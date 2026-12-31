using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Kadr.Capture;
using Kadr.Core;
using Kadr.Record;
using Kadr.UI;

namespace Kadr
{
    public partial class App : Application
    {
        static Mutex _mutex;
        static bool _ephemeral;

        /// <summary>Tests host the real windows without the app itself: no hooks, tray, updates or saved settings.</summary>
        internal static bool Headless { set => _ephemeral = _headless = value; }
        static bool _headless;

        HotkeyHook _hook;
        Tray _tray;

        const string ShowSettingsEvent = "Kadr.Screenshot.ShowSettings";

        public static App Instance { get; private set; }
        public HotkeyHook Hook => _hook;

        public static ImageSource AppIconImage { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            if (_headless) { Instance = this; base.OnStartup(e); return; }
            if (e.Args.Length == 2 && e.Args[0] == "--selftest")
            {
                _ephemeral = true; // the settings file isn't loaded here, so saving on exit would reset it
                try { SelfTest.Run(e.Args[1]); } catch (Exception ex) { File.WriteAllText(Path.Combine(e.Args[1], "error.txt"), ex.ToString()); }
                Shutdown();
                return;
            }
            Instance = this;
            base.OnStartup(e);
            DispatcherUnhandledException += (_, ex) => { Log(ex.Exception); ex.Handled = true; };
            AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log(ex.ExceptionObject as Exception);

            Settings.Load();
            try
            {
                var s = GetResourceStream(new Uri("pack://application:,,,/Assets/kadr.ico")).Stream;
                var dec = BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                AppIconImage = dec.Frames.OrderByDescending(f => f.PixelWidth).First(); // largest frame, crisp at any size
            }
            catch { }

            var args = e.Args;
            bool Has(string a) => Array.Exists(args, x => string.Equals(x, a, StringComparison.OrdinalIgnoreCase));
            // --lang ru|en: UI language for this run only (promo images, testing); never saved
            int li = Array.FindIndex(args, x => string.Equals(x, "--lang", StringComparison.OrdinalIgnoreCase));
            string lang = li >= 0 && li + 1 < args.Length ? args[li + 1].ToLowerInvariant() : null;
            if (lang != null) L.Apply(lang);

            if (Has("--promo") && args.Length >= 3)
            {
                _ephemeral = true; // promo overrides must never reach the real settings file
                try { Promo.Run(args[1], args[2], lang); } catch (Exception ex) { File.WriteAllText(Path.Combine(args[2], "error.txt"), ex.ToString()); }
                Shutdown();
                return;
            }

            if (Has("--promo-film") && args.Length >= 3)
            {
                _ephemeral = true;
                try { PromoFilm.Run(args[1], args[2]); } catch (Exception ex) { File.WriteAllText(Path.Combine(args[2], "error.txt"), ex.ToString()); }
                Shutdown();
                return;
            }

            if (Has("--test-window") && args.Length >= 3)
            {
                // debug: style a real on-screen window exactly like a Space+click capture
                _ephemeral = true;
                var snap = ScreenCapture.TakeSnapshot();
                var win = snap.Windows.Find(x => x.Title.Contains(args[1], StringComparison.OrdinalIgnoreCase));
                if (win != null)
                {
                    var raw = ScreenCapture.CaptureWindow(snap, win);
                    var mon = ScreenCapture.MonitorUnderCursor(snap.Monitors);
                    File.WriteAllBytes(args[2], Output.EncodePng(WindowStyler.Style(raw, mon.Scale, !Has("--no-shadow"))));
                }
                Shutdown();
                return;
            }
            if (Has("--uninstall"))
            {
                if (Has("--quiet")) Installer.Uninstall();
                else InstallWindow.ForUninstall().ShowDialog();
                Shutdown();
                return;
            }
            if (Has("--install"))
            {
                Installer.Install(autoStart: true);
                Installer.LaunchInstalled();
                Shutdown();
                return;
            }
            // a downloaded single-file build offers to install itself
            if (Installer.IsSingleFile && !Installer.IsInstalledCopy && !Has("--portable"))
            {
                var w = InstallWindow.ForInstall();
                w.ShowDialog();
                if (w.Outcome == InstallWindow.Result.Installed) Installer.LaunchInstalled();
                if (w.Outcome != InstallWindow.Result.Portable) { Shutdown(); return; }
            }

            _mutex = new Mutex(true, "Kadr.Screenshot.SingleInstance", out bool fresh);
            if (!fresh)
            {
                _mutex.Dispose(); _mutex = null;
                // already running: a second launch (e.g. from Start) opens its settings
                if (EventWaitHandle.TryOpenExisting(ShowSettingsEvent, out var ev)) ev.Set();
                Shutdown();
                return;
            }
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsEvent);
            new Thread(() => { while (signal.WaitOne()) Dispatcher.BeginInvoke(SettingsWindow.ShowSingle); }) { IsBackground = true }.Start();

            _hook = new HotkeyHook(Dispatcher);
            ApplyHotkeys();
            _hook.Start();

            InitAutoStart();
            if (Installer.IsInstalledCopy) { Updater.Cleanup(); Installer.RefreshRegistration(); }
            _tray = new Tray(this);
            StartUpdateLoop();

            WarmUp();
            if (!Settings.Current.FirstRunDone || Has("--welcome"))
            {
                Settings.Current.FirstRunDone = true;
                Settings.Save();
                Welcome.Show();
            }
            if (Has("--updated"))
                Dispatcher.BeginInvoke(() => { Welcome.ShowUpdated(Installer.Version, Settings.Current.UpdateNotes); Settings.Current.UpdateNotes = null; Settings.Save(); },
                    DispatcherPriority.ApplicationIdle);
            if (Has("--settings")) Dispatcher.BeginInvoke(SettingsWindow.ShowSingle, DispatcherPriority.ApplicationIdle);
            if (Has("--capture")) Dispatcher.BeginInvoke(() => StartCapture(false), DispatcherPriority.ApplicationIdle);
        }

        /// <summary>The app is on its way out: windows close without asking anything.</summary>
        public static bool Exiting { get; private set; }

        public void Quit()
        {
            Exiting = true;
            RecordingSession.Current?.StopForExit(20_000);
            Shutdown();
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            Exiting = true;
            RecordingSession.Current?.StopForExit(4_000); // Windows gives a closing program five seconds
            base.OnSessionEnding(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _hook?.Dispose();
            _tray?.Dispose();
            // only the running copy owns the settings file; installers and second launches must not write it back
            if (!_ephemeral && _mutex != null) Settings.Save();
            base.OnExit(e);
        }

        /// <summary>JIT the hot paths once so the first real capture appears instantly.</summary>
        void WarmUp()
        {
            Dispatcher.BeginInvoke(() =>
            {
                try
                {
                    var surface = new Editor.AnnotationSurface();
                    var tb = new Toolbar(surface);
                    tb.Main.Measure(new Size(2000, 200));
                    CursorFactory.Crosshair(1.25);
                    var img = new PixelImage(4, 4, new byte[64], 1);
                    new Loupe(img).Measure(new Size(300, 300));
                    Output.EncodePng(img);
                }
                catch (Exception ex) { Log(ex); }
                Output.CleanTemp();
            }, DispatcherPriority.ApplicationIdle);
        }

        // ------------------------------------------------------------------ over-the-air updates

        DispatcherTimer _updateTimer;
        (Updater.Release release, string path)? _pendingUpdate;
        bool _checking;
        DateTime _retryAfter;   // a failed check waits longer each time instead of knocking every half hour
        int _failures;

        void StartUpdateLoop()
        {
            _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
            bool first = true;
            _updateTimer.Tick += async (_, _) =>
            {
                if (first) { first = false; if (Installer.IsInstalledCopy) Updater.Cleanup(); } // the previous exe has exited by now
                _updateTimer.Interval = TimeSpan.FromMinutes(_pendingUpdate != null ? 1 : 30);
                if (_pendingUpdate is { } p) { TryApplyWhenIdle(p.release, p.path); return; }
                var s = Settings.Current;
                if (!s.AutoUpdate || !Installer.IsInstalledCopy || _checking) return;
                if (DateTime.Now - s.LastUpdateCheck < TimeSpan.FromHours(6) || DateTime.Now < _retryAfter) return;
                _checking = true;
                try
                {
                    var r = await Updater.FindNewerAsync();
                    if (r != null)
                    {
                        var path = await Updater.DownloadAsync(r);
                        _pendingUpdate = (r, path);
                        _updateTimer.Interval = TimeSpan.FromSeconds(5);
                    }
                    s.LastUpdateCheck = DateTime.Now;
                    Settings.Save();
                    _failures = 0;
                }
                catch (Exception ex)
                {
                    if (_failures == 0) Log(ex); // being offline for a day is one line in the log, not fifty
                    _failures = Math.Min(_failures + 1, 4);
                    _retryAfter = DateTime.Now.AddMinutes(30 * Math.Pow(2, _failures - 1));
                }
                finally { _checking = false; }
            };
            _updateTimer.Start();
        }

        /// <summary>Swap and restart only when nothing is on screen, so an update never interrupts work.</summary>
        void TryApplyWhenIdle(Updater.Release r, string path)
        {
            if (CaptureSession.Current != null || RecordingSession.Current != null || Windows.Count > 0) return;
            ApplyUpdate(r, path);
        }

        public void ApplyUpdate(Updater.Release r, string path)
        {
            if (RecordingSession.Current != null) { _pendingUpdate = (r, path); return; } // after the recording
            try
            {
                Settings.Current.UpdateNotes = Updater.Summary(r.Notes);
                Settings.Save();
                Updater.Apply(path);
                _pendingUpdate = null;
                RestartInto(Installer.InstalledExe, "--updated");
            }
            catch (Exception ex) { Log(ex); _pendingUpdate = null; }
        }

        /// <summary>Hand over to a fresh process: release the hook, tray icon and single-instance lock first.</summary>
        void RestartInto(string exe, string args)
        {
            Exiting = true;
            _updateTimer?.Stop();
            _hook?.Dispose(); _hook = null;
            _tray?.Dispose(); _tray = null;
            Settings.Save();
            try { _mutex?.ReleaseMutex(); _mutex?.Dispose(); } catch { }
            _mutex = null;
            try { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) }); }
            catch (Exception ex)
            {
                // the new copy didn't start: carry on with this one rather than vanish from the tray
                Log(ex);
                Exiting = false;
                _mutex = new Mutex(true, "Kadr.Screenshot.SingleInstance");
                _hook = new HotkeyHook(Dispatcher);
                ApplyHotkeys();
                _hook.Start();
                _tray = new Tray(this);
                _updateTimer?.Start();
                return;
            }
            Shutdown();
        }

        /// <summary>Settings.Language changed: tray menu, Start menu shortcut and the Apps entry follow it.</summary>
        public void ApplyLanguage()
        {
            L.Apply(Settings.Current.Language);
            _tray?.Dispose();
            _tray = new Tray(this);
            _tray.FollowRecording();
            Installer.RefreshRegistration();
        }

        public void ApplyHotkeys()
        {
            var keys = Settings.Current.Hotkeys.Select(b => (b.Vk, b.Mods, (Action)(b.Action switch
            {
                HotkeyAction.Region => () => StartCapture(false),
                HotkeyAction.Window => () => StartCapture(true),
                HotkeyAction.Record => ToggleRecording,
                _ => CaptureFullScreen,
            })));
            // the countdown has no keyboard focus of its own, yet Esc should call it off
            if (RecordingSession.Current is { CountingDown: true } r) keys = keys.Append((0x1B, Mods.None, () => { if (r.CountingDown) r.Drop(); }));
            _hook?.SetBindings(keys);
        }

        public static void ConfirmUninstall(Window owner)
        {
            var w = InstallWindow.ForUninstall();
            w.Owner = owner;
            w.ShowDialog();
            if (w.Outcome == InstallWindow.Result.Uninstalled) Instance.Quit();
        }

        public void StartCapture(bool windowMode)
        {
            if (CaptureSession.Current is { } open)
            {
                if (open.Record) open.SetRecord(false);
                else open.SetWindowMode(!open.WindowMode);
                return;
            }
            OpenCapture(windowMode, record: false);
        }

        void OpenCapture(bool windowMode, bool record)
        {
            try
            {
                var snap = ScreenCapture.TakeSnapshot();
                var session = new CaptureSession(snap, HandleResult, BeginRecording);
                session.Show(windowMode, record);
            }
            catch (Exception ex)
            {
                // a half-open session would swallow every later hotkey
                Log(ex);
                CaptureSession.Current?.Cancel();
                Welcome.ShowNotice(L.T("Снимок не получился", "The shot didn't work"), ex.Message);
            }
        }

        /// <summary>The recording hotkey: choose what to film, and the same key again finishes the recording.</summary>
        public void ToggleRecording()
        {
            if (RecordingSession.Current is { } r) r.Stop();
            else if (CaptureSession.Current is { } open) open.SetRecord(!open.Record);
            else OpenCapture(false, record: true);
        }

        void BeginRecording(MonitorInfo m, Int32Rect area, bool countdown)
        {
            if (RecordingSession.Current != null)
            {
                Welcome.ShowNotice(L.T("Запись уже идёт", "Already recording"), L.T("Сначала закончите её, потом можно начать новую.", "Finish it first, then start a new one."));
                return;
            }
            string path = null;
            try
            {
                var s = Settings.Current;
                Settings.Save();
                try { path = Output.NewVideoPath(s.Folder); }
                catch (Exception ex)
                {
                    Log(ex);
                    path = Output.NewVideoPath(Settings.DefaultFolder());
                    Welcome.ShowNotice(L.T("Папка для снимков недоступна", "The screenshots folder is unavailable"),
                        L.T("Видео сохранится сюда: ", "The video will be saved here: ") + Path.GetDirectoryName(path));
                }
                var session = new RecordingSession(new RecordOptions
                {
                    Monitor = m, Area = area, Path = path, Fps = s.VideoFps == 30 ? 30 : 60, Quality = Math.Clamp(s.VideoQuality, 0, 2),
                    Cursor = s.RecordCursor, SystemSound = s.RecordSystemSound, Microphone = s.RecordMicrophone,
                }, HandleRecording);
                bool counting = false;
                session.Changed += () =>
                {
                    _tray?.FollowRecording();
                    if (session.CountingDown == counting) return;
                    counting = session.CountingDown;
                    ApplyHotkeys();
                };
                session.Start(countdown);
            }
            catch (Exception ex)
            {
                Log(ex);
                if (RecordingSession.Current != null) RecordingSession.Current.Drop();
                else if (path != null) try { File.Delete(path); } catch (IOException) { }
                Welcome.ShowNotice(L.T("Запись не началась", "The recording didn't start"), ex.Message);
            }
        }

        void HandleRecording(RecordingResult r)
        {
            TrimMemorySoon();
            if (r.Path == null)
            {
                Welcome.ShowNotice(L.T("Запись не получилась", "The recording didn't work"), Explain(r.Problem));
                return;
            }
            Output.PlayShutter();
            if (r.Problem != null) Welcome.ShowNotice(L.T("Запись остановлена, видео сохранено", "The recording was stopped, the video is saved"), Explain(r.Problem));
            var s = Settings.Current;
            if (s.CopyToClipboard && !Output.CopyFileToClipboard(r.Path)) Welcome.ClipboardBusy();
            if (s.ShowThumbnail) new ThumbnailWindow(new CaptureResult { Image = r.FirstFrame, Base = r.FirstFrame, Monitor = r.Monitor, SavedPath = r.Path, VideoPath = r.Path, VideoLength = r.Length }).ShowAnimated();
        }

        static string Explain(Exception ex) => ex switch
        {
            null => "",
            DllNotFoundException => L.T("В этой версии Windows нет компонентов для видео. Установите «Пакет дополнительных компонентов мультимедиа» в Параметрах.", "This edition of Windows comes without video components. Install the Media Feature Pack in Settings."),
            _ => ex.Message,
        };

        public static void PlayVideo(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) { Log(ex); Welcome.ShowNotice(L.T("Не удалось открыть видео", "Couldn't open the video"), ex.Message); }
        }

        public void CaptureFullScreen()
        {
            if (CaptureSession.Current != null) return;
            try
            {
                var monitors = ScreenCapture.GetMonitors();
                var m = ScreenCapture.MonitorUnderCursor(monitors);
                var raw = ScreenCapture.CaptureRect(m.Bounds);
                var img = new PixelImage(raw.Width, raw.Height, raw.Pixels, m.Scale);
                HandleResult(new CaptureResult { Image = img, Base = img, Monitor = m, ScreenRect = m.Bounds });
            }
            catch (Exception ex)
            {
                Log(ex);
                Welcome.ShowNotice(L.T("Снимок не получился", "The shot didn't work"), ex.Message);
            }
        }

        static DispatcherTimer _trim;

        /// <summary>
        /// A shot takes tens of megabytes of pixels, and an idle tray app gives the runtime no reason to return them.
        /// Do it once things are quiet.
        /// </summary>
        public static void TrimMemorySoon()
        {
            if (_trim == null)
            {
                _trim = new DispatcherTimer(DispatcherPriority.ContextIdle) { Interval = TimeSpan.FromSeconds(3) };
                _trim.Tick += (_, _) =>
                {
                    if (CaptureSession.Current != null || RecordingSession.Current != null) return; // busy: try again on the next tick
                    _trim.Stop();
                    GC.Collect(2, GCCollectionMode.Aggressive, true, true);
                };
            }
            _trim.Stop();
            _trim.Start();
        }

        void HandleResult(CaptureResult r)
        {
            Output.PlayShutter();
            var s = Settings.Current;
            Settings.Save();
            if (r.Action == FinishAction.Pin)
            {
                PinImage(r.Image, r.IsWindow ? null : r.ScreenRect);
                return;
            }
            if (s.CopyToClipboard && r.Action == FinishAction.Copy && !Output.CopyToClipboard(r.Image)) Welcome.ClipboardBusy();
            if (s.SaveToFolder && r.SavedPath == null) SaveShot(r);
            if (s.ShowThumbnail) new ThumbnailWindow(r).ShowAnimated();
        }

        /// <summary>Save to the chosen folder; if it is gone (unplugged drive, no access), to Pictures, and say so.</summary>
        static void SaveShot(CaptureResult r)
        {
            try { r.SavedPath = Output.SaveToFolder(r.Image); return; }
            catch (Exception ex) { Log(ex); }
            try
            {
                r.SavedPath = Output.SaveToFolder(r.Image, Settings.DefaultFolder());
                Welcome.ShowNotice(L.T("Папка для снимков недоступна", "The screenshots folder is unavailable"),
                    L.T("Снимок сохранён сюда: ", "The shot was saved here: ") + Path.GetDirectoryName(r.SavedPath));
            }
            catch (Exception ex)
            {
                Log(ex);
                Welcome.ShowNotice(L.T("Не удалось сохранить снимок", "Couldn't save the shot"), ex.Message);
            }
        }

        public static void OpenFolder()
        {
            try
            {
                Directory.CreateDirectory(Settings.Current.Folder);
                Process.Start("explorer.exe", $"\"{Settings.Current.Folder}\"");
            }
            catch (Exception ex) { Log(ex); Welcome.ShowNotice(L.T("Папка недоступна", "The folder is unavailable"), Settings.Current.Folder); }
        }

        public static void PinImage(PixelImage img, Int32Rect? at)
        {
            var w = new PinWindow(img, at);
            w.Show();
            Native.ForceForeground(new System.Windows.Interop.WindowInteropHelper(w).Handle);
            w.Activate();
        }

        public static void RevealInExplorer(string path)
        {
            try { Process.Start("explorer.exe", $"/select,\"{path}\""); } catch { }
        }

        public static void Log(Exception ex)
        {
            if (ex == null) return;
            try
            {
                var dir = Settings.Dir;
                Directory.CreateDirectory(dir);
                var log = new FileInfo(Path.Combine(dir, "error.log"));
                if (log.Exists && log.Length > 512 * 1024) log.MoveTo(Path.Combine(dir, "error.old.log"), true);
                File.AppendAllText(Path.Combine(dir, "error.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
            }
            catch { }
        }

        // ------------------------------------------------------------------ autostart

        /// <summary>The installed copy starts with Windows by default; the settings toggle can turn it off for good.</summary>
        static void InitAutoStart()
        {
            if (!Installer.IsInstalledCopy) return;
            try
            {
                if (!Settings.Current.AutoStartInitialized)
                {
                    Installer.AutoStart = true;
                    Settings.Current.AutoStartInitialized = true;
                    Settings.Save();
                }
                else if (Installer.AutoStart) Installer.AutoStart = true; // keep the path current after updates
            }
            catch (Exception ex) { Log(ex); }
        }
    }
}
