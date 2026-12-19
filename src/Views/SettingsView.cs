using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SuperPC.Core;
using SuperPC.Models;
using SuperPC.UI;
using static SuperPC.UI.K;

namespace SuperPC.Views
{
    public sealed class SettingsView : ModuleView
    {
        public string Tab = "general";
        public SettingsView() : base(ModuleInfo.Settings) { Phase = Phase.Results; }
        static Prefs P => Prefs.Shared;

        protected override UIElement Build()
        {
            var tabs = H(0,
                K.Tab("General", Tab == "general", () => { Tab = "general"; Render(); }, Info.Colors, "set"),
                K.Tab("Control", Tab == "control", () => { Tab = "control"; Render(); }, Info.Colors, "set"),
                K.Tab("Cleanup", Tab == "cleanup", () => { Tab = "cleanup"; Render(); }, Info.Colors, "set"),
                K.Tab("Notifications", Tab == "notify", () => { Tab = "notify"; Render(); }, Info.Colors, "set"),
                K.Tab("Autopilot", Tab == "autopilot", () => { Tab = "autopilot"; Render(); }, Info.Colors, "set"),
                K.Tab("Ignore list", Tab == "ignore", () => { Tab = "ignore"; Render(); }, Info.Colors, "set"),
                K.Tab("History", Tab == "history", () => { Tab = "history"; Render(); }, Info.Colors, "set"));
            UIElement body = Tab switch
            {
                "control" => ControlTab(),
                "cleanup" => CleanupTab(),
                "autopilot" => AutopilotTab(),
                "notify" => NotifyTab(),
                "ignore" => IgnoreTab(),
                "history" => HistoryTab(),
                _ => GeneralTab(),
            };
            var g = Rows("auto", "auto", "*");
            var head = Cols("auto", "*");
            head.Add(ArtImage(Tab == "autopilot" ? "automation" : "settings", 76).M(0, 0, 16, 0), V(2, Title(Tab == "autopilot" ? "Autopilot" : "Settings", 32), T(Tab == "autopilot" ? "Scheduled care that keeps working when Super PC is closed." : "Make Super PC work the way you like.", 15, opacity: 0.65)).VCenter().Col(1));
            g.Add(head.M(4, 0, 0, 14), ((FrameworkElement)tabs).Row(1).M(0, 0, 0, 12), Scroll(body).Row(2));
            return g;
        }

        static UIElement Setting(string title, string sub, UIElement control)
        {
            return Screens.Row(null, null, title, sub, null, control);
        }

        static UIElement Section(string t) => T(t, 16, FontWeights.Bold).M(4, 14, 0, 8);

        UIElement GeneralTab()
        {
            var v = new StackPanel();
            v.Children.Add(Section("Language"));
            var langs = new WrapPanel();
            foreach (var (id, name) in new[] { ("auto", "Same as Windows"), ("en", "English"), ("ar", "العربية") })
            {
                var lid = id;
                langs.Children.Add(K.Tab(name, P.Language == id, () => { if (P.Language == lid) return; P.Language = lid; P.Save(); Dispatcher.BeginInvoke(new Action(App.ApplyLanguage)); }, Info.Colors, "lang"));
            }
            v.Children.Add(Screens.Row(null, Tile("\uF2B7", Info.Colors, 34), "Language · اللغة", "Changes right away. Your scan results stay.", null, langs));
            v.Children.Add(Section("App"));
            v.Children.Add(Setting("Check for updates", "Twice a day at most. Reads this project's public GitHub releases — nothing about you is sent.", Switch(P.CheckUpdates, on => { P.CheckUpdates = on; P.Save(); }, Info.Colors)));
            v.Children.Add(Setting("Reduce motion", "Stops the floating art and moving background. Saves a little battery.", Switch(P.ReduceMotion, on => { P.ReduceMotion = on; P.Save(); Motion.SetPaused(on); }, Info.Colors)));
            if (Native.HasBackdrop)
                v.Children.Add(Setting("Glass window", "Lets your desktop show through softly behind Super PC (Windows 11). Takes effect next time Super PC opens.", Switch(!P.SolidBackground, on => { P.SolidBackground = !on; P.Save(); }, Info.Colors)));
            v.Children.Add(Setting("Keep running in the tray", "Closing the window keeps Super PC in the notification area.", Switch(P.CloseToTray, on => { P.CloseToTray = on; P.Save(); }, Info.Colors)));
            v.Children.Add(Setting("Create a restore point first", "Before uninstalling apps, Windows saves a restore point you can go back to (admin).", Switch(P.RestorePointFirst, on => { P.RestorePointFirst = on; P.Save(); }, Info.Colors)));
            v.Children.Add(Section("Safety & data"));
            v.Children.Add(Setting("Backups", "Registry keys Super PC removes are saved here as .reg files.", Ghost("Open folder", () => { System.IO.Directory.CreateDirectory(Elevated.BackupDir); Fs.Reveal(Elevated.BackupDir); })));
            v.Children.Add(Setting("Admin task log", "What the elevated helper did, and when.", Ghost("Open log", () => { if (System.IO.File.Exists(Elevated.LogPath)) Fs.Reveal(Elevated.LogPath); else Main.Info("No admin tasks yet", "Nothing has needed admin rights so far."); })));
            v.Children.Add(Setting("Check for updates now", "Super PC " + Updater.Current.ToString(3), Ghost("Check", async () =>
            {
                var (ver, url) = await Updater.CheckAsync(force: true);
                if (ver == null && Updater.LastFailed) Main.Info("Couldn't check for updates", "GitHub didn't answer. Check your connection and try again.");
                else if (ver == null) Main.Info("You're up to date", $"Super PC {Updater.Current.ToString(3)} is the latest version.");
                else { Main.UpdateAvailable = ver; Main.UpdateUrl = url; Main.RefreshSidebar(); Main.Confirm($"Super PC {ver} is available", "Open the download page?", "Open", Info.Colors, () => Fs.OpenUrl(url)); }
            })));
            return v;
        }

        FrameworkElement Toggle(string key, string title, string detail, string glyph, string[] colors, UIElement tag = null)
        {
            bool on = Choices.On(key);
            var sw = Switch(on, x => { Choices.Set(key, x); Render(); }, Info.Colors); AutomationName(sw, title);
            return Screens.Row(null, glyph == null ? null : Tile(glyph, on ? colors : new[] { "#3B3750", "#2A2739" }, 34), title, detail, null, sw, tag);
        }

        /// <summary>Everything Super PC may look at and do, in one place.</summary>
        UIElement ControlTab()
        {
            var v = new StackPanel();
            v.Children.Add(Section("Before Super PC changes anything"));
            var ask = new WrapPanel();
            foreach (var (id, name) in new[] { ("always", "Always show me first"), ("risky", "Only if it isn't fully safe") })
                ask.Children.Add(K.Tab(name, P.AskFirst == id, () => { P.AskFirst = id; P.Save(); }, Info.Colors, "ask"));
            v.Children.Add(Screens.Row(null, Tile("\uE8FD", Info.Colors, 34), "Show the list first", "What will happen, in plain words, with a Cancel button.", null, ask));

            v.Children.Add(Section("What the labels mean"));
            void Label(Risk r, string text) => v.Children.Add(Glass(H(14, Screens.RiskPill(r), T(text, 13, opacity: 0.75, wrap: TextWrapping.Wrap).VCenter()), 18, 12).M(0, 0, 0, 8));
            Label(Risk.Safe, "Nothing you'd miss. It comes back by itself when it's needed.");
            Label(Risk.Care, "You may notice a difference. One line says what, so read it before you say yes.");
            Label(Risk.Final, "Gone for good. Super PC never ticks these in a Smart Care run.");
            v.Children.Add(Screens.Notice("\uE946", "Not sure what to pick? Use Smart Care and leave everything as it is: the starting choices are the careful ones.", Mint).M(0, 2, 0, 4));

            v.Children.Add(Section("What Run does in Smart Care"));
            foreach (var (id, title, detail) in Choices.Run) v.Children.Add(Toggle("run:" + id, title, detail, null, null));
            v.Children.Add(Section("What Smart Care scans"));
            foreach (var (id, title, detail) in Choices.Scans) v.Children.Add(Toggle("scan:" + id, title, detail, null, null));
            v.Children.Add(Section("What counts in your health score"));
            foreach (var (id, title, detail) in Choices.Checks) v.Children.Add(Toggle("check:" + id, title, detail, null, null));

            v.Children.Add(Section("Helpers in the background"));
            v.Children.Add(Setting("Smart RAM", "Frees memory by itself when it gets full. Off at first: Windows manages memory well, this helps most on PCs with little of it.", Switch(P.SmartRam, on => { P.SmartRam = on; P.Save(); Render(); }, Info.Colors)));
            if (P.SmartRam) v.Children.Add(Setting("Free memory at", "How full it has to be.", Stepper(P.SmartRamPct, new[] { 70, 80, 85, 90, 95 }, n => n + "%", x => { P.SmartRamPct = x; P.Save(); })));
            v.Children.Add(Setting("Auto boost", "Lowers the priority of background apps that hog the CPU. Nothing is closed.", Switch(P.AutoBoost, on => { P.AutoBoost = on; P.Save(); }, Info.Colors)));
            v.Children.Add(Setting("Mini bar", "Memory, CPU, disk and network, always on top.", Switch(P.Widget, on => MiniWidget.Set(on), Info.Colors)));

            v.Children.Add(Section("Start over"));
            v.Children.Add(Setting("Reset my choices", "Back to how Super PC came. Your history, backups, ignore list and language stay.", Ghost("Reset", () => Main.Confirm("Reset your choices?", "Every switch in Settings goes back to how it started. Your history, backups, ignore list and language stay.", "Reset", Info.Colors, () => { Choices.Reset(); Render(); }))));
            return v;
        }

        UIElement CleanupTab()

        {
            var v = new StackPanel();
            v.Children.Add(Section("What Cleanup looks at"));
            foreach (JunkKind k in Enum.GetValues(typeof(JunkKind)))
            {
                var key = k.ToString();
                v.Children.Add(Screens.Row(null, Tile(JunkInfo.Glyph(k), JunkInfo.Colors(k), 34), JunkInfo.Title(k), JunkInfo.After(k), null,
                    Switch(!P.DisabledKinds.Contains(key), on => { if (on) P.DisabledKinds.Remove(key); else if (!P.DisabledKinds.Contains(key)) P.DisabledKinds.Add(key); P.Save(); }, Info.Colors), Screens.RiskPill(JunkInfo.Level(k))));
            }
            v.Children.Add(Section("Thresholds"));
            v.Children.Add(Setting("Temp files older than", "Newer temp files may belong to something running.", Stepper(P.TempAgeDays, new[] { 0, 1, 3, 7, 30 }, d => d == 0 ? "Any age" : Fmt.Plural(d, "day"), x => { P.TempAgeDays = x; P.Save(); })));
            v.Children.Add(Setting("Large files from", "My Clutter lists files at least this big.", Stepper(P.LargeFileMB, new[] { 50, 100, 250, 500, 1000 }, m => m >= 1000 ? $"{m / 1000} GB" : $"{m} MB", x => { P.LargeFileMB = x; P.Save(); })));
            v.Children.Add(Setting("Old installers after", "Installers in Downloads older than this.", Stepper(P.InstallerAgeDays, new[] { 7, 14, 30, 90 }, d => Fmt.Plural(d, "day"), x => { P.InstallerAgeDays = x; P.Save(); })));
            return v;
        }

        UIElement Stepper(int value, int[] options, Func<int, string> label, Action<int> set)
        {
            var p = new WrapPanel();
            foreach (var o in options)
            {
                var opt = o;
                p.Children.Add(K.Tab(label(o), value == o, () => set(opt), Info.Colors, "st" + options[0] + options.Length));
            }
            return p;
        }

        UIElement AutopilotTab()
        {
            var v = new StackPanel();
            v.Children.Add(Section("Schedule"));
            var sched = new WrapPanel();
            foreach (var (id, name) in new[] { ("off", "Off"), ("daily", "Daily"), ("weekly", "Weekly"), ("monthly", "Monthly") })
            {
                var sid = id;
                sched.Children.Add(K.Tab(name, P.Schedule == id, () =>
                {
                    if (P.Schedule == sid) return;
                    var ok = Autopilot.Apply(sid);
                    if (!ok) { Main.Info("Couldn't schedule Autopilot", "Windows Task Scheduler refused the task."); Render(); return; }
                    P.Schedule = sid; P.Save(); Render();
                }, Info.Colors, "sched"));
            }
            v.Children.Add(Screens.Row(null, Tile("", Info.Colors, 34), "Run Autopilot", "Runs at noon (or as soon as your PC is on), not on battery. Uses Windows Task Scheduler — no background service.", null, sched));
            v.Children.Add(Setting("Clean safe junk automatically", "Temp files, Windows and browser caches, crash reports. Never your files, never the Recycle Bin.", Switch(P.AutoClean, on => { P.AutoClean = on; P.Save(); Render(); }, Info.Colors)));
            if (P.AutoClean) foreach (var k in Autopilot.SafeKinds) v.Children.Add(Toggle("auto:" + k, JunkInfo.Title(k), JunkInfo.After(k), JunkInfo.Glyph(k), JunkInfo.Colors(k)).M(28, 0, 0, 8));
            v.Children.Add(Setting("Pop-ups", "Choose what Super PC tells you about near the clock.", Ghost("Notifications", () => { Tab = "notify"; Render(); })));
            v.Children.Add(Section("Last run"));
            v.Children.Add(Screens.Row(null, null, P.LastAutopilot == DateTime.MinValue ? "Not run yet" : P.LastAutopilot.Show("f"), P.LastAutopilotSummary, null,
                Ghost("Run now", async () => { var notes = await System.Threading.Tasks.Task.Run(() => Autopilot.RunOnce()); Render(); Main.Info("Autopilot", notes.Count == 0 ? "Everything looked good." : string.Join("\n", notes)); })));
            return v;
        }

        UIElement NotifyTab()
        {
            var v = new StackPanel();
            void Try(string kind) => Popup.Open(Notifier.Sample(kind), App.Follow);

            v.Children.Add(Screens.Row(null, Tile("\uEA8F", P.NotifyOn ? Info.Colors : new[] { "#3B3750", "#2A2739" }, 42), "Smart pop-ups", P.NotifyOn ? "Small cards near the clock with news about your PC and the next thing to do." : "Off. Super PC won't show anything near the clock.", null,
                H(12, Ghost("Show me one", () => Try("stats"), null, 13), Switch(P.NotifyOn, on => { P.NotifyOn = on; P.Save(); Render(); }, Info.Colors).Let(s => { AutomationName(s, "Smart pop-ups"); return s; }))));
            if (!P.NotifyOn) return v;

            bool back = P.CloseToTray && Notifier.StartsWithWindows;
            if (!back) v.Children.Add(Screens.Notice("\uE946", "Pop-ups need Super PC running. Let it wait quietly near the clock and start with Windows, without opening a window.", Amber, () =>
            {
                P.CloseToTray = true; P.Save();
                if (!Notifier.SetStartsWithWindows(true)) Main.Info("Couldn't change Windows startup", "You can switch Super PC on in Task Manager › Startup apps.");
                Render();
            }, "Turn on").M(0, 4, 0, 4));
            else v.Children.Add(Setting("Keep watching in the background", "Super PC starts quietly with Windows and stays near the clock.", Switch(true, on => { Notifier.SetStartsWithWindows(false); P.CloseToTray = false; P.Save(); Render(); }, Info.Colors)));

            v.Children.Add(Section("Tell me about"));
            foreach (var k in Notifier.Kinds)
            {
                var id = k.Id; bool on = Notifier.Wants(id);
                var sw = Switch(on, x => { Notifier.Choose(id, x); Render(); }, Info.Colors); AutomationName(sw, k.Title);
                var pre = Ghost("Preview", () => Try(id), null, 12.5); AutomationName(pre, "Preview: " + k.Title);
                v.Children.Add(Screens.Row(null, Tile(k.Glyph, on ? k.Colors : new[] { "#3B3750", "#2A2739" }, 36), k.Title, k.Detail, null, H(12, pre, sw)));
            }

            v.Children.Add(Section("How often"));
            if (Notifier.Wants("stats")) v.Children.Add(Setting("PC summary", "How often to show your numbers.", Stepper(P.StatsDays, new[] { 1, 3, 7 }, d => d == 1 ? "Every day" : d == 7 ? "Every week" : "Every 3 days", x => { P.StatsDays = x; P.NoticeLog = P.NoticeLog.Where(n => n.Id != "stats").ToList(); P.Save(); })));
            v.Children.Add(Setting("At most", "Urgent news, like a failing drive or a firewall that's off, always comes through.", Stepper(P.NotifyMax, new[] { 1, 3, 5, 0 }, n => n == 0 ? "No limit" : $"{n} a day", x => { P.NotifyMax = x; P.Save(); })));
            v.Children.Add(Setting("Stay on screen", "A pop-up waits while your mouse is on it.", Stepper(P.NotifySeconds, new[] { 6, 10, 20, 0 }, n => n == 0 ? "Until I close it" : Fmt.Plural(n, "second"), x => { P.NotifySeconds = x; P.Save(); })));

            v.Children.Add(Section("When to stay quiet"));
            v.Children.Add(Setting("Games and full screen", "Nothing pops up over a game, a film or a presentation.", Switch(P.QuietGames, on => { P.QuietGames = on; P.Save(); }, Info.Colors)));
            v.Children.Add(Setting("Quiet hours", "Nothing pops up during these hours.", Switch(P.QuietOn, on => { P.QuietOn = on; P.Save(); Render(); }, Info.Colors)));
            if (P.QuietOn)
            {
                string Hour(int h) => DateTime.Today.AddHours(h).Show("h tt");
                v.Children.Add(Setting("From", "When the quiet starts.", Stepper(P.QuietFrom, new[] { 20, 21, 22, 23, 0 }, Hour, x => { P.QuietFrom = x; P.Save(); })));
                v.Children.Add(Setting("Until", "When pop-ups may come back.", Stepper(P.QuietTo, new[] { 6, 7, 8, 9, 10, 11 }, Hour, x => { P.QuietTo = x; P.Save(); })));
            }
            return v;
        }

        UIElement IgnoreTab()

        {
            var v = new StackPanel();
            v.Children.Add(Screens.Notice("", "Super PC never cleans, lists or removes anything inside these folders.", Sky).M(0, 0, 0, 10));
            foreach (var path in P.Excluded.ToList())
            {
                var pth = path;
                v.Children.Add(Screens.Row(null, FileIcon(path, 28), System.IO.Path.GetFileName(path.TrimEnd('\\')), path, null, Ghost("Remove", () => { P.Excluded.Remove(pth); P.Save(); Render(); }, null, 12.5)));
            }
            if (P.Excluded.Count == 0) v.Children.Add(Screens.Empty("", "Nothing ignored yet", "Add folders you want Super PC to leave alone."));
            v.Children.Add(Primary("Add folder", Info.Colors, () =>
            {
                using var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = L.Plain("Super PC will never touch this folder") };
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !P.Excluded.Contains(dlg.SelectedPath)) { P.Excluded.Add(dlg.SelectedPath); P.Save(); Render(); }
            }, "").Let(b => { b.HorizontalAlignment = HorizontalAlignment.Left; return b; }).M(0, 10, 0, 0));
            return v;
        }

        UIElement HistoryTab()
        {
            var v = new StackPanel();
            var stats = Cols("*", "16", "*", "16", "*");
            var days = P.DaysLeft();
            UIElement Stat(string label, string value, string sub, string[] c) => Glass(V(2, T(label, 13, FontWeights.SemiBold, 0.6), T(value, 28, FontWeights.Bold, brush: Grad(c)), T(sub, 12, opacity: 0.55, wrap: TextWrapping.Wrap)), 26, 18);
            stats.Add(Stat("All-time cleaned", Fmt.Bytes(P.TotalFreed), Fmt.Plural(P.History.Count, "cleanup"), new[] { Violet, Pink }).Col(0),
                      Stat("Last 14 days", Fmt.Bytes(P.History.Where(h => h.Date > DateTime.Now.AddDays(-14)).Sum(h => h.Bytes)), "freed", new[] { Mint, Aqua }).Col(2),
                      Stat("Disk forecast", days.HasValue ? (days.Value > 365 ? "1 year+" : $"~{Math.Round(days.Value)} days") : "Learning…", days.HasValue ? "until your disk is full at this rate" : "Needs a few days of data", new[] { Amber, Coral }).Col(4));
            v.Children.Add(stats);
            v.Children.Add(Glass(Chart(), 26, 18).M(0, 16, 0, 0));
            v.Children.Add(Section("Recent"));
            foreach (var h in P.History.AsEnumerable().Reverse().Take(60))
                v.Children.Add(Screens.Row(null, Tile("", Info.Colors, 30), h.Action, h.Date.Show("g"), h.Bytes > 0 ? h.Bytes : (long?)null, h.Report != null && System.IO.File.Exists(h.Report) ? Ghost("See what was removed", () => Screens.OpenReport(h.Report), null, 12.5) : null));
            if (P.History.Count == 0) v.Children.Add(Screens.Empty("", "No history yet", "Cleanups show up here."));
            return v;
        }

        UIElement Chart()
        {
            var g = Cols(Enumerable.Repeat("*", 14).ToArray());
            var vals = Enumerable.Range(0, 14).Select(i => DateTime.Today.AddDays(i - 13)).Select(d => (d, P.History.Where(h => h.Date.Date == d).Sum(h => h.Bytes))).ToList();
            long max = Math.Max(1, vals.Max(x => x.Item2));
            for (int i = 0; i < 14; i++)
            {
                var (d, b) = vals[i];
                var col = Rows("*", "auto");
                var bar = new Border { CornerRadius = new CornerRadius(6), Background = b > 0 ? Grad(Info.Colors, 1, true) : W(0.08), Height = Math.Max(6, 120.0 * b / max), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4, 0, 4, 0), ToolTip = d.Show("ddd d MMM") + ": " + L.Tr(Fmt.Bytes(b)) };
                col.Add(bar.Row(0), T(L.Day2(d), 11, opacity: 0.5).Center().Row(1).M(0, 6, 0, 0));
                col.Height = 150;
                g.Add(col.Col(i));
            }
            return V(8, T("Freed per day", 14, FontWeights.SemiBold), g);
        }
    }
}
