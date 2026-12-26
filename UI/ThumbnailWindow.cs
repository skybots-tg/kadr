using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Kadr.Capture;
using Kadr.Core;
using Kadr.Editor;

namespace Kadr.UI
{
    /// <summary>macOS-style floating preview in the screen corner: drag it out, click to edit, swipe to dismiss.</summary>
    public sealed class ThumbnailWindow : Window
    {
        static readonly List<ThumbnailWindow> Open = new();
        const double EdgeMargin = 18, MaxW = 220, MaxH = 150, Pad = 20;
        const double MinW = 180, MinH = 88; // room for the buttons, whatever the shot's shape

        readonly CaptureResult _r;
        readonly DispatcherTimer _timer;
        readonly Grid _card;
        readonly Grid _hoverLayer, _playMark;
        readonly TranslateTransform _tt = new();
        Point _downScreen;
        bool _down, _dragging, _closing;
        MonitorInfo _mon;
        IntPtr _hwnd;
        int _x, _y, _targetY, _w, _h;   // physical pixels
        DispatcherTimer _slide;

        public ThumbnailWindow(CaptureResult r)
        {
            _r = r;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            Title = L.T("Кадр — миниатюра", "Kadr — thumbnail");

            var img = r.Image;
            double iw = img.Width / img.Scale, ih = img.Height / img.Scale;
            double k = Math.Min(1, Math.Min(MaxW / iw, MaxH / ih)); // small shots keep their size: enlarged they only blur
            double w = Math.Max(MinW, iw * k), h = Math.Max(MinH, ih * k);

            var picture = new Image { Source = img.Bitmap, Width = iw * k, Height = ih * k, Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(picture, k == 1 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);

            _card = new Grid { Width = w, Height = h, RenderTransform = _tt, Cursor = Cursors.Hand, UseLayoutRounding = true, Background = Brushes.Transparent };
            if (r.IsWindow) _card.Children.Add(picture); // brings its own corners and shadow
            else
            {
                _card.Children.Add(Shadow.Plate(10, blur: 22, depth: 6, opacity: 0.45, Color.FromRgb(30, 30, 30)));
                var clip = new Grid { Background = new SolidColorBrush(Color.FromRgb(30, 30, 32)), Clip = new RectangleGeometry(new Rect(0, 0, w, h), 10, 10) };
                clip.Children.Add(picture);
                _card.Children.Add(clip);
                _card.Children.Add(new Border { CornerRadius = new CornerRadius(10), BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), BorderThickness = new Thickness(1), IsHitTestVisible = false });
            }

            _hoverLayer = new Grid { Opacity = 0, IsHitTestVisible = true };
            double round = 10;
            if (r.IsWindow)
            {
                // buttons sit on the window itself, not on the shadow around it
                var m = ShadowMargin(img, k / img.Scale);
                bool room = w == iw * k && w - m.Left - m.Right >= MinW - 20 && h - m.Top - m.Bottom >= MinH - 8;
                if (room) _hoverLayer.Margin = m;
                round = room ? Math.Round(16 * k) : 10;
            }
            _hoverLayer.Children.Add(new Border { CornerRadius = new CornerRadius(round), Background = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)) });
            bool video = r.VideoPath != null;
            var center = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            center.Children.Add(video
                ? Chip(L.T("Смотреть", "Play"), Icons.Play, OpenVideo)
                : Chip(L.T("Изменить", "Edit"), Icons.Edit, () => OpenEditor()));
            center.Children.Add(Chip(L.T("Копировать", "Copy"), Icons.Copy, () => { if (video ? Output.CopyFileToClipboard(_r.VideoPath) : Output.CopyToClipboard(_r.Image)) Flash(L.T("Скопировано", "Copied")); else Welcome.ClipboardBusy(); }));
            _hoverLayer.Children.Add(center);
            _hoverLayer.Children.Add(Round(Icons.Close, HorizontalAlignment.Left, VerticalAlignment.Top, L.T("Закрыть", "Close"), () => Dismiss(true)));
            _hoverLayer.Children.Add(video
                ? Round(Icons.Trash, HorizontalAlignment.Right, VerticalAlignment.Top, L.T("Удалить в корзину", "Move to the Recycle Bin"), DeleteVideo)
                : Round(Icons.Pin, HorizontalAlignment.Right, VerticalAlignment.Top, L.T("Закрепить", "Pin"), () => { App.PinImage(_r.Image, null); Dismiss(false); }));
            _hoverLayer.Children.Add(Round(Icons.Folder, HorizontalAlignment.Right, VerticalAlignment.Bottom, L.T("Показать в папке", "Show in folder"), () => { App.RevealInExplorer(EnsureFile()); Dismiss(false); }));
            if (video)
            {
                _playMark = PlayMark(r.VideoLength);
                _card.Children.Add(_playMark);
            }
            _card.Children.Add(_hoverLayer);

            Content = new Border { Padding = new Thickness(Pad), Child = _card, Background = Brushes.Transparent };

            _card.MouseEnter += (_, _) => { _timer.Stop(); _hoverLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120))); _playMark?.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(120))); };
            _card.MouseLeave += (_, _) => { if (!_down && !_closing) _timer.Start(); _hoverLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(160))); _playMark?.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160))); };
            _card.MouseLeftButtonDown += OnDown;
            _card.MouseMove += OnMove;
            _card.MouseLeftButtonUp += OnUp;
            _card.LostMouseCapture += (_, _) => CancelPress(); // Alt+Tab, an admin prompt: no button-up will come

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(video ? 10 : 6) };
            _timer.Tick += (_, _) => { _timer.Stop(); Dismiss(true); };
        }

        /// <summary>What tells a video from a picture: a play triangle and how long it is.</summary>
        static Grid PlayMark(TimeSpan length)
        {
            var g = new Grid { IsHitTestVisible = false };
            var play = Icons.Solid(Icons.Play, 20, Brushes.White);
            play.Margin = new Thickness(3, 0, 0, 0); // a triangle looks centred a little to the right
            g.Children.Add(new Border
            {
                Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = new SolidColorBrush(Color.FromArgb(190, 30, 30, 34)), Child = play,
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            });
            g.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Color.FromArgb(190, 30, 30, 34)), Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock { Text = RecordingBar.Format(length), Foreground = Brushes.White, FontSize = 11.5, FontWeight = FontWeights.SemiBold, FontFamily = KFonts.Family, Padding = new Thickness(0, 0, 1, 0) },
            });
            return g;
        }

        void OpenVideo()
        {
            Dismiss(false);
            App.PlayVideo(_r.VideoPath);
        }

        void DeleteVideo()
        {
            Dismiss(true);
            try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(_r.VideoPath, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
            catch (Exception ex) { App.Log(ex); Welcome.ShowNotice(L.T("Не удалось удалить видео", "Couldn't delete the video"), ex.Message); }
        }

        /// <summary>How far the opaque window is from the picture's edges, in on-screen units.</summary>
        static Thickness ShadowMargin(PixelImage img, double unit)
        {
            int cx = img.Width / 2, cy = img.Height / 2, l = 0, t = 0, r = 0, b = 0;
            bool Solid(int x, int y) => img.Pixels[(y * img.Width + x) * 4 + 3] > 200;
            while (l < cx && !Solid(l, cy)) l++;
            while (t < cy && !Solid(cx, t)) t++;
            while (r < cx && !Solid(img.Width - 1 - r, cy)) r++;
            while (b < cy && !Solid(cx, img.Height - 1 - b)) b++;
            return new Thickness(l * unit, t * unit, r * unit, b * unit);
        }

        FrameworkElement Chip(string text, string icon, Action act)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(Icons.Make(icon, 13));
            sp.Children.Add(new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 0, 0, 1), Padding = new Thickness(0, 0, 1, 0) /* rounding must not cut the last letter */, FontFamily = KFonts.Family, VerticalAlignment = VerticalAlignment.Center });
            var b = new Border
            {
                Child = sp, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5, 12, 6), Margin = new Thickness(0, 3, 0, 3),
                Background = new SolidColorBrush(Color.FromArgb(215, 36, 36, 40)), BorderBrush = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)), BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            b.MouseEnter += (_, _) => b.Background = new SolidColorBrush(AnnotationSurface.Accent);
            b.MouseLeave += (_, _) => b.Background = new SolidColorBrush(Color.FromArgb(215, 36, 36, 40));
            b.MouseLeftButtonDown += (_, e) => e.Handled = true;
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; act(); };
            return b;
        }

        FrameworkElement Round(string icon, HorizontalAlignment ha, VerticalAlignment va, string tip, Action act)
        {
            var b = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Child = Icons.Make(icon, 12, Brushes.White, 2.2),
                Background = new SolidColorBrush(Color.FromArgb(225, 36, 36, 40)), BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), BorderThickness = new Thickness(1),
                HorizontalAlignment = ha, VerticalAlignment = va, Margin = new Thickness(6), ToolTip = tip,
            };
            b.MouseEnter += (_, _) => b.Background = new SolidColorBrush(AnnotationSurface.Accent);
            b.MouseLeave += (_, _) => b.Background = new SolidColorBrush(Color.FromArgb(225, 36, 36, 40));
            b.MouseLeftButtonDown += (_, e) => e.Handled = true;
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; act(); };
            return b;
        }

        void Flash(string text)
        {
            var t = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(235, 52, 199, 89)), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 4, 10, 5),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
                Child = new TextBlock { Text = "✓ " + text, Padding = new Thickness(0, 0, 1, 0), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 12, FontFamily = KFonts.Family },
            };
            _card.Children.Add(t);
            var a = new DoubleAnimationUsingKeyFrames();
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(900))));
            a.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1200))));
            a.Completed += (_, _) => _card.Children.Remove(t);
            t.BeginAnimation(OpacityProperty, a);
        }

        string EnsureFile()
        {
            if (_r.VideoPath != null) return _r.VideoPath;
            if (_r.SavedPath == null || !System.IO.File.Exists(_r.SavedPath)) _r.SavedPath = Output.SaveTemp(_r.Image);
            return _r.SavedPath;
        }

        void OpenEditor()
        {
            Dismiss(false);
            var ed = new EditorWindow(_r);
            ed.Show();
            Native.ForceForeground(new WindowInteropHelper(ed).Handle);
            ed.Activate();
        }

        // ------------------------------------------------------------------ drag / swipe

        void OnDown(object s, MouseButtonEventArgs e)
        {
            Press(PointToScreen(e.GetPosition(this)));
            _card.CaptureMouse();
        }

        void Press(Point screen)
        {
            _down = true;
            _dragging = false;
            _tt.BeginAnimation(TranslateTransform.XProperty, null); // a finished animation would keep overriding the swipe
            _tt.X = 0;
            _downScreen = screen;
            _timer.Stop();
        }

        /// <summary>The press ended without a proper button-up: back to where it was, and on with the countdown.</summary>
        void CancelPress()
        {
            if (!_down) return;
            _down = _dragging = false;
            _card.ReleaseMouseCapture();
            SlideBack();
        }

        void SlideBack()
        {
            _tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(_tt.X, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase() });
            _timer.Start();
        }

        void OnMove(object s, MouseEventArgs e)
        {
            if (!_down) return;
            if (e.LeftButton != MouseButtonState.Pressed) { CancelPress(); return; } // a drag begun now would have nothing to end it
            var now = PointToScreen(e.GetPosition(this));
            var d = now - _downScreen;
            var dpi = VisualTreeHelper.GetDpi(this);
            double dx = d.X / dpi.DpiScaleX, dy = d.Y / dpi.DpiScaleY;
            if (!_dragging && (Math.Abs(dx) > 6 || Math.Abs(dy) > 6))
            {
                if (dx > 0 && Math.Abs(dx) > Math.Abs(dy) * 1.2)
                {
                    _dragging = true; // swipe right to dismiss
                }
                else
                {
                    // drag the file out to another app
                    _down = false;
                    _card.ReleaseMouseCapture();
                    var data = new DataObject();
                    data.SetFileDropList(new System.Collections.Specialized.StringCollection { EnsureFile() });
                    if (_r.VideoPath == null) data.SetImage(_r.Image.FlattenOn(Colors.White));
                    Opacity = 0.5;
                    var dropped = DragDropEffects.None;
                    try { dropped = DragDrop.DoDragDrop(_card, data, DragDropEffects.Copy | DragDropEffects.Move); } catch (Exception ex) { App.Log(ex); }
                    Opacity = 1;
                    if (dropped != DragDropEffects.None) Dismiss(false);
                    else _timer.Start(); // dropped nowhere: the shot is still wanted
                    return;
                }
            }
            if (_dragging) _tt.X = Math.Max(0, dx);
        }

        void OnUp(object s, MouseButtonEventArgs e)
        {
            if (!_down) return;
            _down = false;
            _card.ReleaseMouseCapture();
            if (_dragging)
            {
                _dragging = false;
                EndSwipe();
                return;
            }
            if (_r.VideoPath != null) OpenVideo(); else OpenEditor();
        }

        void EndSwipe()
        {
            if (_tt.X > 60) Dismiss(true);
            else SlideBack();
        }

        // ------------------------------------------------------------------ show / hide

        public void ShowAnimated()
        {
            _mon = _r.Monitor ?? ScreenCapture.MonitorUnderCursor(ScreenCapture.GetMonitors());
            _tt.X = MaxW + 2 * Pad; // starts out of sight, so nothing flashes before the window is in place
            Show();
            _hwnd = new WindowInteropHelper(this).Handle;
            UpdateLayout();
            _w = (int)Math.Ceiling(ActualWidth * _mon.Scale);
            _h = (int)Math.Ceiling(ActualHeight * _mon.Scale);
            var wa = _mon.WorkArea;
            _x = wa.X + wa.Width - _w - (int)((EdgeMargin - Pad) * _mon.Scale);

            Open.RemoveAll(t => t._closing);
            // a full column makes room by letting the oldest go
            while (Open.FindAll(SameMonitor) is { Count: > 0 } column && ColumnHeight(column) + _h > wa.Height) column[0].Dismiss(false);
            Open.Add(this);
            _y = _targetY = SlotOf(this);
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, _x, _y, _w, _h, Native.SWP_NOACTIVATE);

            var ease = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut };
            _tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(ActualWidth, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = ease });
            _timer.Start();
        }

        bool SameMonitor(ThumbnailWindow t) => t._mon != null && t._mon.Bounds == _mon.Bounds;

        // neighbours share the transparent margin around the cards
        int Step(ThumbnailWindow t) => t._h - (int)(Pad * _mon.Scale);
        int ColumnHeight(List<ThumbnailWindow> column) { int sum = 0; foreach (var t in column) sum += Step(t); return sum; }

        /// <summary>Top of the window for its place in the column: the oldest at the bottom, newer ones above.</summary>
        static int SlotOf(ThumbnailWindow w)
        {
            var wa = w._mon.WorkArea;
            int y = wa.Y + wa.Height - w._h - (int)((EdgeMargin - Pad) * w._mon.Scale);
            foreach (var t in Open)
            {
                if (t == w) break;
                if (w.SameMonitor(t)) y -= w.Step(t);
            }
            return y;
        }

        /// <summary>Close the gap a dismissed preview left; otherwise the next one would land on top of another.</summary>
        static void Settle()
        {
            foreach (var t in Open)
            {
                int y = SlotOf(t);
                if (y != t._targetY) t.SlideTo(y);
            }
        }

        void SlideTo(int y)
        {
            _targetY = y;
            _slide?.Stop();
            int from = _y;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            _slide = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(8) };
            _slide.Tick += (_, _) =>
            {
                double p = Math.Min(1, clock.Elapsed.TotalMilliseconds / 220);
                double e = 1 - Math.Pow(1 - p, 3);
                _y = (int)Math.Round(from + (y - from) * e);
                Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, _x, _y, 0, 0, 0x0001 /*NOSIZE*/ | Native.SWP_NOACTIVATE);
                if (p >= 1) _slide.Stop();
            };
            _slide.Start();
        }

        public void Dismiss(bool animate)
        {
            if (_closing) return;
            _closing = true;
            _timer.Stop();
            _slide?.Stop();
            Open.Remove(this);
            Settle();
            if (!animate) { Close(); return; }
            var a = new DoubleAnimation(_tt.X, ActualWidth + 20, TimeSpan.FromMilliseconds(240)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            a.Completed += (_, _) => Close();
            _tt.BeginAnimation(TranslateTransform.XProperty, a);
        }

        public static void DismissAll()
        {
            foreach (var t in Open.ToArray()) t.Dismiss(false);
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            App.TrimMemorySoon();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var hwnd = new WindowInteropHelper(this).Handle;
            Native.HideFromCapture(this); // like on a Mac, the preview never gets into the next shot
            long ex = Native.GetExStyle(hwnd);
            Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW));
        }
    }
}
