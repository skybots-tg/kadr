using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Kadr.Core;
using Kadr.Editor;

namespace Kadr.Capture
{
    public enum FinishAction { Copy, Save, Pin }

    public sealed class CaptureResult
    {
        public PixelImage Image;                 // final, flattened
        public PixelImage Base;                  // without annotations
        public List<Annotation> Annotations = new();
        public MonitorInfo Monitor;
        public bool IsWindow;
        public FinishAction Action = FinishAction.Copy;
        public string SavedPath;
        public Int32Rect ScreenRect;             // where it was on screen (for pinning in place)
        public string VideoPath;                 // a finished recording: Image is its first frame
        public TimeSpan VideoLength;
    }

    /// <summary>One capture: a frozen snapshot plus an overlay per monitor.</summary>
    public sealed class CaptureSession
    {
        public readonly ScreenSnapshot Snapshot;
        readonly List<OverlayWindow> _overlays = new();
        internal IReadOnlyList<OverlayWindow> Overlays => _overlays;
        readonly Action<CaptureResult> _done;
        readonly Action<MonitorInfo, Int32Rect, bool> _record;
        readonly IntPtr _previous = Native.GetForegroundWindow(); // where the user was: focus goes back there
        bool _closed;

        public bool WindowMode { get; private set; }
        /// <summary>Choosing an area to film instead of a picture to take.</summary>
        public bool Record { get; private set; }
        public OverlayWindow Active { get; private set; }
        public static CaptureSession Current { get; private set; }

        public CaptureSession(ScreenSnapshot snap, Action<CaptureResult> done, Action<MonitorInfo, Int32Rect, bool> record = null)
        {
            Snapshot = snap;
            _done = done;
            _record = record;
        }

        public void Show(bool startInWindowMode = false, bool record = false)
        {
            Current = this;
            WindowMode = startInWindowMode;
            Record = record;
            var cursorMon = ScreenCapture.MonitorUnderCursor(Snapshot.Monitors);
            foreach (var m in Snapshot.Monitors)
            {
                var o = new OverlayWindow(this, m, Snapshot.CropMonitor(m));
                _overlays.Add(o);
            }
            foreach (var o in _overlays) o.Show();
            var focus = _overlays.FirstOrDefault(o => o.Monitor == cursorMon) ?? _overlays[0];
            focus.ActivateHard();
        }

        public void SetWindowMode(bool on)
        {
            WindowMode = on;
            foreach (var o in _overlays) o.OnModeChanged();
        }

        /// <summary>Picture or video: an area already selected stays.</summary>
        public void SetRecord(bool on)
        {
            if (on == Record) return;
            Record = on;
            WindowMode = false;
            foreach (var o in _overlays) o.OnRecordChanged();
        }

        /// <summary>The area filmed last, if it still fits on one of the screens.</summary>
        public (OverlayWindow overlay, Int32Rect area)? LastArea()
        {
            try
            {
                if (Settings.Current.LastRecordArea is not { Length: > 0 } text) return null;
                var a = Int32Rect.Parse(text);
                foreach (var o in _overlays)
                {
                    var b = o.Monitor.Bounds;
                    if (a.HasArea && a.X >= b.X && a.Y >= b.Y && a.X + a.Width <= b.X + b.Width && a.Y + a.Height <= b.Y + b.Height) return (o, a);
                }
            }
            catch (FormatException) { }
            return null;
        }

        /// <summary>Clear the overlays away and film this part of the screen.</summary>
        public void StartRecording(MonitorInfo m, Int32Rect area, bool countdown)
        {
            Settings.Current.LastRecordArea = area.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Close();
            _record?.Invoke(m, area, countdown);
        }

        public void BeginSelection(OverlayWindow o)
        {
            if (Active != null && Active != o) Active.ResetToIdle();
            Active = o;
        }

        public void Cancel() => Close();

        public void Complete(CaptureResult r)
        {
            Close();
            _done(r);
        }

        void Close()
        {
            if (_closed) return;
            _closed = true;
            FocusReturn.Before(_overlays.ConvertAll(o => o.Handle), _previous);
            foreach (var o in _overlays) o.CloseQuietly();
            _overlays.Clear();
            if (Current == this) Current = null;
            App.TrimMemorySoon();
        }

        public WindowInfo WindowAt(int vx, int vy)
        {
            foreach (var w in Snapshot.Windows)
                if (!w.CoverOnly && vx >= w.Bounds.X && vx < w.Bounds.X + w.Bounds.Width && vy >= w.Bounds.Y && vy < w.Bounds.Y + w.Bounds.Height)
                    return w;
            return null;
        }

        public void CaptureWindow(WindowInfo w, bool shadow)
        {
            var raw = ScreenCapture.CaptureWindow(Snapshot, w);
            var cx = w.Bounds.X + w.Bounds.Width / 2;
            var cy = w.Bounds.Y + w.Bounds.Height / 2;
            var mon = Snapshot.Monitors.FirstOrDefault(m => cx >= m.Bounds.X && cx < m.Bounds.X + m.Bounds.Width && cy >= m.Bounds.Y && cy < m.Bounds.Y + m.Bounds.Height)
                      ?? Snapshot.Monitors[0];
            var styled = WindowStyler.Style(raw, mon.Scale, shadow);
            Complete(new CaptureResult { Image = styled, Base = styled, Monitor = mon, IsWindow = true, ScreenRect = w.Bounds });
        }
    }
}
