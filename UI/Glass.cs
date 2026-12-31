using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Kadr.Editor;

namespace Kadr.UI
{
    /// <summary>Three colours, those of the sign: graphite, white and one red dot.</summary>
    static class Theme
    {
        public static readonly Color Panel = Color.FromRgb(22, 22, 24);
        public static readonly Color Red = Color.FromRgb(255, 59, 48);
        public static readonly Color AccentHover = Color.FromRgb(51, 149, 255);
        public static SolidColorBrush Brush(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
        public static readonly Brush Hairline = Brush(26, 255, 255, 255);
        public static readonly Brush Hover = Brush(24, 255, 255, 255);
        public static readonly Brush Pressed = Brush(56, 255, 255, 255);
        public static readonly Brush On = Brush(43, 255, 255, 255);
        public static readonly Brush SegmentOn = Brush(46, 255, 255, 255);
        public static readonly Brush Well = Brush(16, 255, 255, 255);
        public static readonly Brush Muted = Brush(150, 255, 255, 255);
        public static readonly Brush Dark = Brush(255, 22, 22, 24);
        public static readonly Brush RedInk = Brush(255, 255, 59, 48);
        /// <summary>The edge of a sheet of glass catches the light from above.</summary>
        public static readonly Brush Edge = EdgeBrush();

        static Brush EdgeBrush()
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            foreach (var (a, at) in new[] { (92, 0.0), (26, 0.34), (14, 0.7), (42, 1.0) }) g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)a, 255, 255, 255), at));
            g.Freeze();
            return g;
        }

        public static TextBlock Label(string text, double size = 13, Brush ink = null) => new()
        {
            Text = text, FontSize = size, FontWeight = FontWeights.SemiBold, FontFamily = KFonts.Small, Foreground = ink ?? Icons.Ink,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 1, 0), // rounding must not cut the last letter
        };
    }

    /// <summary>A capsule of smoked glass: what is behind it stays readable as light and dark.</summary>
    public class GlassPanel : Grid
    {
        const double BlurMargin = 40;
        readonly Rectangle _glass;
        readonly ImageBrush _brush;
        readonly Border _tint;
        public readonly Border Content;

        /// <param name="solid">The colour when there is no picture to blur behind it.</param>
        public GlassPanel(double radius = 24, Color? solid = null)
        {
            _brush = new ImageBrush { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
            _glass = new Rectangle
            {
                Fill = _brush,
                Margin = new Thickness(-BlurMargin),
                Effect = new BlurEffect { Radius = 40, RenderingBias = RenderingBias.Performance },
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
            };
            var clipHost = new Grid();
            clipHost.Children.Add(_glass);
            var plain = solid ?? Color.FromArgb(246, Theme.Panel.R, Theme.Panel.G, Theme.Panel.B);
            _tint = new Border { Background = new SolidColorBrush(plain), CornerRadius = new CornerRadius(radius) };
            var inner = new Border { CornerRadius = new CornerRadius(radius), BorderBrush = Theme.Edge, BorderThickness = new Thickness(1), IsHitTestVisible = false };
            var outer = new Border { CornerRadius = new CornerRadius(radius + 1), BorderBrush = Theme.Brush(80, 0, 0, 0), BorderThickness = new Thickness(1), Margin = new Thickness(-1), IsHitTestVisible = false };
            Content = new Border { Padding = new Thickness(6) };
            Children.Add(Shadow.Plate(radius, blur: 30, depth: 9, opacity: 0.30));
            Children.Add(clipHost);
            Children.Add(_tint);
            Children.Add(Content);
            Children.Add(inner);
            Children.Add(outer);
            SizeChanged += (_, _) => clipHost.Clip = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), radius, radius);
            UseLayoutRounding = true;
        }

        /// <summary>Show a blurred copy of <paramref name="img"/> behind the panel; rectPx = panel rect in image pixels.</summary>
        public void SetBackdrop(ImageSource img, Rect rectPx, double scale)
        {
            _brush.ImageSource = img;
            double m = BlurMargin * scale;
            _brush.Viewbox = new Rect(rectPx.X - m, rectPx.Y - m, rectPx.Width + 2 * m, rectPx.Height + 2 * m);
            _glass.Visibility = Visibility.Visible;
            _tint.Background = Theme.Brush(219, Theme.Panel.R, Theme.Panel.G, Theme.Panel.B);
        }
    }

    /// <summary>Several capsules side by side: what belongs together sits on one piece of glass.</summary>
    public sealed class GlassRow : StackPanel
    {
        const double Gap = 8;
        readonly Color? _solid;

        public GlassRow(Color? solid = null) { Orientation = Orientation.Horizontal; _solid = solid; }

        public void Add(params UIElement[] buttons)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var b in buttons) if (b != null) row.Children.Add(b);
            var p = new GlassPanel(solid: _solid) { Margin = new Thickness(Children.Count == 0 ? 0 : Gap, 0, 0, 0) };
            p.Content.Child = row;
            Children.Add(p);
        }

        /// <summary>The picture behind the capsules; the row stands at x, y of it, in pixels.</summary>
        public void SetBackdrop(ImageSource img, double x, double y, double scale)
        {
            double k = scale * (LayoutTransform is ScaleTransform s ? s.ScaleX : 1);
            foreach (GlassPanel p in Children)
            {
                x += p.Margin.Left * k;
                double w = p.DesiredSize.Width - p.Margin.Left;
                p.SetBackdrop(img, new Rect(x, y, w * k, p.DesiredSize.Height * k), k);
                x += w * k;
            }
        }
    }

    /// <summary>A round button on the glass, or the white one, which is the main thing to do.</summary>
    public sealed class ToolButton : Border
    {
        static readonly Brush WhiteHover = Theme.Brush(255, 226, 226, 230), WhitePressed = Theme.Brush(255, 204, 204, 210);
        readonly bool _primary;
        bool _active, _hover, _enabled = true;
        public event Action Click;

        public ToolButton(FrameworkElement content, string tip, double w = 36, bool primary = false)
        {
            _primary = primary;
            Width = w; Height = 36;
            CornerRadius = new CornerRadius(18);
            Child = content;
            content.HorizontalAlignment = HorizontalAlignment.Center;
            content.VerticalAlignment = VerticalAlignment.Center;
            Tip(this, tip);
            Cursor = Cursors.Arrow;
            MouseEnter += (_, _) => { _hover = true; Update(); };
            MouseLeave += (_, _) => { _hover = false; Update(); };
            MouseLeftButtonDown += (_, e) => { e.Handled = true; if (_enabled) { Background = _primary ? WhitePressed : Theme.Pressed; CaptureMouse(); } };
            MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                bool inside = IsMouseOver;
                ReleaseMouseCapture();
                Update();
                if (_enabled && inside) Click?.Invoke();
            };
            Update();
        }

        /// <summary>The white one, with its icon and a word.</summary>
        public static ToolButton Main(UIElement icon, string text, string tip)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(13, 0, 15, 0) };
            var label = Theme.Label(text, 13.5, Theme.Dark);
            label.Margin = new Thickness(8, 0, 0, 1);
            row.Children.Add(icon);
            row.Children.Add(label);
            return new ToolButton(row, tip, double.NaN, primary: true) { Margin = new Thickness(6, 0, 0, 0) };
        }

        public static void Tip(FrameworkElement of, string text)
        {
            of.ToolTip = text;
            ToolTipService.SetInitialShowDelay(of, 500);
            ToolTipService.SetPlacement(of, System.Windows.Controls.Primitives.PlacementMode.Top);
            ToolTipService.SetVerticalOffset(of, -6);
        }

        public bool Active { get => _active; set { _active = value; Update(); } }
        public bool Enabled { get => _enabled; set { _enabled = value; Opacity = value ? 1 : 0.32; Update(); } }

        void Update()
        {
            if (_primary) Background = _hover && _enabled ? WhiteHover : Brushes.White;
            else Background = _active ? Theme.On : _hover && _enabled ? Theme.Hover : Brushes.Transparent;
        }
    }

    /// <summary>Compact segmented control of the settings window.</summary>
    public sealed class Segmented : Border
    {
        readonly List<Border> _items = new();
        int _selected = -1;
        public event Action<int> Picked;

        public Segmented(IEnumerable<(FrameworkElement content, string tip)> items, Action<int> pick, double minWidth = 30)
        {
            Background = Theme.Well;
            CornerRadius = new CornerRadius(8);
            Padding = new Thickness(2);
            Margin = new Thickness(2, 0, 2, 0);
            VerticalAlignment = VerticalAlignment.Center;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            int i = 0;
            foreach (var (content, tip) in items)
            {
                content.HorizontalAlignment = HorizontalAlignment.Center;
                content.VerticalAlignment = VerticalAlignment.Center;
                var b = new Border
                {
                    Child = content, MinWidth = minWidth, Height = 26, CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(8, 0, 8, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand,
                };
                if (tip != null) b.ToolTip = tip;
                int idx = i++;
                b.MouseEnter += (_, _) => { if (idx != _selected) b.Background = Theme.Hover; };
                b.MouseLeave += (_, _) => { if (idx != _selected) b.Background = Brushes.Transparent; };
                b.MouseLeftButtonDown += (_, e) => { e.Handled = true; pick?.Invoke(idx); Picked?.Invoke(idx); };
                _items.Add(b);
                row.Children.Add(b);
            }
            Child = row;
        }

        public int Selected
        {
            get => _selected;
            set
            {
                _selected = value;
                for (int i = 0; i < _items.Count; i++) _items[i].Background = i == value ? Theme.SegmentOn : Brushes.Transparent;
            }
        }
    }
}
