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
    public sealed class PerformanceView : ModuleView
    {
        public List<StartupItem> StartupItems = new List<StartupItem>();
        public List<HeavyApp> HeavyApps = new List<HeavyApp>();
        List<PowerPlan> _plans = new List<PowerPlan>();
        public List<ServiceItem> ServiceItems = new List<ServiceItem>();
        public List<TaskItem> TaskItems = new List<TaskItem>();
        public ProofEntry LastProof;
        public bool HasScanned;
        string _tab = "maint"; string _kind = "apps"; double _progress; string _current = ""; string _done = ""; string _boost;

        public PerformanceView() : base(ModuleInfo.Performance) { }

        /// <summary>kind (startup tab only): apps, services or tasks.</summary>
        public void ShowTab(string tab, string kind = "apps")
        {
            _kind = kind;
            _tab = tab;
            if (Phase == Phase.Idle) _ = ScanAsync(); else Render();
        }

        internal List<BgApp> _bg; string _turboMsg;

        public int SelectedTasks => Perf.Tasks.Count(t => t.Selected);
        public int StartupOn => StartupItems.Count(s => s.Enabled);

        public async Task ScanAsync(bool animated = true)
        {
            Go(Phase.Scanning);
            var start = DateTime.Now;
            StartupItems = await Task.Run(() => Startup.Scan());
            ServiceItems = await Task.Run(() => Services.Scan());
            TaskItems = await Task.Run(() => SchedTasks.Scan());
            await Task.Run(() => { foreach (var s in StartupItems) Friendly.Describe(s.Display, s.Target); foreach (var t in TaskItems) Friendly.Describe(t.Name, t.Exe); }); // reads each program's name once
            HeavyApps = await Task.Run(() => Perf.Heavy());
            _plans = await Task.Run(() => Perf.Plans());
            _bg = await Task.Run(() => Turbo.Running());
            if (animated) { var e = (DateTime.Now - start).TotalMilliseconds; if (e < 1400) await Task.Delay(1400 - (int)e); }
            HasScanned = true;
            Go(Phase.Results);
        }

        public async Task RunTasksAsync(bool skipAdmin = false)
        {
            var tasks = Perf.Tasks.Where(t => t.Selected && !(skipAdmin && t.Admin)).ToList();
            Go(Phase.Working);
            var start = Snapshot.Take(); LastProof = null;
            int i = 0; long ram = 0; var msgs = new List<string>();
            foreach (var t in tasks.Where(x => !x.Admin))
            {
                _current = t.Title; _progress = (double)i++ / Math.Max(1, tasks.Count); Render();
                switch (t.Id)
                {
                    case "ram": ram = await Task.Run(() => Perf.FreeRam()); break;
                    case "dns": await Task.Run(() => Native.DnsFlushResolverCache()); break;
                    case "icons": await Task.Run(() => Perf.RefreshIcons()); break;
                }
            }
            var admin = tasks.Where(x => x.Admin).ToList();
            if (admin.Count > 0)
            {
                _current = string.Join(", ", admin.Select(a => a.Title)) + (admin.Any(a => a.Slow) ? " — this can take a while" : "");
                _progress = (double)i / Math.Max(1, tasks.Count); Render();
                var (_, before, _) = Sys.Memory();
                var r = await Elevated.RunAsync("maint", admin.Select(a => a.Id).ToArray());
                if (r == -2) msgs.Add("Admin tasks were skipped.");
                else if (r != 0) msgs.Add("Some admin tasks reported problems (see the log in Settings › General).");
                if (admin.Any(a => a.Id == "purge")) { var (_, after, _) = Sys.Memory(); ram += Math.Max(0, (long)before - (long)after); }
                if (admin.Any(a => a.Id == "winsock") && r == 0) msgs.Add("Restart your PC to finish the network reset.");
            }
            _progress = 1;
            Prefs.Shared.Log("Maintenance", 0);
            _done = (ram > 0 ? $"Freed {Fmt.Bytes(ram)} of memory. " : "") + $"{Fmt.Plural(tasks.Count, "task")} done. " + string.Join(" ", msgs);
            if (!skipAdmin) { _current = "Checking the result…"; Render(); LastProof = await Proof.Finish("Maintenance", start); }
            Go(Phase.Done);
        }

        async Task Toggle(StartupItem s, bool on)
        {
            if (s.Location.Machine) await Elevated.RunAsync("startup-approve", s.Location.Id, s.Name, on ? "1" : "0");
            else { try { Startup.SetApproved(s.Location, s.Name, on); } catch { } }
            s.Enabled = Startup.IsApproved(s.Location, s.Name);
            Render();
        }

        async Task Toggle(ServiceItem s, bool on)
        {
            var r = await Services.Set(s, on);
            if (r > 0 || r == -1) Main.Info("Windows didn't allow that", $"{s.Display} wasn't changed. The admin task log in Settings › General has the details.");
            ServiceItems = await Task.Run(() => Services.Scan()); Render();
        }

        async Task Toggle(TaskItem t, bool on)
        {
            var r = await SchedTasks.Set(t, on);
            if (r > 0 || r == -1) Main.Info("Windows didn't allow that", $"{t.Name} wasn't changed. The admin task log in Settings › General has the details.");
            TaskItems = await Task.Run(() => SchedTasks.Scan()); Render();
        }

        protected override UIElement Build()
        {
            switch (Phase)
            {
                case Phase.Idle: return Screens.Landing(Info, "Scan", () => _ = ScanAsync());
                case Phase.Scanning: return Screens.Scanning(Info, "Looking for speed-ups…", "Startup apps, memory, power settings");
                case Phase.Working: return Screens.Working(Info, "Running maintenance…", _progress, _current);
                case Phase.Done: return Screens.Done(Info, "Maintenance done", _done, () => Go(Phase.Results), LastProof == null ? null : ToolboxView.ProofCard(LastProof, false).Let(c => { c.Width = 480; return c; }));
            }
            var tabs = H(0,
                Tab("Maintenance", _tab == "maint", () => { _tab = "maint"; Render(); }, Info.Colors, "perf"),
                Tab($"Startup apps  ·  {StartupOn}", _tab == "startup", () => { _tab = "startup"; Render(); }, Info.Colors, "perf"),
                Tab("Heavy apps", _tab == "heavy", () => { _tab = "heavy"; Render(); }, Info.Colors, "perf"),
                Tab("Power & gaming", _tab == "power", () => { _tab = "power"; Render(); }, Info.Colors, "perf"));
            var rescan = Screens.Rescan(() => _ = ScanAsync());
            switch (_tab)
            {
                case "startup":
                    {
                        var list = new StackPanel();
                        Button Kind(string id, string text) => Ghost(text, () => { _kind = id; Render(); }, null, 12.5).Let(b => { if (_kind == id) b.Background = W(0.24); return b; });
                        list.Children.Add(H(8, Kind("apps", $"Apps  ·  {StartupOn}"), Kind("services", $"Services  ·  {ServiceItems.Count(s => s.Auto)}"), Kind("tasks", $"Scheduled tasks  ·  {TaskItems.Count(t => t.Enabled)}")).M(0, 0, 0, 12));
                        if (_kind == "apps") list.Children.Add(Screens.Notice("", "Switching an app off only stops it starting with Windows — it isn't deleted. This is the same switch as Task Manager › Startup apps.", Sky).M(0, 0, 0, 10));
                        if (_kind == "apps") foreach (var s in StartupItems.OrderByDescending(x => x.Enabled).ThenBy(x => Friendly.Describe(x.Display, x.Target).name))
                        {
                            var sw = Switch(s.Enabled, on => _ = Toggle(s, on), Info.Colors);
                            var (name, hint) = Friendly.Describe(s.Display, s.Target); AutomationName(sw, "Start " + name + " with Windows");
                            var sub = hint ?? (string.IsNullOrEmpty(s.Company) ? "" : s.Company + " · ") + System.IO.Path.GetFileName(s.Target ?? s.Command);
                            UIElement tag = !s.TargetExists ? Pill("Missing", Amber) : !s.Signed ? Pill("Unsigned", Coral) : null;
                            list.Children.Add(Screens.Row(null, FileIcon(s.TargetExists ? s.Target : null, 30), name, sub, null, sw, tag).Let(r => { r.ToolTip = s.Display + "\n" + s.Command; return r; }));
                        }
                        if (_kind == "services")
                        {
                            list.Children.Add(T("Helpers other companies run in the background. Off means the app starts its own service only when it needs it. Windows, security software and graphics drivers aren't listed.", 12.5, opacity: 0.6, wrap: TextWrapping.Wrap).M(4, 0, 0, 10));
                            foreach (var s in ServiceItems.OrderByDescending(x => x.Auto).ThenBy(x => x.Display))
                            {
                                var sw = Switch(s.Auto, on => _ = Toggle(s, on), Info.Colors); var name = Friendly.Describe(s.Display, null).name; AutomationName(sw, "Start service " + name);
                                list.Children.Add(Screens.Row(null, FileIcon(s.Path, 30), name, (string.IsNullOrEmpty(s.Company) ? "" : s.Company + " · ") + (s.Running ? "Running now" : "Not running") + (s.Delayed && s.Auto ? " · starts a little later" : ""), null, sw, Pill("Admin", Aqua)).Let(r => { r.ToolTip = s.Name + "\n" + s.Path; return r; }));
                            }
                        }
                        if (_kind == "tasks")
                        {
                            list.Children.Add(T("Things other companies run by themselves. Turning off an updater means that app stops updating on its own.", 12.5, opacity: 0.6, wrap: TextWrapping.Wrap).M(4, 0, 0, 10));
                            foreach (var t in TaskItems.OrderByDescending(x => x.Promo).ThenByDescending(x => x.Enabled).ThenBy(x => Friendly.Describe(x.Name, x.Exe).name))
                            {
                                var sw = Switch(t.Enabled, on => _ = Toggle(t, on), Info.Colors); var (name, hint) = Friendly.Describe(t.Name, t.Exe); AutomationName(sw, "Run task " + name);
                                list.Children.Add(Screens.Row(null, FileIcon(Fs.Exists(t.Exe) ? t.Exe : null, 30), name, (string.IsNullOrEmpty(t.Company) ? "" : t.Company + " · ") + t.When + (hint == null ? "" : " · " + hint), null, sw, t.Promo ? Pill("Looks like an ad", Amber) : t.Updater ? Pill("Updater", Sky) : !Fs.Exists(t.Exe) ? Pill("Missing", Amber) : null).Let(r => { r.ToolTip = t.Path + "\n" + t.Exe; return r; }));
                            }
                        }
                        if (_kind == "apps" && StartupItems.Count == 0) list.Children.Add(Screens.Empty("", "No startup apps", "Nothing extra starts with Windows."));
                        return Screens.Results(Info, $"{StartupOn} of {StartupItems.Count} apps start with Windows", $"Plus {Fmt.Plural(ServiceItems.Count(s => s.Auto), "service")} and {Fmt.Plural(TaskItems.Count(t => t.Enabled), "scheduled task")} from other companies.", Scroll(list), rescan, Ghost("Did it help?", () => { Main.Show(Main.Toolbox); Main.Toolbox.Open("proof"); }), tabs);
                    }
                case "heavy":
                    {
                        var list = new StackPanel();
                        foreach (var h in HeavyApps)
                        {
                            var quit = Ghost("Quit", () => Main.Confirm($"Quit {h.Name}?", "Unsaved work in this app could be lost. Super PC asks it to close first, and only force-closes it if it doesn't respond.", "Quit", Info.Colors, async () => { await Perf.Quit(h, true); HeavyApps = await Task.Run(() => Perf.Heavy()); Render(); }));
                            list.Children.Add(Screens.Row(null, FileIcon(h.Path, 30), h.Name, $"{(h.Cpu >= 1 ? Math.Round(h.Cpu) + "% CPU · " : "")}{(h.Count > 1 ? h.Count + " processes" : "1 process")}", h.Memory, quit));
                        }
                        if (HeavyApps.Count == 0) list.Children.Add(Screens.Empty("", "Nothing heavy running", "No app is using a lot of memory or CPU."));
                        var refresh = Ghost("Refresh", async () => { HeavyApps = await Task.Run(() => Perf.Heavy()); Render(); }, "");
                        return Screens.Results(Info, "Apps using the most", "Memory is each app's private memory. CPU is measured over one second.", Scroll(list), refresh, null, tabs);
                    }
                case "power":
                    {
                        var list = new StackPanel();
                        var P = Prefs.Shared;
                        // ---- Turbo Boost ----
                        list.Children.Add(T("Turbo Boost", 16, FontWeights.Bold).M(4, 0, 0, 8));
                        var turboBody = new StackPanel();
                        var head = Cols("auto", "*", "auto");
                        head.Add(Tile("", P.TurboOn ? new[] { Mint, Teal } : Info.Colors, 46).Col(0),
                                 V(2, T(P.TurboOn ? "Turbo Boost is on" : "Turbo Boost", 17, FontWeights.Bold), T(_turboMsg ?? "For games and heavy work: high-performance power plan, Game Mode, freed memory, and the background apps you pick closed. Turning it off puts everything back and reopens those apps.", 12.5, opacity: 0.65, wrap: TextWrapping.Wrap)).VCenter().M(14, 0, 14, 0).Col(1),
                                 (P.TurboOn
                                    ? (FrameworkElement)Ghost("Turn off", async () => { await Task.Run(() => Turbo.Off()); _turboMsg = "Back to normal — power plan restored and apps reopened."; _plans = await Task.Run(() => Perf.Plans()); _bg = await Task.Run(() => Turbo.Running()); Render(); })
                                    : (FrameworkElement)Primary("Turn on", Info.Colors, async () => { var pick = (_bg ?? new List<BgApp>()).Where(b => b.Selected).ToList(); _turboMsg = await Task.Run(() => Turbo.On(pick)); _plans = await Task.Run(() => Perf.Plans()); _bg = await Task.Run(() => Turbo.Running()); Render(); }, "")).VCenter().Col(2));
                        turboBody.Children.Add(head);
                        if (!P.TurboOn && _bg != null && _bg.Count > 0)
                        {
                            turboBody.Children.Add(T("Close while Turbo is on:", 13, FontWeights.SemiBold, 0.7).M(0, 14, 0, 6));
                            var wrap = new WrapPanel();
                            foreach (var b in _bg)
                            {
                                var c = Check(b.Selected, on => { b.Selected = on; P.TurboApps = _bg.Where(x => x.Selected).Select(x => x.Process).ToList(); P.Save(); }, Info.Colors);
                                AutomationName(c, "Close " + b.Name);
                                wrap.Children.Add(H(8, c, T(b.Name, 13).VCenter()).M(0, 0, 18, 8));
                            }
                            turboBody.Children.Add(wrap);
                        }
                        list.Children.Add(Glass(turboBody, 26, 18).Let(g => { if (P.TurboOn) g.Background = B(Mint, 0.1); return g; }).M(0, 0, 0, 8));
                        // ---- Smart RAM & auto boost ----
                        list.Children.Add(Screens.Row(null, Tile("", new[] { Violet, Pink }, 36), "Smart RAM",
                            $"While Super PC runs (window or tray), frees memory when it's over {P.SmartRamPct}% full, at most every 5 minutes." + (BgCare.RamFreedToday > 0 ? $" Freed {Fmt.Bytes(BgCare.RamFreedToday)} today." : ""), null,
                            Switch(P.SmartRam, on => { P.SmartRam = on; P.Save(); }, Info.Colors)));
                        list.Children.Add(Screens.Row(null, Tile("", new[] { Amber, Rose }, 36), "Auto boost",
                            "Every 30 seconds, background apps hogging the CPU get a lower priority so the app you're using stays smooth. Nothing is closed.", null,
                            Switch(P.AutoBoost, on => { P.AutoBoost = on; P.Save(); }, Info.Colors)));
                        list.Children.Add(Screens.Notice("", "Smart RAM and Auto boost keep working when you close the window, if \"Keep running in the tray\" is on in Settings.", Sky).M(0, 0, 0, 8));
                        list.Children.Add(T("Power plan", 16, FontWeights.Bold).M(4, 10, 0, 8));
                        var shown = new[] { (Perf.Balanced, "Balanced", "Windows' default: fast when needed, saves power when idle."),
                                            (Perf.High, "High performance", "Keeps the CPU ready. Uses more power."),
                                            (Perf.Ultimate, "Ultimate performance", "For desktops and workstations. Uses the most power.") };
                        foreach (var (guid, name, desc) in shown)
                        {
                            var plan = _plans.FirstOrDefault(p => p.Guid == guid);
                            if (plan == null && guid == Perf.Ultimate) continue;
                            bool active = plan?.Active == true;
                            var btn = active ? (UIElement)Pill("Active", Mint) : Ghost("Use", async () => { await Task.Run(() => Perf.SetPlan(guid)); _plans = await Task.Run(() => Perf.Plans()); Render(); });
                            list.Children.Add(Screens.Row(null, Tile("", active ? Info.Colors : new[] { "#6B7280", "#4B5563" }, 36), name, desc, null, btn));
                        }
                        list.Children.Add(T("Gaming & responsiveness", 16, FontWeights.Bold).M(4, 16, 0, 8));
                        list.Children.Add(Screens.Row(null, Tile("", new[] { Violet, Sky }, 36), "Game Mode", "Windows gives games priority and pauses updates while you play.", null,
                            Switch(Perf.GameMode, on => { Perf.GameMode = on; }, Info.Colors)));
                        var boost = Ghost("Boost now", async () =>
                        {
                            var fg = System.Diagnostics.Process.GetCurrentProcess().Id;
                            var r = await Task.Run(() => Perf.Restrain(fg));
                            _boost = r.Count == 0 ? "Nothing in the background is hogging the CPU." : "Lowered priority of: " + string.Join(", ", r) + ". They go back to normal when restarted.";
                            Render();
                        });
                        list.Children.Add(Screens.Row(null, Tile("", new[] { Amber, Rose }, 36), "Smart boost", _boost ?? "Gives background apps that hog the CPU a lower priority, so what you're using stays snappy.", null, boost));
                        return Screens.Results(Info, "Power & gaming", "Tune how Windows balances speed and power.", Scroll(list), rescan, null, tabs);
                    }
                default:
                    {
                        var list = new StackPanel();
                        foreach (var t in Perf.Tasks)
                        {
                            var c = Check(t.Selected, on => { t.Selected = on; Choices.Set("task:" + t.Id, on); Render(); }, Info.Colors);
                            AutomationName(c, t.Title);
                            list.Children.Add(Screens.Row(c, Tile(t.Glyph, t.Admin ? new[] { Sky, Violet } : Info.Colors, 38), t.Title, t.After == null ? t.Detail : L.Tr(t.Detail) + " " + L.Tr(t.After), null, null, H(6, Screens.RiskPill(t.Risk), t.Admin ? Pill("Admin", Aqua) : null)));
                        }
                        var run = Primary(SelectedTasks == 0 ? "Run" : $"Run {Fmt.Plural(SelectedTasks, "task")}", Info.Colors, () => Main.Review($"Run {Fmt.Plural(SelectedTasks, "task")}?", Perf.Tasks.Where(t => t.Selected).Select(t => new PlanItem { Glyph = t.Glyph, Title = t.Title, Detail = t.After ?? t.Detail, Risk = t.Risk }).ToList(), "Run", Info.Colors, () => _ = RunTasksAsync(),
                            "None of these touch your files."));
                        run.IsEnabled = SelectedTasks > 0;
                        return Screens.Results(Info, $"{Fmt.Plural(SelectedTasks, "task")} ticked", "Routine maintenance Windows doesn't always do on its own.", Scroll(list), rescan, run, tabs);
                    }
            }
        }
    }
}
