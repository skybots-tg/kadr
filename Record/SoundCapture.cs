using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Media.Audio;
using Windows.Win32.System.Com;

namespace Kadr.Record
{
    /// <summary>
    /// The recording's own time: starts with the first frame and stands still while paused.
    /// Moments are in 100 ns units of the system's performance counter, the clock Windows stamps sound with.
    /// </summary>
    public sealed class RecordClock
    {
        readonly List<(long from, long to, long at)> _runs = new(); // system time [from, to) begins at "at" of the recording
        readonly object _lock = new();

        public static long System => (long)(Stopwatch.GetTimestamp() * (10_000_000.0 / Stopwatch.Frequency));

        public bool Running { get { lock (_lock) return _runs.Count > 0 && _runs[^1].to == long.MaxValue; } }

        public void Start(long now) { lock (_lock) if (_runs.Count == 0 || _runs[^1].to != long.MaxValue) _runs.Add((now, long.MaxValue, LengthAt(now))); }

        public void Pause(long now)
        {
            lock (_lock)
                if (_runs.Count > 0 && _runs[^1].to == long.MaxValue) _runs[^1] = (_runs[^1].from, Math.Max(now, _runs[^1].from), _runs[^1].at);
        }

        /// <summary>How much has been recorded by now.</summary>
        public long LengthAt(long now)
        {
            lock (_lock)
            {
                if (_runs.Count == 0) return 0;
                var r = _runs[^1];
                return r.at + Math.Max(0, Math.Min(now, r.to) - r.from);
            }
        }

        /// <summary>Place of a moment in the recording; null when it fell before the start or into a pause.</summary>
        public long? Place(long moment)
        {
            lock (_lock)
            {
                for (int i = _runs.Count - 1; i >= 0; i--)
                    if (moment >= _runs[i].from && moment < _runs[i].to) return _runs[i].at + moment - _runs[i].from;
                return null;
            }
        }
    }

    /// <summary>
    /// Sound of one source laid out along the recording. Packets go where their time stamps say: silence, a late
    /// start or a sound card with a clock of its own never shift the sound against the picture.
    /// </summary>
    public sealed class SoundLane
    {
        public const int Rate = VideoWriter.SoundRate;
        const int Room = Rate * 4, Jump = Rate * 40 / 1000, Slack = Rate * 2 / 1000;
        readonly float[] _ring = new float[Room * 2];
        readonly object _lock = new();
        long _next = -1, _taken; // the next packet's expected place; everything before _taken is already in the file

        public void Put(long place, ReadOnlySpan<float> stereo)
        {
            int frames = stereo.Length / 2;
            if (frames == 0) return;
            lock (_lock)
            {
                long at = place;
                if (_next >= 0 && Math.Abs(place - _next) < Jump)
                {
                    // the same stream goes on: join seamlessly, and make up for clock drift one sample at a time, below hearing
                    at = _next;
                    if (place - _next > Slack) { Write(at, stereo[..2]); at++; }
                    else if (_next - place > Slack && frames > 1) { stereo = stereo[2..]; frames--; }
                }
                Write(at, stereo);
                _next = at + frames;
            }
        }

        void Write(long at, ReadOnlySpan<float> s)
        {
            int frames = s.Length / 2;
            for (int i = 0; i < frames; i++)
            {
                long p = at + i;
                if (p < _taken || p >= _taken + Room) continue;
                int o = (int)(p % Room) * 2;
                _ring[o] = s[i * 2];
                _ring[o + 1] = s[i * 2 + 1];
            }
        }

        /// <summary>Add this lane's sound for [from, from + mix/2) to the mix and forget it. Calls must follow one another.</summary>
        public void Take(long from, Span<float> mix, float gain = 1)
        {
            lock (_lock)
            {
                for (int i = 0; i < mix.Length / 2; i++)
                {
                    int o = (int)((from + i) % Room) * 2;
                    mix[i * 2] += _ring[o] * gain;
                    mix[i * 2 + 1] += _ring[o + 1] * gain;
                    _ring[o] = _ring[o + 1] = 0;
                }
                _taken = from + mix.Length / 2;
            }
        }

        /// <summary>To 16 bits; two loud sources together bend at the top instead of crackling.</summary>
        public static short ToPcm(float v)
        {
            const float knee = 0.9f;
            float a = Math.Abs(v);
            if (a > knee) a = knee + (1 - knee) * MathF.Tanh((a - knee) / (1 - knee));
            return (short)MathF.Round(MathF.CopySign(a, v) * 32767);
        }
    }

    /// <summary>What the computer plays and what the microphone hears, each into its own lane.</summary>
    unsafe sealed class SoundCapture : IDisposable
    {
        sealed class Source
        {
            public bool Mic;
            public readonly SoundLane Lane = new();
            public string Id;
            public IAudioClient* Client;
            public IAudioCaptureClient* Reader;
            public Exception Problem;
        }

        /// <summary>How much sound goes into the file at a time: one AAC frame.</summary>
        public const int Chunk = 1024;
        const uint Silent = 2, BadTime = 4; // AUDCLNT_BUFFERFLAGS
        readonly RecordClock _clock;
        readonly List<Source> _sources = new();
        readonly ManualResetEventSlim _opened = new();
        readonly Thread _thread;
        volatile bool _stop;
        volatile float _micLevel;
        float[] _buffer = new float[SoundLane.Rate];

        public volatile bool MicMuted;
        /// <summary>Loudness of the microphone right now, 0–1.</summary>
        public float MicLevel => MicMuted ? 0 : _micLevel;
        public bool HasMic { get; }

        public SoundCapture(RecordClock clock, bool system, bool mic)
        {
            _clock = clock;
            HasMic = mic;
            if (system) _sources.Add(new Source());
            if (mic) _sources.Add(new Source { Mic = true });
            _thread = new Thread(Run) { IsBackground = true, Name = "Kadr sound", Priority = ThreadPriority.Highest };
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();
        }

        /// <summary>Devices take a moment to open, a wireless headset up to a second or two.</summary>
        public void WaitUntilOpen(int ms) => _opened.Wait(ms);

        /// <summary>Why the microphone can't be heard; null when it can.</summary>
        public Exception MicProblem => _sources.Find(s => s.Mic)?.Problem;

        /// <summary>The mix for the given stretch of the recording.</summary>
        public void Take(long from, Span<short> pcm)
        {
            var mix = new float[pcm.Length];
            foreach (var s in _sources) s.Lane.Take(from, mix, s.Mic && MicMuted ? 0 : 1);
            for (int i = 0; i < pcm.Length; i++) pcm[i] = SoundLane.ToPcm(mix[i]);
        }

        void Run()
        {
            IMMDeviceEnumerator* devices = null;
            try
            {
                devices = Devices();
                foreach (var s in _sources) Open(devices, s);
                _opened.Set();
                var sinceCheck = Stopwatch.StartNew();
                while (!_stop)
                {
                    foreach (var s in _sources) Drain(s);
                    if (sinceCheck.ElapsedMilliseconds > 1000)
                    {
                        // headphones plugged in or out: follow the device Windows switched to
                        sinceCheck.Restart();
                        foreach (var s in _sources) if (s.Client == null || DefaultId(devices, s.Mic) != s.Id) { Drain(s); Open(devices, s); }
                    }
                    Thread.Sleep(10);
                }
                foreach (var s in _sources) Drain(s);
            }
            catch (Exception ex) { App.Log(ex); }
            finally
            {
                foreach (var s in _sources) Close(s);
                if (devices != null) devices->Release();
                _opened.Set();
            }
        }

        static IMMDeviceEnumerator* Devices()
        {
            void* d;
            var cls = typeof(MMDeviceEnumerator).GUID; var id = typeof(IMMDeviceEnumerator).GUID;
            PInvoke.CoCreateInstance(&cls, null, CLSCTX.CLSCTX_INPROC_SERVER, &id, &d).ThrowOnFailure();
            return (IMMDeviceEnumerator*)d;
        }

        static IMMDevice* Default(IMMDeviceEnumerator* devices, bool mic)
        {
            IMMDevice* d;
            devices->GetDefaultAudioEndpoint(mic ? EDataFlow.eCapture : EDataFlow.eRender, ERole.eConsole, &d);
            return d;
        }

        static string IdOf(IMMDevice* d)
        {
            PWSTR id;
            d->GetId(&id);
            var s = id.ToString();
            PInvoke.CoTaskMemFree(id.Value);
            return s;
        }

        static string DefaultId(IMMDeviceEnumerator* devices, bool mic)
        {
            try { var d = Default(devices, mic); try { return IdOf(d); } finally { d->Release(); } }
            catch (COMException) { return null; } // no such device at the moment
        }

        /// <summary>Is there a microphone at all?</summary>
        public static bool AnyMicrophone()
        {
            try
            {
                var e = Devices();
                try { return DefaultId(e, true) != null; } finally { e->Release(); }
            }
            catch (Exception ex) { App.Log(ex); return false; }
        }

        static void Open(IMMDeviceEnumerator* devices, Source s)
        {
            Close(s);
            try
            {
                var device = Default(devices, s.Mic);
                try
                {
                    s.Id = IdOf(device);
                    void* c;
                    var id = typeof(IAudioClient).GUID;
                    device->Activate(&id, CLSCTX.CLSCTX_INPROC_SERVER, null, &c);
                    s.Client = (IAudioClient*)c;
                }
                finally { device->Release(); }
                // Windows brings any device to this one format by itself
                var format = new WAVEFORMATEX { wFormatTag = 3 /* float */, nChannels = 2, nSamplesPerSec = SoundLane.Rate, wBitsPerSample = 32, nBlockAlign = 8, nAvgBytesPerSec = SoundLane.Rate * 8 };
                uint flags = PInvoke.AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | PInvoke.AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY | (s.Mic ? 0 : PInvoke.AUDCLNT_STREAMFLAGS_LOOPBACK);
                s.Client->Initialize(AUDCLNT_SHAREMODE.AUDCLNT_SHAREMODE_SHARED, flags, VideoWriter.Second, 0, &format, null);
                s.Client->GetService(out s.Reader);
                s.Client->Start();
                s.Problem = null;
            }
            catch (Exception ex)
            {
                if (s.Problem?.HResult != ex.HResult) App.Log(ex); // retried every second: one line is enough
                s.Problem = ex;
                Close(s);
            }
        }

        static void Close(Source s)
        {
            if (s.Client != null) try { s.Client->Stop(); } catch (COMException) { }
            if (s.Reader != null) s.Reader->Release();
            if (s.Client != null) s.Client->Release();
            s.Reader = null; s.Client = null;
        }

        void Drain(Source s)
        {
            if (s.Reader == null) return;
            try
            {
                float peak = 0;
                while (true)
                {
                    s.Reader->GetNextPacketSize(out uint waiting);
                    if (waiting == 0) break;
                    byte* data; uint frames, flags; ulong place, time;
                    s.Reader->GetBuffer(&data, &frames, &flags, &place, &time);
                    if (frames == 0) break;
                    int n = (int)frames * 2;
                    if (_buffer.Length < n) _buffer = new float[n];
                    var sound = _buffer.AsSpan(0, n);
                    if ((flags & Silent) != 0) sound.Clear(); else new ReadOnlySpan<float>(data, n).CopyTo(sound);
                    s.Reader->ReleaseBuffer(frames);

                    long began = (flags & BadTime) != 0 ? RecordClock.System - frames * VideoWriter.Second / SoundLane.Rate : (long)time;
                    if (s.Mic) foreach (var v in sound) peak = Math.Max(peak, Math.Abs(v));
                    if (_clock.Place(began) is long t) s.Lane.Put(t * SoundLane.Rate / VideoWriter.Second, sound);
                }
                if (s.Mic) _micLevel = Math.Max(peak, _micLevel * 0.86f);
            }
            catch (COMException ex)
            {
                // the device went away: Open() picks the next one within a second
                if (s.Problem == null) App.Log(ex);
                s.Problem = ex;
                Close(s);
            }
        }

        public void Dispose()
        {
            _stop = true;
            _thread.Join(2000);
        }
    }
}
