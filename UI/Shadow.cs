using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Kadr.UI
{
    /// <summary>
    /// Drop shadows that keep the content sharp. An Effect set on a panel makes WPF draw everything inside it into
    /// an intermediate texture and resample it, so text and pictures turn soft. Here the shadow belongs to an empty
    /// plate behind the content instead.
    /// </summary>
    static class Shadow
    {
        public static Grid Under(FrameworkElement content, double radius, double blur, double depth, double opacity, Color? plate = null)
        {
            var g = new Grid { HorizontalAlignment = content.HorizontalAlignment, VerticalAlignment = content.VerticalAlignment };
            g.Children.Add(Plate(radius, blur, depth, opacity, plate));
            g.Children.Add(content);
            return g;
        }

        public static Border Plate(double radius, double blur, double depth, double opacity, Color? plate = null) => new()
        {
            Background = new SolidColorBrush(plate ?? Theme.Panel),
            CornerRadius = new CornerRadius(radius),
            Margin = new Thickness(0.5), // stays just inside the content so it never adds a second edge
            IsHitTestVisible = false,
            Effect = new DropShadowEffect { BlurRadius = blur, ShadowDepth = depth, Direction = 270, Opacity = opacity, Color = Colors.Black },
        };
    }
}
