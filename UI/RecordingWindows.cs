using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Kadr.Capture;
using Kadr.Core;
using Kadr.Editor;

namespace Kadr.UI
{
    /// <summary>Base of the windows around a recording: always on top, never in the picture, never taking the keyboard.</summary>
    public class FloatingWindow : Window
    {
        readonly bool _filmed, _clickThrough;
        public IntPtr Handle { get; private set; }

        /// <param name="filmed">True for what belongs in the video.</param>
        public FloatingWindow(bool transparent = true, bool clickThrough = false, bool filmed = false)
        {
            _filmed = filmed; _clickThrough = clickThrough;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = transparent;
            if (transparent) Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            UseLayoutRounding = true;
            Title = L.T("Kadr — запись", "Kadr — recording");
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = Top = -20000; // out of sight until it knows its place
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Handle = new WindowInteropHelper(this).Handle;
            if (!_filmed) Native.HideFromCapture(this);
            long style = Native.GetExStyle(Handle) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
            if (_clickThrough) style |= Native.WS_EX_TRANSPARENT;
            Native.SetWindowLongPtr(Handle, Native.GWL_EXSTYLE, new IntPtr(style));
        }

        /// <summary>Physical pixels.</summary>
        public void MoveTo(int x, int y, int w, int h) => Native.SetWindowPos(Handle, Native.HWND_TOPMOST, x, y, w, h, Native.SWP_NOACTIVATE);
        public void MoveTo(int x, int y) => Native.SetWindowPos(Handle, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOACTIVATE | Native.SWP_NOSIZE);
    }

    /// <summary>A thin outline just outside the filmed area: only the outline exists, the middle is open to clicks.</summary>
    public sealed class RecordingFrame : FloatingWindow
    {
        readonly SolidColorBrush _color = new(Theme.Red);

        public RecordingFrame() : base(transparent: false, clickThrough: true) { Background = _color; }

        public void ShowAround(Int32Rect area, double scale)
        {
            int t = Math.Max(2, (int)Math.Round(2 * scale)), w = area.Width + 2 * t, h = area.Height + 2 * t;
            Show();
            int off = 1; // the outline must not get Windows 11's rounded corners or shadow
            Native.DwmSetWindowAttribute(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref off, 4);
            IntPtr ring = Native.CreateRectRgn(0, 0, w, h), hole = Native.CreateRectRgn(t, t, w - t, h - t);
            Native.CombineRgn(ring, ring, hole, 4 /* RGN_DIFF */);
            Native.DeleteObject(hole);
            Native.SetWindowRgn(Handle, ring, true); // Windows owns the region from here on
            MoveTo(area.X - t, area.Y - t, w, h);
        }

        public bool Paused { set => _color.Color = value ? Color.FromRgb(142, 142, 147) : Theme.Red; }
    }

    /// <summary>3, 2, 1 in the middle of the area. A click starts right away.</summary>
    public sealed class CountdownWindow : FloatingWindow
    {
        const double Size = 132, Pad = 24;
        readonly TextBlock _digit = new() { Foreground = Brushes.White, FontSize = 68, FontWeight = FontWeights.SemiBold, FontFamily = KFonts.Family, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -6, 0, 0), RenderTransformOrigin = new Point(0.5, 0.5) };
        readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
        int _left = 3;
        bool _over;
        public event Action Done;

        public CountdownWindow()
        {
            var disc = new Border { Width = Size, Height = Size, CornerRadius = new CornerRadius(Size / 2), Background = new SolidColorBrush(Color.FromArgb(225, Theme.Panel.R, Theme.Panel.G, Theme.Panel.B)), BorderBrush = Theme.Edge, BorderThickness = new Thickness(1), Child = _digit, Cursor = Cursors.Hand, ToolTip = L.T("Начать сразу", "Start now") };
            var host = Shadow.Under(disc, Size / 2, blur: 26, depth: 4, opacity: 0.4);
            host.Margin = new Thickness(Pad);
            Content = host;
            Width = Height = Size + 2 * Pad;
            disc.MouseLeftButtonUp += (_, _) => Finish();
            _timer.Tick += (_, _) => { if (--_left <= 0) Finish(); else ShowDigit(); };
        }

        public void ShowOver(Int32Rect area, double scale)
        {
            int side = (int)Math.Round((Size + 2 * Pad) * scale);
            Show();
            MoveTo(area.X + (area.Width - side) / 2, area.Y + (area.Height - side) / 2, side, side);
            ShowDigit();
            _timer.Start();
        }

        void ShowDigit()
        {
            _digit.Text = _left.ToString();
            var s = new ScaleTransform(1, 1);
            _digit.RenderTransform = s;
            var a = new DoubleAnimation(1.35, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            s.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            s.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            _digit.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(200)));
        }

        void Finish()
        {
            if (_over) return;
            _over = true;
            _timer.Stop();
            Close();
            Done?.Invoke();
        }

        /// <summary>Close without starting anything.</summary>
        public void CallOff()
        {
            _over = true;
            _timer.Stop();
            Close();
        }
    }

    /// <summary>The voice as it is being recorded: the last second and a half, the newest on the right.</summary>
    sealed class Wave : FrameworkElement
    {
        const int Bars = 15;
        const double Thick = 2.5, Tall = 22;
        readonly float[] _levels = new float[Bars];

        public Wave() { Width = Bars * 2 * Thick - Thick; Height = Tall; IsHitTestVisible = false; }

        public void Push(float level)
        {
            Array.Copy(_levels, 1, _levels, 0, Bars - 1);
            _levels[^1] = level;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            for (int i = 0; i < Bars; i++)
            {
                double h = Thick + (Tall - Thick) * Math.Min(1, Math.Sqrt(_levels[i]) * 1.2); // quiet speech should move it too
                dc.DrawRoundedRectangle(Icons.Ink, null, new Rect(i * 2 * Thick, (Tall - h) / 2, Thick, h), Thick / 2, Thick / 2);
            }
        }
    }

    /// <summary>Time, pause and stop, floating by the filmed area; can be dragged out of the way.</summary>
    public sealed class RecordingBar : FloatingWindow
    {
        const double Pad = 26;
        static readonly Brush Resting = Theme.Brush(255, 142, 142, 147);
        readonly GlassPanel _card = new();
        readonly Ellipse _dot = new() { Width = 13, Height = 13, Fill = Theme.RedInk, Margin = new Thickness(11, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock _time = new() { Text = "0:00", Foreground = Icons.Ink, FontSize = 16, FontWeight = FontWeights.SemiBold, FontFamily = KFonts.Family, MinWidth = 33, Margin = new Thickness(0, 0, 10, 1), VerticalAlignment = VerticalAlignment.Center };
        readonly ToolButton _pause, _stop, _mic;
        readonly ToolButton _drop;
        readonly Wave _wave = new() { Margin = new Thickness(6, 0, 0, 0) };
        readonly ContentControl _micIcon = new() { Focusable = false }, _pauseIcon = new() { Focusable = false };
        DispatcherTimer _sure;
        bool _live, _over;
        Int32Rect _area;

        public event Action PauseClicked, StopClicked, MicClicked, DropClicked;

        public RecordingBar(bool mic, string stopKeys)
        {
            System.Windows.Documents.Typography.SetNumeralAlignment(_time, FontNumeralAlignment.Tabular);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(_dot);
            row.Children.Add(_time);
            if (mic)
            {
                _micIcon.Content = Icons.Make(Icons.Mic, 18, null, 1.6);
                _mic = new ToolButton(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 12, 0), Children = { _micIcon, _wave } }, L.T("Выключить микрофон", "Mute the microphone"), double.NaN);
                _mic.Click += () => MicClicked?.Invoke();
                row.Children.Add(_mic);
            }
            _pauseIcon.Content = PauseLook(false);
            _pause = new ToolButton(_pauseIcon, L.T("Пауза", "Pause"));
            _pause.Click += () => PauseClicked?.Invoke();
            row.Children.Add(_pause);

            var stop = new Rectangle { Width = 14, Height = 14, RadiusX = 3.5, RadiusY = 3.5, Fill = Theme.RedInk };
            _stop = new ToolButton(stop, L.T("Закончить и сохранить", "Finish and save") + (stopKeys == null ? "" : " — " + stopKeys));
            _stop.Click += () => StopClicked?.Invoke();
            row.Children.Add(_stop);

            _drop = new ToolButton(Icons.Tool(Icons.Trash), L.T("Удалить запись", "Discard the recording"));
            _drop.Click += AskDrop;
            row.Children.Add(_drop);

            _card.Content.Child = row;
            _card.Cursor = Cursors.SizeAll;
            _card.Margin = new Thickness(Pad);
            Content = new Grid { Children = { _card } };
            SizeToContent = SizeToContent.WidthAndHeight;
            _card.MouseLeftButtonDown += Grab;
            _card.MouseMove += Drag;
            _card.MouseLeftButtonUp += (_, _) => _card.ReleaseMouseCapture();
            _card.LostMouseCapture += (_, _) => { _grabbed = false; UpdateOpacity(); };
            _card.MouseEnter += (_, _) => UpdateOpacity();
            _card.MouseLeave += (_, _) => UpdateOpacity();
            Live = false;
        }

        static FrameworkElement PauseLook(bool paused) => paused ? Icons.Solid(Icons.Play, 17) : Icons.Make(Icons.Pause, 20, null, 2.5);

        /// <summary>False while counting down: there is nothing to pause or save yet.</summary>
        public bool Live
        {
            set
            {
                _live = value;
                _pause.Enabled = _stop.Enabled = value;
                _dot.Opacity = value ? 1 : 0.35;
                UpdateOpacity();
            }
        }

        public void ShowTime(TimeSpan t) => _time.Text = Format(t);
        public static string Format(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";

        public void ShowPaused(bool paused)
        {
            _pauseIcon.Content = PauseLook(paused);
            _pause.ToolTip = paused ? L.T("Продолжить", "Resume") : L.T("Пауза", "Pause");
            _dot.Fill = paused ? Resting : Theme.RedInk;
        }

        public void ShowMic(float level, bool muted, bool broken)
        {
            if (_mic == null) return;
            bool off = muted || broken;
            _wave.Push(off ? 0 : level);
            if (_micIcon.Tag is bool was && was == off) return;
            _micIcon.Tag = off;
            _micIcon.Content = Icons.Make(off ? Icons.MicOff : Icons.Mic, 18, off ? Theme.Muted : null, 1.6);
            _wave.Opacity = off ? 0.4 : 1;
            _mic.ToolTip = broken ? L.T("Микрофон недоступен", "The microphone is unavailable") : muted ? L.T("Включить микрофон", "Unmute the microphone") : L.T("Выключить микрофон", "Mute the microphone");
        }

        public void ShowSaving()
        {
            Live = false;
            _sure?.Stop();
            foreach (var b in new[] { _mic, _pause, _stop, _drop }) if (b != null) b.Visibility = Visibility.Collapsed;
            _time.Text = L.T("Сохраняю…", "Saving…");
        }

        /// <summary>A long recording isn't thrown away by one stray click: the button asks to be pressed again.</summary>
        void AskDrop()
        {
            if (!_live || _sure != null) { _sure?.Stop(); DropClicked?.Invoke(); return; }
            var ask = Theme.Label(L.T("Удалить?", "Discard?"));
            ask.Margin = new Thickness(13, 0, 12, 1);
            _drop.Width = double.NaN;
            _drop.Child = ask;
            _drop.Active = true;
            _sure = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _sure.Tick += (_, _) =>
            {
                _sure.Stop(); _sure = null;
                _drop.Width = 36;
                _drop.Active = false;
                var icon = Icons.Tool(Icons.Trash);
                icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center;
                _drop.Child = icon;
            };
            _sure.Start();
        }

        // ------------------------------------------------------------------ place

        /// <summary>Under the area; above it when there is no room; over its lower edge when it fills the screen.</summary>
        public static (int x, int y, bool over) PlaceFor(Int32Rect area, Int32Rect work, int w, int h, int gap)
        {
            int x = Math.Clamp(area.X + (area.Width - w) / 2, work.X + gap, Math.Max(work.X + gap, work.X + work.Width - w - gap));
            int below = area.Y + area.Height + gap, above = area.Y - gap - h, bottom = work.Y + work.Height;
            if (below + h <= bottom) return (x, below, false);
            if (above >= work.Y) return (x, above, false);
            return (x, Math.Min(area.Y + area.Height, bottom) - gap - h, true);
        }

        public void ShowBy(Int32Rect area, MonitorInfo m)
        {
            Show();
            UpdateLayout();
            _area = area;
            int pad = (int)Math.Round(Pad * m.Scale), w = (int)Math.Ceiling(ActualWidth * m.Scale), h = (int)Math.Ceiling(ActualHeight * m.Scale);
            var (x, y, over) = PlaceFor(area, m.WorkArea, w - 2 * pad, h - 2 * pad, (int)Math.Round(14 * m.Scale));
            _over = over;
            MoveTo(x - pad, y - pad);
            UpdateOpacity();
            BeginAnimation(OpacityProperty, null);
        }

        // over the filmed area the bar steps back so it hides less, until it is needed
        void UpdateOpacity() => _card.Opacity = _over && _live && !_card.IsMouseOver && !_grabbed ? 0.62 : 1;

        /// <summary>A longer caption mustn't push the buttons off the edge of the screen.</summary>
        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);
            if (_area.HasArea) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (_grabbed || !IsLoaded || ScreenCapture.GetMonitors().Find(m => m.Handle == Native.MonitorFromWindow(Handle, Native.MONITOR_DEFAULTTONEAREST)) is not { } m) return;
                Native.GetWindowRect(Handle, out var r);
                int pad = (int)Math.Round((Pad - 6) * m.Scale), right = m.Bounds.X + m.Bounds.Width;
                if (r.Right - pad > right) MoveTo(r.Left - (r.Right - pad - right), r.Top);
            }));
        }

        /// <summary>True when the point, in screen pixels, is on the bar.</summary>
        internal bool Covers(Native.POINT p)
        {
            Native.GetWindowRect(Handle, out var r);
            return p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
        }

        Native.POINT _from;
        Native.RECT _start;
        bool _grabbed;

        void Grab(object s, MouseButtonEventArgs e)
        {
            Native.GetCursorPos(out _from);
            Native.GetWindowRect(Handle, out _start);
            _grabbed = _card.CaptureMouse();
        }

        void Drag(object s, MouseEventArgs e)
        {
            if (!_grabbed) return;
            if (e.LeftButton != MouseButtonState.Pressed) { _card.ReleaseMouseCapture(); return; }
            Native.GetCursorPos(out var p);
            MoveTo(_start.Left + p.X - _from.X, _start.Top + p.Y - _from.Y);
            Native.GetWindowRect(Handle, out var r);
            int cx = (r.Left + r.Right) / 2, cy = (r.Top + r.Bottom) / 2;
            _over = cx >= _area.X && cx < _area.X + _area.Width && cy >= _area.Y && cy < _area.Y + _area.Height;
        }
    }

    /// <summary>A ring around the pointer at every click. Part of the picture, so viewers see where the click was.</summary>
    public sealed class ClickRing : FloatingWindow
    {
        const double Size = 56;
        readonly Ellipse _ring = new() { Width = 44, Height = 44, StrokeThickness = 3, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        readonly ScaleTransform _scale = new(1, 1);
        readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(12) };
        bool _down;
        Native.POINT _at;
        /// <summary>Where clicks are not for the viewers.</summary>
        internal Func<Native.POINT, bool> Skip;

        public ClickRing() : base(clickThrough: true, filmed: true)
        {
            Width = Height = Size;
            _ring.Stroke = new SolidColorBrush(Color.FromArgb(235, 255, 204, 0));
            _ring.Fill = new SolidColorBrush(Color.FromArgb(70, 255, 204, 0));
            _ring.RenderTransform = _scale;
            Content = new Grid { Children = { _ring } };
            _timer.Tick += (_, _) => Follow();
        }

        public void Run() { Show(); _timer.Start(); }

        void Follow()
        {
            bool down = ((Native.GetAsyncKeyState(1) | Native.GetAsyncKeyState(2)) & 0x8000) != 0;
            Native.GetCursorPos(out var p);
            if (down && !_down && Skip?.Invoke(p) == true) return;
            if (down && (p.X != _at.X || p.Y != _at.Y || !_down))
            {
                _at = p;
                double s = Native.GetDpiForMonitor(Native.MonitorFromPoint(p, Native.MONITOR_DEFAULTTONEAREST), 0, out uint d, out _) == 0 ? d / 96.0 : 1;
                int side = (int)Math.Round(Size * s);
                MoveTo(p.X - side / 2, p.Y - side / 2, side, side);
            }
            if (down == _down) return;
            _down = down;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var time = TimeSpan.FromMilliseconds(down ? 110 : 320);
            var grow = down ? new DoubleAnimation(0.45, 0.8, time) { EasingFunction = ease } : new DoubleAnimation(1.12, time) { EasingFunction = ease };
            _ring.BeginAnimation(OpacityProperty, down ? new DoubleAnimation(1, TimeSpan.FromMilliseconds(40)) : new DoubleAnimation(0, time));
            _scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            _scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        }

        protected override void OnClosed(EventArgs e) { _timer.Stop(); base.OnClosed(e); }
    }
}
