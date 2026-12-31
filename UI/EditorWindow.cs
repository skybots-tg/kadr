using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Kadr.Capture;
using Kadr.Core;
using Kadr.Editor;

namespace Kadr.UI
{
    /// <summary>Standalone markup window (opened from the preview thumbnail or for window shots).</summary>
    public sealed class EditorWindow : Window
    {
        readonly CaptureResult _r;
        readonly AnnotationSurface _surface = new();
        readonly Toolbar _toolbar;
        readonly Grid _stage;
        readonly ScaleTransform _zoom = new();
        readonly Border _paper;
        readonly Image _picture;
        bool _dragging, _changed, _finished;

        public EditorWindow(CaptureResult r)
        {
            _r = r;
            Title = L.T("Кадр — редактор", "Kadr — editor");
            Background = new SolidColorBrush(Color.FromRgb(24, 24, 27));
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var img = r.Base;
            double iw = img.DipWidth, ih = img.DipHeight;
            var wa = SystemParameters.WorkArea;
            Width = Math.Clamp(iw + 160, 1100, Math.Max(1100, wa.Width * 0.9));
            Height = Math.Clamp(ih + 200, 640, Math.Max(640, wa.Height * 0.9));
            MinWidth = 940; MinHeight = 520;
            Icon = App.AppIconImage;
            UseLayoutRounding = true;

            _picture = new Image { Source = img.ScaledBitmap(), Width = iw, Height = ih, Stretch = Stretch.Fill };
            _surface.Env = new RenderEnv { Base = img, BaseOrigin = new Point(0, 0) };
            _surface.Width = iw; _surface.Height = ih;
            _surface.Background = Brushes.Transparent; // receive mouse everywhere on the image
            _surface.Load(r.Annotations.Select(a => a.Clone()));

            var layers = new Grid { Width = iw, Height = ih, ClipToBounds = true };
            layers.Children.Add(_picture);
            layers.Children.Add(_surface);

            _paper = new Border
            {
                Child = layers,
                LayoutTransform = _zoom,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };

            _stage = new Grid { Margin = new Thickness(40, 30, 40, 100), ClipToBounds = false };
            _stage.Children.Add(r.IsWindow ? _paper : Shadow.Under(_paper, 0, blur: 30, depth: 8, opacity: 0.5));

            _toolbar = new Toolbar(_surface, overlay: false);
            _toolbar.CopyClicked += () => Done();
            _toolbar.SaveClicked += SaveAs;
            _toolbar.PinClicked += () => { App.PinImage(Render(), null); _finished = true; Close(); };
            _toolbar.CloseClicked += Close;
            _toolbar.Main.VerticalAlignment = VerticalAlignment.Bottom;
            _toolbar.Main.HorizontalAlignment = HorizontalAlignment.Left;

            var root = new Grid();
            root.Children.Add(_stage);
            root.Children.Add(_toolbar.Main);
            Content = root;
            root.SizeChanged += (_, _) => PlaceBar(root.ActualWidth, keep: false);
            _toolbar.Resized += () => PlaceBar(root.ActualWidth, keep: true);

            _stage.SizeChanged += (_, _) => FitZoom();
            _surface.MouseLeftButtonDown += OnDown;
            _surface.MouseMove += OnMove;
            _surface.MouseLeftButtonUp += OnUp;
            _surface.StateChanged += () => _surface.Cursor = _surface.Tool == Tool.None ? Cursors.Arrow : (_surface.Tool == Tool.Text ? Cursors.IBeam : Cursors.Cross);
            PreviewKeyDown += OnKey;
            _surface.ContentChanged += () => _changed = true;
            Closing += (_, e) => e.Cancel = !ConfirmClose();
            FocusReturn.OnClose(this); // after the question above: it may cancel the closing
            Closed += (_, _) => App.TrimMemorySoon();
            if (_surface.Tool == Tool.None) _surface.Tool = Tool.Arrow;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var hwnd = new WindowInteropHelper(this).Handle;
            int dark = 1;
            Native.DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, 4);
            int caption = 0x001B1818; // COLORREF 0x00BBGGRR
            Native.DwmSetWindowAttribute(hwnd, 35 /* DWMWA_CAPTION_COLOR */, ref caption, 4);
        }

        double _barX = double.NaN;

        /// <summary>In the middle of the window; when a tool opens, the bar grows to the right and nothing slips from under the pointer.</summary>
        void PlaceBar(double width, bool keep)
        {
            double w = _toolbar.Main.ActualWidth;
            if (w == 0 || width == 0) return;
            if (!keep || double.IsNaN(_barX)) _barX = (width - w) / 2;
            _toolbar.Main.Margin = new Thickness(Math.Max(8, Math.Min(_barX, width - w - 8)), 0, 0, 26);
        }

        void FitZoom()
        {
            double aw = Math.Max(50, _stage.ActualWidth), ah = Math.Max(50, _stage.ActualHeight);
            // "actual size" is one image pixel per screen pixel, whatever monitor the shot came from
            double actual = _r.Base.Scale / VisualTreeHelper.GetDpi(this).DpiScaleX;
            double z = Math.Min(actual, Math.Min(aw / _r.Base.DipWidth, ah / _r.Base.DipHeight));
            _zoom.ScaleX = _zoom.ScaleY = z;
            RenderOptions.SetBitmapScalingMode(_picture, z == actual ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        }

        /// <summary>Closing with fresh markup asks first. True: go on and close.</summary>
        bool ConfirmClose()
        {
            if (_finished || App.Exiting) return true;
            _surface.EndTextEdit();
            if (!_changed || !_surface.CanUndo && !_surface.HasContent) return true;
            bool file = _r.SavedPath != null && File.Exists(_r.SavedPath);
            var w = new ConfirmWindow(
                L.T("Сохранить пометки?", "Keep your markup?"),
                file ? L.T("Снимок обновится в папке и в буфере обмена.", "The file in the folder and the clipboard will be updated.")
                     : L.T("Снимок с пометками попадёт в буфер обмена.", "The marked-up shot goes to the clipboard."),
                file ? L.T("Сохранить", "Save") : L.T("Копировать", "Copy"),
                L.T("Не сохранять", "Discard"), L.T("Отмена", "Cancel")) { Owner = this };
            w.ShowDialog();
            return w.Result switch { ConfirmWindow.Answer.Keep => Keep(), ConfirmWindow.Answer.Discard => true, _ => false };
        }

        void OnDown(object s, MouseButtonEventArgs e)
        {
            _toolbar.CloseChoice();
            var p = e.GetPosition(_surface);
            if (_surface.OnDown(p, Keyboard.Modifiers, e.ClickCount))
            {
                if (!_surface.IsEditingText) { _dragging = true; _surface.CaptureMouse(); }
                e.Handled = true;
            }
        }

        void OnMove(object s, MouseEventArgs e)
        {
            var p = e.GetPosition(_surface);
            if (_dragging) { _surface.OnMove(p, Keyboard.Modifiers); return; }
            var c = _surface.CursorAt(p);
            _surface.Cursor = c ?? (_surface.Tool == Tool.None ? Cursors.Arrow : (_surface.Tool == Tool.Text ? Cursors.IBeam : Cursors.Cross));
        }

        void OnUp(object s, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            _surface.ReleaseMouseCapture();
            _surface.OnUp(e.GetPosition(_surface));
        }

        void OnKey(object s, KeyEventArgs e)
        {
            if (_surface.IsEditingText) return;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var mods = Keyboard.Modifiers;
            bool ctrl = (mods & ModifierKeys.Control) != 0;
            e.Handled = true;
            if (key == Key.Escape) Close();
            else if (key == Key.Enter || (ctrl && key == Key.C)) Done();
            else if (ctrl && key == Key.S) SaveAs();
            else if (ctrl && (key == Key.Y || (key == Key.Z && (mods & ModifierKeys.Shift) != 0))) _surface.Redo();
            else if (ctrl && key == Key.Z) _surface.Undo();
            else if (key == Key.Delete || key == Key.Back) _surface.DeleteSelected();
            else if (!ctrl && _toolbar.HandleKey(key)) { }
            else e.Handled = false;
        }

        PixelImage Render()
        {
            _surface.EndTextEdit();
            var b = _r.Base;
            if (!_surface.Items.Any(a => !a.IsEmpty)) return b;
            var overlay = AnnotationSurface.RenderOverlay(_surface.Items, _surface.Env, new Int32Rect(0, 0, b.Width, b.Height), b.Scale);
            return b.CompositeOver(overlay);
        }

        void Done()
        {
            if (!Keep()) return;
            _finished = true;
            Close();
        }

        /// <summary>False when the markup got neither into the clipboard nor into the file: the window must stay open then.</summary>
        bool Keep()
        {
            var img = Render();
            bool kept = Output.CopyToClipboard(img);
            if (!kept) Welcome.ClipboardBusy();
            // keep the auto-saved file in sync with the edits
            if (_r.SavedPath != null && File.Exists(_r.SavedPath))
            {
                try { Output.WriteFile(_r.SavedPath, img); kept = true; }
                catch (Exception ex) { App.Log(ex); Welcome.ShowNotice(L.T("Файл не обновился", "The file wasn't updated"), ex.Message); }
            }
            _r.Image = img;
            _r.Annotations = _surface.CloneItems(new Vector());
            return kept;
        }

        void SaveAs()
        {
            string path;
            try { path = Output.SaveAs(Render(), this); }
            catch (Exception ex) { App.Log(ex); Welcome.ShowNotice(L.T("Не удалось сохранить", "Couldn't save"), ex.Message); return; }
            if (path == null) return;
            _finished = true;
            Close();
        }
    }
}
