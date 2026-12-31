using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Kadr.Core;
using Kadr.Editor;

namespace Kadr.UI
{
    /// <summary>A tool on the bar. While it is in use it opens and shows its own settings next to the icon.</summary>
    sealed class ToolCell : Border
    {
        public static readonly Duration Time = TimeSpan.FromMilliseconds(220);
        public readonly ToolButton Button;
        readonly Grid _slot = new() { ClipToBounds = true, Width = 0, Margin = new Thickness(-2, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };

        public ToolCell(ToolButton button)
        {
            Button = button;
            CornerRadius = new CornerRadius(18);
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { button, _slot } };
        }

        /// <summary>How wide the settings will be, and how wide they are at this moment.</summary>
        public double Open { get; private set; }
        public double OpenNow => _slot.ActualWidth;

        public void Show(FrameworkElement settings, bool move, bool fade)
        {
            double from = _slot.ActualWidth, to = 0;
            Background = settings != null ? Theme.On : Brushes.Transparent;
            if (settings != null)
            {
                settings.HorizontalAlignment = HorizontalAlignment.Left;
                settings.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                to = Math.Ceiling(settings.DesiredSize.Width);
                _slot.Children.Clear();
                _slot.Children.Add(settings);
                if (move && fade) settings.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Time));
            }
            _slot.BeginAnimation(WidthProperty, null);
            _slot.Width = Open = to;
            if (settings == null && !move) _slot.Children.Clear();
            if (!move || Math.Abs(from - to) < 0.5) return;
            var a = new DoubleAnimation(from, to, Time) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }, FillBehavior = FillBehavior.Stop };
            if (settings == null) a.Completed += (_, _) => { if (_slot.Width == 0) _slot.Children.Clear(); };
            _slot.BeginAnimation(WidthProperty, a);
        }
    }

    /// <summary>The markup bar: tools, what to do with the shot, close. The settings of a tool open inside the tool.</summary>
    public sealed class Toolbar
    {
        readonly AnnotationSurface _s;
        readonly Dictionary<Tool, ToolCell> _cells = new();
        readonly ToolButton _undo;
        public readonly GlassRow Main;
        string _optionsKind;            // what the settings are for: stroke, text, counter, blur
        string _choice;                 // the setting opened to choose from: colour, style, kind
        (Tool tool, string kind, string choice, Color, int, int, int) _shown;

        public event Action CopyClicked, SaveClicked, PinClicked, CloseClicked, RecordClicked;
        /// <summary>Raised when the bar changes its size.</summary>
        public event Action Resized;
        /// <summary>Off: every change is there at once, for pictures of the bar.</summary>
        public bool Motion = SystemParameters.ClientAreaAnimation;

        // a property, not a field: tips follow a language switch
        public static (Tool tool, string icon, string tip)[] ToolDefs => new[]
        {
            (Tool.Arrow, Icons.Arrow, L.T("Стрелка — A", "Arrow — A")),
            (Tool.Rect, Icons.Rect, L.T("Прямоугольник — R", "Rectangle — R")),
            (Tool.Ellipse, Icons.Ellipse, L.T("Овал — O", "Oval — O")),
            (Tool.Pen, Icons.Pen, L.T("Карандаш — P", "Pen — P")),
            (Tool.Marker, Icons.Marker, L.T("Маркер — H", "Highlighter — H")),
            (Tool.Text, Icons.Text, L.T("Текст — T", "Text — T")),
            (Tool.Counter, Icons.Counter, L.T("Нумерация — N", "Counter — N")),
            (Tool.Blur, Icons.Blur, L.T("Размытие — B", "Blur — B")),
        };

        /// <param name="overlay">Over the frozen screen; false — in the editor's window, where there is no area to film.</param>
        public Toolbar(AnnotationSurface surface, bool overlay = true)
        {
            _s = surface;
            Main = new GlassRow(overlay ? null : Color.FromRgb(46, 46, 50));

            foreach (var (tool, icon, tip) in ToolDefs)
            {
                var btn = new ToolButton(Icons.Tool(icon), tip);
                btn.Click += () => _s.Tool = _s.Tool == tool ? Tool.None : tool;
                _cells[tool] = new ToolCell(btn);
            }
            Main.Add(_cells.Values.ToArray<UIElement>());

            _undo = Button(Icons.Undo, L.T("Отменить — Ctrl+Z, вернуть — Ctrl+Y", "Undo — Ctrl+Z, redo — Ctrl+Y"), () => _s.Undo());
            var pin = Button(Icons.Pin, L.T("Закрепить поверх окон — Ctrl+P", "Pin on top — Ctrl+P"), () => PinClicked?.Invoke());
            var video = overlay ? Button(Icons.Video, L.T("Записать эту область на видео", "Record this area as a video"), () => RecordClicked?.Invoke()) : null;
            var save = Button(Icons.Save, L.T("Сохранить как… — Ctrl+S", "Save as… — Ctrl+S"), () => SaveClicked?.Invoke());
            var copy = ToolButton.Main(Icons.Make(Icons.Copy, 18, Theme.Dark, 1.7), L.T("Копировать", "Copy"), L.T("Скопировать и закрыть — Enter", "Copy and close — Enter"));
            copy.Click += () => CopyClicked?.Invoke();
            Main.Add(_undo, pin, video, save, copy);
            Main.Add(Button(Icons.Close, L.T("Отмена — Esc", "Cancel — Esc"), () => CloseClicked?.Invoke()));
            Main.SizeChanged += (_, _) => Resized?.Invoke();

            _s.StateChanged += UpdateState;
            UpdateState();
        }

        static ToolButton Button(string icon, string tip, Action act)
        {
            var b = new ToolButton(Icons.Tool(icon), tip);
            b.Click += act;
            return b;
        }

        // ------------------------------------------------------------------ settings inside the tool

        static string KindOf(Tool t) => t switch { Tool.None => null, Tool.Blur => "blur", Tool.Text => "text", Tool.Counter => "counter", _ => "stroke" };

        static Tool ToolOf(Annotation a) => a switch
        {
            ArrowAnnotation => Tool.Arrow,
            ShapeAnnotation s => s.IsEllipse ? Tool.Ellipse : Tool.Rect,
            PenAnnotation p => p.Marker ? Tool.Marker : Tool.Pen,
            TextAnnotation => Tool.Text,
            CounterAnnotation => Tool.Counter,
            BlurAnnotation => Tool.Blur,
            _ => Tool.None,
        };

        void UpdateState()
        {
            _undo.Enabled = _s.CanUndo;
            // with a mark selected its tool is the one that opens, and it edits that mark, not the defaults for the next one
            var sel = _s.Selected;
            var open = sel != null ? ToolOf(sel) : _s.Tool;
            foreach (var (tool, cell) in _cells) cell.Button.Active = tool == _s.Tool && tool != open;

            var kind = KindOf(open);
            if (open != _shown.tool || kind != _optionsKind) _choice = null;
            _optionsKind = kind;
            var color = sel?.Color ?? _s.Color;
            int size = sel?.SizeLevel ?? _s.SizeLevel;
            int style = (int)(sel is TextAnnotation t ? t.Style : _s.TextStyle), blur = (int)(sel is BlurAnnotation b ? b.Kind : _s.BlurKind);
            var now = (open, kind, _choice, color, size, style, blur);
            if (now == _shown) return;
            bool turned = open != _shown.tool || _choice != _shown.choice;
            if (open != _shown.tool && _shown.tool != Tool.None) _cells[_shown.tool].Show(null, Motion, false);
            bool switched = open != Tool.None && _shown.tool != Tool.None && open != _shown.tool;
            _shown = now;
            if (open != Tool.None) _cells[open].Show(Settings(kind, color, size, style, blur), Motion, turned);
            if (turned) HoldWidth(switched && Motion);
        }

        System.Windows.Threading.DispatcherTimer _hold;

        /// <summary>One tool folds while another opens: rounding to whole pixels mustn't make everything to the right of them tremble.</summary>
        void HoldWidth(bool on)
        {
            _hold?.Stop();
            var tools = (GlassPanel)Main.Children[0];
            tools.Width = double.NaN;
            double open = _cells.Values.Sum(c => c.Open), now = _cells.Values.Sum(c => c.OpenNow);
            if (!on || Math.Abs(open - now) > 1) return;
            tools.Width = tools.ActualWidth;
            _hold = new() { Interval = ToolCell.Time.TimeSpan + TimeSpan.FromMilliseconds(40) };
            _hold.Tick += (_, _) => { _hold.Stop(); tools.Width = double.NaN; };
            _hold.Start();
        }

        void Choose(string what) { _choice = what; UpdateState(); }

        /// <summary>The pointer went on to the picture: whatever was open for choosing folds back.</summary>
        public void CloseChoice() { if (_choice != null) Choose(null); }

        FrameworkElement Settings(string kind, Color color, int size, int style, int blur)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 36, Margin = new Thickness(0, 0, 7, 0) };
            void Add(FrameworkElement look, double width, string tip, Action act) => row.Children.Add(Option(look, width, tip, act));

            if (_choice == "colour")
            {
                for (int i = 0; i < AnnotationSurface.Palette.Length; i++)
                {
                    var c = AnnotationSurface.Palette[i];
                    var look = new Grid { Width = 22, Height = 22 };
                    if (c == color) look.Children.Add(new Ellipse { Stroke = Brushes.White, StrokeThickness = 1.7 });
                    look.Children.Add(Dot(c));
                    Add(look, 24, $"{L.T("Цвет", "Color")} — {i + 1}", () => { _choice = null; _s.Color = c; });
                }
                return row;
            }
            if (_choice != null)
            {
                bool text = _choice == "style";
                var (names, now) = text ? (TextStyles, style) : (BlurKinds, blur);
                for (int i = 0; i < names.Length; i++)
                {
                    int n = i;
                    var o = Option(Theme.Label(names[i].name), double.NaN, names[i].tip, () => { _choice = null; if (text) _s.TextStyle = (TextStyleKind)n; else _s.BlurKind = (BlurKind)n; });
                    ((Border)o.Children[0]).Background = i == now ? Theme.On : Brushes.Transparent;
                    row.Children.Add(o);
                }
                return row;
            }

            void Next() => _s.SizeLevel = (size + 1) % 3;
            if (kind == "blur")
            {
                Add(new Border { Child = Theme.Label(BlurKinds[blur].name), Margin = new Thickness(-3, 0, 0, 0) }, double.NaN, L.T("Чем закрыть", "How to hide it"), () => Choose("kind"));
                if ((BlurKind)blur != BlurKind.Redact) Add(Disc(5 + 3 * size), 26, L.T("Сила — [ и ]", "Strength — [ and ]"), Next);
                return row;
            }
            Add(Dot(color), 26, L.T("Цвет — 1…9", "Color — 1…9"), () => Choose("colour"));
            if (kind == "text")
            {
                Add(new TextBlock { Text = "A", FontSize = 11 + 3.5 * size, FontWeight = FontWeights.SemiBold, Foreground = Icons.Ink, FontFamily = KFonts.Family, Margin = new Thickness(0, 0, 0, 1) }, 26, L.T("Размер — [ и ]", "Size — [ and ]"), Next);
                Add(Theme.Label(TextStyles[style].name), double.NaN, L.T("Вид текста", "Text style"), () => Choose("style"));
            }
            else if (kind == "counter") Add(Disc(7 + 3 * size), 26, L.T("Размер — [ и ]", "Size — [ and ]"), Next);
            else
            {
                double t = 2 + 1.75 * size;
                Add(new Rectangle { Width = 16, Height = t, RadiusX = t / 2, RadiusY = t / 2, Fill = Icons.Ink }, 28, L.T("Толщина — [ и ]", "Thickness — [ and ]"), Next);
            }
            return row;
        }

        static (string name, string tip)[] BlurKinds => new[]
        {
            (L.T("Пиксели", "Pixelate"), L.T("Мозаика", "Mosaic")),
            (L.T("Размытие", "Blur"), L.T("Мягкое размытие", "Soft blur")),
            (L.T("Закрасить", "Redact"), L.T("Сплошная плашка — надёжно скрывает", "Solid box — hides reliably")),
            (L.T("Фокус", "Focus"), L.T("Размыть всё вокруг области", "Blur everything around the area")),
        };

        static (string name, string tip)[] TextStyles => new[]
        {
            (L.T("Обводка", "Outline"), L.T("Цветной текст с белым контуром", "Colored text with a white outline")),
            (L.T("Плашка", "Label"), L.T("Белый текст на цветной подложке", "White text on a colored background")),
            (L.T("Простой", "Plain"), L.T("Только цвет, с лёгкой тенью", "Color only, with a soft shadow")),
        };

        /// <summary>A setting to click: the whole height of the bar belongs to it, the light under the pointer is smaller.</summary>
        static Grid Option(FrameworkElement look, double width, string tip, Action act)
        {
            look.HorizontalAlignment = HorizontalAlignment.Center;
            look.VerticalAlignment = VerticalAlignment.Center;
            var light = new Border { Child = look, Height = 26, CornerRadius = new CornerRadius(13), Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center };
            if (double.IsNaN(width)) light.Padding = new Thickness(9, 0, 8, 0);
            var g = new Grid { Width = width, Background = Brushes.Transparent, Cursor = Cursors.Hand, Children = { light } };
            ToolButton.Tip(g, tip);
            Brush rest = null;
            g.MouseEnter += (_, _) => { rest = light.Background; if (rest == Brushes.Transparent) light.Background = Theme.Hover; };
            g.MouseLeave += (_, _) => light.Background = rest;
            g.MouseLeftButtonDown += (_, e) => { e.Handled = true; act(); };
            return g;
        }

        static Ellipse Dot(Color c) => new() { Width = 14, Height = 14, Fill = new SolidColorBrush(c), Stroke = Theme.Brush(90, 255, 255, 255), StrokeThickness = c.R + c.G + c.B < 150 ? 1 : 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        static Ellipse Disc(double d) => new() { Width = d, Height = d, Fill = Icons.Ink };

        /// <summary>Single-key shortcuts: tools, 1–9 colors, [ ] size. Returns true if handled.</summary>
        public bool HandleKey(Key key)
        {
            if (key >= Key.D1 && key <= Key.D9 || key >= Key.NumPad1 && key <= Key.NumPad9)
            {
                int i = key >= Key.NumPad1 ? key - Key.NumPad1 : key - Key.D1;
                if (i < AnnotationSurface.Palette.Length) _s.Color = AnnotationSurface.Palette[i];
                return true;
            }
            int size = _s.Selected?.SizeLevel ?? _s.SizeLevel;
            if (key == Key.OemOpenBrackets) { _s.SizeLevel = size - 1; return true; }
            if (key == Key.OemCloseBrackets) { _s.SizeLevel = size + 1; return true; }
            Tool? t = key switch
            {
                Key.A => Tool.Arrow, Key.R => Tool.Rect, Key.O => Tool.Ellipse, Key.E => Tool.Ellipse, Key.P => Tool.Pen,
                Key.H => Tool.Marker, Key.M => Tool.Marker, Key.T => Tool.Text, Key.N => Tool.Counter, Key.B => Tool.Blur,
                Key.V => Tool.None,
                _ => null,
            };
            if (t == null) return false;
            _s.Tool = _s.Tool == t ? Tool.None : t.Value;
            return true;
        }
    }
}
