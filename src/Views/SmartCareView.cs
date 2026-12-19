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
    public sealed class SmartCareView : ModuleView
    {
        string _step = ""; double _progress; string _done = ""; long _freed; ProofEntry _proof; string _report;
        public SmartCareView() : base(ModuleInfo.SmartCare) { }

        MainWindow W => Main;

        public async Task ScanAsync()
        {
            Go(Phase.Scanning);
            if (Choices.On("scan:cleanup"))
            {
                _step = "Cleanup"; _progress = 0.05; Render();
                await W.Cleanup.ScanAsync(false); W.Cleanup.Phase = Phase.Results;
            }
            if (Choices.On("scan:protection"))
            {
                _step = "Protection"; _progress = 0.3; Render();
                await W.Protection.ScanAsync(false);
            }
            if (Choices.On("scan:performance"))
            {
                _step = "Performance"; _progress = 0.5; Render();
                await W.Performance.ScanAsync(false);
            }
            if (Choices.On("scan:apps"))
            {
                _step = "Applications"; _progress = 0.7; Render();
                await W.Apps.ScanAsync(false);
            }
            if (Choices.On("scan:clutter"))
            {
                _step = "My Clutter"; _progress = 0.85; Render();
                await W.Clutter.ScanAsync(false, full: false);
            }
            if (Choices.On("scan:repair"))
            {
                _step = "Registry & shortcuts"; _progress = 0.95; Render();
                await W.Toolbox.ScanRepairAsync();
            }
            _progress = 1;
            _advice = await Task.Run(() => Advisor.Check()); _checked = DateTime.Now; _all = false;
            Phase = Phase.Results;
            foreach (var (v, id) in new (ModuleView, string)[] { (W.Cleanup, "cleanup"), (W.Protection, "protection"), (W.Performance, "performance"), (W.Apps, "apps"), (W.Clutter, "clutter") }) { if (!Choices.On("scan:" + id)) continue; v.Phase = Phase.Results; v.Render(); }
            Prefs.Shared.LastScan = DateTime.Now; Prefs.Shared.SampleDisk();
            Render();
        }

        /// <summary>Run: cleans safe junk, fixes ticked threats (never history, which can't be undone), runs the non-admin maintenance tasks.</summary>
        async Task RunAsync()
        {
            Go(Phase.Working);
            var start = Snapshot.Take(); _proof = null;
            _step = "Cleaning junk…"; _progress = 0.1; Render();
            _freed = 0; _report = null;
            if (Choices.On("run:clean") && W.Cleanup.SelectedSafe > 0) { await W.Cleanup.CleanAsync(safeOnly: true); _freed = W.Cleanup.Freed; _report = W.Cleanup.ReportFile; }
            var did = new System.Collections.Generic.List<string>();
            _step = "Protecting…"; _progress = 0.5; Render();
            int prot = W.Protection.Threats.Count(t => t.Selected);
            if (prot > 0 && Choices.On("run:threats")) { await W.Protection.FixAsync(threatsOnly: true); did.Add($"fixed {Fmt.Plural(prot, "threat")}"); }
            _step = "Repairing…"; _progress = 0.65; Render();
            if (Choices.On("run:repair") && W.Toolbox.RepairSelected > 0) { var n = await W.Toolbox.FixRepairAsync(skipAdmin: true); if (n > 0) did.Add($"repaired {Fmt.Plural(n, "broken entry", "broken entries")}"); }
            _step = "Speeding up…"; _progress = 0.8; Render();
            int tasks = Choices.On("run:tasks") ? Perf.Tasks.Count(t => t.Selected && !t.Admin) : 0;
            if (tasks > 0) await W.Performance.RunTasksAsync(skipAdmin: true);
            if (tasks > 0) did.Add($"ran {Fmt.Plural(tasks, "maintenance task")}");
            _step = "Checking the result…"; _progress = 0.95; Render();
            _proof = await Proof.Finish("Smart Care", start);
            _progress = 1;
            _done = $"Cleaned {Fmt.Bytes(_freed)} of junk" + (did.Count > 0 ? ", " + string.Join(", ", did) : "") + "."
                  + (W.Protection.SecProblems > 0 ? $" {Fmt.Plural(W.Protection.SecProblems, "security setting")} still need your OK in Protection › Security checkup." : "");
            foreach (var v in new ModuleView[] { W.Cleanup, W.Protection, W.Performance }) { v.Phase = Phase.Idle; v.Render(); }
            _advice = await Task.Run(() => Advisor.Check()); _checked = DateTime.Now;
            Go(Phase.Done);
        }

        public void AskRun() => Main.Review("Run Smart Care?", RunPlan(), "Run", Info.Colors, () => _ = RunAsync(), "Nothing else happens. Your files, passwords and history aren't touched.");

        List<PlanItem> RunPlan()
        {
            var l = new List<PlanItem>();
            if (Choices.On("run:threats") && W.Protection.HasScanned) l.AddRange(W.Protection.ThreatPlan());
            if (Choices.On("run:clean")) l.AddRange(W.Cleanup.Plan(true));
            if (Choices.On("run:tasks")) l.AddRange(Perf.Tasks.Where(t => t.Selected && !t.Admin).Select(t => new PlanItem { Glyph = t.Glyph, Title = t.Title, Detail = t.Detail, Risk = t.Risk }));
            if (Choices.On("run:repair")) l.AddRange(W.Toolbox.RepairPlan());
            return l;
        }

        protected override UIElement Build()
        {
            switch (Phase)
            {
                case Phase.Idle: return Idle();
                case Phase.Scanning:
                    {
                        var steps = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
                        foreach (var (m, id) in new[] { (ModuleInfo.Cleanup, "cleanup"), (ModuleInfo.Protection, "protection"), (ModuleInfo.Performance, "performance"), (ModuleInfo.Applications, "apps"), (ModuleInfo.Clutter, "clutter"), (ModuleInfo.Toolbox, "repair") })
                        {
                            if (!Choices.On("scan:" + id)) continue;
                            bool now = m.Title == _step || (m == ModuleInfo.Toolbox && _step == "Registry & shortcuts");
                            steps.Children.Add(new Capsule { Child = H(8, ArtImage(m.Art, 22), T(m.Title, 13, FontWeights.Medium, now ? 1 : 0.55)), CornerRadius = new CornerRadius(0), Background = W(now ? 0.14 : 0.05), Padding = new Thickness(10, 5, 14, 5), Margin = new Thickness(4) });
                        }
                        return Screens.Scanning(Info, "Scanning your PC…", "Checking " + _step, steps);
                    }
                case Phase.Working: return Screens.Working(Info, _step, _progress, "");
                case Phase.Done: return Screens.Done(Info, Fmt.Bytes(_freed) + " cleaned", _done, () => Go(Phase.Idle), _proof == null ? null : V(12, ToolboxView.ProofCard(_proof, false).Let(c => { c.Width = 480; return c; }), Screens.ReportButton(_report)?.Center()));
            }
            return Results();
        }

        // ---------------- what needs doing ----------------
        List<Advice> _advice; DateTime _checked; bool _checking, _all;

        public bool Checked => _advice != null;

        public override void OnShown()
        {
            if (Phase == Phase.Results) Render(); // counts may have changed in other screens
            else if (Phase == Phase.Idle && (DateTime.Now - _checked).TotalSeconds > 30) _ = CheckAsync();
        }

        async Task CheckAsync()
        {
            if (_checking) return; _checking = true;
            try { _advice = await Task.Run(() => Advisor.Check()); _checked = DateTime.Now; }
            finally { _checking = false; }
            if (Phase == Phase.Idle || Phase == Phase.Results) Render();
        }

        /// <summary>The quick check plus what only a full scan can know.</summary>
        List<Advice> Everything()
        {
            var l = new List<Advice>(_advice ?? new List<Advice>());
            var t = W.Protection.HasScanned ? W.Protection.Threats : new List<Threat>();
            if (t.Count > 0)
                l.Add(new Advice { Id = "threats", Glyph = "\uE7BA", Title = Fmt.Plural(t.Count, "threat") + " found", Why = string.Join(", ", t.Take(3).Select(x => x.Title)) + (t.Count > 3 ? $" and {t.Count - 3} more" : "") + ".",
                                   Button = "Review", Go = "threats", Points = Math.Min(40, 20 * t.Count), Serious = true, InRun = Choices.On("run:threats") && t.Any(x => x.Selected) });
            return Advisor.Sort(l);
        }

        public void Follow(string go)
        {
            switch (go)
            {
                case "system": case "crash": case "monitor": Main.Show(W.Toolbox); W.Toolbox.Open(go); break;
                case "security": Main.Show(W.Protection); W.Protection.ShowTab("security"); break;
                case "threats": Main.Show(W.Protection); W.Protection.ShowTab("scan"); break;
                case "startup": case "heavy": Main.Show(W.Performance); W.Performance.ShowTab(go); break;
                case "clutter": Main.Show(W.Clutter); if (W.Clutter.Phase == Phase.Idle) _ = W.Clutter.ScanAsync(); break;
                case "cleanup": Main.Show(W.Cleanup); if (W.Cleanup.Phase == Phase.Idle) _ = W.Cleanup.ScanAsync(); break;
            }
        }

        static readonly string[] Quiet = { "#3B3750", "#2A2739" };

        FrameworkElement AdviceRow(Advice a)
        {
            var g = Cols("auto", "*", "auto", "auto");
            var hide = IconButton("\uE711", () => { Advisor.Hide(a); Render(); }, "Hide for 30 days. Settings › Control switches a check off for good", 28);
            AutomationName(hide, "Hide " + a.Title);
            var go = Ghost(a.Button, () => Follow(a.Go), null, 13); AutomationName(go, a.Button + ": " + a.Title);
            g.Add(Tile(a.Glyph, a.Serious ? new[] { Rose, Coral } : new[] { Amber, Coral }, 40).Col(0),
                  V(2, H(8, T(a.Title, 15.5, FontWeights.SemiBold), T("\u2212" + a.Points, 12.5, FontWeights.SemiBold, brush: B(a.Serious ? Coral : Amber)).VCenter(), a.InRun ? Pill("Included in Run", Mint) : null),
                       T(a.Why, 13, opacity: 0.62, wrap: TextWrapping.Wrap)).VCenter().M(14, 0, 14, 0).Col(1),
                  go.VCenter().Col(2), hide.VCenter().M(8, 0, 0, 0).Col(3));
            var b = Glass(g, 24, 14); b.Margin = new Thickness(0, 0, 0, 8);
            return b;
        }

        static FrameworkElement Heading(string text, string sub = null) => H(10, T(text, 16, FontWeights.Bold), sub == null ? null : T(sub, 13, opacity: 0.55).VCenter()).M(4, 10, 0, 10);

        /// <summary>The ring with the score, and one sentence that explains it.</summary>
        FrameworkElement Hero(List<Advice> all, bool scan)
        {
            var (score, label) = Advisor.Score(all); int hidden = all.Count(Advisor.Hidden), seen = all.Count - hidden;
            var colors = score >= 75 ? new[] { Mint, Teal } : score >= 55 ? new[] { Amber, Coral } : new[] { Rose, Pink };
            bool ready = _advice != null;
            var g = Cols("auto", "*", "auto");
            var num = T(ready ? score.ToString() : "\u2026", 34, FontWeights.Bold).Center().VCenter();
            var P = Prefs.Shared; var last = P.Proofs.LastOrDefault();
            string why = !ready ? "Looking at security, crashes, startup apps and disk space." : all.Count == 0 ? "Nothing is holding it back." : (seen > 0 ? $"{Fmt.Plural(seen, "thing")} below{(hidden > 0 ? $" and {hidden} hidden" : "")}" : Fmt.Plural(hidden, "hidden thing")) + (all.Count == 1 ? " takes " : " take ") + (100 - score) + " points off. Fix them and the score goes up.";
            int off = Choices.Checks.Count(x => !Choices.On("check:" + x.id));
            string note = (off > 0 ? $"{Fmt.Plural(off, "check")} switched off in Settings › Control. " : "") + (last != null ? $"Last run {Fmt.Ago(last.Date)}: {Proof.Verdict(last)}" : "You haven't run a full scan yet.");
            g.Add(Ring(ready ? score / 100.0 : 0, colors, 116, 10, num).Col(0),
                  V(5, T("PC health", 13, FontWeights.SemiBold, 0.6), T(ready ? label : "Checking\u2026", 28, FontWeights.Bold), T(why, 14, opacity: 0.75, wrap: TextWrapping.Wrap), T(note, 12.5, opacity: 0.5, wrap: TextWrapping.Wrap)).VCenter().M(24, 0, 20, 0).Col(1));
            if (scan) g.Add(Orb("Scan", Info.Colors, () => _ = ScanAsync(), 92).VCenter().Col(2));
            var b = Glass(g, 30, 20); b.Margin = new Thickness(0, 0, 0, 10);
            return b;
        }

        void AddAdvice(StackPanel body, List<Advice> all, string heading)
        {
            var shown = all.Where(a => !Advisor.Hidden(a)).ToList(); int hidden = all.Count - shown.Count;
            if (shown.Count > 0)
            {
                body.Children.Add(Heading(heading, shown.Count > 3 && !_all ? "The 3 that matter most" : null));
                foreach (var a in _all ? shown : shown.Take(3)) body.Children.Add(AdviceRow(a));
            }
            var links = H(8);
            if (shown.Count > 3) links.Children.Add(Ghost(_all ? "Show fewer" : $"Show {shown.Count - 3} more", () => { _all = !_all; Render(); }, null, 12.5).M(0, 0, 8, 0));
            if (hidden > 0) links.Children.Add(Ghost($"{hidden} hidden \u00B7 Show again", () => { Prefs.Shared.HiddenAdvice = new List<HiddenAdvice>(); Prefs.Shared.Save(); Render(); }, null, 12.5));
            if (links.Children.Count > 0) body.Children.Add(links.M(0, 2, 0, 4));
        }

        UIElement Idle()
        {
            var all = Everything(); var shown = all.Where(a => !Advisor.Hidden(a)).ToList();
            var body = V(0, Hero(all, true));
            AddAdvice(body, all, "Do these first");
            body.Children.Add(Heading("Quick tools"));
            var tools = new UniformGrid3();
            void Tool(string glyph, string title, string sub, Action go)
            {
                var g = Cols("auto", "*");
                g.Add(Tile(glyph, Quiet, 38).Col(0), V(1, T(title, 14.5, FontWeights.SemiBold), T(sub, 12.5, opacity: 0.6, wrap: TextWrapping.Wrap)).VCenter().M(12, 0, 0, 0).Col(1));
                var b = Plain(Glass(g, 24, 14), go, 24); AutomationName(b, title); tools.Add(b);
            }
            Tool("\uE9D9", "Live Monitor", "Speed and temperature", () => { Main.Show(W.Toolbox); W.Toolbox.Open("monitor"); });
            Tool("\uE945", "Turbo Boost", "For games and heavy work", () => { Main.Show(W.Performance); W.Performance.ShowTab("power"); });
            Tool("\uE81C", "PC Timeline", "What changed lately", () => { Main.Show(W.Toolbox); W.Toolbox.Open("timeline"); });
            body.Children.Add(tools.Panel);
            var ap = Prefs.Shared.Schedule;
            var title = _advice == null ? "Checking your PC\u2026" : shown.Count == 0 ? "Your PC is in good shape" : shown.Count == 1 ? "1 thing worth doing" : $"{shown.Count} things worth doing";
            return Screens.Results(Info, title, "A full scan also looks for junk, threats, broken entries and clutter.", Scroll(body),
                Ghost(ap == "off" ? "Autopilot is off \u00B7 Set up" : $"Autopilot runs {ap}", () => Main.ShowSettings("autopilot"), "\uE823"));
        }

        /// <summary>Scan results in the order they matter: problems, what Run does, what can wait, what's fine.</summary>
        UIElement Results()
        {
            var c = W.Cleanup; var p = W.Protection; var pf = W.Performance; var a = W.Apps; var cl = W.Clutter; var tb = W.Toolbox;
            var all = Everything(); var shown = all.Where(x => !Advisor.Hidden(x)).ToList();
            var body = V(0, Hero(all, false));
            AddAdvice(body, all, "Needs your attention");

            void Line(ModuleInfo m, string title, string sub, Action review, string label = "Review")
            {
                var b = Ghost(label, review, null, 13); AutomationName(b, label + ": " + title);
                body.Children.Add(Screens.Row(null, ArtImage(m.Art, 36), title, sub, null, b));
            }
            void Repair() { Main.Show(tb); tb.Open("repair"); }

            int tasks = Perf.Tasks.Count(t => t.Selected && !t.Admin);
            // Each part of Run has its own switch, remembered for next time.
            void Part(string id, ModuleInfo m, string title, string sub, Risk risk, Action review)
            {
                var b = Ghost("Review", review, null, 13); AutomationName(b, "Review: " + title);
                var sw = Switch(Choices.On("run:" + id), x => { Choices.Set("run:" + id, x); Render(); }, Info.Colors); AutomationName(sw, "Include in Run: " + title);
                body.Children.Add(Screens.Row(null, ArtImage(m.Art, 36), title, sub, null, H(14, b, sw), Screens.RiskPill(risk)).Let(r => { if (!Choices.On("run:" + id)) r.Opacity = 0.6; return r; }));
            }
            int threats = p.HasScanned ? p.Threats.Count(t => t.Selected) : 0;
            if (c.SelectedSafe > 0 || tb.RepairSelected > 0 || tasks > 0 || threats > 0)
            {
                body.Children.Add(Heading("Run does what's switched on", "Your choices are remembered"));
                if (threats > 0) Part("threats", ModuleInfo.Protection, Fmt.Plural(threats, "ticked threat"), "Known adware that starts with Windows. Backed up first.", Risk.Care, () => { Main.Show(p); p.ShowTab("scan"); });
                if (c.SelectedSafe > 0) Part("clean", ModuleInfo.Cleanup, Fmt.Bytes(c.SelectedSafe) + " of junk", "Caches and temporary files. Apps rebuild what they need.", c.Plan(true).Select(x => x.Risk).DefaultIfEmpty(Risk.Safe).Max(), () => Main.Show(c));
                if (tb.RepairSelected > 0) Part("repair", ModuleInfo.Toolbox, Fmt.Plural(tb.RepairSelected, "broken entry", "broken entries"), "Shortcuts and registry entries that point to deleted programs. Backed up first.", Risk.Care, Repair);
                if (tasks > 0) Part("tasks", ModuleInfo.Performance, Fmt.Plural(tasks, "maintenance task"), string.Join(", ", Perf.Tasks.Where(t => t.Selected && !t.Admin).Select(t => t.Title)) + ".", Risk.Safe, () => { Main.Show(pf); pf.ShowTab("maint"); });
            }

            body.Children.Add(Heading("When you have time"));
            long rest = c.Total - c.SelectedSafe;
            if (rest > 50_000_000) Line(ModuleInfo.Cleanup, Fmt.Bytes(rest) + " more junk", "Not in Run: it needs your OK or admin rights.", () => Main.Show(c));
            if (!a.HasScanned) { } else if (a.Updates == null) Line(ModuleInfo.Applications, "App updates", "Checking\u2026", () => Main.Show(a), "Open");
            else if (a.UpdateCount > 0) Line(ModuleInfo.Applications, Fmt.Plural(a.UpdateCount, "app update") + " available", "Updates often fix security holes.", () => Main.Show(a));
            if (cl.Found > 0) Line(ModuleInfo.Clutter, Fmt.Bytes(cl.Found) + " of large or old files", $"{Fmt.Plural(cl.Large.Count, "large file")}, {Fmt.Plural(cl.Installers.Count, "old installer")}. Nothing is ticked for you.", () => Main.Show(cl));
            if (p.TweaksOff > 0) Line(ModuleInfo.Protection, $"{Fmt.Plural(p.TweaksOff, "Windows tracking setting")} on", "Advertising, activity history and diagnostics.", () => { Main.Show(p); p.ShowTab("tweaks"); });
            if (Prefs.Shared.Schedule == "off") Line(ModuleInfo.Autopilot, "Autopilot is off", "It can clean safe junk on a schedule and warn you when space runs low.", () => Main.ShowSettings("autopilot"), "Set up");

            var fine = new List<string>();
            if (p.HasScanned && p.Threats.Count == 0) fine.Add("No threats");
            if (c.HasScanned && c.Total == 0) fine.Add("No junk");
            if (tb.RepairScanned && tb.RepairCount == 0) fine.Add("No broken entries");
            if (a.Updates != null && a.UpdateCount == 0) fine.Add("Apps up to date");
            fine.AddRange(p.Sec.Where(x => x.Ok).Select(x => x.Title));
            if (fine.Count > 0)
            {
                body.Children.Add(Heading("All good"));
                var wrap = new WrapPanel();
                foreach (var f in fine) wrap.Children.Add(new Capsule { Child = H(8, Glyph("\uE73E", 12, B(Mint)), T(f, 13, opacity: 0.8)), CornerRadius = new CornerRadius(0), Background = W(0.06), Padding = new Thickness(12, 6, 14, 6), Margin = new Thickness(0, 0, 8, 8) });
                body.Children.Add(wrap);
            }
            var plan = RunPlan(); long clean = Choices.On("run:clean") ? c.SelectedSafe : 0;
            var run = Primary(clean > 0 ? "Run   " + Fmt.Bytes(clean) : "Run", Info.Colors, AskRun);
            run.IsEnabled = plan.Count > 0;
            return Screens.Results(Info, shown.Count == 0 ? "Your PC is in good shape" : Fmt.Plural(shown.Count, "thing") + (shown.Count == 1 ? " needs" : " need") + " your attention",
                "Run only does what you switched on below. It never deletes your files or history.", Scroll(body), Screens.Rescan(() => _ = ScanAsync()), run);
        }

    }
}
