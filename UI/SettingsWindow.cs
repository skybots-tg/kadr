using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Kadr.Core;
using Kadr.Editor;

namespace Kadr.UI
{
    public sealed class SettingsWindow : DarkWindow
    {
        static SettingsWindow _open;
        readonly StackPanel _hotkeyCard = new();
        Border _recordingChip;

        public static void ShowSingle()
        {
            if (_open != null) { _open.Activate(); return; }
            _open = new SettingsWindow();
            _open.Closed += (_, _) => _open = null;
            _open.Show();
            Native.ForceForeground(new System.Windows.Interop.WindowInteropHelper(_open).Handle);
            _open.Activate();
        }

        /// <summary>Content without the scroll viewer — used to render README images.</summary>
        public StackPanel PromoRoot { get; private set; }
        public static SettingsWindow CreateForPromo() => new();

        SettingsWindow()
        {
            Title = L.T("Кадр — настройки", "Kadr — settings");
            Width = 600; Height = 760; MinWidth = 520; MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var root = new StackPanel { Margin = new Thickness(28, 22, 28, 28) };

            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) };
            if (App.AppIconImage != null) head.Children.Add(new Image { Source = App.AppIconImage, Width = 44, Height = 44, Margin = new Thickness(0, 0, 14, 0) });
            var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(Text(L.AppName, 22, weight: FontWeights.SemiBold));
            titles.Children.Add(Text(L.T($"Скриншоты и запись экрана как на Mac · версия {Installer.Version}", $"macOS-style screenshots and screen recording · version {Installer.Version}"), 12.5, dim: true));
            head.Children.Add(titles);
            root.Children.Add(head);

            // hotkeys
            root.Children.Add(Section(L.T("Горячие клавиши", "Hotkeys"), L.T("Нажмите на сочетание и введите новое. Esc — отмена, Backspace — удалить.", "Click a shortcut and press a new one. Esc cancels, Backspace removes.")));
            root.Children.Add(Card(_hotkeyCard));
            BuildHotkeys();
            var reset = Link(L.T("Вернуть стандартные", "Restore defaults"));
            reset.MouseLeftButtonUp += (_, _) =>
            {
                Settings.Current.Hotkeys = Hotkeys.Defaults();
                Commit(customized: false);
            };
            reset.Margin = new Thickness(4, 8, 0, 0);
            root.Children.Add(reset);

            // after capture
            var s = Settings.Current;
            root.Children.Add(Section(L.T("После снимка", "After capture")));
            var folderRow = FolderRow();
            root.Children.Add(Card(
                ToggleRow(L.T("Копировать в буфер обмена", "Copy to clipboard"), L.T("PNG с прозрачностью — вставляется в мессенджеры и документы", "PNG with transparency — pastes into chats and documents"), s.CopyToClipboard, v => s.CopyToClipboard = v),
                ToggleRow(L.T("Сохранять в папку", "Save to folder"), null, s.SaveToFolder, v => s.SaveToFolder = v),
                folderRow,
                FormatRows(),
                ToggleRow(L.T("Показывать миниатюру", "Show thumbnail"), L.T("Карточка в углу: клик — редактор, можно перетащить в чат", "Corner card: click to edit, drag into a chat"), s.ShowThumbnail, v => s.ShowThumbnail = v),
                ToggleRow(L.T("Звук затвора", "Shutter sound"), null, s.PlaySound, v => s.PlaySound = v)));

            root.Children.Add(Section(L.T("Снимок", "Capture")));
            root.Children.Add(Card(
                ToggleRow(L.T("Тень у снимков окон", "Window shot shadow"), L.T("Мягкая тень, как на Mac. Alt+клик — без тени", "Soft macOS-style shadow. Alt+click — no shadow"), s.WindowShadow, v => s.WindowShadow = v),
                CornersRow(),
                ToggleRow(L.T("Лупа при выделении", "Magnifier while selecting"), L.T("Увеличение, координаты и цвет пикселя под курсором", "Zoom, coordinates and pixel color under the cursor"), s.ShowMagnifier, v => s.ShowMagnifier = v)));

            root.Children.Add(Section(L.T("Запись видео", "Video recording"), L.T("Файл MP4 в той же папке. Звук компьютера и микрофон включаются на панели перед записью.", "An MP4 file in the same folder. Computer sound and the microphone are switched on the bar before recording.")));
            root.Children.Add(Card(
                VideoQualityRow(),
                VideoFpsRow(),
                ToggleRow(L.T("Отсчёт перед записью", "Countdown before recording"), L.T("Три секунды, чтобы приготовиться. Щелчок по цифре — начать сразу", "Three seconds to get ready. Click the number to start at once"), s.RecordCountdown, v => s.RecordCountdown = v),
                ToggleRow(L.T("Показывать курсор", "Show the pointer"), null, s.RecordCursor, v => s.RecordCursor = v),
                ToggleRow(L.T("Подсвечивать клики", "Highlight clicks"), L.T("Кольцо вокруг курсора при нажатии, видно и на экране, и в видео", "A ring around the pointer on every click, both on the screen and in the video"), s.RecordClicks, v => s.RecordClicks = v)));

            root.Children.Add(Section(L.T("Система", "System")));
            var sys = new System.Collections.Generic.List<UIElement>
            {
                ToggleRow(L.T("Запускать вместе с Windows", "Start with Windows"), null, Installer.AutoStart, v => Installer.AutoStart = v),
                ToggleRow(L.T("Обновлять автоматически", "Update automatically"), L.T("Новые версии с GitHub ставятся сами, когда вы не делаете снимок", "New versions from GitHub install themselves while you are not capturing"), s.AutoUpdate, v => s.AutoUpdate = v),
                UpdateRow(),
                LanguageRow(),
            };
            if (Installer.IsInstalledCopy)
            {
                var un = new PillButton(L.T("Удалить Кадр", "Uninstall Kadr"), primary: false, danger: true) { HorizontalAlignment = HorizontalAlignment.Right };
                un.Click += () => App.ConfirmUninstall(this);
                sys.Add(Row(L.T("Удаление", "Uninstall"), L.T("Снимки в папке останутся", "Your screenshots stay in the folder"), un));
            }
            root.Children.Add(Card(sys.ToArray()));

            var gh = Link(L.T("Кадр на GitHub", "Kadr on GitHub"));
            gh.Margin = new Thickness(4, 16, 0, 0);
            gh.MouseLeftButtonUp += (_, _) => { try { Process.Start(new ProcessStartInfo("https://github.com/skybots-tg/kadr") { UseShellExecute = true }); } catch { } };
            root.Children.Add(gh);

            var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            scroll.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), Application.Current.Resources["SlimScrollBar"]);
            Content = scroll;
            PromoRoot = root;
            FocusReturn.OnClose(this);
            Closed += (_, _) => { App.Instance?.Hook?.StopRecording(); Settings.Save(); };
            Deactivated += (_, _) => CancelRecording();
        }

        // ------------------------------------------------------------------ building blocks

        static FrameworkElement Section(string title, string sub = null)
        {
            var sp = new StackPanel { Margin = new Thickness(4, 18, 0, 8) };
            sp.Children.Add(Text(title, 14, weight: FontWeights.SemiBold));
            if (sub != null) sp.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = TextDim, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap });
            return sp;
        }

        static Border Card(params UIElement[] rows)
        {
            var sp = new StackPanel();
            for (int i = 0; i < rows.Length; i++)
            {
                if (i > 0) sp.Children.Add(new Border { Height = 1, Background = Theme.Hairline, Margin = new Thickness(16, 0, 16, 0) });
                sp.Children.Add(rows[i]);
            }
            return Card(sp);
        }

        static Border Card(StackPanel content) => new()
        {
            Background = new SolidColorBrush(CardColor), CornerRadius = new CornerRadius(12),
            BorderBrush = Theme.Hairline, BorderThickness = new Thickness(1), Child = content,
        };

        static Grid Row(string title, string sub, UIElement right)
        {
            var g = new Grid { Margin = new Thickness(16, 12, 16, 12), MinHeight = 26 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            left.Children.Add(Text(title, 13.5));
            if (sub != null) left.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = TextDim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            g.Children.Add(left);
            if (right is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(right, 1);
            g.Children.Add(right);
            return g;
        }

        static Grid ToggleRow(string title, string sub, bool value, Action<bool> set)
        {
            var t = new ToggleSwitch(value);
            t.Toggled += v => { set(v); Settings.Save(); };
            return Row(title, sub, t);
        }

        static TextBlock Link(string text)
        {
            var t = new TextBlock { Text = text, FontSize = 12.5, Foreground = new SolidColorBrush(Color.FromRgb(100, 170, 255)), Cursor = Cursors.Hand };
            t.MouseEnter += (_, _) => t.TextDecorations = TextDecorations.Underline;
            t.MouseLeave += (_, _) => t.TextDecorations = null;
            return t;
        }

        Grid UpdateRow()
        {
            var status = new TextBlock { FontSize = 12, Foreground = TextDim, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            void Status(string t) { status.Text = t; status.Visibility = Visibility.Visible; }
            var btn = new PillButton(L.T("Проверить", "Check"), false);
            bool busy = false;
            btn.Click += async () =>
            {
                if (busy) return;
                busy = true;
                try
                {
                    Status(L.T("Проверяю…", "Checking…"));
                    var r = await Updater.FindNewerAsync();
                    Settings.Current.LastUpdateCheck = DateTime.Now;
                    if (r == null) { Status(L.T("У вас последняя версия", "You have the latest version")); return; }
                    if (!Installer.IsInstalledCopy)
                    {
                        Status(L.T($"Доступна версия {r.Version} — откройте страницу релиза", $"Version {r.Version} is available — see the release page"));
                        Process.Start(new ProcessStartInfo(r.PageUrl) { UseShellExecute = true });
                        return;
                    }
                    var progress = new Progress<double>(p => Status(L.T($"Скачиваю {r.Version}… {Math.Round(p * 100)}%", $"Downloading {r.Version}… {Math.Round(p * 100)}%")));
                    var path = await Updater.DownloadAsync(r, progress);
                    Status(L.T("Устанавливаю и перезапускаю…", "Installing and restarting…"));
                    await System.Threading.Tasks.Task.Delay(400);
                    Close();
                    App.Instance.ApplyUpdate(r, path);
                }
                catch (Exception ex)
                {
                    App.Log(ex);
                    Status(L.T("Не удалось: ", "Failed: ") + ex.Message);
                }
                finally { busy = false; }
            };
            var g = Row(L.T($"Версия {Installer.Version}", $"Version {Installer.Version}"), null, btn);
            ((StackPanel)g.Children[0]).Children.Add(status);
            return g;
        }

        Grid LanguageRow()
        {
            var seg = new Segmented(new (FrameworkElement, string)[]
            {
                (new TextBlock { Text = "Русский", FontSize = 12.5, Foreground = Brushes.White }, null),
                (new TextBlock { Text = "English", FontSize = 12.5, Foreground = Brushes.White }, null),
            }, null);
            seg.Selected = L.En ? 1 : 0;
            seg.Picked += i =>
            {
                if (i == seg.Selected) return;
                Settings.Current.Language = i == 1 ? "en" : "ru";
                Settings.Save();
                App.Instance.ApplyLanguage();
                // the window is built from strings once: reopen it in the new language
                Close();
                Dispatcher.BeginInvoke(ShowSingle);
            };
            return Row(L.T("Язык", "Language"), null, seg);
        }

        static Grid CornersRow()
        {
            var seg = new Segmented(new (FrameworkElement, string)[]
            {
                (new TextBlock { Text = L.T("Классика", "Classic"), FontSize = 12.5, Foreground = Brushes.White }, L.T("Как в macOS до 26-й версии", "As in macOS before 26")),
                (new TextBlock { Text = "macOS 26", FontSize = 12.5, Foreground = Brushes.White }, L.T("Круглее, как в macOS 26", "Rounder, as in macOS 26")),
            }, null);
            seg.Selected = Settings.Current.WindowCorners == 0 ? 0 : 1;
            seg.Picked += i => { seg.Selected = i; Settings.Current.WindowCorners = i; Settings.Save(); };
            return Row(L.T("Скругление углов окна", "Window corners"), L.T("Одинаковое для окон любого размера", "Same for windows of any size"), seg);
        }

        static TextBlock SegText(string t) => new() { Text = t, FontSize = 12.5, Foreground = Brushes.White };

        static Grid VideoQualityRow()
        {
            var s = Settings.Current;
            var seg = new Segmented(new (FrameworkElement, string)[]
            {
                (SegText(L.T("Максимум", "Maximum")), L.T("Для монтажа и мелкого текста в движении, самый крупный файл", "For editing and small moving text, the largest file")),
                (SegText(L.T("Высокое", "High")), L.T("Чёткая картинка при разумном размере", "Crisp picture at a sensible size")),
                (SegText(L.T("Компактно", "Compact")), L.T("Чтобы быстро отправить в чат", "Quick to send in a chat")),
            }, null) { Selected = Math.Clamp(s.VideoQuality, 0, 2) };
            seg.Picked += i => { seg.Selected = s.VideoQuality = i; Settings.Save(); };
            return Row(L.T("Качество видео", "Video quality"), L.T("Размер кадра всегда как на экране", "The frame is always as large as on the screen"), seg);
        }

        static Grid VideoFpsRow()
        {
            var s = Settings.Current;
            var seg = new Segmented(new (FrameworkElement, string)[]
            {
                (SegText("30"), L.T("Легче файл, хватает для инструкций", "Smaller file, enough for tutorials")), (SegText("60"), L.T("Плавное движение", "Smooth motion")),
            }, null) { Selected = s.VideoFps == 30 ? 0 : 1 };
            seg.Picked += i => { seg.Selected = i; s.VideoFps = i == 0 ? 30 : 60; Settings.Save(); };
            return Row(L.T("Кадров в секунду", "Frames per second"), null, seg);
        }

        /// <summary>File format, and the JPEG quality under it while JPEG is picked.</summary>
        static StackPanel FormatRows()
        {
            var s = Settings.Current;
            var quality = new Segmented(new (FrameworkElement, string)[]
            {
                (SegText(L.T("Максимум", "Maximum")), L.T("Почти без потерь, самый крупный файл", "Nearly lossless, the largest file")),
                (SegText(L.T("Высокое", "High")), L.T("Чёткий текст при меньшем размере", "Crisp text at a smaller size")),
                (SegText(L.T("Компактно", "Compact")), L.T("Самый лёгкий файл, цветной текст мягче", "Smallest file, coloured text is softer")),
            }, null) { Selected = Math.Clamp(s.JpegQuality, 0, 2) };
            quality.Picked += i => { quality.Selected = s.JpegQuality = i; Settings.Save(); };
            var qualityRow = new StackPanel { Visibility = s.FileFormat == 1 ? Visibility.Visible : Visibility.Collapsed };
            qualityRow.Children.Add(new Border { Height = 1, Background = Theme.Hairline, Margin = new Thickness(16, 0, 16, 0) });
            qualityRow.Children.Add(Row(L.T("Качество JPEG", "JPEG quality"), L.T("Снимки окон с тенью остаются в PNG", "Window shots with a shadow stay PNG"), quality));

            var format = new Segmented(new (FrameworkElement, string)[]
            {
                (SegText("PNG"), L.T("Без потерь", "Lossless")), (SegText("JPEG"), L.T("Меньше места для фото и видеокадров", "Takes less space for photos and video frames")),
            }, null) { Selected = s.FileFormat == 1 ? 1 : 0 };
            format.Picked += i =>
            {
                format.Selected = s.FileFormat = i;
                Settings.Save();
                qualityRow.Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed;
            };
            var block = new StackPanel();
            block.Children.Add(Row(L.T("Формат файлов", "File format"), L.T("PNG сохраняет экран точно, пиксель в пиксель", "PNG keeps the screen exactly, pixel for pixel"), format));
            block.Children.Add(qualityRow);
            return block;
        }

        Grid FolderRow()
        {
            var path = new TextBlock { FontSize = 12, Foreground = TextDim, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 260, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            void Refresh() { path.Text = Settings.Current.Folder; path.ToolTip = Settings.Current.Folder; }
            Refresh();
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            btns.Children.Add(path);
            var open = new PillButton(L.T("Открыть", "Open"), false) { Margin = new Thickness(0, 0, 6, 0) };
            open.Click += App.OpenFolder;
            var change = new PillButton(L.T("Изменить…", "Change…"), false);
            change.Click += () =>
            {
                var dlg = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = Settings.Current.Folder, Title = L.T("Куда сохранять снимки", "Where to save screenshots") };
                if (dlg.ShowDialog(this) == true) { Settings.Current.Folder = dlg.FolderName; Settings.Save(); Refresh(); }
            };
            btns.Children.Add(open);
            btns.Children.Add(change);
            return Row(L.T("Папка", "Folder"), null, btns);
        }

        // ------------------------------------------------------------------ hotkeys

        void BuildHotkeys()
        {
            _hotkeyCard.Children.Clear();
            _recordingChip = null;
            var actions = new[] { HotkeyAction.Region, HotkeyAction.Window, HotkeyAction.FullScreen, HotkeyAction.Record };
            string[] subs =
            {
                L.T("Экран замирает. Пробел — режим окна", "The screen freezes. Space — window mode"),
                L.T("Сразу выбор окна — снимок с тенью", "Pick a window right away — shot with shadow"),
                L.T("Монитор под курсором целиком", "The whole monitor under the cursor"),
                L.T("Область, окно или весь экран. Ещё раз — закончить", "A region, a window or the whole screen. Again to finish"),
            };
            for (int i = 0; i < actions.Length; i++)
            {
                if (i > 0) _hotkeyCard.Children.Add(new Border { Height = 1, Background = Theme.Hairline, Margin = new Thickness(16, 0, 16, 0) });
                var a = actions[i];
                var chips = new StackPanel { Orientation = Orientation.Horizontal };
                var list = Settings.Current.Hotkeys.Where(b => b.Action == a).ToList();
                foreach (var b in list) chips.Children.Add(Chip(a, b));
                if (list.Count < 2) chips.Children.Add(Chip(a, null));
                _hotkeyCard.Children.Add(Row(Hotkeys.Title(a), subs[i], chips));
            }
        }

        Border Chip(HotkeyAction action, HotkeyBinding binding)
        {
            FrameworkElement content = binding != null
                ? KeyCaps.Make(Hotkeys.Parts(binding.Vk, binding.Mods))
                : new TextBlock { Text = L.T("+ Добавить", "+ Add"), FontSize = 12, Foreground = TextDim, Margin = new Thickness(4, 1, 4, 1) };
            var chip = new Border
            {
                Child = content, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 5, 4, 5), Margin = new Thickness(6, 0, 0, 0),
                Background = Brushes.Transparent, BorderBrush = binding == null ? Theme.Hairline : Brushes.Transparent, BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand, ToolTip = binding == null ? L.T("Добавить сочетание", "Add a shortcut") : L.T("Изменить", "Change"),
            };
            chip.MouseEnter += (_, _) => { if (chip != _recordingChip) chip.Background = Theme.Hover; };
            chip.MouseLeave += (_, _) => { if (chip != _recordingChip) chip.Background = Brushes.Transparent; };
            chip.MouseLeftButtonUp += (_, _) => StartRecording(chip, action, binding);
            return chip;
        }

        void StartRecording(Border chip, HotkeyAction action, HotkeyBinding binding)
        {
            CancelRecording();
            _recordingChip = chip;
            chip.Child = new TextBlock { Text = L.T("Нажмите сочетание…", "Press a shortcut…"), FontSize = 12, Foreground = Brushes.White, Margin = new Thickness(6, 1, 6, 1) };
            chip.BorderBrush = new SolidColorBrush(AnnotationSurface.Accent);
            chip.Background = new SolidColorBrush(Color.FromArgb(40, 10, 132, 255));
            App.Instance.Hook?.Record((vk, mods) =>
            {
                if (chip != _recordingChip) return;
                _recordingChip = null;
                var list = Settings.Current.Hotkeys;
                if (vk == 0x1B && mods == Mods.None) { BuildHotkeys(); return; }                // Esc: cancel
                if ((vk == 0x08 || vk == 0x2E) && mods == Mods.None)                           // Backspace/Delete: remove
                {
                    if (binding != null) list.Remove(binding);
                    Commit();
                    return;
                }
                if (!Hotkeys.IsUsable(vk, mods))                                               // would block typing everywhere
                {
                    StartRecording(chip, action, binding);
                    ((TextBlock)chip.Child).Text = L.T("Добавьте Ctrl, Alt или Win", "Add Ctrl, Alt or Win");
                    return;
                }
                var nb = new HotkeyBinding(action, vk, mods);
                list.RemoveAll(b => b.SameKeys(nb));      // a combo belongs to one action only
                int idx = binding != null ? list.IndexOf(binding) : -1;
                if (idx >= 0) list[idx] = nb; else list.Add(nb);
                Commit();
            });
        }

        void CancelRecording()
        {
            if (_recordingChip == null) return;
            App.Instance?.Hook?.StopRecording();
            BuildHotkeys();
        }

        void Commit(bool customized = true)
        {
            Settings.Current.HotkeysCustomized = customized;
            Settings.Save();
            App.Instance.ApplyHotkeys();
            BuildHotkeys();
        }

    }
}
