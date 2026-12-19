using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using SuperPC.Core;
using SuperPC.Models;
using SuperPC.UI;
using static SuperPC.UI.K;

namespace SuperPC.Views
{
    /// <summary>The small glass card near the clock. It never takes the keyboard, waits while the mouse is on it, and leaves by itself.</summary>
    public sealed class Popup : Window
    {
        public static Popup Current;
        const double Edge = 26; // room for the shadow
        readonly System.Windows.Threading.DispatcherTimer _life = new System.Windows.Threading.DispatcherTimer();
        readonly TranslateTransform _slide = new TranslateTransform();
        readonly Grid _card = new Grid();
        bool _leaving;

        /// <summary>go runs when the main button is pressed.</summary>
        public static void Open(Notice n, Action<Notice> go)
        {
            Current?.Close();
            Current = new Popup(n, go);
            Current.Show();
        }

        Popup(Notice n, Action<Notice> go)
        {
            Title = "Super PC notification"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Height; Width = 404 + Edge * 2; FontFamily = K.Font; Foreground = Brushes.White; UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            var kind = Notifier.Kind(n.Kind);

            // The same deep violet glass as the main window, with a pool of the subject's colour behind the icon.
            var back = new Border { CornerRadius = new CornerRadius(28), Background = new LinearGradientBrush(Color.FromArgb(0xF7, 0x17, 0x12, 0x2A), Color.FromArgb(0xF7, 0x0B, 0x09, 0x14), 70),
                                    Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 8, Direction = 270, Opacity = 0.55, Color = Colors.Black } };
            var pool = new Grid { IsHitTestVisible = false };
            pool.Children.Add(new Ellipse { Width = 320, Height = 260, Fill = Radial(kind.Colors[0], 0.42), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-130, -130, 0, 0) });
            pool.Children.Add(new Ellipse { Width = 280, Height = 210, Fill = Radial(kind.Colors[1], 0.2), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -120, -120) });
            pool.SizeChanged += (s, e) => pool.Clip = new RectangleGeometry(new Rect(0, 0, pool.ActualWidth, pool.ActualHeight), 28, 28);
            var rim = new Border { CornerRadius = new CornerRadius(28), BorderThickness = new Thickness(1), BorderBrush = (Brush)Application.Current.Resources["GlassStroke"], Background = (Brush)Application.Current.Resources["GlassFill"] };
            rim.Child = Body(n, kind, go);
            _card.Children.Add(back); _card.Children.Add(pool); _card.Children.Add(rim);
            _card.Margin = new Thickness(Edge); _card.RenderTransform = _slide; _card.FlowDirection = L.Flow;
            Content = _card;

            SourceInitialized += (s, e) =>
            {
                // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW: a click works, but the app you're typing in keeps the keyboard.
                var h = new WindowInteropHelper(this).Handle; SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000000 | 0x80);
            };
            Loaded += (s, e) => { Place(); Enter(); };
            SizeChanged += (s, e) => Place();
            Closed += (s, e) => { _life.Stop(); if (Current == this) Current = null; };
            int secs = Prefs.Shared.NotifySeconds;
            if (secs > 0)
            {
                _life.Interval = TimeSpan.FromSeconds(secs); _life.Tick += (s, e) => Leave(); _life.Start();
                MouseEnter += (s, e) => _life.Stop(); MouseLeave += (s, e) => { if (!_leaving) _life.Start(); };
            }
        }

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

        UIElement Body(Notice n, NoticeKind kind, Action<Notice> go)
        {
            var head = Cols("auto", "*", "auto");
            head.Add(H(8, ArtImage("logo_a", 20), T("Super PC", 12.5, FontWeights.SemiBold, 0.75).VCenter(), n.Example ? Pill("Example", Lilac, 9.5) : null).VCenter().Col(0), IconButton("\uE711", Leave, "Close", 28).Col(2));
            var body = new StackPanel(); body.Children.Add(head);

            var text = V(3, T(n.Title, 16.5, FontWeights.Bold, wrap: TextWrapping.Wrap), T(n.Text, 13.5, opacity: 0.72, wrap: TextWrapping.Wrap));
            if (n.Stats)
            {
                var colors = n.Score >= 75 ? new[] { Mint, Teal } : n.Score >= 55 ? new[] { Amber, Coral } : new[] { Rose, Pink };
                var row = Cols("auto", "*");
                row.Add(Ring(n.Score / 100.0, colors, 68, 7, T(n.Score.ToString(), 21, FontWeights.Bold).Center().VCenter()).Col(0), text.VCenter().M(16, 0, 0, 0).Col(1));
                body.Children.Add(row.M(0, 12, 0, 0));
                Border Small(string label, string value, double v, string[] c) => new Border { CornerRadius = new CornerRadius(16), Background = W(0.07), Padding = new Thickness(12, 9, 12, 12), Child = V(7, V(0, T(label, 12, opacity: 0.62), T(value, 13.5, FontWeights.SemiBold)), Bar(v, c, 4)) };
                var three = Cols("1.3*", "8", "*", "8", "*");
                three.Add(Small("Disk", Fmt.Bytes(n.DiskFree) + " free", n.DiskUsed, new[] { Aqua, Sky }).Col(0), Small("Memory", n.Mem + "%", n.Mem / 100.0, new[] { Violet, Pink }).Col(2), Small("CPU", n.Cpu + "%", n.Cpu / 100.0, new[] { Amber, Coral }).Col(4));
                body.Children.Add(three.M(0, 14, 4, 0));
            }
            else
            {
                var row = Cols("auto", "*");
                row.Add(Tile(kind.Glyph, kind.Colors, 48).Let(t => { t.VerticalAlignment = VerticalAlignment.Top; return t; }).Col(0), text.VCenter().M(14, 0, 0, 0).Col(1));
                body.Children.Add(row.M(0, 12, 0, 0));
            }

            var bar = Cols("auto", "auto", "*", "auto");
            var main = Primary(n.Button, kind.Colors, () => { Leave(); go?.Invoke(n); }); main.Padding = new Thickness(18, 8, 18, 9); main.MinWidth = 0;
            var later = Ghost("Tomorrow", () => { Notifier.Shown(n, 20, false); Leave(); }, null, 13).Tip("Remind me tomorrow");
            var mute = IconButton("\uE7ED", () => { if (!n.Example) Notifier.Choose(n.Kind, false); Leave(); }, "Don't show this kind again", 32);
            bar.Add(main.Col(0), later.M(8, 0, 0, 0).Col(1), mute.Col(3));
            body.Children.Add(bar.M(0, 16, 0, 0));
            return body.M(18, 14, 14, 16);
        }

        /// <summary>The corner next to the clock: right, or left where Windows itself runs right to left.</summary>
        void Place()
        {
            var a = SystemParameters.WorkArea; bool left = System.Globalization.CultureInfo.InstalledUICulture.TextInfo.IsRightToLeft;
            Left = left ? a.Left + 14 - Edge : a.Right - Width - 14 + Edge; Top = a.Bottom - ActualHeight - 14 + Edge;
        }

        void Enter()
        {
            if (Prefs.Shared.ReduceMotion) return;
            _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(60, 0, TimeSpan.FromMilliseconds(520)) { EasingFunction = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut } });
            _card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        }

        void Leave()
        {
            if (_leaving) return; _leaving = true; _life.Stop();
            if (Prefs.Shared.ReduceMotion) { Close(); return; }
            _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 40, TimeSpan.FromMilliseconds(240)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(220)); fade.Completed += (s, e) => Close();
            _card.BeginAnimation(OpacityProperty, fade);
        }
    }
}
