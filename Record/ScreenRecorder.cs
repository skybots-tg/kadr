using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using Kadr.Capture;
using Kadr.Core;
using Windows.Win32;
using Windows.Win32.System.Power;
using Windows.Win32.System.WinRT;

namespace Kadr.Record
{
    public sealed class RecordOptions
    {
        public MonitorInfo Monitor;
        public Int32Rect Area;          // physical pixels, virtual-screen coordinates, inside the monitor
        public string Path;
        public int Fps = 60;
        public int Quality = 1;         // 0 — maximum, 1 — high, 2 — compact
        public bool Cursor = true;
        public bool SystemSound = true;
        public bool Microphone;
        internal bool Software;         // tests: as on a computer without a hardware encoder
    }

    /// <summary>
    /// Films a part of the screen into an MP4 on a thread of its own. Frames follow the clock, not the encoder: when
    /// the computer can't keep up some are left out, and the picture never drifts away from the sound.
    /// </summary>
    public sealed class ScreenRecorder
    {
        const int MinSide = 64, MinHardwareSide = 160;
        const long MinFreeSpace = 300L << 20;

        readonly RecordOptions _o;
        readonly ManualResetEventSlim _go = new(), _stop = new(), _done = new();
        RecordClock _clock = new();
        SoundCapture _sound;
        Thread _thread;
        volatile bool _paused, _micMuted;
        long _stoppedAt;

        /// <summary>Filming has begun. Raised on the recording thread, like <see cref="Finished"/>.</summary>
        public event Action Started;
        /// <summary>The file is closed. The argument tells what cut the recording short, null when it was asked to stop.</summary>
        public event Action<Exception> Finished;

        public RecordOptions Options => _o;
        public PixelImage FirstFrame { get; private set; }
        /// <summary>Length of the finished file; zero when there is nothing to keep.</summary>
        public TimeSpan Length { get; private set; }
        public long Frames { get; private set; }
        public long Skipped { get; private set; }
        public bool Hardware { get; private set; }

        public ScreenRecorder(RecordOptions o)
        {
            _o = o;
            o.Area = Fit(o.Area, o.Monitor.Bounds);
        }

        /// <summary>
        /// The nearest area an encoder accepts: even sides (H.264 stores colour for pairs of pixels), not too small,
        /// inside the monitor.
        /// </summary>
        public static Int32Rect Fit(Int32Rect a, Int32Rect monitor)
        {
            int w = Math.Min(Math.Max(MinSide, a.Width), monitor.Width) & ~1, h = Math.Min(Math.Max(MinSide, a.Height), monitor.Height) & ~1;
            int x = a.Width < MinSide ? a.X - (w - a.Width) / 2 : a.X, y = a.Height < MinSide ? a.Y - (h - a.Height) / 2 : a.Y;
            return new Int32Rect(Math.Clamp(x, monitor.X, monitor.X + monitor.Width - w), Math.Clamp(y, monitor.Y, monitor.Y + monitor.Height - h), w, h);
        }

        public TimeSpan Elapsed => new(_clock.LengthAt(RecordClock.System));
        public bool Paused => _paused;
        public float MicLevel => _sound?.MicLevel ?? 0;
        public Exception MicProblem => _sound?.MicProblem;
        public bool MicMuted { get => _micMuted; set { _micMuted = value; if (_sound is { } s) s.MicMuted = value; } }

        /// <summary>Open the devices and the encoder, which takes most of a second, and wait for <see cref="Begin"/>.</summary>
        public void Prepare()
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "Kadr recording", Priority = ThreadPriority.AboveNormal };
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();
        }

        public void Begin() => _go.Set();

        public void SetPaused(bool on)
        {
            if (on == _paused || _stop.IsSet || on && !_clock.Running) return;
            _paused = on;
            if (on) _clock.Pause(RecordClock.System); else _clock.Start(RecordClock.System);
        }

        public void Stop()
        {
            if (_stop.IsSet) return;
            _stoppedAt = RecordClock.System;
            _stop.Set();
        }

        /// <summary>For shutting down: the file has to be closed before the process goes.</summary>
        public bool WaitUntilDone(int ms) => _done.Wait(ms);

        void Run()
        {
            Exception problem = null;
            try
            {
                PInvoke.RoInitialize(RO_INIT_TYPE.RO_INIT_MULTITHREADED);
                PInvoke.MFStartup(PInvoke.MF_VERSION, 0).ThrowOnFailure();
                PInvoke.SetThreadExecutionState(EXECUTION_STATE.ES_CONTINUOUS | EXECUTION_STATE.ES_DISPLAY_REQUIRED | EXECUTION_STATE.ES_SYSTEM_REQUIRED);
                bool hardware = !_o.Software && Math.Min(_o.Area.Width, _o.Area.Height) >= MinHardwareSide;
                problem = Attempt(hardware);
                if (problem != null && hardware && Frames < _o.Fps && !_stop.IsSet)
                {
                    // an old card, a virtual machine, all of the card's encoders busy: Windows' own encoder works everywhere
                    App.Log(problem);
                    Frames = Skipped = 0;
                    _clock = new RecordClock();
                    problem = Attempt(false);
                }
            }
            catch (Exception ex) { problem = ex; }
            finally
            {
                PInvoke.SetThreadExecutionState(EXECUTION_STATE.ES_CONTINUOUS);
                try { PInvoke.MFShutdown(); } catch (DllNotFoundException) { }
                _stop.Set();
                _done.Set();
                Finished?.Invoke(problem);
            }
        }

        /// <summary>One go at filming, from opening everything to closing the file. Returns what went wrong.</summary>
        unsafe Exception Attempt(bool hardware)
        {
            Exception problem = null;
            VideoWriter video = null;
            ScreenSource source = null;
            Length = default;
            try
            {
                bool sound = _o.SystemSound || _o.Microphone;
                if (sound) _sound = new SoundCapture(_clock, _o.SystemSound, _o.Microphone) { MicMuted = _micMuted }; // opens while the encoder does
                video = new VideoWriter(_o.Path, _o.Area.Width, _o.Area.Height, _o.Fps, _o.Quality, sound, hardware);
                Hardware = hardware;
                source = new ScreenSource(video.Device, _o.Monitor.Handle, _o.Cursor);
                Film(video, source);
            }
            catch (Exception ex) { problem = ex; }

            // whatever happened, what has been filmed so far is worth keeping
            var length = new TimeSpan(_filmed);
            _filmed = 0;
            source?.Dispose();
            _sound?.Dispose();
            try { if (video != null && length > default(TimeSpan)) { video.Finish(); Length = length; } }
            catch (Exception ex) { problem ??= ex; }
            try { video?.Dispose(); } catch (Exception ex) { App.Log(ex); }
            return problem;
        }

        long _filmed; // how much is in the file

        unsafe void Film(VideoWriter video, ScreenSource source)
        {
            var m = _o.Monitor.Bounds;
            var area = new Int32Rect(_o.Area.X - m.X, _o.Area.Y - m.Y, _o.Area.Width, _o.Area.Height);
            bool Grab() => source.CopyNewest(video.Context, video.Picture, area);

            using var pace = new Pace();
            for (int i = 0; !Grab(); i++)
            {
                if (_stop.IsSet) return;
                if (i > 300) throw new TimeoutException(L.T("Windows не отдаёт картинку экрана", "Windows gives no picture of the screen"));
                pace.Sleep(100_000);
            }
            _sound?.WaitUntilOpen(2500);
            while (!_go.IsSet && !_stop.IsSet) { Grab(); pace.Sleep(50_000); }
            if (_stop.IsSet) return;
            Grab();
            _clock.Start(RecordClock.System);
            FirstFrame = new PixelImage(video.Width, video.Height, video.ReadPicture(), _o.Monitor.Scale);
            Started?.Invoke();

            const long SoundDelay = VideoWriter.Second / 4; // packets get this long to arrive before their place is written
            long next = 0, soundAt = 0;
            Exception full = null;
            var pcm = new short[SoundCapture.Chunk * 2];

            void WriteSoundUpTo(long time, bool tail)
            {
                if (_sound == null) return;
                long end = time * VideoWriter.SoundRate / VideoWriter.Second;
                while (soundAt + SoundCapture.Chunk <= end || tail && soundAt < end)
                {
                    int n = (int)Math.Min(SoundCapture.Chunk, end - soundAt);
                    var part = pcm.AsSpan(0, n * 2);
                    _sound.Take(soundAt, part);
                    video.WriteSound(part, soundAt);
                    soundAt += n;
                }
            }

            while (!_stop.IsSet)
            {
                long now = _clock.LengthAt(RecordClock.System), due = next * VideoWriter.Second / _o.Fps;
                if (_paused) { Grab(); pace.Sleep(150_000); WriteSoundUpTo(now - SoundDelay, false); continue; }
                if (now < due) { pace.Sleep(due - now); continue; }

                Grab();
                long number = Math.Max(next, now * _o.Fps / VideoWriter.Second);
                Skipped += number - next;
                video.WriteFrame(number);
                Frames++;
                next = number + 1;
                _filmed = next * VideoWriter.Second / _o.Fps;
                if (Frames % (_o.Fps * 2) == 1 && FreeSpace() < MinFreeSpace)
                {
                    // a full disk would ruin the whole file: stop while there is room to close it
                    Stop();
                    full = new IOException(L.T("На диске заканчивается место", "The disk is almost full"));
                }
                WriteSoundUpTo(now - SoundDelay, false);
            }

            long length = _clock.LengthAt(_stoppedAt);
            // the last packets are still on their way
            if (_sound != null) { if (!_paused) Thread.Sleep(80); WriteSoundUpTo(Math.Max(length, next * VideoWriter.Second / _o.Fps), true); }
            _clock.Pause(_stoppedAt);
            if (full != null) throw full;
        }

        long FreeSpace()
        {
            try { return new DriveInfo(System.IO.Path.GetPathRoot(_o.Path)).AvailableFreeSpace; }
            catch (Exception) { return long.MaxValue; } // a network folder: no telling
        }

        /// <summary>Sleeps precise to a fraction of a millisecond, where an ordinary Sleep takes up to 16.</summary>
        sealed class Pace : IDisposable
        {
            readonly Microsoft.Win32.SafeHandles.SafeFileHandle _timer = PInvoke.CreateWaitableTimerEx((Windows.Win32.Security.SECURITY_ATTRIBUTES?)null, (string)null, 2 /* CREATE_WAITABLE_TIMER_HIGH_RESOLUTION */, 0x1F0003);

            /// <summary><paramref name="time"/> in 100 ns.</summary>
            public unsafe void Sleep(long time)
            {
                if (_timer.IsInvalid || !PInvoke.SetWaitableTimer(_timer, -time, 0, null, null, false)) { Thread.Sleep((int)Math.Max(1, time / 10_000)); return; }
                PInvoke.WaitForSingleObject(_timer, 100);
            }

            public void Dispose() => _timer.Dispose();
        }
    }
}
