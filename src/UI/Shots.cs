using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SuperPC.Core;
using SuperPC.Models;

namespace SuperPC.UI
{
    /// <summary>"SuperPC.exe --shots &lt;folder&gt;" renders every screen to PNG, running the real (read-only) scans.
    /// Used for the README screenshots and as a smoke test: nothing is cleaned, removed or changed.</summary>
    public static class Shots
    {
        public static async Task Run(MainWindow w, string dir, bool promo = false)
        {
            Directory.CreateDirectory(dir);
            var log = Path.Combine(dir, "shots.log");
            void L(string s) { try { File.AppendAllText(log, $"{DateTime.Now:HH:mm:ss} {s}\r\n"); } catch { } }
            // A stray click or key would change the page being photographed.
            ((UIElement)w.Content).IsHitTestVisible = false; w.PreviewKeyDown += (s, e) => e.Handled = true;
            async Task Snap(string name, int wait = 900)
            {
                await Task.Delay(wait);
                w.UpdateLayout();
                var dpi = VisualTreeHelper.GetDpi(w);
                var el = (FrameworkElement)w.Content;
                var bmp = new RenderTargetBitmap((int)(el.ActualWidth * dpi.DpiScaleX), (int)(el.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                var bg = new DrawingVisual();
                using (var dc = bg.RenderOpen()) dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x0B, 0x0A, 0x12)), null, el.Clip ?? new RectangleGeometry(new Rect(0, 0, el.ActualWidth, el.ActualHeight)));
                bmp.Render(bg); bmp.Render(el);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
                using var f = File.Create(Path.Combine(dir, name + ".png")); enc.Save(f);
                L("saved " + name);
            }
            async Task Pop(string kind)
            {
                var n = Models.Notifier.Sample(kind); n.Example = !promo; Views.Popup.Open(n, null); await Task.Delay(900);
                var el = (FrameworkElement)Views.Popup.Current.Content; var dpi = VisualTreeHelper.GetDpi(w);
                var box = new Rect(0, 0, el.ActualWidth + 52, el.ActualHeight + 52);
                var bmp = new RenderTargetBitmap((int)(box.Width * dpi.DpiScaleX), (int)(box.Height * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                bmp.Render(el);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
                using (var f = File.Create(Path.Combine(dir, "popup_" + kind + ".png"))) enc.Save(f);
                Views.Popup.Current.Close(); L("saved popup " + kind);
            }
            async Task Bar(string name)
            {
                var P = Prefs.Shared; bool more = P.WidgetMore; P.WidgetMore = name.EndsWith("more");
                Views.MiniWidget.Reopen(); await Task.Delay(4500);
                var bw = Views.MiniWidget.Current; var el = (FrameworkElement)bw.Content; var dpi = VisualTreeHelper.GetDpi(w);
                var bmp = new RenderTargetBitmap((int)(el.ActualWidth * 2), (int)(el.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32); bmp.Render(el);
                // Windows mirrors a right-to-left window as a whole, which the picture misses.
                BitmapSource pic = bw.FlowDirection == FlowDirection.RightToLeft ? new TransformedBitmap(bmp, new ScaleTransform(-1, 1)) : (BitmapSource)bmp;
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(pic));
                using (var f = File.Create(Path.Combine(dir, name + ".png"))) enc.Save(f);
                P.WidgetMore = more; bw.Close(); L("saved " + name);
            }
            async Task Step(string name, Func<Task> a)

            {
                var t0 = DateTime.Now;
                try { await a(); L($"{name} ok in {(DateTime.Now - t0).TotalSeconds:0.0}s"); }
                catch (Exception e) { L($"{name} FAILED: {e}"); }
            }
            try
            {
                w.Width = 1320; w.Height = 860;
                if (promo) { await Promo(w, Snap, Pop, Bar); L("promo done"); App.Quit(); return; }
                for (int i = 0; i < 60 && !w.Smart.Checked; i++) await Task.Delay(250); await Snap("01_smart_idle");
                await Step("smart scan", () => w.Smart.ScanAsync()); w.Show(w.Smart); await Snap("02_smart_results");
                w.Show(w.Cleanup); await Snap("03_cleanup_results"); w.Cleanup.ShowByApp(true); await Snap("33_cleanup_apps"); w.Cleanup.ShowByApp(false);
                L($"cleanup total {Fmt.Bytes(w.Cleanup.Total)} in {w.Cleanup.Groups.Count} groups: " + string.Join(", ", w.Cleanup.Groups.ConvertAll(g => $"{g.Kind}={Fmt.Bytes(g.Total)}/{g.Items.Count}")));
                w.Show(w.Protection); await Snap("04_protection_results");
                L($"threats {w.Protection.Threats.Count}: " + string.Join(" | ", w.Protection.Threats.ConvertAll(t => t.Title + " — " + t.Reason)));
                L($"privacy groups {w.Protection.Privacy.Count}; defender on={w.Protection.Defender.AntivirusOn} rt={w.Protection.Defender.RealTimeOn}");
                w.Show(w.Performance); await Snap("05_performance_results");
                L($"startup items {w.Performance.StartupItems.Count}, heavy {w.Performance.HeavyApps.Count}");
                w.Show(w.Apps); await Snap("06_apps_results");
                L($"apps desktop {w.Apps.Desktop.Count}, store {w.Apps.Store.Count}, empty dirs {w.Apps.EmptyDirs.Count}");
                for (int i = 0; i < 240 && w.Apps.Updates == null; i++) await Task.Delay(500);
                L($"updates {(w.Apps.Updates == null ? "timeout" : w.Apps.Updates.Count.ToString())}: " + (w.Apps.Updates == null ? "" : string.Join(", ", w.Apps.Updates.ConvertAll(u => $"{u.Id} {u.Version}->{u.Available}"))));
                w.Show(w.Clutter); await Snap("07_clutter_results");
                L($"clutter large {w.Clutter.Large.Count}, installers {w.Clutter.Installers.Count}");
                w.Show(w.Lens); await Snap("08_lens_idle");
                w.Show(w.Settings); w.ShowSettings("autopilot"); await Snap("09_settings_autopilot");
                w.ShowSettings("history"); await Snap("10_settings_history");
                w.Review("Clean " + Fmt.Bytes(w.Cleanup.Selected) + "?", w.Cleanup.Plan(false), "Clean", w.Cleanup.Info.Colors, () => { }, "Junk is deleted right away, so the space is yours at once. Afterwards you can see a list of everything that was removed."); await Snap("34_review"); w.CloseOverlay();
                w.Smart.AskRun(); await Snap("35_review_run"); w.CloseOverlay(); Views.Feedback.Open(w, true); await Snap("36_feedback", 2500); w.CloseOverlay();
                w.ShowSettings("control"); await Snap("37_control"); ScrollTo(w, 560); await Snap("38_control2"); ScrollTo(w, 1150); await Snap("39_control3"); ScrollTo(w, 9999); await Snap("40_control4"); w.ShowSettings("cleanup"); await Snap("41_settings_cleanup");
                w.ShowSettings("notify"); await Snap("31_settings_notify"); w.ShowSettings("general"); await Snap("32_settings_general");
                await Step("widget", () => Bar("widget")); await Step("widget more", () => Bar("widget_more"));
                foreach (var k in Models.Notifier.Kinds) await Step("popup " + k.Id, () => Pop(k.Id));
                w.Show(w.About); await Snap("11_about");
                w.Show(w.Smart); w.OpenPalette(); await Snap("12_palette");
                w.CloseOverlay();
                foreach (var v in new ModuleView[] { w.Cleanup, w.Protection, w.Performance, w.Apps, w.Clutter }) { v.Phase = Phase.Idle; v.Render(); }
                w.Show(w.Cleanup); await Snap("13_cleanup_idle");
                w.Show(w.Protection); await Snap("14_protection_idle");
                w.Show(w.Protection); w.Protection.ShowTab("security"); await Snap("15_security", 9000);
                L("security: " + string.Join(" | ", w.Protection.Sec.ConvertAll(s => $"{s.Id}={(s.Ok ? "ok" : s.Tip ? "tip" : "BAD")}")));
                w.Show(w.Performance); w.Performance.ShowTab("power"); await Snap("16_turbo", 7000);
                w.Show(w.Toolbox); await Snap("17_toolbox");
                L($"repair: reg {w.Toolbox.Reg.Count} ({string.Join(", ", w.Toolbox.Reg.ConvertAll(r => r.Category + ":" + r.Title))}), links {w.Toolbox.Links.Count} ({string.Join(", ", w.Toolbox.Links.ConvertAll(l => l.Name + "->" + l.Target))})");
                w.Toolbox.Open("repair"); await Snap("18_repair", 1500);
                w.Toolbox.Open("system"); await Snap("19_system", 6000);
                w.Toolbox.Open("dns"); await Snap("20_dns", 7000);
                w.Toolbox.Open("winfix"); await Snap("21_winfix");
                w.Toolbox.Open("rescue"); await Snap("22_rescue", 1500);
                async Task Ready(Func<bool> ok) { for (int i = 0; i < 60 && !ok(); i++) await Task.Delay(250); }
                w.Toolbox.Open("crash"); await Ready(() => w.Toolbox.Crashes != null); await Snap("23_crash");
                L($"crashes {w.Toolbox.Crashes?.Count}: " + string.Join(" | ", w.Toolbox.Crashes?.ConvertAll(c => $"{c.Title} x{c.Times.Count}") ?? new System.Collections.Generic.List<string>()));
                w.Toolbox.Open("timeline"); await Ready(() => w.Toolbox.Crashes != null); await Snap("24_timeline");
                L($"timeline items {w.Toolbox.Events?.Count}");
                w.Toolbox.Open("monitor"); await Snap("25_monitor", 9000);
                w.Toolbox.Open("sleep"); await Snap("26_sleep", 3500);
                w.Toolbox.Open("proof"); await Snap("27_proof");
                w.Show(w.Performance); w.Performance.ShowTab("startup"); await Ready(() => w.Performance.Phase == Phase.Results); await Snap("28_startup");
                w.Performance.ShowTab("startup", "services"); await Snap("29_services"); w.Performance.ShowTab("startup", "tasks"); await Snap("30_tasks");
                L($"services {w.Performance.ServiceItems.Count}, tasks {w.Performance.TaskItems.Count}");

            }
            catch (Exception e) { L("FATAL " + e); }
            if (Core.L.Missing != null) File.WriteAllLines(Path.Combine(dir, "missing.txt"), Core.L.Missing);
            App.Quit();
        }

        /// <summary>"--promo &lt;folder&gt;": the README pictures. Crashes, events, apps and folders are made-up samples, so nobody's PC ends up online.</summary>
        static void ScrollTo(DependencyObject root, double y)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                if (c is System.Windows.Controls.ScrollViewer s && s.IsVisible && s.ScrollableHeight > 0) { s.ScrollToVerticalOffset(y); return; }
                ScrollTo(c, y);
            }
        }
        static async Task Promo(MainWindow w, Func<string, int, Task> snap, Func<string, Task> pop, Func<string, Task> bar)
        {
            var now = DateTime.Now;
            Advisor.Sample = new List<Advice>
            {
                new Advice { Id = "crash:demo", Glyph = "\uEBE8", Title = "Windows crashed with a blue screen", Why = "2 times in 60 days, last 3 d ago. Crash Doctor explains why.", Button = "Explain", Go = "crash", Points = 10, Serious = true, When = now.AddDays(-3) },
                new Advice { Id = "startup", Glyph = "\uE7E8", Title = "12 apps start with Windows", Why = "Turning off the ones you don't need can make signing in faster.", Button = "Choose", Go = "startup", Points = 5 },
                new Advice { Id = "bin", Glyph = "\uE74D", Title = "6.4 GB in the Recycle Bin", Why = "Deleted files still take up space until you empty it.", Button = "Review", Go = "cleanup", Points = 3 },
            };
            await w.Smart.ScanAsync();
            FileItem C(string app, string what, int mb) => new FileItem(@"C:\Sample\" + app + @"\" + what, mb * 1000000L) { Tag = new JunkSource { Label = app, What = what } };
            JunkGroup Sample(JunkKind k, params FileItem[] items) { w.Cleanup.Groups.RemoveAll(g => g.Kind == k); var n = new JunkGroup { Kind = k, Items = items.ToList() }; w.Cleanup.Groups.Add(n); return n; }
            foreach (var g in w.Cleanup.Groups) g.Skipped = "";
            Sample(JunkKind.Browser, C("Google Chrome", AppCaches.Pages, 412), C("Google Chrome", AppCaches.Code, 96), C("Google Chrome", AppCaches.Gpu, 38), C("Microsoft Edge", AppCaches.Pages, 188), C("Microsoft Edge", AppCaches.Code, 41));
            Sample(JunkKind.AppCache, C("Adobe Creative Cloud", AppCaches.Pages, 164), C("Adobe Creative Cloud", AppCaches.Code, 72), C("Figma", AppCaches.Code, 152), C("Figma", AppCaches.Pages, 94), C("Figma", AppCaches.Gpu, 8),
                C("Spotify", AppCaches.Pages, 133), C("Spotify", AppCaches.Gpu, 12)).Open.Add(new OpenApp { Label = "Discord", Size = 162000000 });
            w.Cleanup.Groups.Sort((a, b) => a.Kind.CompareTo(b.Kind));
            DiskTemps.Sample = new List<DiskTemp> { new DiskTemp { Name = "Samsung SSD 990 PRO 2TB", Temp = 34, Warn = 82 }, new DiskTemp { Name = "WD Blue 4TB", Temp = 31, Warn = 60 } };
            w.Cleanup.Render();
            w.Show(w.Smart); w.Smart.Render(); await snap("results", 1200);
            w.Smart.AskRun(); await snap("review", 900); w.CloseOverlay();
            w.Smart.Phase = Phase.Idle; w.Smart.Render(); await snap("home", 1200);
            w.Show(w.Cleanup); await snap("cleanup", 900);
            w.Cleanup.ShowByApp(true); await snap("appcaches", 900); w.Cleanup.ShowByApp(false);
            var known = new[] { "Google Chrome", "Discord", "Steam", "Figma", "Telegram", "Git", "Adobe Acrobat", "Adobe Creative Cloud", "Microsoft Edge", "PowerToys", "NVIDIA App", "Epic Games Launcher", "EA app", "Visual Studio Code", "GitHub CLI" };
            w.Apps.Desktop = w.Apps.Desktop.Where(a => known.Any(k => a.Name.StartsWith(k, StringComparison.OrdinalIgnoreCase))).GroupBy(a => a.Name).Select(g => g.First()).ToList();
            w.Apps.Store.Clear(); w.Apps.EmptyDirs.Clear(); w.Apps.Render(); w.Show(w.Apps); await snap("apps", 1500);

            LensNode D(string n, double gb, params LensNode[] kids) => new LensNode { Name = n, Path = @"C:\" + n, IsDir = true, Size = (long)(gb * 1e9), FileCount = (int)(gb * 310), Children = kids.ToList() };
            w.Lens.ShowMap(D("This PC", 402, D("Games", 148), D("Videos", 74), D("Photos", 52), D("Program Files", 38), D("Windows", 29), D("Projects", 21), D("Downloads", 16), D("AppData", 11), D("Music", 7), D("Documents", 4), D("Desktop", 2)));
            w.Show(w.Lens); await snap("lens", 1200);

            var (_, bsod, fix) = ("", "The graphics card stopped responding and couldn't recover.", "Update or reinstall the graphics driver, remove any GPU overclock and check for overheating.");
            w.Show(w.Toolbox); w.Toolbox.Open("crash"); for (int i = 0; i < 80 && w.Toolbox.Crashes == null; i++) await Task.Delay(250);
            w.Toolbox.Crashes = new List<CrashItem>
            {
                new CrashItem { Kind = CrashKind.BlueScreen, Title = "Blue screen", What = bsod, Next = fix, Code = "VIDEO_TDR_FAILURE", Times = { now.AddDays(-3), now.AddDays(-11) } },
                new CrashItem { Kind = CrashKind.App, Title = "Photo Editor crashed", What = "It tried to use memory it wasn't allowed to: usually a bug in the app or one of its add-ons.", Next = "Update the app. If it keeps crashing, uninstall it and install it again.", Times = { now.AddDays(-5) } },
            };
            w.Toolbox.Events = new List<TimelineItem>(); // the real ones would name this PC's apps
            w.Toolbox.Render(); await snap("crash", 900);
            TimelineItem E(double hours, EventKind k, string t, string d = "") => new TimelineItem { When = now.AddHours(-hours), Kind = k, Title = t, Detail = d };
            w.Toolbox.Open("timeline"); await Task.Delay(400); for (int i = 0; i < 80 && w.Toolbox.Crashes == null; i++) await Task.Delay(250);
            w.Toolbox.Events = new List<TimelineItem>
            {
                E(1, EventKind.SuperPC, "Super PC: Junk cleanup", "5.2 GB"), E(3, EventKind.Update, "2026-12 Security Update"), E(26, EventKind.Installed, "Figma", "Installed or updated"),
                E(72, EventKind.Crash, "Blue screen", "VIDEO_TDR_FAILURE"), E(74, EventKind.Driver, "NVIDIA graphics driver", "Installed or updated"), E(98, EventKind.Removed, "Old Toolbar", "Removed"), E(120, EventKind.Crash, "Photo Editor crashed"),
            };
            w.Toolbox.Render(); await snap("timeline", 900);
            w.Toolbox.Open("monitor"); await snap("monitor", 12000);
            w.Toolbox.Open(null); await snap("toolbox", 900);
            w.Show(w.Performance); w.Performance.ShowTab("power"); await Task.Delay(5500);
            w.Performance._bg = new[] { "Microsoft Teams", "Discord", "Steam", "Spotify", "OneDrive" }.Select(n => new BgApp { Process = n, Name = n }).ToList(); w.Performance.Render(); await snap("turbo", 500);
            w.ShowSettings("control"); await snap("control", 900);
            w.ShowSettings("notify"); await snap("notifications", 900);
            w.Show(w.About); await snap("about", 900);
            w.Show(w.Smart); w.OpenPalette(); await snap("palette", 900); w.CloseOverlay();
            await bar("widget"); await bar("widget_more");
            foreach (var k in Notifier.Kinds) await pop(k.Id);
        }
    }
}
