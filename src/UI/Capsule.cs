using System.Windows;
using System.Windows.Controls;

namespace SuperPC.UI
{
    /// <summary>A Border whose corners are always exactly half its height (WPF doesn't clamp large radii like CSS does).</summary>
    public class Capsule : Border
    {
        public Capsule() { SizeChanged += (s, e) => CornerRadius = new CornerRadius(System.Math.Max(0, ActualHeight / 2)); }
    }
}

namespace SuperPC.UI
{
    public static class Round
    {
        public static readonly DependencyProperty CapsuleProperty = DependencyProperty.RegisterAttached("Capsule", typeof(bool), typeof(Round),
            new PropertyMetadata(false, (d, e) =>
            {
                if (d is Border b && (bool)e.NewValue)
                    b.SizeChanged += (s, a) => b.CornerRadius = new CornerRadius(System.Math.Max(0, b.ActualHeight / 2));
            }));
        public static void SetCapsule(DependencyObject d, bool v) => d.SetValue(CapsuleProperty, v);
        public static bool GetCapsule(DependencyObject d) => (bool)d.GetValue(CapsuleProperty);
    }
}
