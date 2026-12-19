using System;
using System.Collections.Generic;
using System.Linq;
using SuperPC.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace SuperPC.UI
{
    /// <summary>The Super PC look, as small building blocks (the WPF twin of Super Mac's Theme.swift).</summary>
    public static class K
    {
        public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        public static SolidColorBrush B(string hex, double a = 1) { var c = C(hex); c.A = (byte)(c.A * a); var b = new SolidColorBrush(c); b.Freeze(); return b; }
        public static SolidColorBrush W(double a) { var b = new SolidColorBrush(Color.FromArgb((byte)(255 * a), 255, 255, 255)); b.Freeze(); return b; }

        public const string Violet = "#8B5CF6", Magenta = "#D946EF", Pink = "#EC4899", Aqua = "#22D3EE", Sky = "#3B82F6", Amber = "#F59E0B",
            Coral = "#FB7185", Mint = "#10B981", Teal = "#14B8A6", Rose = "#F43F5E", Lilac = "#A78BFA", Peach = "#FDBA74";

        public static LinearGradientBrush Grad(string[] colors, double opacity = 1, bool vertical = false)
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = vertical ? new Point(0, 1) : new Point(1, 1) };
            for (int i = 0; i < colors.Length; i++) { var c = C(colors[i]); c.A = (byte)(c.A * opacity); g.GradientStops.Add(new GradientStop(c, colors.Length == 1 ? 0 : (double)i / (colors.Length - 1))); }
            g.Freeze();
            return g;
        }

        public static FontFamily Font => (FontFamily)Application.Current.Resources["UiFont"];
        public static FontFamily Icons => (FontFamily)Application.Current.Resources["IconFont"];

        // ---------- text ----------
        public static TextBlock T(string text, double size = 14, FontWeight? weight = null, double opacity = 1, Brush brush = null, TextWrapping wrap = TextWrapping.NoWrap)
        {
            var t = new TextBlock { Text = L.Tr(text) ?? "", FontSize = size, FontWeight = weight ?? FontWeights.Normal, TextWrapping = wrap, TextTrimming = TextTrimming.CharacterEllipsis };
            // Names, paths and numbers read left to right, but still start at the right edge.
            if (L.Arabic && t.Text.Length > 0 && !L.HasArabic(t.Text)) { t.FlowDirection = FlowDirection.LeftToRight; t.TextAlignment = TextAlignment.Right; }
            if (brush != null) t.Foreground = brush; else if (opacity < 1) t.Foreground = W(opacity);
            return t;
        }
        public static TextBlock Title(string text, double size = 30) => T(text, size, FontWeights.Bold, wrap: TextWrapping.Wrap);
        public static TextBlock Eyebrow(string text) { var t = T(L.Arabic ? text : text.ToUpperInvariant(), 12, FontWeights.SemiBold, 0.55); t.HorizontalAlignment = HorizontalAlignment.Center; return L.Arabic ? t : Track(t, 3); /* Arabic letters join: never space them out */ }
        static TextBlock Track(TextBlock t, double spacing) { t.Text = string.Join(" ", t.Text.ToCharArray()); return t; }

        public static TextBlock Glyph(string g, double size = 16, Brush brush = null)
        {
            // Arrows point the way the text runs.
            if (L.Arabic) g = g switch { "\uE76C" => "\uE76B", "\uE76B" => "\uE76C", "\uE72A" => "\uE72B", "\uE72B" => "\uE72A", _ => g };
            var t = new TextBlock { Text = g, FontFamily = Icons, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            if (brush != null) t.Foreground = brush;
            return t;
        }

        // ---------- layout ----------
        public static StackPanel H(double gap, params UIElement[] kids) => Stack(Orientation.Horizontal, gap, kids);
        public static StackPanel V(double gap, params UIElement[] kids) => Stack(Orientation.Vertical, gap, kids);
        static StackPanel Stack(Orientation o, double gap, UIElement[] kids)
        {
            var s = new StackPanel { Orientation = o };
            bool first = true;
            foreach (var k in kids.Where(k => k != null))
            {
                if (!first && k is FrameworkElement fe)
                {
                    var m = fe.Margin;
                    fe.Margin = o == Orientation.Horizontal ? new Thickness(m.Left + gap, m.Top, m.Right, m.Bottom) : new Thickness(m.Left, m.Top + gap, m.Right, m.Bottom);
                }
                s.Children.Add(k); first = false;
            }
            return s;
        }

        public static T M<T>(this T e, double l, double t, double r, double b) where T : FrameworkElement { e.Margin = new Thickness(l, t, r, b); return e; }
        public static T M<T>(this T e, double all) where T : FrameworkElement { e.Margin = new Thickness(all); return e; }
        public static T Center<T>(this T e) where T : FrameworkElement { e.HorizontalAlignment = HorizontalAlignment.Center; return e; }
        public static T VCenter<T>(this T e) where T : FrameworkElement { e.VerticalAlignment = VerticalAlignment.Center; return e; }
        public static T Tip<T>(this T e, string tip) where T : FrameworkElement { e.ToolTip = L.Tr(tip); return e; }
        public static T Col<T>(this T e, int c) where T : UIElement { Grid.SetColumn(e, c); return e; }
        public static T Row<T>(this T e, int r) where T : UIElement { Grid.SetRow(e, r); return e; }
        public static TextBlock Center(this TextBlock t, bool align) { t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center; return t; }

        public static Grid Cols(params string[] widths)
        {
            var g = new Grid();
            foreach (var w in widths) g.ColumnDefinitions.Add(new ColumnDefinition { Width = Len(w) });
            return g;
        }
        public static Grid Rows(params string[] heights)
        {
            var g = new Grid();
            foreach (var h in heights) g.RowDefinitions.Add(new RowDefinition { Height = Len(h) });
            return g;
        }
        static GridLength Len(string w) => w == "*" ? new GridLength(1, GridUnitType.Star) : w == "auto" ? GridLength.Auto :
            w.EndsWith("*") ? new GridLength(double.Parse(w.TrimEnd('*'), System.Globalization.CultureInfo.InvariantCulture), GridUnitType.Star) : new GridLength(double.Parse(w, System.Globalization.CultureInfo.InvariantCulture));
        public static Grid Add(this Grid g, params UIElement[] kids) { foreach (var k in kids) if (k != null) g.Children.Add(k); return g; }

        public static ScrollViewer Scroll(UIElement content, bool horizontal = false)
            => new ScrollViewer { Content = content, VerticalScrollBarVisibility = horizontal ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto,
                                  HorizontalScrollBarVisibility = horizontal ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled, Focusable = false, PanningMode = PanningMode.VerticalOnly };

        // ---------- glass ----------
        public static Border Glass(UIElement child, double radius = 26, double pad = 18, Brush tint = null)
        {
            return new Border
            {
                Child = child, CornerRadius = new CornerRadius(radius), Padding = new Thickness(pad),
                Background = tint ?? (Brush)Application.Current.Resources["GlassFill"],
                BorderBrush = (Brush)Application.Current.Resources["GlassStroke"], BorderThickness = new Thickness(1),
            };
        }

        public static Border Pill(string text, string color = null, double size = 10.5)
        {
            var t = T(L.Arabic ? text : text.ToUpperInvariant(), L.Arabic ? size + 1 : size, FontWeights.Bold, brush: color == null ? W(0.8) : B(color));
            return new Capsule { Child = t, CornerRadius = new CornerRadius(0), Padding = new Thickness(8, 2.5, 8, 3), Background = color == null ? W(0.12) : B(color, 0.2), VerticalAlignment = VerticalAlignment.Center };
        }

        // ---------- buttons ----------
        public static Button Primary(string text, string[] colors, Action click, string glyph = null)
        {
            var content = glyph == null ? (UIElement)T(text, 14.5, FontWeights.SemiBold) : H(8, Glyph(glyph, 14), T(text, 14.5, FontWeights.SemiBold));
            var b = new Button { Content = content, Style = (Style)Application.Current.Resources["Pill"], Background = Grad(colors, 0.92), MinWidth = 120 };
            b.Effect = new DropShadowEffect { Color = C(colors.Last()), BlurRadius = 22, ShadowDepth = 5, Direction = 270, Opacity = 0.45 };
            b.Click += (s, e) => click?.Invoke(); AutomationName(b, text);
            return b;
        }

        public static Button Ghost(string text, Action click, string glyph = null, double size = 13.5)
        {
            var content = glyph == null ? (UIElement)T(text, size, FontWeights.Medium) : H(8, Glyph(glyph, size), T(text, size, FontWeights.Medium));
            var b = new Button { Content = content, Style = (Style)Application.Current.Resources["Pill"], Background = W(0.09), Padding = new Thickness(16, 8, 16, 8) };
            b.Click += (s, e) => click?.Invoke(); AutomationName(b, text);
            return b;
        }

        public static Button Plain(UIElement content, Action click, double radius = 12)
        {
            var b = new Button { Content = content, Style = (Style)Application.Current.Resources["Plain"], Tag = new CornerRadius(radius) };
            b.Click += (s, e) => click?.Invoke();
            return b;
        }

        public static Button IconButton(string glyph, Action click, string tip = null, double size = 34)
        {
            var g = new Grid { Width = size, Height = size };
            g.Children.Add(new Ellipse { Fill = W(0.08), Stroke = W(0.15), StrokeThickness = 1 });
            g.Children.Add(Glyph(glyph, 14));
            var b = Plain(g, click, size / 2);
            if (tip != null) { b.ToolTip = L.Tr(tip); AutomationName(b, tip); }
            return b;
        }

        public static void AutomationName(UIElement e, string name) => System.Windows.Automation.AutomationProperties.SetName(e, L.Plain(name) ?? "");

        public static CheckBox Check(bool on, Action<bool> changed, string[] colors = null)
        {
            var c = new CheckBox { IsChecked = on, Style = (Style)Application.Current.Resources["RoundCheck"], Background = Grad(colors ?? new[] { Violet, Pink }), VerticalAlignment = VerticalAlignment.Center };
            c.Checked += (s, e) => changed?.Invoke(true);
            c.Unchecked += (s, e) => changed?.Invoke(false);
            return c;
        }

        public static CheckBox Switch(bool on, Action<bool> changed, string[] colors = null)
        {
            var c = new CheckBox { IsChecked = on, Style = (Style)Application.Current.Resources["Switch"], Background = Grad(colors ?? new[] { Violet, Pink }), VerticalAlignment = VerticalAlignment.Center };
            c.Checked += (s, e) => changed?.Invoke(true);
            c.Unchecked += (s, e) => changed?.Invoke(false);
            return c;
        }

        public static RadioButton Tab(string text, bool on, Action click, string[] colors, string group)
        {
            var r = new RadioButton { Content = T(text, 13.5, FontWeights.SemiBold), IsChecked = on, GroupName = group, Style = (Style)Application.Current.Resources["Tab"], Tag = Grad(colors, 0.85) };
            r.Checked += (s, e) => click?.Invoke();
            return r;
        }

        public static TextBox SearchBox(string placeholder, Action<string> changed, string text = "")
        {
            var t = new TextBox { Style = (Style)Application.Current.Resources["Search"], Tag = L.Tr(placeholder), Text = text ?? "" };
            AutomationName(t, placeholder);
            t.TextChanged += (s, e) => changed?.Invoke(t.Text);
            return t;
        }

        // ---------- art ----------
        static readonly Dictionary<string, BitmapImage> Cache = new Dictionary<string, BitmapImage>();
        public static ImageSource Art(string name)
        {
            if (Cache.TryGetValue(name, out var b)) return b;
            try
            {
                b = new BitmapImage();
                b.BeginInit(); b.UriSource = new Uri($"pack://application:,,,/Assets/{name}.png"); b.CacheOption = BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze();
                Cache[name] = b; return b;
            }
            catch { return null; }
        }

        public static Image ArtImage(string name, double size)
        {
            var i = new Image { Source = Art(name), Width = size, Height = size, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            return i;
        }

        /// <summary>The module's 3D glass art, gently floating over a coloured glow.</summary>
        public static Grid FloatingArt(string art, string[] colors, double size)
        {
            var g = new Grid { Width = size * 1.3, Height = size * 1.15 };
            var glow = new Ellipse { Width = size * 0.95, Height = size * 0.5, Fill = Radial(colors[0], 0.55), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, size * 0.02) };
            var img = ArtImage(art, size);
            img.Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 18, Direction = 270, Opacity = 0.45 };
            var tt = new TranslateTransform();
            img.RenderTransform = tt;
            g.Children.Add(glow); g.Children.Add(img);
            Motion.Loop(tt, TranslateTransform.YProperty, -6, 6, 3.2);
            Motion.Loop(glow, UIElement.OpacityProperty, 0.6, 0.95, 3.2);
            return g;
        }

        public static RadialGradientBrush Radial(string color, double opacity)
        {
            var c = C(color); c.A = (byte)(255 * opacity);
            var t = c; t.A = 0;
            var r = new RadialGradientBrush(c, t); r.Freeze();
            return r;
        }

        /// <summary>The icon tile used in cards: a rounded gradient square with a white glyph.</summary>
        public static Border Tile(string glyph, string[] colors, double size = 44)
        {
            var b = new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.28), Background = Grad(colors),
                Child = Glyph(glyph, size * 0.45, Brushes.White),
                Effect = new DropShadowEffect { Color = C(colors[0]), BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = 0.45 },
            };
            return b;
        }

        // ---------- ring ----------
        public static Grid Ring(double value, string[] colors, double size, double thickness, UIElement center = null)
        {
            var g = new Grid { Width = size, Height = size };
            g.Children.Add(new Ellipse { Stroke = W(0.08), StrokeThickness = thickness });
            value = Math.Max(0.001, Math.Min(0.9999, value));
            double r = (size - thickness) / 2, cx = size / 2, cy = size / 2;
            double ang = value * 2 * Math.PI;
            var start = new Point(cx, cy - r);
            var end = new Point(cx + r * Math.Sin(ang), cy - r * Math.Cos(ang));
            var fig = new PathFigure { StartPoint = start, IsClosed = false };
            fig.Segments.Add(new ArcSegment(end, new Size(r, r), 0, value > 0.5, SweepDirection.Clockwise, true));
            var geo = new PathGeometry(); geo.Figures.Add(fig);
            g.Children.Add(new Path { Data = geo, Stroke = Grad(colors), StrokeThickness = thickness, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                                      Effect = new DropShadowEffect { Color = C(colors[0]), BlurRadius = 10, ShadowDepth = 0, Opacity = 0.6 } });
            if (center != null) g.Children.Add(center);
            return g;
        }

        public static Grid Bar(double value, string[] colors, double height = 5)
        {
            var g = new Grid { Height = height };
            g.Children.Add(new Border { CornerRadius = new CornerRadius(height / 2), Background = W(0.1) });
            var fill = new Border { CornerRadius = new CornerRadius(height / 2), Background = Grad(colors), HorizontalAlignment = HorizontalAlignment.Left };
            g.Children.Add(fill);
            g.SizeChanged += (s, e) => fill.Width = Math.Max(height, g.ActualWidth * Math.Max(0, Math.Min(1, value)));
            g.Tag = (Action<double>)(v => { value = v; fill.Width = Math.Max(height, g.ActualWidth * Math.Max(0, Math.Min(1, v))); });
            return g;
        }

        // ---------- the big round scan button ----------
        public static Button Orb(string title, string[] colors, Action click, double size = 108)
        {
            var g = new Grid { Width = size * 1.5, Height = size * 1.5 };
            var glow = new Ellipse { Width = size * 1.45, Height = size * 1.45, Fill = Radial(colors[0], 0.5), RenderTransformOrigin = new Point(0.5, 0.5) };
            var st = new ScaleTransform(0.9, 0.9); glow.RenderTransform = st;
            var ball = new Grid { Width = size, Height = size };
            ball.Children.Add(new Ellipse { Fill = Grad(colors), Effect = new DropShadowEffect { Color = C(colors.Last()), BlurRadius = 30, ShadowDepth = 10, Direction = 270, Opacity = 0.55 } });
            var shine = new LinearGradientBrush(Color.FromArgb(115, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), new Point(0.5, 0), new Point(0.5, 0.5));
            ball.Children.Add(new Ellipse { Fill = shine, Margin = new Thickness(3) });
            ball.Children.Add(new Ellipse { StrokeThickness = 1.2, Stroke = new LinearGradientBrush(Color.FromArgb(204, 255, 255, 255), Color.FromArgb(26, 255, 255, 255), 90) });
            ball.Children.Add(T(title, 17, FontWeights.SemiBold).Center().VCenter());
            g.Children.Add(glow); g.Children.Add(ball);
            Motion.Loop(st, ScaleTransform.ScaleXProperty, 0.9, 1.1, 2.2);
            Motion.Loop(st, ScaleTransform.ScaleYProperty, 0.9, 1.1, 2.2);
            var b = Plain(g, click, size);
            b.HorizontalContentAlignment = HorizontalAlignment.Center;
            b.HorizontalAlignment = HorizontalAlignment.Center;
            var hover = new ScaleTransform(1, 1); ball.RenderTransformOrigin = new Point(0.5, 0.5); ball.RenderTransform = hover;
            b.MouseEnter += (s, e) => { hover.BeginAnimation(ScaleTransform.ScaleXProperty, Motion.Spring(1.06)); hover.BeginAnimation(ScaleTransform.ScaleYProperty, Motion.Spring(1.06)); };
            b.MouseLeave += (s, e) => { hover.BeginAnimation(ScaleTransform.ScaleXProperty, Motion.Spring(1)); hover.BeginAnimation(ScaleTransform.ScaleYProperty, Motion.Spring(1)); };
            AutomationName(b, title);
            return b;
        }

        public static FrameworkElement Spinner(string[] colors, double size)
        {
            var g = new Grid { Width = size, Height = size };
            g.Children.Add(new Ellipse { Stroke = W(0.06), StrokeThickness = 12 });
            Path Arc(double frac, double inset, double thick, Brush br)
            {
                double r = (size - thick) / 2 - inset, c = size / 2, a = frac * 2 * Math.PI;
                var f = new PathFigure { StartPoint = new Point(c, c - r) };
                f.Segments.Add(new ArcSegment(new Point(c + r * Math.Sin(a), c - r * Math.Cos(a)), new Size(r, r), 0, frac > 0.5, SweepDirection.Clockwise, true));
                var pg = new PathGeometry(); pg.Figures.Add(f);
                return new Path { Data = pg, Stroke = br, StrokeThickness = thick, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransformOrigin = new Point(0.5, 0.5) };
            }
            var a1 = Arc(0.28, 0, 12, Grad(colors.Concat(new[] { "#FFFFFF" }).ToArray()));
            a1.Effect = new DropShadowEffect { Color = C(colors[0]), BlurRadius = 18, ShadowDepth = 0, Opacity = 0.8 };
            var a2 = Arc(0.12, 22, 4, B(colors[1], 0.8));
            var r1 = new RotateTransform(); a1.RenderTransform = r1;
            var r2 = new RotateTransform(); a2.RenderTransform = r2;
            g.Children.Add(a1); g.Children.Add(a2);
            r1.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.5)) { RepeatBehavior = RepeatBehavior.Forever });
            r2.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, -720, TimeSpan.FromSeconds(1.5)) { RepeatBehavior = RepeatBehavior.Forever });
            return g;
        }

        public static Image FileIcon(string path, double size = 32)
        {
            var src = Icons_.For(path);
            var i = new Image { Source = src, Width = size, Height = size };
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            return i;
        }
    }

    /// <summary>Decorative loops that pause while Super PC isn't the active window or Reduce Motion is on.</summary>
    public static class Motion
    {
        static readonly List<(WeakReference target, DependencyProperty prop, AnimationTimeline anim)> Loops = new List<(WeakReference, DependencyProperty, AnimationTimeline)>();
        public static bool Paused { get; private set; }

        public static void Loop(IAnimatable target, DependencyProperty prop, double from, double to, double seconds)
        {
            var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            Timeline.SetDesiredFrameRate(a, 30);
            lock (Loops)
            {
                Loops.RemoveAll(l => !l.target.IsAlive);
                Loops.Add((new WeakReference(target), prop, a));
            }
            if (!Paused) target.BeginAnimation(prop, a);
        }

        public static void SetPaused(bool paused)
        {
            if (paused == Paused) return;
            Paused = paused;
            lock (Loops)
            {
                Loops.RemoveAll(l => !l.target.IsAlive);
                foreach (var (t, p, a) in Loops)
                    if (t.Target is IAnimatable an) an.BeginAnimation(p, paused ? null : a);
            }
        }

        public static DoubleAnimation Spring(double to, double ms = 350)
            => new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut } };

        public static void FadeIn(UIElement e, double dy = 10, double ms = 320)
        {
            if (Core.Prefs.Shared.ReduceMotion) return;
            var tt = new TranslateTransform(0, dy);
            e.RenderTransform = tt;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, 0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
        }
    }

    /// <summary>Shell icons for files and app entries, cached.</summary>
    public static class Icons_
    {
        static readonly Dictionary<string, ImageSource> Cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public static ImageSource For(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            lock (Cache) if (Cache.TryGetValue(path, out var c)) return c;
            ImageSource src = null;
            try
            {
                if (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(path))
                {
                    var b = new BitmapImage(); b.BeginInit(); b.UriSource = new Uri(path); b.DecodePixelWidth = 64; b.CacheOption = BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze(); src = b;
                }
                else
                {
                    string file = path; int index = 0;
                    var comma = path.LastIndexOf(',');
                    if (comma > 2 && int.TryParse(path.Substring(comma + 1).Trim(), out var ix)) { file = path.Substring(0, comma); index = ix; }
                    file = Environment.ExpandEnvironmentVariables(file.Trim().Trim('"'));
                    if (System.IO.File.Exists(file) && (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                    {
                        var large = new IntPtr[1];
                        if (Core.Native.ExtractIconEx(file, index, large, null, 1) > 0 && large[0] != IntPtr.Zero)
                        {
                            src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(large[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                            Core.Native.DestroyIcon(large[0]); src.Freeze();
                        }
                    }
                    if (src == null)
                    {
                        var info = new Core.Native.SHFILEINFO();
                        bool exists = System.IO.File.Exists(file) || System.IO.Directory.Exists(file);
                        Core.Native.SHGetFileInfo(file, exists ? 0u : 0x80u, ref info, (uint)System.Runtime.InteropServices.Marshal.SizeOf(info),
                            Core.Native.SHGFI_ICON | Core.Native.SHGFI_LARGEICON | (exists ? 0 : Core.Native.SHGFI_USEFILEATTRIBUTES));
                        if (info.hIcon != IntPtr.Zero)
                        {
                            src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                            Core.Native.DestroyIcon(info.hIcon); src.Freeze();
                        }
                    }
                }
            }
            catch { }
            lock (Cache) Cache[path] = src;
            return src;
        }
    }
}
