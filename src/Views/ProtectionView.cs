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
    public sealed class ProtectionView : ModuleView
    {
        public List<Threat> Threats = new List<Threat>();
        public List<PrivacyGroup> Privacy = new List<PrivacyGroup>();
        public DefenderStatus Defender = new DefenderStatus();
        public bool HasScanned;
        string _tab = "scan"; string _message = ""; bool _defScanning; string _defResult;

        public ProtectionView() : base(ModuleInfo.Protection) { }

        public int SelectedCount => Threats.Count(t => t.Selected) + Privacy.Count(p => p.Selected && !p.IsRunning);
        public int TweaksOff => PrivacyTweaks.All.Count(t => t.Recommended && !t.IsOn);
        public override string Badge => HasScanned && Threats.Count + SecProblems > 0 ? (Threats.Count + SecProblems).ToString() : null;
        public List<SecItem> Sec = new List<SecItem>();
        public int SecProblems => Security.Problems(Sec);

        public List<PlanItem> ThreatPlan() => Threats.Where(t => t.Selected).Select(t => new PlanItem { Glyph = "\uE7BA", Colors = new[] { Rose, Pink }, Title = t.Title, Detail = t.Reason + ". A backup is kept in Toolbox › Rescue Center.", Risk = Risk.Care }).ToList();

        public async Task RefreshSecurity() { Sec = await Task.Run(() => Security.Scan()); Render(); }

        /// <summary>Opens a tab; scans first if nothing has been scanned yet.</summary>
        public void ShowTab(string tab)
        {
            _tab = tab;
            if (Phase == Phase.Idle) _ = ScanAsync(); else Render();
        }

        public async Task ScanAsync(bool animated = true)
        {
            Go(Phase.Scanning);
            var start = DateTime.Now;
            var running = await Task.Run(() => Sys.RunningNames());
            var t = await Task.Run(() => ProtectionScanner.ScanThreats());
            var p = await Task.Run(() => ProtectionScanner.ScanPrivacy(running));
            var d = await Task.Run(() => ProtectionScanner.Defender());
            Sec = await Task.Run(() => Security.Scan());
            if (animated) { var e = (DateTime.Now - start).TotalMilliseconds; if (e < 1600) await Task.Delay(1600 - (int)e); }
            Threats = t; Privacy = p; Defender = d; HasScanned = true;
            Go(Phase.Results);
        }

        /// <summary>threatsOnly: Smart Care never clears history, because that can't be undone.</summary>
        public async Task FixAsync(bool threatsOnly = false)
        {
            Go(Phase.Working);
            int ok = 0, failed = 0;
            foreach (var t in Threats.Where(x => x.Selected).ToList()) { if (await ProtectionScanner.Fix(t)) ok++; else failed++; }
            if (!threatsOnly) foreach (var g in Privacy.Where(x => x.Selected && !x.IsRunning).ToList()) { if (await Task.Run(() => ProtectionScanner.Clear(g))) ok++; else failed++; }
            await Task.Delay(700);
            _message = failed == 0 ? $"{Fmt.Plural(ok, "item")} taken care of." : $"{ok} fixed, {failed} couldn't be changed.";
            Prefs.Shared.Log("Protection & privacy", 0);
            HasScanned = false; Threats.Clear(); Privacy.Clear();
            Go(Phase.Done);
        }

        async void QuickScan()
        {
            _defScanning = true; _defResult = null; Render();
            var (ok, found, _) = await Task.Run(() => ProtectionScanner.DefenderQuickScan());
            _defScanning = false;
            _defResult = !ok ? "The scan couldn't run. Open Windows Security to scan." : found ? "Defender found threats and is handling them. Open Windows Security for details." : "No threats found.";
            Defender = await Task.Run(() => ProtectionScanner.Defender());
            Render();
        }

        async void Quit(string proc)
        {
            foreach (var p in System.Diagnostics.Process.GetProcessesByName(proc)) { try { if (p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow(); } catch { } finally { p.Dispose(); } }
            await Task.Delay(2500);
            var running = Sys.RunningNames();
            foreach (var g in Privacy.Where(x => x.Process == proc)) g.IsRunning = running.Contains(proc);
            Render();
        }

        protected override UIElement Build()
        {
            switch (Phase)
            {
                case Phase.Idle:
                    return Screens.Landing(Info, "Scan", () => _ = ScanAsync());
                case Phase.Scanning:
                    return Screens.Scanning(Info, "Checking your PC…", "Startup items, scheduled tasks, browsers and Microsoft Defender");
                case Phase.Working:
                    return Screens.Working(Info, "Protecting your PC…", 0.6, "");
                case Phase.Done:
                    return Screens.Done(Info, "All set", _message, () => Go(Phase.Idle));
            }
            var tabs = H(0, Tab("Threats & privacy", _tab == "scan", () => { _tab = "scan"; Render(); }, Info.Colors, "prot"),
                            Tab($"Security checkup{(SecProblems > 0 ? $"  ·  {SecProblems}" : "")}", _tab == "security", () => { _tab = "security"; Render(); }, Info.Colors, "prot"),
                            Tab($"Windows privacy settings{(TweaksOff > 0 ? $"  ·  {TweaksOff}" : "")}", _tab == "tweaks", () => { _tab = "tweaks"; Render(); }, Info.Colors, "prot"));
            if (_tab == "tweaks") return TweaksView(tabs);
            if (_tab == "security")
                return Screens.Results(Info, SecProblems == 0 ? "Security looks good" : Fmt.Plural(SecProblems, "security setting") + " to fix",
                    "Windows' built-in protection, checked like a security suite would — and fixed with Windows' own switches.",
                    Scroll(SecurityPanel.List(this, Sec, RefreshSecurity)), Screens.Rescan(() => _ = RefreshSecurity()), null, tabs);

            var list = new StackPanel();
            list.Children.Add(DefenderCard());
            list.Children.Add(SectionTitle(Threats.Count == 0 ? "No threats found" : $"{Fmt.Plural(Threats.Count, "item")} to look at", "Startup entries and scheduled tasks").M(4, 18, 0, 8));
            if (Threats.Count == 0)
                list.Children.Add(Screens.Notice("", "Nothing suspicious starts with Windows. Super PC checks Run keys, Startup folders and scheduled tasks against known adware and risky locations.", Mint));
            foreach (var t in Threats)
            {
                var check = Check(t.Selected, on => { t.Selected = on; Render(); }, Info.Colors);
                AutomationName(check, t.Title);
                list.Children.Add(Screens.Row(check, Tile(t.TaskPath != null ? "" : "", t.Known ? new[] { Rose, Pink } : new[] { Amber, Coral }, 36), t.Title, t.Reason + " · " + t.Detail, null,
                    t.Startup?.Target != null && Fs.Exists(t.Startup.Target) ? IconButton("", () => Fs.Reveal(t.Startup.Target), "Show in Explorer", 30) : null,
                    t.Known ? Pill("Adware", Rose) : null));
            }
            list.Children.Add(SectionTitle("Privacy", "Clear browsing traces").M(4, 18, 0, 8));
            foreach (var g in Privacy)
            {
                var check = Check(g.Selected && !g.IsRunning, on => { g.Selected = on; Render(); }, Info.Colors);
                check.IsEnabled = !g.IsRunning;
                AutomationName(check, g.App + " " + g.Kind);
                UIElement trailing = g.IsRunning ? Ghost("Quit " + g.App, () => Quit(g.Process), null, 12.5) : null;
                list.Children.Add(Screens.Row(check, Tile(g.Glyph, new[] { Sky, Aqua }, 36), g.App, g.Kind + (g.IsRunning ? " — close the browser first" : ""), g.Size > 0 ? g.Size : (long?)null, trailing, Screens.RiskPill(g.Risk)).Let(r => r.Tip(g.After)));
            }
            var fix = Primary(SelectedCount == 0 ? "Fix" : $"Fix {SelectedCount}", Info.Colors, () => Main.Review($"Fix {Fmt.Plural(SelectedCount, "item")}?", ThreatPlan().Concat(Privacy.Where(p => p.Selected && !p.IsRunning)
                .Select(p => new PlanItem { Glyph = p.Glyph, Colors = new[] { Sky, Aqua }, Title = p.App + ": " + p.Kind, Detail = p.After, Risk = p.Risk, Size = p.Size })).ToList(), "Fix", Info.Colors, () => _ = FixAsync(),
                "Threats are backed up first. Browser files go to the Recycle Bin."));
            fix.IsEnabled = SelectedCount > 0;
            var title = Threats.Count == 0 ? "No threats" : Fmt.Plural(Threats.Count, "item") + " need attention";
            return Screens.Results(Info, title, "Threats are backed up before removal. Browser data goes to the Recycle Bin. Windows history is cleared for good.", Scroll(list), Screens.Rescan(() => _ = ScanAsync()), fix, tabs);
        }

        static FrameworkElement SectionTitle(string a, string b)
        {
            var g = Cols("*", "auto");
            g.Add(T(a, 16, FontWeights.Bold).Col(0), T(b, 12.5, opacity: 0.55).VCenter().Col(1));
            return g;
        }

        UIElement DefenderCard()
        {
            var d = Defender;
            bool good = d.AntivirusOn && d.RealTimeOn;
            string status = !d.Available ? "Status unavailable" : good ? $"{d.Product} is protecting your PC" : "Real-time protection is off";
            var details = new List<string>();
            if (d.SignatureAgeDays >= 0) details.Add(d.SignatureAgeDays == 0 ? "definitions up to date" : $"definitions {d.SignatureAgeDays} d old");
            if (d.QuickScanAgeDays >= 0) details.Add(d.QuickScanAgeDays == 0 ? "last quick scan today" : $"last quick scan {d.QuickScanAgeDays} d ago");
            var g = Cols("auto", "*", "auto");
            g.Add(Tile("", good ? new[] { Mint, Teal } : new[] { Amber, Rose }, 48).Col(0),
                  V(2, T(status, 16, FontWeights.Bold), T(_defScanning ? "Quick scan running — this takes a few minutes…" : _defResult ?? string.Join(" · ", details), 12.5, opacity: 0.6, wrap: TextWrapping.Wrap)).VCenter().M(14, 0, 0, 0).Col(1));
            var actions = H(8, Ghost("Windows Security", () => Fs.OpenUrl("windowsdefender:")),
                               _defScanning ? (UIElement)Spinner(Info.Colors, 30) : Primary("Quick scan", Info.Colors, QuickScan, ""));
            if (d.Product == "Microsoft Defender") g.Add(actions.VCenter().Col(2)); else g.Add(Ghost("Open", () => Fs.OpenUrl("windowsdefender:")).VCenter().Col(2));
            return Glass(g, 26, 18);
        }

        // ---------------- tweaks ----------------
        UIElement TweaksView(UIElement tabs)
        {
            var list = new StackPanel();
            foreach (var grp in PrivacyTweaks.All.GroupBy(t => t.Group))
            {
                list.Children.Add(T(grp.Key, 16, FontWeights.Bold).M(4, list.Children.Count == 0 ? 0 : 16, 0, 8));
                foreach (var t in grp)
                {
                    var sw = Switch(t.IsOn, on => _ = SetTweak(t, on), Info.Colors);
                    AutomationName(sw, t.Title);
                    list.Children.Add(Screens.Row(null, null, t.Title, t.Detail, null, sw, t.Machine ? Pill("Admin", Aqua) : (t.Recommended ? null : Pill("Optional"))));
                }
            }
            var restore = Ghost("Restore Windows defaults", () => Main.Confirm("Restore Windows defaults?", "Every setting Super PC changed goes back to exactly how it was before.", "Restore", Info.Colors, () => _ = RestoreAll()), "");
            restore.IsEnabled = Prefs.Shared.TweakBackups.Count > 0;
            var apply = Primary("Apply recommended", Info.Colors, () => Main.Review("Apply the recommended settings?", PrivacyTweaks.All.Where(t => t.Recommended && !t.IsOn).Select(t => new PlanItem { Glyph = "\uE72E", Title = t.Title, Detail = t.Detail, Risk = Risk.Safe }).ToList(),
                "Apply", Info.Colors, () => _ = ApplyRecommended(), "Nothing is deleted. Each one has its own switch, and Restore Windows defaults puts everything back."));
            apply.IsEnabled = TweaksOff > 0;
            return Screens.Results(Info, "Windows privacy settings", "The same documented settings as Windows' Settings app and Group Policy. Super PC remembers the old value of each, so you can put it back.", Scroll(list), restore, apply, tabs);
        }

        async Task SetTweak(Tweak t, bool on)
        {
            if (t.Machine)
            {
                var (existed, val) = t.Current();
                if (on)
                {
                    if (PrivacyTweaks.Backup(t.Id) == null) { Prefs.Shared.TweakBackups.Add(new TweakBackup { Id = t.Id, Existed = existed, Value = val }); Prefs.Shared.Save(); }
                    await Elevated.RunAsync("tweak", t.Id, "on");
                }
                else
                {
                    var b = PrivacyTweaks.Backup(t.Id);
                    await Elevated.RunAsync("tweak", t.Id, "off", b != null && b.Existed && b.Value != t.OnValue ? "1" : "0", b?.Value.ToString() ?? "0");
                    if (!t.IsOn) PrivacyTweaks.Forget(t.Id);
                }
            }
            else
            {
                try
                {
                    if (on) { PrivacyTweaks.RememberBefore(t); t.Apply(); }
                    else
                    {
                        var b = PrivacyTweaks.Backup(t.Id);
                        t.Revert(b != null && b.Existed && b.Value != t.OnValue, b?.Value ?? 0);
                        PrivacyTweaks.Forget(t.Id);
                    }
                }
                catch { }
            }
            Render();
        }

        async Task ApplyRecommended()
        {
            var user = PrivacyTweaks.All.Where(t => t.Recommended && !t.IsOn && !t.Machine).ToList();
            foreach (var t in user) { try { PrivacyTweaks.RememberBefore(t); t.Apply(); } catch { } }
            var machine = PrivacyTweaks.All.Where(t => t.Recommended && !t.IsOn && t.Machine).ToList();
            foreach (var t in machine)
            {
                var (e, v) = t.Current();
                if (PrivacyTweaks.Backup(t.Id) == null) Prefs.Shared.TweakBackups.Add(new TweakBackup { Id = t.Id, Existed = e, Value = v });
            }
            Prefs.Shared.Save();
            // all admin settings in one UAC prompt
            if (machine.Count > 0) await Elevated.RunAsync("tweaks-on", machine.Select(t => t.Id).ToArray());
            Prefs.Shared.Log("Privacy settings", 0);
            Render();
        }

        async Task RestoreAll()
        {
            foreach (var b in Prefs.Shared.TweakBackups.ToList())
            {
                var t = PrivacyTweaks.All.FirstOrDefault(x => x.Id == b.Id);
                if (t == null) continue;
                if (t.Machine) { var r = await Elevated.RunAsync("tweak", t.Id, "off", b.Existed ? "1" : "0", b.Value.ToString()); if (r == -2) break; }
                else { try { t.Revert(b.Existed, b.Value); } catch { } }
                PrivacyTweaks.Forget(t.Id);
            }
            Render();
        }
    }
}
