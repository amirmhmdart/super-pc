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
    /// <summary>Security checkup list, shared by Protection and Smart Care.</summary>
    public static class SecurityPanel
    {
        public static async Task Fix(ModuleView host, SecItem s, Func<Task> after)
        {
            if (s.Link != null) { Fs.OpenUrl(s.Link); return; }
            if (s.Fix != null) { try { s.Fix(); } catch { } await after(); return; }
            if (s.AdminTask == null) return;
            async Task Go()
            {
                var r = await Elevated.RunAsync("sec", s.AdminTask);
                if (r == -2) return;
                if (r != 0) host.Main.Info("That didn't fully work", "Windows reported a problem. The admin task log in Settings › General has the details.");
                await after();
            }
            if (s.Confirm != null) host.Main.Confirm(s.FixLabel + "?", s.Confirm, s.FixLabel, host.Info.Colors, () => _ = Go());
            else await Go();
        }

        public static StackPanel List(ModuleView host, List<SecItem> items, Func<Task> refresh)
        {
            var list = new StackPanel();
            int problems = Security.Problems(items);
            list.Children.Add(Screens.Notice(problems == 0 ? "" : "",
                problems == 0 ? "Windows' security features are switched on. Tips below are optional extra hardening."
                              : $"{Fmt.Plural(problems, "setting")} weaken your PC's protection. Each fix uses Windows' own switch, and you can change it back in Windows Settings.",
                problems == 0 ? Mint : Amber).M(0, 0, 0, 10));
            foreach (var s in items.OrderBy(i => i.Ok ? 2 : i.Tip ? 1 : 0))
            {
                var colors = s.Ok ? new[] { Mint, Teal } : s.Tip ? new[] { Sky, Violet } : new[] { Amber, Coral };
                UIElement trailing = s.Ok && s.Link == null ? Glyph("", 16, B(Mint)) : s.Ok ? Ghost("Open", () => Fs.OpenUrl(s.Link), null, 12.5) : Ghost(s.FixLabel, () => _ = Fix(host, s, refresh), null, 12.5);
                UIElement tag = s.Ok ? null : s.Tip ? Pill("Tip", Sky) : s.AdminTask != null ? Pill("Admin", Aqua) : null;
                list.Children.Add(Screens.Row(null, Tile(s.Glyph, colors, 36), s.Title, s.Detail, null, trailing, tag));
            }
            return list;
        }
    }

    public sealed partial class ToolboxView : ModuleView
    {
        string _tool; // null = the tools grid
        public ToolboxView() : base(ModuleInfo.Toolbox) { Phase = Phase.Results; }

        // state
        public List<RegIssue> Reg = new List<RegIssue>();
        public List<BrokenShortcut> Links = new List<BrokenShortcut>();
        public bool RepairScanned;
        List<Backup> _backups; List<(string, string)> _info; List<DiskHealth> _disks; List<(DateTime, double)> _boots;
        List<DnsChoice> _dns; List<string> _dnsNow; bool _busy; string _note;

        public int RepairCount => Reg.Count + Links.Count;
        public int RepairSelected => Reg.Count(r => r.Selected) + Links.Count(l => l.Selected && !l.Machine);

        public async Task ScanRepairAsync()
        {
            var r = await Task.Run(() => RegTidy.Scan());
            var l = await Task.Run(() => Shortcuts.Scan());
            Reg = r; Links = l; RepairScanned = true;
        }

        /// <summary>Removes the ticked broken shortcuts (Recycle Bin) and registry entries (.reg backup first). Returns how many.</summary>
        public List<PlanItem> RepairPlan()
        {
            var l = new List<PlanItem>(); int links = Links.Count(x => x.Selected), regs = Reg.Count(x => x.Selected);
            if (links > 0) l.Add(new PlanItem { Glyph = "\uE71B", Title = Fmt.Plural(links, "broken shortcut"), Detail = "They go to the Recycle Bin.", Risk = Risk.Safe });
            if (regs > 0) l.Add(new PlanItem { Glyph = "\uE74C", Title = Fmt.Plural(regs, "registry entry", "registry entries"), Detail = "Only tidying: Windows won't get faster. Each one is backed up, and Toolbox › Rescue Center puts it back.", Risk = Risk.Care });
            return l;
        }

        public async Task<int> FixRepairAsync(bool skipAdmin = false)
        {
            int n = 0;
            var mine = Links.Where(x => x.Selected && !x.Machine).Select(x => x.Path).ToList();
            if (mine.Count > 0) n += mine.Count - (await Task.Run(() => Fs.Recycle(mine))).Count;
            var common = Links.Where(x => x.Selected && x.Machine).Select(x => x.Path).ToList();
            if (!skipAdmin && common.Count > 0 && await Elevated.RunAsync("recycle", common.ToArray()) == 0) n += common.Count;
            n += await Task.Run(() => RegTidy.Fix(Reg.Where(x => x.Selected).ToList()));
            Reg.Clear(); Links.Clear(); RepairScanned = false;
            return n;
        }

        public void Open(string tool) { _tool = tool; _note = null; Render(); _ = Load(tool); }

        async Task Load(string tool)
        {
            switch (tool)
            {
                case "repair": if (!RepairScanned) { _busy = true; Render(); await ScanRepairAsync(); _busy = false; Render(); } break;
                case "rescue": _backups = await Task.Run(() => Rescue.List()); Render(); break;
                case "system":
                    _busy = true; Render();
                    _info = await Task.Run(() => SysInfo.Collect());
                    _disks = await Task.Run(() => SysInfo.Disks());
                    _boots = await Task.Run(() => SysInfo.BootTimes());
                    _busy = false; Render(); break;
                case "dns": await MeasureDns(); break;
                case "timeline": case "crash": case "sleep": await LoadInsight(tool); break;
            }
        }

        async Task MeasureDns()
        {
            _busy = true; _dns = null; Render();
            _dnsNow = await Task.Run(() => Dns.CurrentServers());
            var results = new List<DnsChoice>();
            var current = new DnsChoice { Id = "auto", Name = "Your current DNS", Note = _dnsNow.Count == 0 ? "Not connected" : string.Join(", ", _dnsNow.Take(2)), Primary = _dnsNow.FirstOrDefault() };
            var all = new[] { current }.Concat(Dns.Presets.Select(p => new DnsChoice { Id = p.Id, Name = p.Name, Note = p.Note, Primary = p.Primary, Secondary = p.Secondary })).ToList();
            await Task.WhenAll(all.Where(c => c.Primary != null).Select(c => Task.Run(() => c.Ms = Dns.Measure(c.Primary))));
            foreach (var c in all.Skip(1)) c.Current = _dnsNow.Contains(c.Primary);
            current.Current = !all.Skip(1).Any(c => c.Current);
            _dns = all; _busy = false; Render();
        }

        protected override UIElement Build()
        {
            if (_tool == null) return Grid();
            var back = Screens.Back(() => { _tool = null; Render(); }, "Toolbox");
            return _tool switch
            {
                "repair" => Repair(back),
                "winfix" => WinFixPage(back),
                "rescue" => RescuePage(back),
                "system" => SystemPage(back),
                "dns" => DnsPage(back),
                "shutdown" => ShutdownPage(back),
                "timeline" => TimelinePage(back),
                "crash" => CrashPage(back),
                "monitor" => MonitorPage(back),
                "sleep" => SleepPage(back),
                "proof" => ProofPage(back),
                _ => Grid(),
            };
        }

        // ---------------- grid ----------------
        UIElement Grid()
        {
            UniformGrid3 g = null; var groups = new StackPanel();
            void Section(string title) { groups.Children.Add(T(title, 16, FontWeights.Bold).M(4, groups.Children.Count == 0 ? 0 : 4, 0, 10)); g = new UniformGrid3(); groups.Children.Add(g.Panel); }
            void Card(string id, string glyph, string[] colors, string title, string sub, string badge = null)
            {
                var top = Cols("auto", "*", "auto");
                top.Add(Tile(glyph, colors, 46).Col(0));
                if (badge != null) top.Add(Pill(badge, colors[0]).Let(b => { b.VerticalAlignment = VerticalAlignment.Top; return b; }).Col(2));
                var v = V(0, top, T(title, 16, FontWeights.Bold).M(0, 14, 0, 0), T(sub, 12.5, opacity: 0.6, wrap: TextWrapping.Wrap).M(0, 4, 0, 0));
                var b2 = Plain(Glass(v, 28, 20).Let(x => { x.MinHeight = 158; return x; }), () => Open(id), 28);
                AutomationName(b2, title);
                g.Add(b2);
            }
            Section("Understand your PC");
            Card("crash", "\uEBE8", new[] { Rose, Pink }, "Crash Doctor", "Blue screens, power loss and apps that crash, explained in plain words.", Crashes != null && Crashes.Count(x => x.Serious) is int cs && cs > 0 ? cs.ToString() : null);
            Card("timeline", "\uE81C", new[] { Violet, Sky }, "PC Timeline", "What was installed or updated just before something went wrong.");
            Card("monitor", "\uE9D9", new[] { Amber, Coral }, "Live Monitor", "CPU, graphics, network speed and drive temperature, with a mini widget.");
            Section("Speed");
            Card("sleep", "\uE708", new[] { Lilac, Violet }, "Sleeping apps", "Slow down background apps. They wake when you open them.");
            Card("dns", "", new[] { Sky, Aqua }, "Internet Boost", "Measure DNS speed and switch to a faster or ad-blocking DNS.");
            Card("proof", "\uE9D2", new[] { Mint, Teal }, "Before & after", "Measured results of every run, and your startup time.");
            Section("Repair");
            Card("repair", "", new[] { Teal, Sky }, "Registry & shortcuts", "Broken shortcuts and registry entries that point to deleted programs.", RepairScanned && RepairCount > 0 ? RepairCount.ToString() : null);
            Card("winfix", "", new[] { Amber, Coral }, "Win Fix", "One-click fixes for Explorer, the Store, Windows Update, printing and the network.");
            Card("rescue", "", new[] { Violet, Pink }, "Rescue Center", "Undo what Super PC changed: registry backups, restore points.");
            Section("More");
            Card("system", "", new[] { Lilac, Sky }, "System info", "Your hardware, disk health and how long Windows takes to start.");
            Card("shutdown", "", new[] { Rose, Pink }, "Auto shutdown", "Turn the PC off after a download or a long render finishes.");
            var links = new StackPanel();
            links.Children.Add(T("Windows tools", 16, FontWeights.Bold).M(4, 6, 0, 8));
            foreach (var (glyph, title, sub, url) in new[]
            {
                ("", "Driver updates", "Windows Update › Optional updates has drivers from your PC's maker — the safe way to update them.", "ms-settings:windowsupdate-optionalupdates"),
                ("", "Default apps", "Choose which app opens links, photos, music and PDFs.", "ms-settings:defaultapps"),
                ("", "Storage Sense", "Let Windows clear temp files and the Recycle Bin on a schedule.", "ms-settings:storagesense"),
                ("", "Troubleshooters", "Windows' own fixers for audio, Bluetooth, printers and more.", "ms-settings:troubleshoot"),
            })
                links.Children.Add(Screens.Row(null, Tile(glyph, new[] { "#6B7280", "#4B5563" }, 34), title, sub, null, Ghost("Open", () => Fs.OpenUrl(url), null, 12.5)));
            var body = V(0, groups, links);
            return Screens.Results(Info, "Toolbox", "Extra tools for repairs, speed and peace of mind.", Scroll(body));
        }

        // ---------------- registry & shortcuts ----------------
        UIElement Repair(UIElement back)
        {
            if (_busy || !RepairScanned) return Screens.Scanning(Info, "Looking for broken entries…", "Shortcuts on your desktop and Start menu, and your registry");
            var list = new StackPanel();
            list.Children.Add(Screens.Notice("", "Only entries that point to a program file that's no longer on this PC. Shortcuts go to the Recycle Bin, registry keys are backed up to Rescue Center first. Cleaning the registry doesn't make Windows faster — it's just tidy.", Sky).M(0, 0, 0, 10));
            if (Links.Count > 0)
            {
                list.Children.Add(T("Broken shortcuts", 16, FontWeights.Bold).M(4, 6, 0, 8));
                foreach (var l in Links)
                {
                    var c = Check(l.Selected, on => { l.Selected = on; Render(); }, Info.Colors); AutomationName(c, l.Name);
                    list.Children.Add(Screens.Row(c, Tile("", new[] { Amber, Coral }, 32), l.Name, "Points to " + l.Target, null, IconButton("", () => Fs.Reveal(l.Path), "Show in Explorer", 30), l.Machine ? Pill("Admin", Aqua) : null));
                }
            }
            foreach (var cat in Reg.GroupBy(r => r.Category))
            {
                list.Children.Add(T(cat.Key, 16, FontWeights.Bold).M(4, 12, 0, 8));
                foreach (var r in cat.Take(300))
                {
                    var c = Check(r.Selected, on => { r.Selected = on; Render(); }, Info.Colors); AutomationName(c, r.Title);
                    list.Children.Add(Screens.Row(c, Tile("", new[] { Teal, Sky }, 32), r.Title, r.Detail, null));
                }
            }
            if (RepairCount == 0) list.Children.Add(Screens.Empty("", "Nothing broken", "Every shortcut and registry entry we checked points to something real."));
            var fix = Primary(RepairSelected == 0 ? "Fix" : $"Fix {RepairSelected}", Info.Colors, () => Main.Review($"Remove {Fmt.Plural(RepairSelected, "broken entry", "broken entries")}?", RepairPlan(), "Remove", Info.Colors, async () =>
            {
                _busy = true; Render();
                var n = await FixRepairAsync();
                Prefs.Shared.Log("Registry & shortcuts", 0);
                _busy = false; RepairScanned = true; _note = $"{Fmt.Plural(n, "item")} fixed.";
                Render();
                Main.Info("Done", $"{Fmt.Plural(n, "item")} fixed. Registry backups are in Toolbox › Rescue Center.");
            }));
            fix.IsEnabled = RepairSelected > 0;
            return Screens.Results(Info, RepairCount == 0 ? "All tidy" : Fmt.Plural(RepairCount, "broken entry", "broken entries"), "Broken shortcuts and leftover registry entries.", Scroll(list),
                H(10, back, Screens.Rescan(async () => { RepairScanned = false; _busy = true; Render(); await ScanRepairAsync(); _busy = false; Render(); })), fix);
        }

        // ---------------- win fix ----------------
        UIElement WinFixPage(UIElement back)
        {
            var list = new StackPanel();
            if (_note != null) list.Children.Add(Screens.Notice("", _note, Mint).M(0, 0, 0, 10));
            foreach (var f in Fixes.All)
            {
                var run = Ghost(_busy ? "…" : "Run", () => { if (f.Risk == Risk.Safe) _ = RunFix(f); else Main.Review(f.Title + "?", new List<PlanItem> { new PlanItem { Glyph = f.Glyph, Title = f.Title, Detail = f.After, Risk = f.Risk } }, "Run", Info.Colors, () => _ = RunFix(f)); }, null, 12.5);
                run.IsEnabled = !_busy;
                list.Children.Add(Screens.Row(null, Tile(f.Glyph, f.Admin ? new[] { Sky, Violet } : Info.Colors, 36), f.Title, f.Detail, null, run, H(6, Screens.RiskPill(f.Risk), f.Admin ? Pill("Admin", Aqua) : null)));
            }
            return Screens.Results(Info, "Win Fix", "Common Windows problems, fixed with Windows' own tools.", Scroll(list), back);
        }

        async Task RunFix(WinFix f)
        {
            _busy = true; _note = null; Render();
            int code = 0;
            switch (f.Id)
            {
                case "explorer": await Task.Run(() => Fixes.RestartExplorer()); break;
                case "icons": await Task.Run(() => Perf.RefreshIcons()); break;
                case "store": Fixes.ResetStore(); break;
                case "dns": await Task.Run(() => Native.DnsFlushResolverCache()); break;
                default: _note = f.Title + " is running — this can take a while…"; Render(); code = await Elevated.RunAsync("maint", f.Id); break;
            }
            _busy = false;
            _note = code == -2 ? "Cancelled." : code != 0 ? f.Title + " reported a problem — see the admin task log in Settings › General." : f.Title + " — done." + (f.Id == "winsock" ? " Restart your PC to finish." : "");
            Render();
        }

        // ---------------- internet boost ----------------
        UIElement DnsPage(UIElement back)
        {
            var list = new StackPanel();
            list.Children.Add(Screens.Notice("", "DNS turns names like google.com into addresses. A faster one makes every new site start loading sooner. Changing it needs admin, and you can always go back to automatic.", Sky).M(0, 0, 0, 10));
            if (_note != null) list.Children.Add(Screens.Notice("", _note, Mint).M(0, 0, 0, 10));
            if (_dns == null) list.Children.Add(Screens.Empty("", "Measuring…", "Timing real lookups against each DNS server."));
            else
            {
                var best = _dns.Where(d => d.Ms.HasValue && d.Id != "auto").OrderBy(d => d.Ms).FirstOrDefault();
                foreach (var d in _dns)
                {
                    string speed = d.Ms.HasValue ? $"{Math.Round(d.Ms.Value)} ms" : d.Primary == null ? "" : "no answer";
                    UIElement trailing = d.Current ? Pill(d.Id == "auto" ? "In use" : "In use", Mint)
                        : d.Id == "auto" ? null : Ghost("Use", () => _ = SetDns(d.Id, d.Name), null, 12.5);
                    list.Children.Add(Screens.Row(null, Tile(d.Id == "auto" ? "" : "", d == best ? new[] { Mint, Teal } : Info.Colors, 36), d.Name, d.Note + (speed != "" ? " · " + speed : ""), null, trailing, d == best ? Pill("Fastest", Mint) : null));
                }
                list.Children.Add(Screens.Row(null, Tile("", new[] { "#6B7280", "#4B5563" }, 36), "Automatic (from your router)", "Go back to the DNS your network gives you.", null, Ghost("Use automatic", () => _ = SetDns("auto", "automatic DNS"), null, 12.5)));
            }
            return Screens.Results(Info, "Internet Boost", "Pick the quickest DNS for your connection.", Scroll(list), H(10, back, Ghost("Measure again", () => _ = MeasureDns(), "")));
        }

        async Task SetDns(string id, string name)
        {
            var r = await Elevated.RunAsync("dns", id);
            if (r == -2) return;
            _note = r == 0 ? $"Now using {name}." : "Windows couldn't change DNS on every adapter — see the admin task log.";
            await MeasureDns();
        }

        // ---------------- rescue center ----------------
        UIElement RescuePage(UIElement back)
        {
            var list = new StackPanel();
            if (_note != null) list.Children.Add(Screens.Notice("", _note, Mint).M(0, 0, 0, 10));
            list.Children.Add(T("System restore", 16, FontWeights.Bold).M(4, 0, 0, 8));
            list.Children.Add(Screens.Row(null, Tile("", Info.Colors, 36), "Create a restore point", "A snapshot of Windows settings and system files you can go back to (admin).", null,
                Ghost("Create", async () => { _note = "Creating a restore point…"; Render(); var r = await Elevated.RunAsync("maint", "restore"); _note = r == 0 ? "Restore point created." : r == -2 ? "Cancelled." : "Windows couldn't create a restore point (System Protection may be off)."; Render(); }, null, 12.5)));
            list.Children.Add(Screens.Row(null, Tile("", Info.Colors, 36), "Go back to a restore point", "Opens Windows System Restore.", null,
                Ghost("Open", () => { try { System.Diagnostics.Process.Start(Sys.SystemTool("rstrui.exe")); } catch { } }, null, 12.5)));
            list.Children.Add(Screens.Row(null, Tile("", Info.Colors, 36), "Windows privacy settings", "Put back every tracking setting Super PC switched off.", null,
                Ghost("Review", () => { Main.Show(Main.Protection); Main.Protection.ShowTab("tweaks"); }, null, 12.5)));
            list.Children.Add(T("Registry backups", 16, FontWeights.Bold).M(4, 16, 0, 8));
            if (_backups == null) list.Children.Add(Screens.Empty("", "Loading…", ""));
            else if (_backups.Count == 0) list.Children.Add(Screens.Empty("", "No backups yet", "Every registry key Super PC removes is saved here first."));
            else foreach (var b in _backups.Take(200))
                {
                    var restore = Ghost("Restore", () => Main.Confirm("Restore this backup?", $"Puts back {b.Key} as it was on {b.Date.Show("g")}.", "Restore", Info.Colors, async () =>
                    {
                        bool ok = b.Machine ? await Elevated.RunAsync("reg-import", b.File) == 0 : await Task.Run(() => Rescue.ImportUser(b.File));
                        _note = ok ? "Backup restored." : "That backup couldn't be restored.";
                        Render();
                    }), null, 12.5);
                    list.Children.Add(Screens.Row(null, Tile("", new[] { Teal, Sky }, 32), b.Key.Length > 90 ? "…" + b.Key.Substring(b.Key.Length - 90) : b.Key, b.Date.Show("g"), b.Size, restore, b.Machine ? Pill("Admin", Aqua) : null));
                }
            return Screens.Results(Info, "Rescue Center", "Everything Super PC changes can be undone from here.", Scroll(list),
                H(10, back, Ghost("Open folder", () => { System.IO.Directory.CreateDirectory(Elevated.BackupDir); Fs.Reveal(Elevated.BackupDir); }, "")));
        }

        // ---------------- system info ----------------
        UIElement SystemPage(UIElement back)
        {
            if (_busy || _info == null) return Screens.Scanning(Info, "Reading your hardware…", "Processor, graphics, memory, disks");
            var list = new StackPanel();
            var info = new StackPanel();
            foreach (var (label, value) in _info)
            {
                var row = Cols("150", "*");
                row.Add(T(label, 13.5, FontWeights.SemiBold, 0.6).Col(0), T(value, 13.5, wrap: TextWrapping.Wrap).Col(1));
                info.Children.Add(row.M(0, 4, 0, 4));
            }
            list.Children.Add(Glass(info, 26, 18));
            list.Children.Add(T("Disk health", 16, FontWeights.Bold).M(4, 16, 0, 8));
            foreach (var d in _disks ?? new List<DiskHealth>())
                list.Children.Add(Screens.Row(null, Tile("", d.Ok ? new[] { Mint, Teal } : new[] { Rose, Pink }, 36), d.Name, d.Media + (d.Bus != "" && !d.Media.Contains(d.Bus) ? " · " + d.Bus : ""), d.Size, null, Pill(d.Health, d.Ok ? Mint : Rose)));
            if ((_disks ?? new List<DiskHealth>()).Any(d => !d.Ok && d.Health != "Unknown"))
                list.Children.Add(Screens.Notice("", "Windows reports a problem with a disk. Back up your files now — a failing disk can stop working without more warning.", Rose));
            list.Children.Add(T("Startup time", 16, FontWeights.Bold).M(4, 16, 0, 8));
            if (_boots != null && _boots.Count > 0)
                foreach (var (when, sec) in _boots)
                    list.Children.Add(Screens.Row(null, Tile("", sec < 60 ? new[] { Mint, Teal } : new[] { Amber, Coral }, 32), $"{Math.Round(sec)} seconds", when.Show("g"), null));
            else
                list.Children.Add(Screens.Notice("", $"Windows started {SysInfo.LastBoot()?.Show("g")} and has been up for {SysInfo.Uptime()}. Detailed startup timing is only readable by administrators.", Sky));
            list.Children.Add(Screens.Row(null, Tile("", Info.Colors, 32), "Speed up startup", "Turn off apps you don't need at sign-in.", null, Ghost("Startup apps", () => { Main.Show(Main.Performance); Main.Performance.ShowTab("startup"); }, null, 12.5)).M(0, 8, 0, 0));
            return Screens.Results(Info, "System info", Environment.MachineName, Scroll(list), H(10, back, Ghost("Copy", () => { try { Clipboard.SetText(string.Join("\r\n", _info.Select(x => x.Item1 + ": " + x.Item2))); } catch { } }, "")));
        }

        // ---------------- auto shutdown ----------------
        UIElement ShutdownPage(UIElement back)
        {
            var list = new StackPanel();
            if (Fixes.ShutdownAt.HasValue && Fixes.ShutdownAt > DateTime.Now)
                list.Children.Add(Screens.Notice("", $"Your PC will shut down at {Fixes.ShutdownAt:t}. Save your work before then.", Amber, () => { Fixes.CancelShutdown(); Render(); }, "Cancel shutdown"));
            var row = new WrapPanel();
            foreach (var (m, label) in new[] { (15, "15 minutes"), (30, "30 minutes"), (60, "1 hour"), (120, "2 hours"), (240, "4 hours") })
                row.Children.Add(Ghost(label, () => { if (!Fixes.ScheduleShutdown(m)) Main.Info("Couldn't schedule", "Windows refused the shutdown timer — there may already be one set."); Render(); }).M(0, 0, 10, 10));
            list.Children.Add(Glass(V(10, T("Shut down in…", 16, FontWeights.Bold), T("Windows shows a warning before it happens. Apps with unsaved work may stop the shutdown.", 13, opacity: 0.6, wrap: TextWrapping.Wrap), row), 26, 18));
            list.Children.Add(Ghost("Cancel any scheduled shutdown", () => { Fixes.CancelShutdown(); Render(); }, "").M(0, 12, 0, 0).Let(b => { b.HorizontalAlignment = HorizontalAlignment.Left; return b; }));
            return Screens.Results(Info, "Auto shutdown", "Turn the PC off later, automatically.", Scroll(list), back);
        }
    }
}
