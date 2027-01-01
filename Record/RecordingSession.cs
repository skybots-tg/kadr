using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Kadr.Capture;
using Kadr.Core;
using Kadr.UI;
using Microsoft.Win32;

namespace Kadr.Record
{
    public sealed class RecordingResult
    {
        public string Path;             // null when there is nothing to show for it
        public PixelImage FirstFrame;
        public TimeSpan Length;
        public MonitorInfo Monitor;
        public Exception Problem;       // what cut it short
    }

    /// <summary>One recording from the countdown to the finished file, with everything it puts on the screen.</summary>
    public sealed class RecordingSession
    {
        public static RecordingSession Current { get; private set; }

        readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
        readonly ScreenRecorder _rec;
        readonly RecordOptions _o;
        readonly Action<RecordingResult> _done;
        readonly DispatcherTimer _tick;
        RecordingBar _bar;
        RecordingFrame _frame;
        CountdownWindow _count;
        ClickRing _rings;
        bool _dropped, _stopping, _micTold;
        Exception _cut;

        /// <summary>Counting down, filming, finished: the tray and the hotkeys follow.</summary>
        public event Action Changed;

        public bool CountingDown => _count != null;
        public bool Filming { get; private set; }
        public TimeSpan Elapsed => _rec.Elapsed;

        public RecordingSession(RecordOptions o, Action<RecordingResult> done)
        {
            _o = o;
            _done = done;
            _rec = new ScreenRecorder(o); // may move the edges a pixel: H.264 wants even sizes
            _tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _tick.Tick += (_, _) => Refresh();
        }

        public void Start(bool countdown)
        {
            Current = this;
            _rec.Started += () => _ui.BeginInvoke(OnStarted);
            _rec.Finished += ex => _ui.BeginInvoke(() => OnFinished(ex));
            SystemEvents.DisplaySettingsChanged += OnDisplay;
            SystemEvents.PowerModeChanged += OnPower;
            _rec.Prepare(); // first of all: from here on whatever goes wrong ends in OnFinished

            var m = _o.Monitor;
            _bar = new RecordingBar(_o.Microphone, Hotkeys.FirstFor(HotkeyAction.Record));
            _bar.PauseClicked += TogglePause;
            _bar.StopClicked += Stop;
            _bar.DropClicked += Drop;
            _bar.MicClicked += () => { _rec.MicMuted = !_rec.MicMuted; Refresh(); };
            if (_o.Area != m.Bounds)
            {
                _frame = new RecordingFrame();
                _frame.ShowAround(_o.Area, m.Scale);
            }
            _bar.ShowBy(_o.Area, m);
            if (countdown)
            {
                _count = new CountdownWindow();
                _count.Done += () => { _count = null; _rec.Begin(); Changed?.Invoke(); };
                _count.ShowOver(_o.Area, m.Scale);
            }
            else _rec.Begin();
            Changed?.Invoke();
        }

        void OnStarted()
        {
            if (_stopping) return;
            Filming = true;
            if (Settings.Current.RecordClicks && _rings == null) { _rings = new ClickRing { Skip = p => _bar?.Covers(p) == true }; _rings.Run(); }
            _bar.Live = true;
            _tick.Start();
            Refresh();
            Changed?.Invoke();
        }

        void Refresh()
        {
            if (_stopping) return;
            _bar.ShowTime(_rec.Elapsed);
            _bar.ShowMic(_rec.MicLevel, _rec.MicMuted, _rec.MicProblem != null);
            if (_o.Microphone && !_micTold && _rec.MicProblem is { } ex)
            {
                // better now than after half an hour of talking
                _micTold = true;
                bool denied = ex is UnauthorizedAccessException || ex.HResult == unchecked((int)0x80070005);
                Welcome.ShowNotice(L.T("Микрофон не записывается", "The microphone isn't being recorded"), denied
                    ? L.T("Windows не даёт к нему доступ. Включите его: Параметры → Конфиденциальность → Микрофон → классические приложения.", "Windows denies access to it. Turn it on in Settings → Privacy → Microphone → desktop apps.")
                    : L.T("Он отключён или занят другой программой. Как только появится, Kadr подхватит его сам.", "It is unplugged or taken by another program. Kadr will pick it up as soon as it is back."));
            }
            Changed?.Invoke();
        }

        void TogglePause()
        {
            if (!Filming || _stopping) return;
            _rec.SetPaused(!_rec.Paused);
            _bar.ShowPaused(_rec.Paused);
            if (_frame != null) _frame.Paused = _rec.Paused;
            Refresh();
        }

        /// <summary>Finish and keep the file. During the countdown there is nothing to keep, so it just goes away.</summary>
        public void Stop()
        {
            if (_stopping) return;
            if (!Filming) { Drop(); return; }
            _stopping = true;
            _rec.Stop();
            _tick.Stop();
            _bar.ShowSaving();
            _frame?.Close(); _frame = null;
            _rings?.Close(); _rings = null;
        }

        /// <summary>Throw the recording away.</summary>
        public void Drop()
        {
            _dropped = true;
            _stopping = true;
            _rec.Stop();
            CloseWindows();
            Changed?.Invoke();
        }

        /// <summary>The program is closing: save what there is, and wait for it.</summary>
        public void StopForExit(int ms)
        {
            if (Filming) _rec.Stop(); else Drop();
            bool closed = _rec.WaitUntilDone(ms);
            CloseWindows();
            Leave();
            if (closed && (_dropped || _rec.Length == default)) DeleteFile();
        }

        void OnDisplay(object s, EventArgs e) => _ui.BeginInvoke(() =>
        {
            // another resolution or an unplugged monitor: the area isn't where it was
            var now = ScreenCapture.GetMonitors().Find(m => m.Handle == _o.Monitor.Handle);
            if (_stopping || now != null && now.Bounds == _o.Monitor.Bounds) return;
            _cut = new InvalidOperationException(L.T("Изменилось разрешение или набор экранов", "The resolution or the set of screens has changed"));
            Stop();
        });

        void OnPower(object s, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend) _ui.BeginInvoke(() => { if (Filming && !_rec.Paused) TogglePause(); });
        }

        void OnFinished(Exception problem)
        {
            if (Current != this) return;
            _stopping = true;
            Filming = false;
            CloseWindows();
            Leave();
            problem ??= _cut;
            if (problem != null && !_dropped) App.Log(problem);
            bool keep = !_dropped && _rec.Length > default(TimeSpan);
            if (!keep) DeleteFile();
            if (_dropped) return;
            _done(new RecordingResult { Path = keep ? _o.Path : null, FirstFrame = _rec.FirstFrame, Length = _rec.Length, Monitor = _o.Monitor, Problem = problem });
        }

        void DeleteFile()
        {
            try { File.Delete(_o.Path); } catch (Exception ex) { App.Log(ex); }
        }

        void CloseWindows()
        {
            _tick.Stop();
            _count?.CallOff(); _count = null;
            _rings?.Close(); _rings = null;
            _frame?.Close(); _frame = null;
            _bar?.Close(); _bar = null;
        }

        void Leave()
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplay;
            SystemEvents.PowerModeChanged -= OnPower;
            if (Current == this) Current = null;
            Changed?.Invoke();
        }
    }
}
