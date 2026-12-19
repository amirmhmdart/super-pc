using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using SuperPC.Core;
using SuperPC.Models;
using SuperPC.Views;
using static SuperPC.UI.K;

namespace SuperPC.UI
{
    public sealed class MainWindow : Window
    {
        public readonly SmartCareView Smart;
        public readonly CleanupView Cleanup;
        public readonly ProtectionView Protection;
        public readonly PerformanceView Performance;
        public readonly AppsView Apps;
        public readonly ClutterView Clutter;
        public readonly LensView Lens;
        public readonly ToolboxView Toolbox;
        public readonly SettingsView Settings;
        public readonly AboutView About;

        readonly Grid _root = new Grid();
        readonly Grid _content = new Grid();
        readonly Border _sidebar = new Border();
        readonly Grid _overlay = new Grid { Visibility = Visibility.Collapsed };
        readonly Ellipse[] _blobs = new Ellipse[3];
        readonly DispatcherTimer _stats = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        ModuleView _current;
        (long total, long free) _disk; (ulong total, ulong used, int pct) _mem; int _cpu;
        public string UpdateAvailable; public string UpdateUrl;

        public ModuleView Current => _current;

        public MainWindow()
        {
            Title = "Super PC";
            Width = 1240; Height = 820; MinWidth = 1060; MinHeight = 700;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Glassy = Native.HasBackdrop && Native.TransparencyOn && !Prefs.Shared.SolidBackground;
            Background = Brushes.Transparent;
            FontFamily = Font;
            Foreground = Brushes.White;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 44, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            try { Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/app.ico")); } catch { }

            Smart = new SmartCareView(); Cleanup = new CleanupView(); Protection = new ProtectionView(); Performance = new PerformanceView();
            Apps = new AppsView(); Clutter = new ClutterView(); Lens = new LensView(); Toolbox = new ToolboxView(); Settings = new SettingsView(); About = new AboutView();

            BuildBackground();
            var layout = Cols("300", "*");
            _sidebar.Margin = new Thickness(Gap, Gap, 0, Gap);
            layout.Add(_sidebar.Col(0), _content.Col(1).M(34, 44, 30, 22));
            _root.Children.Add(layout);
            _root.Children.Add(_caption = (FrameworkElement)CaptionButtons()); _root.FlowDirection = L.Flow;
            _root.Children.Add(_overlay);
            _edge = new Border { BorderThickness = new Thickness(1), BorderBrush = new LinearGradientBrush(Color.FromArgb(0x4A, 255, 255, 255), Color.FromArgb(0x1C, 255, 255, 255), 90), IsHitTestVisible = false };
            _root.Children.Add(_edge);
            _root.SizeChanged += (s, e) => ShapeCorners();
            Content = _root;

            SourceInitialized += (s, e) => DarkChrome();
            Activated += (s, e) => { Motion.SetPaused(Prefs.Shared.ReduceMotion); AnimateBlobs(!Prefs.Shared.ReduceMotion); _stats.Start(); Tick(); };
            Deactivated += (s, e) => { Motion.SetPaused(true); AnimateBlobs(false); };
            StateChanged += (s, e) => { if (WindowState == WindowState.Minimized) _stats.Stop(); else _stats.Start(); };
            _stats.Tick += (s, e) => Tick();
            PreviewKeyDown += OnKey;
            Closing += OnClosing;
            Closed += (s, e) => _glass?.Dispose();
            Closed += (s, e) => App.Quit();
            Prefs.Changed += () => Dispatcher.BeginInvoke(new Action(RefreshSidebar));

            Tick();
            Show(Smart);
        }

        FrameworkElement _caption;

        /// <summary>Redraws everything after the language changed. Scan results stay.</summary>
        public void Retranslate()
        {
            CloseOverlay();
            _root.FlowDirection = L.Flow;
            int at = _root.Children.IndexOf(_caption); _root.Children.RemoveAt(at); _root.Children.Insert(at, _caption = (FrameworkElement)CaptionButtons());
            foreach (var v in new ModuleView[] { Smart, Cleanup, Protection, Performance, Apps, Clutter, Lens, Toolbox, Settings, About }) if (v.Content != null) v.Render();
            RefreshSidebar();
            if (Prefs.Shared.Widget) MiniWidget.Reopen();
        }

        void DarkChrome()

        {
            var h = new WindowInteropHelper(this).Handle;
            int on = 1; Native.DwmSetWindowAttribute(h, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, 4);
            Native.UsePixelAlpha(h);
            var src = HwndSource.FromHwnd(h);
            if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
            if (!Glassy) return;
            _glass = GlassBackdrop.Create(h, () => Radius * VisualTreeHelper.GetDpi(this).DpiScaleX);
            if (_glass == null) _tint.Fill = B("#07060D");
        }

        /// <summary>One radius for the whole window. Panels inside use Radius - Gap, so their corners run parallel to the window's.</summary>
        const double Radius = 36, Gap = 10;
        GlassBackdrop _glass; Border _edge; readonly Rectangle _tint = new Rectangle();

        void ShapeCorners()
        {
            double r = WindowState == WindowState.Maximized ? 0 : Radius;
            _root.Clip = new RectangleGeometry(new Rect(0, 0, _root.ActualWidth, _root.ActualHeight), r, r);
            _edge.CornerRadius = new CornerRadius(r); _edge.Visibility = r == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        public readonly bool Glassy;

        void OnClosing(object s, System.ComponentModel.CancelEventArgs e)
        {
            if ((Prefs.Shared.CloseToTray || Prefs.Shared.Widget) && !App.Quitting) { e.Cancel = true; Hide(); App.Tray?.ShowHint(); }
        }

        // ---------------- background ----------------
        void BuildBackground()
        {
            var bg = new Grid { IsHitTestVisible = false, ClipToBounds = true };
            // Over the Acrylic backdrop: a deep violet-black tint, so the desktop shows through softly like Super Mac's glass.
            bg.Children.Add(_tint);
            _tint.Fill = !Glassy ? (Brush)B("#07060D") : new LinearGradientBrush(Color.FromArgb(0xC8, 0x07, 0x06, 0x0D), Color.FromArgb(0xAC, 0x0E, 0x0A, 0x1E), 60);
            var canvas = new Grid();
            // Like Super Mac's mesh: colour pools at the top, left and right; the corners and the middle stay near-black.
            var pos = new[] { (HorizontalAlignment.Center, VerticalAlignment.Top, 760.0, new Thickness(120, -300, 0, 0)), (HorizontalAlignment.Left, VerticalAlignment.Center, 640.0, new Thickness(-220, 80, 0, 0)), (HorizontalAlignment.Right, VerticalAlignment.Bottom, 620.0, new Thickness(0, 0, -200, -220)) };
            for (int i = 0; i < 3; i++)
            {
                var e = new Ellipse { Width = pos[i].Item3, Height = pos[i].Item3 * 0.75, HorizontalAlignment = pos[i].Item1, VerticalAlignment = pos[i].Item2, Margin = pos[i].Item4, RenderTransform = new TranslateTransform() };
                var brush = new RadialGradientBrush(C(Violet), Color.FromArgb(0, 0x8B, 0x5C, 0xF6));
                e.Fill = brush;
                _blobs[i] = e;
                canvas.Children.Add(e);
            }
            bg.Children.Add(canvas);
            var vignette = new RadialGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(150, 0, 0, 0)) { RadiusX = 0.75, RadiusY = 0.75 };
            bg.Children.Add(new Rectangle { Fill = vignette });
            bg.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Color.FromArgb(10, 255, 255, 255), Colors.Transparent, 90) { EndPoint = new Point(0, 0.5) } });
            _root.Children.Add(bg);
        }

        void SetBackground(string[] colors, bool animate = true)
        {
            var cs = new[] { (colors[0], 0.5), (colors[1], 0.34), (colors[0], 0.26) };
            for (int i = 0; i < 3; i++)
            {
                var b = (RadialGradientBrush)_blobs[i].Fill;
                var c = C(cs[i].Item1); c.A = (byte)(255 * cs[i].Item2);
                // The outer stop is the same colour at zero alpha — fading to "Transparent" (transparent white) would leave a grey haze.
                var edge = c; edge.A = 0;
                for (int s = 0; s < 2; s++)
                {
                    var stop = b.GradientStops[s]; var to = s == 0 ? c : edge;
                    if (animate && !Prefs.Shared.ReduceMotion) stop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(to, TimeSpan.FromMilliseconds(700)));
                    else { stop.BeginAnimation(GradientStop.ColorProperty, null); stop.Color = to; }
                }
            }
        }

        bool _blobsOn;
        void AnimateBlobs(bool on)
        {
            if (on == _blobsOn) return;
            _blobsOn = on;
            for (int i = 0; i < 3; i++)
            {
                var tt = (TranslateTransform)_blobs[i].RenderTransform;
                if (!on) { tt.BeginAnimation(TranslateTransform.XProperty, null); tt.BeginAnimation(TranslateTransform.YProperty, null); continue; }
                double d = 22 + i * 7;
                var ax = new DoubleAnimation(-140 + i * 40, 160 - i * 30, TimeSpan.FromSeconds(d)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
                var ay = new DoubleAnimation(-90, 110, TimeSpan.FromSeconds(d * 0.8)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
                System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(ax, 15); System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(ay, 15);
                tt.BeginAnimation(TranslateTransform.XProperty, ax); tt.BeginAnimation(TranslateTransform.YProperty, ay);
            }
        }

        UIElement CaptionButtons()
        {
            Button Cap(string glyph, Action a, string tip, bool close = false)
            {
                var g = new Grid { Width = 42, Height = 32, Background = Brushes.Transparent };
                var hl = new Border { Background = close ? B("#E81123") : W(0.1), CornerRadius = new CornerRadius(10), Opacity = 0 };
                g.Children.Add(hl); g.Children.Add(Glyph(glyph, 10));
                var b = Plain(g, a, 0);
                b.MouseEnter += (s, e) => hl.Opacity = 1; b.MouseLeave += (s, e) => hl.Opacity = 0;
                WindowChrome.SetIsHitTestVisibleInChrome(b, true);
                b.ToolTip = L.Tr(tip); AutomationName(b, tip);
                return b;
            }
            var p = H(0, Cap("", () => WindowState = WindowState.Minimized, "Minimize"),
                         Cap("", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized, "Maximize"),
                         Cap("", Close, "Close", true));
            p.HorizontalAlignment = HorizontalAlignment.Right; p.VerticalAlignment = VerticalAlignment.Top; p.Margin = new Thickness(0, Gap, Gap + 4, 0);
            return p;
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            _root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            ShapeCorners();
        }

        // ---------------- navigation ----------------
        public void Show(ModuleView v)
        {
            if (v == null) return;
            if (_current != v)
            {
                _current = v;
                _content.Children.Clear();
                _content.Children.Add(v);
                if (v.Content == null) v.Render();
                Motion.FadeIn(v, 8, 260);
                SetBackground(v.Info.Colors);
                v.OnShown();
            }
            RefreshSidebar();
            CloseOverlay();
        }

        public void ShowSettings(string tab) { Settings.Tab = tab; Settings.Render(); Show(Settings); }

        void Tick()
        {
            _disk = Sys.Disk(); _mem = Sys.Memory(); _cpu = Sys.Cpu();
            UpdateStats();
        }

        // ---------------- sidebar ----------------
        StackPanel _statsPanel;

        public void RefreshSidebar()
        {
            var g = Rows("auto", "auto", "auto", "*", "auto", "auto");
            // header
            var head = Cols("auto", "*", "auto");
            var logo = ArtImage("logo_a", 50);
            head.Add(logo.Col(0), V(0, T("Super PC", 19, FontWeights.Bold), T("Care for your PC", 12, opacity: 0.6)).VCenter().M(12, 0, 0, 0).Col(1),
                     IconButton("", OpenPalette, "Search actions (Ctrl+K)").Col(2));
            g.Add(head.Row(0).M(6, 8, 0, 18));
            g.Add(NavItem(ModuleInfo.SmartCare, Smart, true).Row(1));
            var tools = V(2, T("TOOLS", 11, FontWeights.SemiBold, 0.45).M(14, 18, 0, 8));
            var list = new StackPanel();
            list.Children.Add(tools);
            foreach (var (m, v) in new (ModuleInfo, ModuleView)[] { (ModuleInfo.Cleanup, Cleanup), (ModuleInfo.Protection, Protection), (ModuleInfo.Performance, Performance),
                                                                    (ModuleInfo.Applications, Apps), (ModuleInfo.Clutter, Clutter), (ModuleInfo.SpaceLens, Lens), (ModuleInfo.Toolbox, Toolbox) })
                list.Children.Add(NavItem(m, v, false));
            g.Add(list.Row(2));

            var bottom = new StackPanel();
            if (UpdateAvailable != null)
                bottom.Children.Add(Plain(Glass(H(10, Glyph("", 16, Grad(new[] { Mint, Aqua })), V(0, T("Update available", 13, FontWeights.SemiBold), T("Super PC " + UpdateAvailable, 11.5, opacity: 0.6))), 20, 12), () => Fs.OpenUrl(UpdateUrl)).M(0, 0, 0, 10));
            _statsPanel = new StackPanel();
            bottom.Children.Add(Glass(_statsPanel, 22, 14));
            var btns = Cols("*", "10", "*");
            btns.Add(SideButton("", "Settings", () => Show(Settings), Settings).Col(0), SideButton("", "About", () => Show(About), About).Col(2));
            bottom.Children.Add(btns.M(0, 10, 0, 0));
            g.Add(bottom.Row(5));

            _sidebar.Child = g;
            _sidebar.Padding = new Thickness(12, 14, 12, 12);
            _sidebar.CornerRadius = new CornerRadius(Radius - Gap);
            _sidebar.Background = new LinearGradientBrush(Color.FromArgb(0x9A, 0x0B, 0x0A, 0x14), Color.FromArgb(0x80, 0x12, 0x0E, 0x22), 90);
            _sidebar.BorderBrush = (Brush)Application.Current.Resources["GlassStroke"];
            _sidebar.BorderThickness = new Thickness(1);
            WindowChrome.SetIsHitTestVisibleInChrome(_sidebar, true);
            UpdateStats();
        }

        UIElement NavItem(ModuleInfo m, ModuleView v, bool big)
        {
            bool sel = _current == v;
            var row = Cols("auto", "*", "auto");
            row.Add(ArtImage(m.Art, big ? 34 : 30).Col(0), T(m.Title, 15.5, sel ? FontWeights.Bold : FontWeights.Medium, sel ? 1 : 0.85).VCenter().M(12, 0, 0, 0).Col(1));
            var badge = v.Badge;
            if (!string.IsNullOrEmpty(badge)) row.Add(new Capsule { Child = T(badge, 11.5, FontWeights.Bold), Background = W(0.14), CornerRadius = new CornerRadius(0), Padding = new Thickness(9, 2, 9, 3) }.VCenter().Col(2));
            var inner = new Border { Child = row, Padding = new Thickness(10, big ? 10 : 8, 10, big ? 10 : 8), CornerRadius = new CornerRadius(20) };
            if (sel) { inner.Background = Grad(m.Colors, 0.22); inner.BorderBrush = W(0.18); inner.BorderThickness = new Thickness(1); }
            var b = Plain(inner, () => Show(v), 20);
            b.Margin = new Thickness(0, 1, 0, 1);
            AutomationName(b, m.Title);
            return b;
        }

        UIElement SideButton(string glyph, string text, Action a, ModuleView v)
        {
            var inner = new Border { Child = H(8, Glyph(glyph, 14), T(text, 13.5, FontWeights.Medium)).Center(), Padding = new Thickness(0, 9, 0, 9), CornerRadius = new CornerRadius(18), Background = _current == v ? W(0.14) : W(0.06) };
            var b = Plain(inner, a, 18);
            AutomationName(b, text);
            return b;
        }

        void UpdateStats()
        {
            if (_statsPanel == null) return;
            _statsPanel.Children.Clear();
            double dUsed = _disk.total > 0 ? 1 - (double)_disk.free / _disk.total : 0;
            _statsPanel.Children.Add(Stat("", "Disk", Fmt.Bytes(_disk.free) + " free", dUsed, new[] { Aqua, Sky }));
            _statsPanel.Children.Add(Stat("", "Memory", _mem.pct + "%", _mem.pct / 100.0, new[] { Violet, Pink }).M(0, 12, 0, 0));
            _statsPanel.Children.Add(Stat("", "CPU", _cpu + "%", _cpu / 100.0, new[] { Amber, Coral }).M(0, 12, 0, 0));
        }

        FrameworkElement Stat(string glyph, string label, string value, double v, string[] colors)
        {
            var top = Cols("auto", "*", "auto");
            top.Add(Glyph(glyph, 12, Grad(colors)).Col(0), T(label, 13, FontWeights.SemiBold).M(8, 0, 0, 0).Col(1), T(value, 12, opacity: 0.7).Col(2));
            return V(6, top, Bar(v, colors, 4));
        }

        // ---------------- keyboard ----------------
        void OnKey(object s, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (_overlay.Visibility == Visibility.Visible && e.Key == Key.Escape) { CloseOverlay(); e.Handled = true; return; }
            if (!ctrl) return;
            ModuleView target = e.Key switch
            {
                Key.D1 => Smart, Key.D2 => Cleanup, Key.D3 => Protection, Key.D4 => Performance, Key.D5 => Apps, Key.D6 => Clutter, Key.D7 => Lens, Key.D8 => Toolbox,
                Key.OemComma => Settings, _ => null,
            };
            if (target != null) { Show(target); e.Handled = true; }
            else if (e.Key == Key.K) { OpenPalette(); e.Handled = true; }
            else if (e.Key == Key.D9) { ShowSettings("autopilot"); e.Handled = true; }
        }

        // ---------------- overlays ----------------
        public void ShowOverlay(UIElement card)
        {
            _overlay.Children.Clear();
            var dim = new Border { Background = new SolidColorBrush(Color.FromArgb(150, 5, 4, 10)) };
            dim.MouseLeftButtonDown += (s, e) => CloseOverlay();
            _overlay.Children.Add(dim);
            _overlay.Children.Add(card);
            _overlay.Visibility = Visibility.Visible;
            WindowChrome.SetIsHitTestVisibleInChrome(_overlay, true);
            Motion.FadeIn(card, -8, 200);
        }

        public void CloseOverlay() { _overlay.Visibility = Visibility.Collapsed; _overlay.Children.Clear(); }

        /// <summary>An in-app confirmation sheet. Returns via callback.</summary>
        public void Confirm(string title, string message, string ok, string[] colors, Action yes, string cancel = "Cancel", bool danger = false)
        {
            var card = Glass(V(14,
                T(title, 20, FontWeights.Bold, wrap: TextWrapping.Wrap),
                T(message, 14, opacity: 0.75, wrap: TextWrapping.Wrap),
                H(10, Ghost(cancel, CloseOverlay), Primary(ok, danger ? new[] { Rose, Pink } : colors, () => { CloseOverlay(); yes(); })).M(0, 8, 0, 0).Let(p => { p.HorizontalAlignment = HorizontalAlignment.Right; return p; })), 22, 26);
            card.Background = B("#F0141222");
            card.Width = 480; card.HorizontalAlignment = HorizontalAlignment.Center; card.VerticalAlignment = VerticalAlignment.Center;
            ShowOverlay(card);
        }

        /// <summary>Shows exactly what is about to happen and how careful to be. Skipped only if the user asked for that and all of it is safe.</summary>
        public void Review(string title, List<PlanItem> plan, string ok, string[] colors, Action yes, string note = null)
        {
            if (plan.Count == 0) return;
            bool safe = plan.All(p => p.Risk == Risk.Safe), final = plan.Any(p => p.Risk == Risk.Final);
            if (safe && Prefs.Shared.AskFirst == "risky") { yes(); return; }
            var list = new StackPanel();
            foreach (var p in plan.OrderByDescending(p => p.Risk).ThenByDescending(p => p.Size))
            {
                var g = Cols("auto", "*", "auto");
                g.Add(Tile(p.Glyph, p.Colors ?? colors, 32).Let(t => { t.VerticalAlignment = VerticalAlignment.Top; return t; }).Col(0),
                      V(2, H(8, T(p.Title, 14, FontWeights.SemiBold), Screens.RiskPill(p.Risk)), string.IsNullOrEmpty(p.Detail) ? null : T(p.Detail, 12.5, opacity: 0.65, wrap: TextWrapping.Wrap)).M(12, 0, 10, 0).Col(1),
                      p.Size > 0 ? T(Fmt.Bytes(p.Size), 13.5, FontWeights.SemiBold).Col(2) : new TextBlock().Col(2));
                list.Children.Add(g.M(0, 0, 6, 12));
            }
            var scroll = Scroll(list); scroll.MaxHeight = 330;
            UIElement quiet = !safe ? null : H(8, Check(false, on => { Prefs.Shared.AskFirst = on ? "risky" : "always"; Prefs.Shared.Save(); }, colors).Let(c => { AutomationName(c, "Don't ask again when everything is safe"); return c; }), T("Don't ask again when everything is safe", 12.5, opacity: 0.7).VCenter());
            var card = Glass(V(14, T(title, 20, FontWeights.Bold, wrap: TextWrapping.Wrap), scroll, note == null ? null : T(note, 12.5, opacity: 0.6, wrap: TextWrapping.Wrap), quiet,
                H(10, Ghost("Cancel", CloseOverlay), Primary(ok, final ? new[] { Rose, Pink } : colors, () => { CloseOverlay(); yes(); })).M(0, 4, 0, 0).Let(p => { p.HorizontalAlignment = HorizontalAlignment.Right; return p; })), 22, 26);
            card.Background = B("#F6141222"); card.Width = 560; card.HorizontalAlignment = HorizontalAlignment.Center; card.VerticalAlignment = VerticalAlignment.Center;
            ShowOverlay(card);
        }

        public void Info(string title, string message)
        {

            var card = Glass(V(14, T(title, 20, FontWeights.Bold, wrap: TextWrapping.Wrap), T(message, 14, opacity: 0.75, wrap: TextWrapping.Wrap),
                Primary("OK", _current?.Info.Colors ?? new[] { Violet, Pink }, CloseOverlay).Let(b => { b.HorizontalAlignment = HorizontalAlignment.Right; return b; })), 22, 26);
            card.Background = B("#F0141222"); card.Width = 480; card.HorizontalAlignment = HorizontalAlignment.Center; card.VerticalAlignment = VerticalAlignment.Center;
            ShowOverlay(card);
        }

        public void OpenPalette() => Palette.Open(this);
    }
}
