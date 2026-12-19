using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SuperPC.Core;
using SuperPC.Models;
using SuperPC.UI;
using static SuperPC.UI.K;

namespace SuperPC.Views
{
    /// <summary>PC Timeline, Crash Doctor, Live Monitor, Sleeping apps and Before &amp; after.</summary>
    public sealed partial class ToolboxView
    {
        public List<CrashItem> Crashes; public List<TimelineItem> Events; List<SleepCandidate> _sleep;
        string _filter = "all"; int _days = 30; (double latest, double usual)? _boot;

        public async Task ScanInsightAsync()
        {
            var c = await Task.Run(() => CrashDoctor.Scan());
            Events = await Task.Run(() => Timeline.Build(c));
            Crashes = c;
        }

        async Task LoadInsight(string tool)
        {
            if (tool == "sleep") { _sleep = null; Render(); _sleep = await Task.Run(() => Sleeper.Candidates()); if (_tool == tool) Render(); return; }
            Crashes = null; Render();
            await ScanInsightAsync();
            if (_tool == tool) Render();
        }

        // ---------------- timeline ----------------
        static (string glyph, string[] colors) Look(EventKind k) => k switch
        {
            EventKind.Installed => ("\uE896", new[] { Sky, Violet }),
            EventKind.Removed => ("\uE74D", new[] { "#6B7280", "#4B5563" }),
            EventKind.Update => ("\uE895", new[] { Mint, Teal }),
            EventKind.UpdateFailed => ("\uE7BA", new[] { Amber, Coral }),
            EventKind.Driver => ("\uE950", new[] { Violet, Pink }),
            EventKind.Crash => ("\uEBE8", new[] { Rose, Pink }),
            EventKind.Power => ("\uE7E8", new[] { Rose, Coral }),
            _ => ("\uE734", new[] { Lilac, Violet }),
        };

        UIElement TimelinePage(UIElement back)
        {
            if (Crashes == null || Events == null) return Screens.Scanning(Info, "Reading what happened…", "Installs, updates, drivers and crashes");
            var since = DateTime.Today.AddDays(-_days);
            var all = Events.Where(e => e.When >= since).ToList();
            var shown = _filter == "problems" ? all.Where(e => e.Problem).ToList() : _filter == "changes" ? all.Where(e => e.Change).ToList() : all;
            var tabs = H(0,
                Tab($"Everything  ·  {all.Count}", _filter == "all", () => { _filter = "all"; Render(); }, Info.Colors, "tl"),
                Tab($"Problems  ·  {all.Count(e => e.Problem)}", _filter == "problems", () => { _filter = "problems"; Render(); }, Info.Colors, "tl"),
                Tab($"Changes  ·  {all.Count(e => e.Change)}", _filter == "changes", () => { _filter = "changes"; Render(); }, Info.Colors, "tl"));
            var list = new StackPanel();
            foreach (var day in shown.GroupBy(e => e.When.Date))
            {
                var d = day.Key; var rel = d == DateTime.Today ? "Today" : d == DateTime.Today.AddDays(-1) ? "Yesterday" : d.Show(L.Arabic ? "dddd d MMMM" : "dddd, d MMMM");
                list.Children.Add(T(rel, 15, FontWeights.Bold, 0.85).M(4, list.Children.Count == 0 ? 0 : 12, 0, 8));
                foreach (var e in day)
                {
                    var (glyph, colors) = Look(e.Kind);
                    UIElement trailing = e.Kind == EventKind.Crash || e.Kind == EventKind.Power ? Ghost("Explain", () => Open("crash"), null, 12.5) : null;
                    var sub = (e.DateOnly ? "" : e.When.Show("t")) + (string.IsNullOrEmpty(e.Detail) ? "" : (e.DateOnly ? "" : " · ") + e.Detail);
                    list.Children.Add(Screens.Row(null, Tile(glyph, colors, 34), e.Title, sub, null, trailing));
                }
            }
            if (shown.Count == 0) list.Children.Add(Screens.Empty("\uE73E", "Nothing here", "Windows recorded nothing like this in the last " + _days + " days."));
            var range = H(6, Enumerable.Select(new[] { 7, 30, 60 }, n => (UIElement)Ghost(n + " days", () => { _days = n; Render(); }, null, 12.5).Let(b => { if (n == _days) b.Background = W(0.22); return b; })).ToArray());
            return Screens.Results(Info, "PC Timeline", "What was installed, updated or removed, next to what went wrong.", Scroll(list), H(10, back, Screens.Rescan(() => _ = LoadInsight("timeline"))), range, tabs);
        }

        // ---------------- crash doctor ----------------
        UIElement CrashPage(UIElement back)
        {
            if (Crashes == null || Events == null) return Screens.Scanning(Info, "Reading crash records…", "Blue screens, power loss and apps that crashed");
            var list = new StackPanel();
            foreach (var c in Crashes)
            {
                var (glyph, colors) = c.Kind == CrashKind.PowerLoss || c.Kind == CrashKind.ForcedOff ? Look(EventKind.Power) : c.Kind == CrashKind.BlueScreen ? ("\uE7BA", new[] { Rose, Pink }) : ("\uEBE8", new[] { Amber, Coral });
                var icon = c.Path != null ? (FrameworkElement)FileIcon(c.Path, 36) : Tile(glyph, colors, 40);
                var head = Cols("auto", "*", "auto");
                head.Add(icon.Let(i => { i.VerticalAlignment = VerticalAlignment.Top; return i; }).Col(0),
                         V(2, T(c.Title, 16, FontWeights.Bold, wrap: TextWrapping.Wrap), T($"{Fmt.Plural(c.Times.Count, "time")} in 60 days · last {Fmt.Ago(c.Last)}", 12.5, opacity: 0.6)).M(14, 0, 14, 0).Col(1),
                         c.Serious ? Pill("Worth fixing", Rose).Let(p => { p.VerticalAlignment = VerticalAlignment.Top; return p; }).Col(2) : null);
                var body = V(10, head, Para("What happened", c.What), Para("What to do", c.Next));
                if (c.Notes.Count > 0) body.Children.Add(Para("When", string.Join("\n", c.Notes.Take(5))).M(0, 10, 0, 0));
                // Only useful for things that began inside the window we can see.
                var before = Timeline.Before(Events, c.First);
                if (before.Count > 0 && c.Kind != CrashKind.PowerLoss && c.Kind != CrashKind.ForcedOff)
                    body.Children.Add(Para("Changed in the 3 days before it first happened", string.Join(", ", before.Select(b => b.Title).Distinct().Take(6)) + ". This could be a coincidence.").M(0, 10, 0, 0));
                var tech = string.Join(" · ", new[] { c.Code, string.IsNullOrEmpty(c.Module) ? null : c.Module }.Where(x => !string.IsNullOrEmpty(x)));
                var actions = H(8);
                if (c.Link != null) actions.Children.Add(Ghost(c.LinkLabel, () => Fs.OpenUrl(c.Link), null, 12.5).M(0, 0, 8, 0));
                if (c.Path != null && Fs.Exists(c.Path)) actions.Children.Add(Ghost("Show app", () => Fs.Reveal(c.Path), null, 12.5).M(0, 0, 8, 0));
                if (tech != "") actions.Children.Add(T("Code: " + tech, 12, opacity: 0.45).VCenter());
                if (actions.Children.Count > 0) body.Children.Add(actions.M(0, 12, 0, 0));
                list.Children.Add(Glass(body, 26, 18).M(0, 0, 0, 10));
            }
            if (Crashes.Count == 0) list.Children.Add(Screens.Empty("\uE73E", "No crashes", "Windows recorded no blue screens, power loss or app crashes in the last 60 days."));
            var serious = Crashes.Count(c => c.Serious); int blue = Crashes.Where(c => c.Kind == CrashKind.BlueScreen).Sum(c => c.Times.Count);
            var title = Crashes.Count == 0 ? "Running smoothly" : serious > 0 ? Fmt.Plural(serious, "thing") + " worth fixing" : "Nothing serious";
            return Screens.Results(Info, title, blue > 0 ? $"{Fmt.Plural(blue, "blue screen")} in the last 60 days." : "No blue screens in the last 60 days.", Scroll(list),
                H(10, back, Screens.Rescan(() => _ = LoadInsight("crash")), Ghost("See the timeline", () => { _filter = "all"; Open("timeline"); }, "\uE81C")),
                Crashes.Count == 0 ? null : Ghost("Copy report", () => { try { Clipboard.SetText(Report()); Main.Info("Copied", "Paste it into an email or a forum post to get help."); } catch { } }, "\uE8C8"));
        }

        static StackPanel Para(string title, string text) => V(2, T(title, 12.5, FontWeights.SemiBold, 0.55), T(text, 14, opacity: 0.92, wrap: TextWrapping.Wrap));

        string Report() => "Super PC crash report\r\n" + Sys.WindowsName + "\r\n\r\n" + string.Join("\r\n\r\n", Crashes.Select(c =>
            $"{c.Title}: {Fmt.Plural(c.Times.Count, "time")}, last {c.Last:yyyy-MM-dd HH:mm}" + (string.IsNullOrEmpty(c.Code) ? "" : $"\r\nCode: {c.Code}") + (string.IsNullOrEmpty(c.Module) ? "" : $"\r\nModule: {c.Module}") + $"\r\n{c.What}"));

        // ---------------- live monitor ----------------
        UIElement MonitorPage(UIElement back)
        {
            var sw = Switch(Prefs.Shared.Widget, on => { MiniWidget.Set(on); }, Info.Colors);
            AutomationName(sw, "Mini widget");
            var row = Screens.Row(null, Tile("\uE7F4", Info.Colors, 36), "Mini widget", "A slim bar that stays on top: memory, CPU, disk and network. Click its logo to free up memory, the arrow for more. Right-click to close it.", null, sw);
            return Screens.Results(Info, "Live Monitor", "Updated every second. No driver and no admin rights needed.", Scroll(V(0, new MonitorPanel(), row.M(0, 6, 0, 0))), H(10, back, Ghost("Heavy apps", () => { Main.Show(Main.Performance); Main.Performance.ShowTab("heavy"); }, "\uE9D9")));
        }

        // ---------------- sleeping apps ----------------
        UIElement SleepPage(UIElement back)
        {
            if (_sleep == null) return Screens.Scanning(Info, "Looking at background apps…", "What's running and how much it uses");
            var P = Prefs.Shared;
            var list = new StackPanel();
            list.Children.Add(Screens.Notice("\uE946", "Apps you choose run in Windows' Efficiency mode while they're in the background and wake the moment you switch to them. Nothing is closed. Don't choose music, call, download or recording apps.", Sky).M(0, 0, 0, 10));
            if (P.SleepApps.Count > 0 && !P.CloseToTray)
                list.Children.Add(Screens.Notice("\uE7BA", "This works while Super PC is running. Keep it in the tray when you close the window?", Amber, () => { P.CloseToTray = true; P.Save(); Render(); }, "Keep in tray").M(0, 0, 0, 10));
            foreach (var a in _sleep)
            {
                var sw = Switch(a.Chosen, async on => { await Task.Run(() => Sleeper.Choose(a.Process, on)); _sleep = await Task.Run(() => Sleeper.Candidates()); Render(); }, Info.Colors);
                AutomationName(sw, "Let " + a.Name + " sleep");
                list.Children.Add(Screens.Row(null, FileIcon(a.Path, 30), a.Name, a.Memory > 0 ? Fmt.Bytes(a.Memory) + " of memory" : "Not running right now", null, sw, a.Asleep ? Pill("Asleep", Lilac) : null));
            }
            int n = P.SleepApps.Count;
            return Screens.Results(Info, n == 0 ? "Sleeping apps" : $"{Fmt.Plural(n, "app")} may sleep", "Less CPU, heat and battery use from apps you aren't using.", Scroll(list), H(10, back, Ghost("Refresh", () => _ = LoadInsight("sleep"), "\uE72C")));
        }

        // ---------------- before & after ----------------
        UIElement ProofPage(UIElement back)
        {
            var list = new StackPanel();
            string bootText = _boot == null ? "Reads Windows' own startup records. They're for administrators only, so Windows will ask."
                : _boot.Value.usual <= 0 ? $"Your last startup took {_boot.Value.latest:0} seconds. There's nothing earlier to compare with yet."
                : $"Your last startup took {_boot.Value.latest:0} seconds. Before that it was usually {_boot.Value.usual:0} seconds. " +
                  (_boot.Value.usual - _boot.Value.latest >= 3 ? $"That's {_boot.Value.usual - _boot.Value.latest:0} seconds faster." : _boot.Value.latest - _boot.Value.usual >= 3 ? $"That's {_boot.Value.latest - _boot.Value.usual:0} seconds slower." : "No real difference.");
            var g = Cols("auto", "*", "auto");
            g.Add(Tile("\uE7E8", new[] { Mint, Teal }, 46).Col(0), V(2, T("Startup time", 17, FontWeights.Bold), T(_note ?? bootText, 13, opacity: 0.65, wrap: TextWrapping.Wrap)).VCenter().M(14, 0, 14, 0).Col(1),
                  Ghost("Measure", async () =>
                  {
                      var r = await Elevated.RunAsync("boot-time");
                      _boot = Proof.Unpack(r);
                      _note = r == -2 ? "Cancelled." : _boot == null ? "Windows has no startup records to read yet." : null;
                      Render();
                  }).VCenter().Col(2));
            list.Children.Add(Glass(g, 26, 18).M(0, 0, 0, 10));
            list.Children.Add(Screens.Notice("\uE946", "Turned startup apps off? Restart your PC, use it for a minute, then measure again.", Sky).M(0, 0, 0, 14));
            foreach (var e in Enumerable.Reverse(Prefs.Shared.Proofs)) list.Children.Add(ProofCard(e).M(0, 0, 0, 10));
            if (Prefs.Shared.Proofs.Count == 0) list.Children.Add(Screens.Empty("\uE9D2", "Nothing measured yet", "Every cleanup and maintenance run is measured from now on, before and after."));
            return Screens.Results(Info, "Before & after", "Did it help? Measured on your PC, not promised.", Scroll(list), back);
        }

        /// <summary>Measured result of one run. Also shown on the Done screens.</summary>
        public static FrameworkElement ProofCard(ProofEntry e, bool title = true)
        {
            UIElement Line(string name, string from, string to, bool better)
            {
                var r = Cols("150", "*");
                r.Add(T(name, 13.5, FontWeights.SemiBold, 0.6).Col(0), H(8, T(from, 13.5, opacity: 0.6), Glyph("\uE72A", 10, W(0.4)), T(to, 13.5, FontWeights.SemiBold, brush: better ? B(Mint) : null)).Col(1));
                return r;
            }
            var v = V(6, title ? T($"{e.Action}  ·  {e.Date.Show("g")}", 14.5, FontWeights.Bold) : null,
                T(Proof.Verdict(e), 13.5, opacity: 0.9, wrap: TextWrapping.Wrap),
                Line("Free disk space", Fmt.Bytes(e.DiskBefore), Fmt.Bytes(e.DiskAfter), e.DiskAfter - e.DiskBefore >= Proof.DiskMatters),
                Line("Memory in use", Fmt.Bytes(e.MemBefore), Fmt.Bytes(e.MemAfter), e.MemBefore - e.MemAfter >= Proof.MemMatters));
            if (e.MemBefore - e.MemAfter >= Proof.MemMatters) v.Children.Add(T("Memory fills up again as you use your apps. That's normal.", 12, opacity: 0.5).M(0, 6, 0, 0));
            return Glass(v, 24, 16);
        }
    }

    /// <summary>Four live charts and the drive temperatures. Only reads while it's on screen.</summary>
    public sealed class MonitorPanel : StackPanel
    {
        readonly System.Windows.Threading.DispatcherTimer _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly LiveReader _reader = new LiveReader();
        readonly Chart _cpu = new Chart(new[] { Amber, Coral }, 100), _mem = new Chart(new[] { Violet, Pink }, 100), _gpu = new Chart(new[] { Mint, Teal }, 100), _net = new Chart(new[] { Aqua, Sky }, 0);
        readonly TextBlock _cpuT = Big(), _memT = Big(), _gpuT = Big(), _netT = Big(), _memS = Small(), _gpuS = Small(), _netS = Small(), _cpuS = Small();
        readonly WrapPanel _disks = new WrapPanel(); bool _busy; int _n;

        static TextBlock Big() => T("–", 26, FontWeights.Bold);
        static TextBlock Small() => T("", 12.5, opacity: 0.6);

        public MonitorPanel()
        {
            var grid = new UniformGrid3(2);
            grid.Add(Card("CPU", _cpuT, _cpuS, _cpu)); grid.Add(Card("Memory", _memT, _memS, _mem)); grid.Add(Card("Graphics", _gpuT, _gpuS, _gpu)); grid.Add(Card("Network", _netT, _netS, _net));
            Children.Add(grid.Panel);
            Children.Add(T("Drive temperature", 16, FontWeights.Bold).M(4, 2, 0, 8));
            Children.Add(_disks);
            _timer.Tick += async (s, e) => await Tick();
            IsVisibleChanged += async (s, e) => { if (IsVisible) { _timer.Start(); await Tick(); } else _timer.Stop(); };
            Unloaded += (s, e) => _timer.Stop();
        }

        static UIElement Card(string name, TextBlock value, TextBlock sub, Chart chart)
        {
            chart.Height = 70;
            return Glass(V(4, T(name, 13, FontWeights.SemiBold, 0.65), value, sub, chart.M(0, 10, 0, 0)), 26, 18);
        }

        async Task Tick()
        {
            if (_busy) return; _busy = true;
            try
            {
                bool disks = _n++ % 5 == 0;
                var (s, d) = await Task.Run(() => (_reader.Read(), disks ? DiskTemps.Read() : null));
                _cpuT.Text = s.Cpu + "%"; _cpuS.Text = L.Tr(Environment.ProcessorCount + " threads"); _cpu.Push(s.Cpu);
                _memT.Text = s.Mem + "%"; _memS.Text = L.Tr($"{Fmt.Bytes(s.MemUsed)} of {Fmt.Bytes(s.MemTotal)}"); _mem.Push(s.Mem);
                _gpuT.Text = s.Gpu < 0 ? "–" : L.Tr(s.Gpu + "%" + (s.GpuTemp > 0 ? $"  ·  {s.GpuTemp} °C" : ""));
                _gpuS.Text = L.Tr(s.GpuMemTotal > 0 ? $"{Fmt.Bytes(s.GpuMem)} of {Fmt.Bytes(s.GpuMemTotal)} video memory" : s.Gpu < 0 ? "Not available on this PC" : "Busiest engine"); _gpu.Push(Math.Max(0, s.Gpu));
                _netT.Text = L.Tr("↓ " + LiveReader.Speed(s.Down)); _netS.Text = L.Tr("↑ " + LiveReader.Speed(s.Up)); _net.Push(Math.Max(0, s.Down));
                if (d != null)
                {
                    _disks.Children.Clear();
                    foreach (var x in d)
                        _disks.Children.Add(Glass(H(12, Tile("\uEDA2", x.Hot ? new[] { Rose, Coral } : new[] { Mint, Teal }, 32), V(0, T(x.Name, 13, FontWeights.SemiBold), T($"{x.Temp} °C" + (x.Hot ? " · too hot" : x.Warn > 0 ? $" · limit {x.Warn} °C" : ""), 12.5, opacity: 0.65)).VCenter()), 22, 12).M(0, 0, 10, 10));
                    if (d.Count == 0) _disks.Children.Add(T("These drives don't report a temperature.", 13, opacity: 0.6).M(4, 0, 0, 10));
                }
            }
            catch { }
            finally { _busy = false; }
        }
    }

    /// <summary>A one-minute line chart. Max 0 means it scales itself.</summary>
    public sealed class Chart : FrameworkElement
    {
        readonly Queue<double> _v = new Queue<double>(); readonly string[] _c; readonly double _max;
        public Chart(string[] colors, double max) { FlowDirection = FlowDirection.LeftToRight; /* time runs left to right */ _c = colors; _max = max; }
        public void Push(double v) { _v.Enqueue(v); while (_v.Count > 60) _v.Dequeue(); InvalidateVisual(); }
        protected override void OnRender(System.Windows.Media.DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 4 || h < 4) return;
            dc.DrawRoundedRectangle(W(0.04), null, new Rect(0, 0, w, h), 8, 8);
            if (_v.Count < 2) return;
            double max = _max > 0 ? _max : Math.Max(100_000, _v.Max() * 1.15), step = w / 59; var pts = _v.ToArray(); double x0 = w - (pts.Length - 1) * step;
            Point P(int i) => new Point(x0 + i * step, h - 2 - Math.Min(1, pts[i] / max) * (h - 6));
            var line = new System.Windows.Media.StreamGeometry(); var fill = new System.Windows.Media.StreamGeometry();
            using (var g = line.Open()) { g.BeginFigure(P(0), false, false); for (int i = 1; i < pts.Length; i++) g.LineTo(P(i), true, true); }
            using (var g = fill.Open()) { g.BeginFigure(new Point(x0, h), true, true); for (int i = 0; i < pts.Length; i++) g.LineTo(P(i), false, false); g.LineTo(new Point(w, h), false, false); }
            dc.PushClip(new System.Windows.Media.RectangleGeometry(new Rect(0, 0, w, h), 8, 8));
            dc.DrawGeometry(B(_c[0], 0.18), null, fill);
            dc.DrawGeometry(null, new System.Windows.Media.Pen(Grad(_c), 2) { LineJoin = System.Windows.Media.PenLineJoin.Round }, line);
            dc.Pop();
        }
    }

    /// <summary>The small always-on-top bar. The logo frees memory, the arrow shows more. It never takes focus when it opens.</summary>
    public sealed class MiniWidget : Window
    {
        static MiniWidget _open;
        public static MiniWidget Current => _open;
        readonly System.Windows.Threading.DispatcherTimer _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly LiveReader _reader = new LiveReader();
        readonly TextBlock _mem = Num(), _cpu = Num(), _disk = Num(), _net = Num(), _gpu = Small(), _down = Small(), _up = Small(), _used = Small(), _drive = Small();
        readonly TextBlock _msg = T("", 13, FontWeights.SemiBold); readonly StackPanel _stats; readonly Border _more; readonly FrameworkElement _gpuRow, _diskCell, _driveRow; readonly TextBlock _arrow = Glyph("\uE70D", 11);
        bool _busy, _freeing;

        static TextBlock Num() => T("–", 15, FontWeights.SemiBold);
        static TextBlock Small() => T("–", 12.5, FontWeights.SemiBold).Let(t => { t.HorizontalAlignment = HorizontalAlignment.Right; return t; });

        public static void Set(bool on) { Prefs.Shared.Widget = on; Prefs.Shared.Save(); if (on) Open(); else _open?.Close(); }
        public static void Reopen() { _open?.Close(); Open(); }
        public static void Open() { if (_open != null) return; _open = new MiniWidget(); _open.Show(); }

        MiniWidget()
        {
            var P = Prefs.Shared;
            Title = "Super PC widget"; FlowDirection = L.Flow; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = System.Windows.Media.Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
            FontFamily = K.Font; Foreground = System.Windows.Media.Brushes.White; UseLayoutRounding = true;

            FrameworkElement Cell(string name, TextBlock v, double width, bool first = false)
            {
                var cell = V(0, T(name, 10, FontWeights.Medium, 0.6), v); cell.Width = width;
                return first ? cell : (FrameworkElement)H(11, new Border { Width = 1, Height = 22, Background = W(0.14), VerticalAlignment = VerticalAlignment.Center }, cell);
            }
            _diskCell = Cell("Disk", _disk, 42);
            _stats = H(11, Cell("Memory", _mem, 46, true), Cell("CPU", _cpu, 42), _diskCell, Cell("Network", _net, 84));
            _msg.Visibility = Visibility.Collapsed; _msg.VerticalAlignment = VerticalAlignment.Center; _msg.TextAlignment = TextAlignment.Center;
            // Both share one place, so the bar keeps its width while the message shows.
            var middle = new Grid { VerticalAlignment = VerticalAlignment.Center }; middle.Children.Add(_stats); middle.Children.Add(_msg);

            var face = new Grid { Width = 40, Height = 40 };
            face.Children.Add(new System.Windows.Shapes.Ellipse { Fill = W(0.07), Stroke = Grad(new[] { Violet, Pink }, 0.8), StrokeThickness = 1.5 });
            face.Children.Add(ArtImage("logo_a", 27));
            var boost = Plain(face, () => _ = Boost(), 20).Tip("Free up memory"); AutomationName(boost, "Free up memory");
            var arrow = new Grid { Width = 28, Height = 28 }; arrow.Children.Add(new System.Windows.Shapes.Ellipse { Fill = W(0.1) }); arrow.Children.Add(_arrow);
            var more = Plain(arrow, () => { P.WidgetMore = !P.WidgetMore; P.Save(); ShowMore(); }, 14).Tip("More details"); AutomationName(more, "More details");
            var bar = Card(H(14, boost, middle, more), 25, new Thickness(5, 4, 10, 4));

            FrameworkElement Line(string name, string color, TextBlock v)
            {
                var g = Cols("auto", "auto", "*");
                g.Add(new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = B(color), VerticalAlignment = VerticalAlignment.Center }.Col(0), T(name, 12.5, opacity: 0.7).M(8, 0, 8, 0).Col(1), v.Col(2));
                return g.M(0, 3, 0, 3);
            }
            _gpuRow = Line("GPU", Mint, _gpu);
            _driveRow = Line("Busiest drive", Amber, _drive);
            var free = Ghost("Free up memory", () => _ = Boost(), null, 12.5); var open = Ghost("Open Super PC", () => App.Tray?.Open(), null, 12.5);
            _more = Card(V(0, Line("Memory in use", Violet, _used), _gpuRow, _driveRow, Line("Down", Aqua, _down), Line("Up", Sky, _up), H(8, free, open).M(0, 10, 0, 0)), 20, new Thickness(16, 12, 16, 14));
            _more.Margin = new Thickness(0, 6, 0, 0);
            Content = V(0, bar, _more); ShowMore();

            WindowStartupLocation = WindowStartupLocation.Manual;
            MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2) { App.Tray?.Open(); return; }
                try { DragMove(); } catch { }
                P.WidgetX = Left; P.WidgetY = Top; P.Save();
            };
            var menu = new ContextMenu();
            void Item(string text, Action run) { var m = new MenuItem { Header = L.Plain(text) }; m.Click += (s, e) => run(); menu.Items.Add(m); }
            Item("Open Super PC", () => App.Tray?.Open()); Item("Free up memory", () => _ = Boost()); Item("Close widget", () => Set(false));
            ContextMenu = menu;
            _timer.Tick += async (s, e) => await Tick();
            Loaded += async (s, e) => { Place(); _timer.Start(); await Tick(); };
            Closed += (s, e) => { _timer.Stop(); _open = null; };
        }

        static Border Card(UIElement child, double radius, Thickness pad) { var c = Glass(child, radius, 0); c.Padding = pad; c.Background = B("#F2100D1A"); return c; }

        void ShowMore() { bool on = Prefs.Shared.WidgetMore; _more.Visibility = on ? Visibility.Visible : Visibility.Collapsed; _arrow.Text = on ? "\uE70E" : "\uE70D"; }

        /// <summary>Back where it was, kept fully on the desktop; the top corner the first time.</summary>
        void Place()
        {
            var P = Prefs.Shared; var area = SystemParameters.WorkArea;
            double left = SystemParameters.VirtualScreenLeft, top = SystemParameters.VirtualScreenTop, right = left + SystemParameters.VirtualScreenWidth, bottom = top + SystemParameters.VirtualScreenHeight;
            if (P.WidgetX is double x && P.WidgetY is double y && x >= left && x <= right && y >= top && y <= bottom)
            { Left = Math.Max(left, Math.Min(x, right - ActualWidth - 8)); Top = Math.Max(top, Math.Min(y, bottom - ActualHeight - 8)); }
            else { Left = area.Right - ActualWidth - 16; Top = area.Top + 16; }
        }

        async Task Boost()
        {
            if (_freeing) return; _freeing = true;
            try
            {
                Say("Freeing memory…");
                var freed = await Task.Run(() => Perf.FreeRam());
                Say(freed >= 10_000_000 ? $"Freed {Fmt.Bytes(freed)}." : "Memory is already tidy"); await Tick();
                await Task.Delay(2500);
            }
            catch { }
            finally { Say(null); _freeing = false; }
        }

        void Say(string text)
        {
            if (text != null) _msg.Text = L.Tr(text);
            _msg.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible; _stats.Visibility = text == null ? Visibility.Visible : Visibility.Hidden;
        }

        async Task Tick()
        {
            if (_busy) return; _busy = true;
            try
            {
                var s = await Task.Run(() => { var r = _reader.Read(); r.Disk = _reader.DiskBusy(); return r; });
                _cpu.Text = s.Cpu + "%"; _mem.Text = s.Mem + "%"; _mem.Foreground = s.Mem >= 90 ? B(Coral) : W(1);
                _diskCell.Visibility = s.Disk < 0 ? Visibility.Collapsed : Visibility.Visible; _disk.Text = s.Disk + "%"; _driveRow.Visibility = _diskCell.Visibility; _drive.Text = s.Disk <= 0 ? "–" : _reader.BusyDrive + " " + s.Disk + "%";
                _net.Text = L.Tr(LiveReader.Speed(s.Down < 0 ? -1 : s.Down + s.Up)); _down.Text = L.Tr(LiveReader.Speed(s.Down)); _up.Text = L.Tr(LiveReader.Speed(s.Up));
                _used.Text = L.Tr(Fmt.Bytes(s.MemUsed));
                _gpuRow.Visibility = s.Gpu < 0 ? Visibility.Collapsed : Visibility.Visible; _gpu.Text = s.Gpu + "%" + (s.GpuTemp > 0 ? $" {s.GpuTemp}°" : "");
            }
            catch { }
            finally { _busy = false; }
        }
    }
}
