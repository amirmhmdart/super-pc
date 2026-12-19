using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using SuperPC.Core;
using SuperPC.UI;

namespace SuperPC
{
    public partial class App : Application
    {
        public static bool Quitting;
        static Models.Notice Headless;
        public static Tray Tray;
        static Mutex _single;
        static EventWaitHandle _show;
        const string ShowEvent = @"Local\SuperPC.Show";

        [STAThread]
        public static int Start(string[] args)
        {
            // Elevated helper: no UI at all.
            if (args.Length > 0 && args[0] == Elevated.Flag) return Elevated.Main(args);

            // Autopilot (scheduled): headless run + a notification.
            if (args.Length > 0 && args[0] == "--autopilot")
            {
                var notes = Autopilot.RunOnce();
                if (notes.Count > 0 && Prefs.Shared.NotifyOn && Models.Notifier.GoodMoment())
                {
                    Headless = new Models.Notice { Kind = "stats", Title = "Autopilot checked your PC", Text = string.Join(" ", notes.Take(2)), Button = "Open Super PC", Go = "home" };
                    var mini = new App(); mini.InitializeComponent(); mini.Run();
                }

                return 0;
            }

            _single = new Mutex(true, @"Local\SuperPC.SingleInstance", out bool first);
            if (!first) { BringOtherToFront(); return 0; }
            _show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEvent);

            var app = new App();
            app.InitializeComponent();
            app.DispatcherUnhandledException += (s, e) =>
            {
                try { System.IO.File.AppendAllText(System.IO.Path.Combine(Prefs.Dir, "errors.log"), $"{DateTime.Now:s} {e.Exception}\r\n"); } catch { }
                e.Handled = true;
            };
            TaskScheduler.UnobservedTaskException += (s, e) => e.SetObserved();
            return app.Run();
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            L.Use(Prefs.Shared.Language);
            if (Headless != null) // Autopilot: one pop-up, no main window
            {
                Views.Popup.Open(Headless, n => System.Diagnostics.Process.Start(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName));
                Views.Popup.Current.Closed += (s, a) => Shutdown();
                return;
            }

            System.IO.Directory.CreateDirectory(Prefs.Dir);
            var w = new MainWindow();
            MainWindow = w;
            Tray = new Tray(w);
            if (!e.Args.Contains("--minimized")) w.Show();
            // A second launch (Start menu, desktop) signals us to come forward, even when hidden in the tray.
            if (_show != null)
                new Thread(() => { while (_show.WaitOne()) Dispatcher.BeginInvoke(new Action(() => Tray?.Open())); }) { IsBackground = true }.Start();
            Prefs.Shared.SampleDisk();
            // Smart RAM + Auto boost (both opt-in) run on a light timer for as long as Super PC is running.
            var care = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            care.Tick += (s, a) => { Models.BgCare.Tick(); Task.Run(() => Models.Sleeper.Sweep()); };
            care.Start();
            Models.Sleeper.Start();
            Exit += (s, a) => Models.Sleeper.WakeAll();
            SessionEnding += (s, a) => Models.Sleeper.WakeAll();
            int li = Array.IndexOf(e.Args, "--lang"); // for the screen check: shows a language without saving it
            if (li >= 0 && li + 1 < e.Args.Length) { L.Use(e.Args[li + 1]); L.Missing = new System.Collections.Generic.HashSet<string>(); w.Retranslate(); }
            int si = Array.IndexOf(e.Args, "--shots");
            if (si >= 0 && si + 1 < e.Args.Length) { w.Show(); _ = Shots.Run(w, e.Args[si + 1]); return; }
            int pi = Array.IndexOf(e.Args, "--promo");
            if (pi >= 0 && pi + 1 < e.Args.Length) { w.Show(); _ = Shots.Run(w, e.Args[pi + 1], promo: true); return; }
            foreach (var t in Models.Perf.Tasks) t.Selected = Models.Choices.On("task:" + t.Id); // ticks from last time
            if (Prefs.Shared.Widget) Views.MiniWidget.Open();
            _ = CheckUpdates(w);
            var news = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            news.Tick += async (s, a) =>
            {
                var n = await Models.Notifier.Next(w.UpdateAvailable, w.UpdateUrl);
                if (n == null || w.IsActive || Views.Popup.Current != null) return;
                Models.Notifier.Shown(n); Views.Popup.Open(n, Follow);
            };
            news.Start();
        }

        /// <summary>A pop-up's button: bring Super PC forward on the right page.</summary>
        public static void Follow(Models.Notice n)
        {
            if (n.Url != null) { Fs.OpenUrl(n.Url); return; }
            if (!(Current.MainWindow is MainWindow w)) return;
            Tray?.Open(); w.Show(w.Smart);
            if (n.Go == "scan") _ = w.Smart.ScanAsync(); else w.Smart.Follow(n.Go);
        }

        public static void ApplyLanguage()
        {
            L.Use(Prefs.Shared.Language);
            (Current.MainWindow as MainWindow)?.Retranslate();
            Tray?.Build();
        }


        static async Task CheckUpdates(MainWindow w)
        {
            await Task.Delay(4000);
            var (ver, url) = await Updater.CheckAsync();
            if (ver != null) { w.UpdateAvailable = ver; w.UpdateUrl = url; w.RefreshSidebar(); }
        }

        public static void Quit()
        {
            Quitting = true;
            Tray?.Dispose();
            Current.Shutdown();
        }

        static void BringOtherToFront()
        {
            try { using (var ev = EventWaitHandle.OpenExisting(ShowEvent)) ev.Set(); return; } catch { }
            foreach (var p in System.Diagnostics.Process.GetProcessesByName(System.Diagnostics.Process.GetCurrentProcess().ProcessName))
            {
                try
                {
                    if (p.Id == System.Diagnostics.Process.GetCurrentProcess().Id || p.MainWindowHandle == IntPtr.Zero) continue;
                    Native.ShowWindow(p.MainWindowHandle, 9);
                    Native.SetForegroundWindow(p.MainWindowHandle);
                }
                catch { }
            }
        }
    }

    /// <summary>Notification-area icon: quick actions, and the way back when "keep running in the tray" is on.</summary>
    public sealed class Tray : IDisposable
    {
        readonly System.Windows.Forms.NotifyIcon _icon;
        readonly MainWindow _w;

        public Tray(MainWindow w)
        {
            _w = w;
            _icon = new System.Windows.Forms.NotifyIcon { Text = "Super PC", Icon = AppIcon(), Visible = true };
            Build();
            _icon.DoubleClick += (s, e) => ShowWindow();
        }

        /// <summary>The right-click menu, in the current language.</summary>
        public void Build()
        {
            var w = _w; var m = new System.Windows.Forms.ContextMenuStrip { RightToLeft = L.Arabic ? System.Windows.Forms.RightToLeft.Yes : System.Windows.Forms.RightToLeft.No };
            m.Items.Add(L.Plain("Open Super PC"), null, (s, e) => ShowWindow());
            m.Items.Add(L.Plain("Smart Care scan"), null, (s, e) => { ShowWindow(); w.Show(w.Smart); _ = w.Smart.ScanAsync(); });
            m.Items.Add(L.Plain("Show or hide widget"), null, (s, e) => Views.MiniWidget.Set(!Prefs.Shared.Widget));
            m.Items.Add(L.Plain("Free up memory"), null, async (s, e) => { var b = await Task.Run(() => Models.Perf.FreeRam()); Balloon("Memory freed", $"Freed {Fmt.Bytes(b)}."); });
            m.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            m.Items.Add(L.Plain("Quit"), null, (s, e) => App.Quit());
            _icon.ContextMenuStrip = m;
        }

        static System.Drawing.Icon AppIcon()
        {
            try
            {
                var s = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))?.Stream;
                if (s != null) return new System.Drawing.Icon(s);
            }
            catch { }
            return System.Drawing.SystemIcons.Application;
        }

        public void Open() => ShowWindow();

        void ShowWindow()
        {
            _w.Show();
            if (_w.WindowState == WindowState.Minimized) _w.WindowState = WindowState.Normal;
            _w.Activate();
        }

        bool _hinted;
        public void ShowHint()
        {
            if (_hinted) return; _hinted = true;
            Balloon("Super PC is still running", "It's in the notification area. Right-click the icon to quit.");
        }

        void Balloon(string title, string text) { _icon.BalloonTipTitle = L.Plain(title); _icon.BalloonTipText = L.Plain(text); _icon.ShowBalloonTip(4000); }

        public void Dispose() { _icon.Visible = false; _icon.Dispose(); }
    }
}

namespace SuperPC
{
    public static class Program
    {
        [System.STAThread]
        public static int Main(string[] args) => App.Start(args);
    }
}
