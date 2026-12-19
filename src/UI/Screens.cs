using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SuperPC.Core;
using SuperPC.Models;
using static SuperPC.UI.K;

namespace SuperPC.UI
{
    /// <summary>The screens every module shares: landing, scanning, working, done and the results frame.</summary>
    public static class Screens
    {
        public static UIElement Landing(ModuleInfo m, string orb, Action scan, UIElement extra = null, string orbTitle = null)
        {
            var feats = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var (g, t) in m.Features ?? new (string, string)[0])
            {
                var p = new Capsule { CornerRadius = new CornerRadius(0), Background = W(0.08), BorderBrush = W(0.16), BorderThickness = new Thickness(1), Padding = new Thickness(14, 8, 16, 8), Margin = new Thickness(5) };
                p.Child = H(9, Glyph(g, 14, Grad(m.Colors)), T(t, 14, FontWeights.Medium));
                feats.Children.Add(p);
            }
            var col = V(0,
                FloatingArt(m.Art, m.Colors, 230).Center(),
                Eyebrow(m.Title).M(0, 6, 0, 0),
                T(m.Headline, 38, FontWeights.Bold, wrap: TextWrapping.Wrap).Center(true).M(0, 10, 0, 0),
                T(m.Blurb, 16, opacity: 0.68, wrap: TextWrapping.Wrap).Center(true).M(0, 12, 0, 0),
                feats.M(0, 16, 0, 0),
                extra?.Let(e => { if (e is FrameworkElement fe) { fe.Margin = new Thickness(0, 14, 0, 0); fe.HorizontalAlignment = HorizontalAlignment.Center; } return e; }),
                Orb(orb, m.Colors, scan).M(0, 10, 0, 0));
            col.MaxWidth = 760;
            col.HorizontalAlignment = HorizontalAlignment.Center;
            col.VerticalAlignment = VerticalAlignment.Center;
            return Scroll(col.M(0, 10, 0, 10));
        }

        public static UIElement Scanning(ModuleInfo m, string title, string status, UIElement extra = null, Action cancel = null)
        {
            var center = V(4, T(title, 22, FontWeights.Bold).Center(), T(status, 13, opacity: 0.6).Center());
            var ring = new Grid();
            ring.Children.Add(Spinner(m.Colors, 300));
            ring.Children.Add(ArtImage(m.Art, 150).Center().VCenter());
            var col = V(26, ring.Center(), center, extra, cancel == null ? null : Ghost("Stop", cancel, "").Center());
            col.VerticalAlignment = VerticalAlignment.Center; col.HorizontalAlignment = HorizontalAlignment.Center;
            return col;
        }

        public static UIElement Working(ModuleInfo m, string title, double progress, string current)
        {
            var pct = T($"{Math.Round(progress * 100)}%", 34, FontWeights.Bold).Center().VCenter();
            var ring = Ring(progress, m.Colors, 230, 14, pct);
            var col = V(22, ring.Center(), T(title, 22, FontWeights.Bold).Center(), T(current ?? "", 13, opacity: 0.55).Center().Let(t => { t.MaxWidth = 520; return t; }));
            col.VerticalAlignment = VerticalAlignment.Center; col.HorizontalAlignment = HorizontalAlignment.Center;
            return col;
        }

        public static UIElement Done(ModuleInfo m, string title, string subtitle, Action back, UIElement extra = null, string backTitle = "Done")
        {
            var tick = new Grid { Width = 150, Height = 150 };
            tick.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Radial(m.Colors[0], 0.5), Width = 220, Height = 220, Margin = new Thickness(-35) });
            tick.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Grad(m.Colors), Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = C(m.Colors[1]), BlurRadius = 30, ShadowDepth = 8, Direction = 270, Opacity = 0.5 } });
            tick.Children.Add(Glyph("", 64, Brushes.White));
            var col = V(18, tick.Center(), T(title, 32, FontWeights.Bold, wrap: TextWrapping.Wrap).Center(true), T(subtitle, 15, opacity: 0.65, wrap: TextWrapping.Wrap).Center(true).Let(t => { t.MaxWidth = 560; return t; }),
                          extra, Primary(backTitle, m.Colors, back).Center().M(0, 8, 0, 0));
            col.VerticalAlignment = VerticalAlignment.Center; col.HorizontalAlignment = HorizontalAlignment.Center;
            return col;
        }

        /// <summary>Header (art + title + subtitle), a body, and a bottom bar with secondary actions left and the main action right.</summary>
        public static UIElement Results(ModuleInfo m, string title, string subtitle, UIElement body, UIElement left = null, UIElement right = null, UIElement toolbar = null)
        {
            var g = Rows("auto", "auto", "*", "auto");
            var head = Cols("auto", "*");
            head.Add(ArtImage(m.Art, 84).M(0, 0, 18, 0), V(4, Title(title, 34), T(subtitle, 15, opacity: 0.65, wrap: TextWrapping.Wrap)).VCenter().Col(1));
            g.Add(head.Row(0).M(4, 0, 0, 14));
            if (toolbar != null) g.Add(((FrameworkElement)toolbar).Row(1).M(0, 0, 0, 12));
            g.Add(((FrameworkElement)body).Row(2));
            var bar = Cols("auto", "*", "auto");
            if (left != null) bar.Add(((FrameworkElement)left).VCenter().Col(0));
            if (right != null) bar.Add(((FrameworkElement)right).VCenter().Col(2));
            g.Add(bar.Row(3).M(0, 14, 0, 0));
            return g;
        }

        /// <summary>The label that says how careful to be. The same three everywhere.</summary>
        public static Border RiskPill(Risk r) => r == Risk.Safe ? Pill("Safe", Mint) : r == Risk.Care ? Pill("Read first", Amber) : Pill("Can't be undone", Rose);

        public static Button ReportButton(string file) => file == null ? null : Ghost("See what was removed", () => OpenReport(file), "\uE8A5", 13);
        public static void OpenReport(string file) { try { System.Diagnostics.Process.Start(Sys.SystemTool("notepad.exe"), "\"" + file + "\""); } catch { } }

        /// <summary>Adds a file or folder to the ignore list, from right where you see it.</summary>
        public static Button Protect(string path, Action after) => IconButton("\uE72E", () =>
        {
            var p = Prefs.Shared; if (!p.Excluded.Contains(path)) { p.Excluded.Add(path); p.Save(); }
            after();
        }, "Never touch this", 30);

        public static Button Rescan(Action a)
 => Ghost("Rescan", a, "");
        public static Button Back(Action a, string text = "Back") => Ghost(text, a, "");

        public static FrameworkElement Empty(string glyph, string title, string sub)
        {
            var v = V(8, Glyph(glyph, 40, W(0.4)).Center(), T(title, 18, FontWeights.SemiBold).Center(), T(sub, 13, opacity: 0.55, wrap: TextWrapping.Wrap).Center(true));
            v.VerticalAlignment = VerticalAlignment.Center; v.HorizontalAlignment = HorizontalAlignment.Center; v.Margin = new Thickness(0, 40, 0, 40);
            return v;
        }

        /// <summary>A row in a results list: [check] [icon] title/subtitle ... [trailing] size</summary>
        public static Border Row(UIElement check, UIElement icon, string title, string subtitle, long? size, UIElement trailing = null, UIElement tag = null, Action click = null)
        {
            var g = Cols("auto", "auto", "*", "auto", "auto");
            if (check != null) g.Add(((FrameworkElement)check).M(0, 0, 14, 0).Col(0));
            if (icon != null) g.Add(((FrameworkElement)icon).VCenter().M(0, 0, 14, 0).Col(1));
            var tt = T(title, 15, FontWeights.SemiBold);
            var titleRow = tag == null ? (UIElement)tt : H(8, tt, tag);
            var text = V(2, titleRow, string.IsNullOrEmpty(subtitle) ? null : T(subtitle, 12.5, opacity: 0.55));
            g.Add(text.VCenter().Col(2));
            if (trailing != null) g.Add(((FrameworkElement)trailing).VCenter().M(12, 0, 0, 0).Col(3));
            if (size.HasValue) g.Add(T(Fmt.Bytes(size.Value), 15, FontWeights.Bold).VCenter().M(18, 0, 4, 0).Let(t => { t.MinWidth = 70; t.TextAlignment = TextAlignment.Right; return t; }).Col(4));
            var b = Glass(g, 22, 14);
            b.Padding = new Thickness(16, 11, 16, 11);
            b.Margin = new Thickness(0, 0, 0, 8);
            if (click != null) { b.Cursor = System.Windows.Input.Cursors.Hand; b.MouseLeftButtonUp += (s, e) => { if (!(e.OriginalSource is DependencyObject d) || !IsInButton(d)) click(); }; }
            return b;
        }

        static bool IsInButton(DependencyObject d)
        {
            while (d != null) { if (d is System.Windows.Controls.Primitives.ButtonBase) return true; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : null; }
            return false;
        }

        public static FrameworkElement Notice(string glyph, string text, string color, Action action = null, string actionTitle = null)
        {
            var g = Cols("auto", "*", "auto");
            g.Add(Glyph(glyph, 16, B(color)).M(0, 0, 12, 0).Col(0), T(text, 13, opacity: 0.85, wrap: TextWrapping.Wrap).VCenter().Col(1));
            if (action != null) g.Add(Ghost(actionTitle, action, null, 12.5).M(12, 0, 0, 0).Col(2));
            var b = Glass(g, 20, 12); b.Background = B(color, 0.12); b.BorderBrush = B(color, 0.35);
            return b;
        }
    }

    public static class Fn
    {
        public static R Let<T, R>(this T v, Func<T, R> f) => f(v);
    }
}
