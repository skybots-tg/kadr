using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Kadr.UI
{
    /// <summary>Stroke icons on a 24×24 grid, drawn to one consistent weight.</summary>
    public static class Icons
    {
        public static readonly Brush Ink = Frozen(Color.FromRgb(244, 244, 246));

        public const string Arrow = "M6 18 L17.6 6.4 M8.8 6 H18 V15.2";
        public const string Rect = "M7.5 4.8 H16.5 A2.7 2.7 0 0 1 19.2 7.5 V16.5 A2.7 2.7 0 0 1 16.5 19.2 H7.5 A2.7 2.7 0 0 1 4.8 16.5 V7.5 A2.7 2.7 0 0 1 7.5 4.8 Z";
        public const string Ellipse = "M12 4.4 A7.6 7.6 0 1 1 12 19.6 A7.6 7.6 0 0 1 12 4.4 Z";
        public const string Pen = "M4.6 19.4 L5.6 15.3 L15.9 5 A2.2 2.2 0 0 1 19 8.1 L8.7 18.4 Z M14 6.9 L17.1 10";
        public const string Marker = "M9.2 13.8 L5 18 V19.6 H10.4 L12.2 17.8 M20 11.6 L15.6 16 A2 2 0 0 1 12.8 16 L8 11.2 A2 2 0 0 1 8 8.4 L12.4 4";
        public const string Text = "M5.6 7.8 V5.4 H18.4 V7.8 M12 5.4 V18.6 M9.4 18.6 H14.6";
        public const string Blur = "M12 3.8 C12 3.8 5.8 9.8 5.8 14.2 A6.2 6.2 0 0 0 18.2 14.2 C18.2 9.8 12 3.8 12 3.8 Z";
        public const string Undo = "M8.6 13.6 L4.4 9.4 L8.6 5.2 M4.4 9.4 H13.8 A5 5 0 0 1 13.8 19.4 H10.8";
        public const string Counter = "M12 4.4 A7.6 7.6 0 1 1 12 19.6 A7.6 7.6 0 0 1 12 4.4 Z M10.3 10.1 L12.4 8.7 V15.3";
        public const string Copy = "M10.8 8.6 H17.2 A2.2 2.2 0 0 1 19.4 10.8 V17.2 A2.2 2.2 0 0 1 17.2 19.4 H10.8 A2.2 2.2 0 0 1 8.6 17.2 V10.8 A2.2 2.2 0 0 1 10.8 8.6 Z M5.8 15.3 A2.2 2.2 0 0 1 4.6 13.4 V6.8 A2.2 2.2 0 0 1 6.8 4.6 H13.4 C14.2 4.6 14.9 5.1 15.3 5.8";
        public const string Save = "M12 4 V15 M7.4 10.6 L12 15.2 L16.6 10.6 M4.6 19.6 H19.4";
        public const string Pin = "M12 16 V20.6 M8.8 4 H15.2 M9.7 4 V9.6 C9.7 10.9 6.4 11.8 6.4 14.8 V16 H17.6 V14.8 C17.6 11.8 14.3 10.9 14.3 9.6 V4";
        public const string Close = "M6.8 6.8 L17.2 17.2 M17.2 6.8 L6.8 17.2";
        public const string Check = "M19.5 7 L9.5 17 L4.5 12";
        public const string Edit = "M12 20 H20 M15.6 5.4 A2.1 2.1 0 0 1 18.6 8.4 L8 19 L4 20 L5 16 Z";
        public const string Folder = "M3.5 7.5 A2 2 0 0 1 5.5 5.5 H9.5 L11.5 7.5 H18.5 A2 2 0 0 1 20.5 9.5 V16.5 A2 2 0 0 1 18.5 18.5 H5.5 A2 2 0 0 1 3.5 16.5 Z";

        public const string Video = "M5.6 6.8 H13.2 A2.6 2.6 0 0 1 15.8 9.4 V14.6 A2.6 2.6 0 0 1 13.2 17.2 H5.6 A2.6 2.6 0 0 1 3 14.6 V9.4 A2.6 2.6 0 0 1 5.6 6.8 Z M15.8 11 L21 8 V16 L15.8 13";
        public const string Mic = "M12 3.8 A2.9 2.9 0 0 1 14.9 6.7 V11.5 A2.9 2.9 0 0 1 9.1 11.5 V6.7 A2.9 2.9 0 0 1 12 3.8 Z M5.8 11.4 A6.2 6.2 0 0 0 18.2 11.4 M12 17.6 V20.4";
        public const string MicOff = Mic + " M4 3.5 L20 20";
        public const string Speaker = "M4.4 9.6 H7.6 L12 5.8 V18.2 L7.6 14.4 H4.4 Z M15.6 9.4 A3.9 3.9 0 0 1 15.6 14.6 M18.2 6.9 A7.5 7.5 0 0 1 18.2 17.1";
        public const string SpeakerOff = "M4.4 9.6 H7.6 L12 5.8 V18.2 L7.6 14.4 H4.4 Z M15.8 9.6 L20.6 14.4 M20.6 9.6 L15.8 14.4";
        public const string Timer = "M12 6.2 A7 7 0 1 1 12 20.2 A7 7 0 0 1 12 6.2 Z M12 9.8 V13.4 L14.3 14.8 M9.8 3.4 H14.2";
        public const string Pause = "M8.8 6.4 V17.6 M15.2 6.4 V17.6";
        public const string Play = "M8 5.2 L18.6 12 L8 18.8 Z";
        public const string Trash = "M5 7.2 H19 M9.4 7 V5.2 A1.1 1.1 0 0 1 10.5 4.1 H13.5 A1.1 1.1 0 0 1 14.6 5.2 V7 M6.8 7.4 L7.5 17.9 A2 2 0 0 0 9.5 19.8 H14.5 A2 2 0 0 0 16.5 17.9 L17.2 7.4";

        /// <summary>Filled, with slightly rounded corners.</summary>
        public static FrameworkElement Solid(string data, double size, Brush fill = null)
        {
            var box = (Viewbox)Make(data, size, fill, 1.6);
            ((Path)((Canvas)box.Child).Children[0]).Fill = fill ?? Ink;
            return box;
        }

        static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public static FrameworkElement Make(string data, double size = 18, Brush stroke = null, double thickness = 1.7)
        {
            var path = new Path
            {
                Data = Geometry.Parse(data),
                Stroke = stroke ?? Ink,
                StrokeThickness = thickness,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            };
            return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { path } } };
        }

        /// <summary>The size and weight of the icons on the bars.</summary>
        public static FrameworkElement Tool(string data) => Make(data, 20, null, 1.6);
    }
}
