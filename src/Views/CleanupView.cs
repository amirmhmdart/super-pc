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
    public sealed class CleanupView : ModuleView
    {
        public List<JunkGroup> Groups = new List<JunkGroup>();
        JunkKind? _scanning; readonly HashSet<JunkKind> _scanned = new HashSet<JunkKind>();
        long _found; double _progress; string _current = ""; long _freed; int _skipped; JunkGroup _detail; bool _byApp;
        public bool HasScanned;

        public CleanupView() : base(ModuleInfo.Cleanup) { }

        public long Total => Groups.Sum(g => g.Total);
        public long Selected => Groups.Where(g => g.Enabled).Sum(g => g.Size);
        /// <summary>What Smart Care's Run removes: everything ticked except the Recycle Bin and admin system junk (those are confirmed here).</summary>
        public long SelectedSafe => Groups.Where(g => g.Enabled && g.Kind != JunkKind.RecycleBin && g.Kind != JunkKind.System).Sum(g => g.Size);
        public override string Badge => HasScanned && Total > 0 ? Fmt.Bytes(Total) : null;

        static IEnumerable<JunkKind> Kinds => Enum.GetValues(typeof(JunkKind)).Cast<JunkKind>().Where(k => !Prefs.Shared.DisabledKinds.Contains(k.ToString()));

        public async Task ScanAsync(bool animated = true)
        {
            Groups = new List<JunkGroup>(); _found = 0; _scanned.Clear(); _detail = null;
            Go(Phase.Scanning);
            var running = await Task.Run(() => Sys.RunningNames());
            foreach (var k in Kinds)
            {
                _scanning = k; Render();
                var start = DateTime.Now;
                string skipped = ""; var open = new List<OpenApp>();
                var items = await Task.Run(() => JunkScanner.Scan(k, running, out skipped, open));
                if (animated) { var e = (DateTime.Now - start).TotalMilliseconds; if (e < 350) await Task.Delay(350 - (int)e); }
                var g = new JunkGroup { Kind = k, Items = items, Skipped = skipped, Open = open };
                // Admin junk and the Recycle Bin are opt-in: one asks for a UAC prompt, the other deletes for good.
                g.Enabled = Choices.On("junk:" + k); // remembered
                _scanned.Add(k);
                if (items.Count > 0 || open.Any(o => o.Size > 0)) Groups.Add(g);
                _found += g.Total;
            }
            _scanning = null; HasScanned = true;
            Go(Phase.Results);
        }

        public long Freed => _freed; ProofEntry _proof; string _report; public string ReportFile => _report;

        public async Task CleanAsync(bool safeOnly = false)
        {
            var targets = Groups.Where(g => g.Enabled && !(safeOnly && (g.Kind == JunkKind.RecycleBin || g.Kind == JunkKind.System))).ToList();
            _freed = 0; _skipped = 0; _progress = 0; _proof = null; _report = null; var report = new Report();
            var start = Snapshot.Take();
            Go(Phase.Working);
            var allowed = JunkScanner.Allowed();
            var items = targets.Where(g => g.Kind != JunkKind.RecycleBin && g.Kind != JunkKind.System).SelectMany(g => g.Items.Where(i => i.Selected)).ToList();
            int n = Math.Max(1, items.Count + (targets.Any(g => g.Kind == JunkKind.RecycleBin) ? 1 : 0) + (targets.Any(g => g.Kind == JunkKind.System) ? 1 : 0)), i = 0;
            foreach (var it in items)
            {
                _current = it.Path;
                var left = await Task.Run(() => JunkScanner.Remove(it, allowed));
                _freed += Math.Max(0, it.Size - left);
                if (left > 0) _skipped++;
                report.Add(it.Path, it.Size, left <= 0 ? "removed" : left < it.Size ? "partly" : "in use");
                _progress = (double)++i / n;
                if (i % 5 == 0 || items.Count < 60) Render();
            }
            var sys = targets.FirstOrDefault(g => g.Kind == JunkKind.System);
            if (sys != null)
            {
                _current = "Windows Update files and system temp (admin)…"; Render();
                var ids = sys.Items.Where(x => x.Selected && x.Tag is JunkSource s).Select(x => ((JunkSource)x.Tag).SystemId).Distinct().ToArray();
                if (ids.Length > 0)
                {
                    var before = sys.Items.Where(x => x.Selected).Sum(x => x.Size);
                    var r = await Elevated.RunAsync("clean-system", ids);
                    if (r == -2) _skipped++;
                    else
                    {
                        long after = await Task.Run(() => sys.Items.Where(x => x.Selected).Sum(x => Fs.Exists(x.Path) ? Fs.Size(x.Path) : 0));
                        _freed += Math.Max(0, before - after);
                        foreach (var x in sys.Items.Where(x => x.Selected)) report.Add(x.Path, x.Size, Fs.Exists(x.Path) ? "in use" : "removed");
                    }
                }
                _progress = (double)++i / n;
            }
            if (targets.Any(g => g.Kind == JunkKind.RecycleBin))
            {
                _current = "Emptying the Recycle Bin…"; Render();
                var (size, _) = Fs.RecycleBinInfo();
                if (await Task.Run(() => Fs.EmptyRecycleBin())) { _freed += size; report.Add("Recycle Bin", size, "emptied"); } else _skipped++;
                _progress = 1;
            }
            _report = report.Save("Junk cleanup"); Prefs.Shared.Log("Junk cleanup", _freed, _report);
            if (!safeOnly) { _current = "Checking the result…"; Render(); _proof = await Proof.Finish("Cleanup", start); }
            Groups.Clear(); HasScanned = false;
            Go(Phase.Done);
        }

        protected override UIElement Build()
        {
            switch (Phase)
            {
                case Phase.Idle:
                    return Screens.Landing(Info, "Scan", () => _ = ScanAsync());
                case Phase.Scanning:
                    {
                        var steps = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 640 };
                        foreach (var k in Kinds)
                        {
                            bool done = _scanned.Contains(k), now = _scanning == k;
                            steps.Children.Add(new Capsule
                            {
                                Child = H(7, Glyph(done ? "" : JunkInfo.Glyph(k), 12, done ? B(Mint) : W(now ? 1 : 0.45)), T(JunkInfo.Title(k), 12.5, FontWeights.Medium, now || done ? 1 : 0.5)),
                                CornerRadius = new CornerRadius(0), Background = W(now ? 0.14 : 0.06), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(4),
                            });
                        }
                        return Screens.Scanning(Info, Fmt.Bytes(_found) + " found", _scanning.HasValue ? "Looking at " + JunkInfo.Title(_scanning.Value) : "", steps);
                    }
                case Phase.Working:
                    return Screens.Working(Info, "Cleaning up…", _progress, _current);
                case Phase.Done:
                    return Screens.Done(Info, Fmt.Bytes(_freed) + " cleaned", _skipped > 0 ? $"{Fmt.Plural(_skipped, "item")} were in use and were left alone." : "Your PC is tidier. Apps will rebuild what they need.", () => Go(Phase.Idle), _proof == null ? null : V(12, ToolboxView.ProofCard(_proof, false).Let(c => { c.Width = 480; return c; }), Screens.ReportButton(_report)?.Center()));
                default:
                    return _detail != null ? Detail(_detail) : ResultsView();
            }
        }

        UIElement ResultsView()
        {
            if (Groups.Count == 0)
                return Screens.Results(Info, "All clean", "No junk worth removing right now.", Screens.Empty("", "Nothing to clean", "Check back in a few days."), Screens.Rescan(() => _ = ScanAsync()));
            var grid = new UniformGrid3();
            foreach (var g in Groups) grid.Add(Card(g));
            var body = _byApp ? ByApp() : Scroll(grid.Panel);
            var tabs = H(8, K.Tab("By type", !_byApp, () => { _byApp = false; Render(); }, Info.Colors, "clean"), K.Tab("By app", _byApp, () => { _byApp = true; Render(); }, Info.Colors, "clean"));
            var right = Primary("Clean   " + Fmt.Bytes(Selected), Info.Colors, () =>
            {
                Main.Review("Clean " + Fmt.Bytes(Selected) + "?", Plan(false), "Clean", Info.Colors, () => _ = CleanAsync(), "Junk is deleted right away, so the space is yours at once. Afterwards you can see a list of everything that was removed.");
            });
            right.IsEnabled = Selected > 0;
            return Screens.Results(Info, Fmt.Bytes(Total) + " of junk", _byApp ? "Choose what to clean in each app. Your choices are remembered." : "Pick what to remove. Apps recreate these files whenever they need them.", body, H(10, Screens.Rescan(() => _ = ScanAsync()), Ghost("Only what's safe", OnlySafe, "\uE73E").Tip("Ticks everything marked Safe and nothing else")), right, tabs);
        }

        /// <summary>What a clean would do, in plain words.</summary>
        public List<PlanItem> Plan(bool safeOnly) => Groups.Where(g => g.Enabled && g.Size > 0 && !(safeOnly && (g.Kind == JunkKind.RecycleBin || g.Kind == JunkKind.System)))
            .Select(g => new PlanItem { Glyph = JunkInfo.Glyph(g.Kind), Colors = JunkInfo.Colors(g.Kind), Title = JunkInfo.Title(g.Kind), Detail = JunkInfo.After(g.Kind), Risk = JunkInfo.Level(g.Kind), Size = g.Size }).ToList();

        void OnlySafe()
        {
            foreach (var g in Groups)
            {
                g.Enabled = JunkInfo.Level(g.Kind) == Risk.Safe; Choices.Set("junk:" + g.Kind, g.Enabled);
                foreach (var i in g.Items) i.Selected = !(i.Tag is JunkSource s) || AppCaches.Wanted(s);
            }
            Render();
        }

        public void ShowByApp(bool on) { _byApp = on; Render(); }

        static string ExeOf(string label)
        {
            var procs = label switch { "Google Chrome" => new[] { "chrome" }, "Microsoft Edge" => new[] { "msedge" }, "Brave" => new[] { "brave" }, "Firefox" => new[] { "firefox" }, "Opera" => new[] { "opera" }, "Vivaldi" => new[] { "vivaldi" }, "Spotify" => new[] { "Spotify" }, _ => AppCaches.ProcessesOf(label) };
            foreach (var p in procs)
                foreach (var hive in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
                    try { using var k = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + p + ".exe"); if (k?.GetValue(null) is string f && System.IO.File.Exists(f.Trim('"'))) return f.Trim('"'); } catch { }
            return null;
        }

        /// <summary>The same caches, one row per app, with a tick for each kind. Choices are remembered for the next scan and for Autopilot.</summary>
        UIElement ByApp()
        {
            var list = new StackPanel();
            list.Children.Add(Screens.Notice("\uE72E", "Only caches are listed here. Passwords, cookies, history, bookmarks and sign-ins are never touched.", Mint));
            var groups = Groups.Where(g => g.Kind == JunkKind.Browser || g.Kind == JunkKind.AppCache).ToList();
            var items = groups.SelectMany(g => g.Items.Where(i => i.Tag is JunkSource s && s.Label != "").Select(i => (g, i, s: (JunkSource)i.Tag))).ToList();
            foreach (var app in items.GroupBy(x => x.s.Label).OrderByDescending(a => a.Sum(x => x.i.Size)))
            {
                var name = app.Key;
                void Set(string what, bool on)
                {
                    // Turning on one app must not bring back the others in a type that was switched off.
                    foreach (var g in app.Select(x => x.g).Distinct().Where(g => on && !g.Enabled).ToList())
                    {
                        g.Enabled = true; Choices.Set("junk:" + g.Kind, true);
                        foreach (var x in items.Where(x => x.g == g)) x.i.Selected = false;
                        foreach (var k in items.Where(x => x.g == g).Select(x => (x.s.Label, x.s.What)).Distinct()) AppCaches.Choose(k.Label, k.What, false);
                    }
                    foreach (var x in app.Where(x => what == null || x.s.What == what)) x.i.Selected = on;
                    foreach (var k in app.Select(x => x.s.What).Distinct().Where(k => what == null || k == what)) AppCaches.Choose(name, k, on);
                    Render();
                }
                var kinds = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                foreach (var kind in app.GroupBy(x => x.s.What).OrderByDescending(k => k.Sum(x => x.i.Size)))
                {
                    var what = kind.Key; var c = Check(kind.All(x => x.i.Selected && x.g.Enabled), on => Set(what, on), Info.Colors); AutomationName(c, name + ": " + what);
                    kinds.Children.Add(H(8, c, T(what, 13, opacity: 0.85).VCenter(), T(Fmt.Bytes(kind.Sum(x => x.i.Size)), 12.5, opacity: 0.5).VCenter()).M(0, 0, 26, 4));
                }
                var all = Check(app.Any(x => x.i.Selected && x.g.Enabled), on => Set(null, on), Info.Colors); AutomationName(all, name);
                var exe = ExeOf(name); var chosen = app.Where(x => x.i.Selected && x.g.Enabled).Sum(x => x.i.Size);
                var row = Cols("auto", "auto", "*", "auto");
                row.Add(all.VCenter().Col(0), (exe != null ? (FrameworkElement)FileIcon(exe, 34) : Tile("\uE7B8", JunkInfo.Colors(JunkKind.AppCache), 34)).VCenter().M(14, 0, 14, 0).Col(1),
                        V(0, T(name, 15, FontWeights.SemiBold), kinds).VCenter().Col(2), T(Fmt.Bytes(chosen), 15, FontWeights.SemiBold, chosen > 0 ? 1 : 0.4).VCenter().M(12, 0, 4, 0).Col(3));
                list.Children.Add(Glass(row, 20, 14).M(0, 0, 0, 8));
            }
            var open = groups.SelectMany(g => g.Open).Where(o => o.Size > 1_000_000).GroupBy(o => o.Label).Select(o => new OpenApp { Label = o.Key, Size = o.Sum(x => x.Size), Processes = o.SelectMany(x => x.Processes).Distinct().ToArray() }).OrderByDescending(o => o.Size).ToList();
            if (open.Count > 0) list.Children.Add(Section("Open right now"));
            foreach (var o in open)
            {
                var quit = o.Processes.Length == 0 ? null : Ghost("Quit and rescan", () => Main.Confirm($"Quit {o.Label}?", "Save your work first. Super PC asks the app to close and never forces it.", "Quit", Info.Colors, async () =>
                {
                    await Task.Run(() => { foreach (var n in o.Processes) foreach (var p in System.Diagnostics.Process.GetProcessesByName(n)) using (p) try { if (p.MainWindowHandle != System.IntPtr.Zero) p.CloseMainWindow(); } catch { } });
                    await Task.Delay(3000); await ScanAsync(false);
                }));
                var exe = ExeOf(o.Label);
                list.Children.Add(Screens.Row(null, exe != null ? (FrameworkElement)FileIcon(exe, 30) : Tile("\uE7B8", new[] { "#3B3750", "#2A2739" }, 34), o.Label, "Close it to clean its cache.", o.Size, quit));
            }
            if (items.Count == 0 && open.Count == 0) list.Children.Add(Screens.Empty("\uE73E", "Nothing to clean", "Check back in a few days."));
            return Scroll(list);
        }

        static UIElement Section(string t) => T(t, 15, FontWeights.Bold).M(4, 12, 0, 8);

        UIElement Card(JunkGroup g)

        {
            var colors = JunkInfo.Colors(g.Kind);
            var top = Cols("auto", "*", "auto");
            top.Add(Tile(JunkInfo.Glyph(g.Kind), colors).Col(0), Switch(g.Enabled, on => { g.Enabled = on; Choices.Set("junk:" + g.Kind, on); Render(); }, colors).Let(s => { s.VerticalAlignment = VerticalAlignment.Top; AutomationName(s, "Include " + JunkInfo.Title(g.Kind)); return s; }).Col(2));
            var bottom = Cols("*", "auto");
            bottom.Add(T(Fmt.Bytes(g.Size), 26, FontWeights.Bold).VCenter().Col(0), Ghost(Fmt.Plural(g.SelectedCount, "item") + "  ", () => { _detail = g; Render(); }).Col(1));
            ((Button)bottom.Children[1]).Content = H(6, T(Fmt.Plural(g.SelectedCount, "item"), 13, FontWeights.Medium), Glyph("", 10));
            var v = V(0, top, H(8, T(JunkInfo.Title(g.Kind), 17, FontWeights.Bold), Screens.RiskPill(JunkInfo.Level(g.Kind))).M(0, 14, 0, 0), T(JunkInfo.Subtitle(g.Kind), 12.5, opacity: 0.8, wrap: TextWrapping.Wrap).M(0, 3, 0, 0), T(JunkInfo.After(g.Kind), 12.5, opacity: 0.55, wrap: TextWrapping.Wrap).M(0, 3, 0, 0),
                      string.IsNullOrEmpty(g.Skipped) ? null : T(g.Skipped, 11.5, brush: B(Amber), wrap: TextWrapping.Wrap).M(0, 4, 0, 0),
                      bottom.M(0, 14, 0, 0));
            var card = Glass(v, 28, 20);
            if (!g.Enabled) card.Opacity = 0.6;
            return card;
        }

        UIElement Detail(JunkGroup g)
        {
            var list = new StackPanel();
            foreach (var it in g.Items.Take(500))
            {
                var check = Check(it.Selected, on => { it.Selected = on; Render(); }, JunkInfo.Colors(g.Kind));
                AutomationName(check, it.Name);
                var sub = it.Path == "Recycle Bin" ? it.Note : (string.IsNullOrEmpty(it.Note) ? it.Path : it.Note + " · " + it.Path);
                var reveal = it.Path == "Recycle Bin" ? null : IconButton("", () => Fs.Reveal(it.Path), "Show in Explorer", 30);
                UIElement tools = reveal == null ? null : H(6, reveal, Screens.Protect(it.Path, () => { g.Items.Remove(it); Render(); }));
                list.Children.Add(Screens.Row(check, FileIcon(it.Path == "Recycle Bin" ? null : it.Path, 28), it.Name, sub, it.Size, tools));
            }
            if (g.Items.Count > 500) list.Children.Add(T($"…and {g.Items.Count - 500} more", 13, opacity: 0.5).M(6));
            var all = Ghost(g.Items.All(i => i.Selected) ? "Deselect all" : "Select all", () => { bool on = !g.Items.All(i => i.Selected); g.Items.ForEach(i => i.Selected = on); Render(); });
            return Screens.Results(Info, JunkInfo.Title(g.Kind), $"{Fmt.Bytes(g.Size)} selected of {Fmt.Bytes(g.Total)}. " + JunkInfo.After(g.Kind), Scroll(list),
                H(10, Screens.Back(() => { _detail = null; Render(); }), all), null);
        }
    }

    /// <summary>A simple responsive 3-column card grid.</summary>
    public sealed class UniformGrid3
    {
        public readonly Grid Panel = new Grid();
        int _n;
        public UniformGrid3(int cols = 3)
        {
            for (int i = 0; i < cols; i++) { Panel.ColumnDefinitions.Add(new ColumnDefinition()); if (i < cols - 1) Panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) }); }
            Cols = cols;
        }
        readonly int Cols;
        public void Add(UIElement e)
        {
            int r = _n / Cols, c = _n % Cols;
            if (c == 0) { Panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); if (r > 0) { } }
            Grid.SetRow(e, r); Grid.SetColumn(e, c * 2);
            if (e is FrameworkElement fe) fe.Margin = new Thickness(0, 0, 0, 16);
            Panel.Children.Add(e); _n++;
        }
    }
}
