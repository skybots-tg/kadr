using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Kadr.Capture;
using Kadr.Editor;
using Kadr.UI;

namespace Kadr.Core
{
    /// <summary>
    /// Draws the real interface for the film, layer by layer (kadr --promo-film &lt;job.json&gt; &lt;out&gt;, see promo/film).
    /// The scenario decides what is selected, drawn and typed at every moment; coordinates are DIPs of the filmed screen.
    /// </summary>
    static class PromoFilm
    {
        internal sealed class Moment
        {
            public string File { get; set; }
            public string Phase { get; set; }           // idle, window, select, edit, record
            public string[] Layers { get; set; }        // marks, frame, size, loupe, hint, bar, options, window, title
            public double[] Clip { get; set; }          // the part to draw; without it, whatever the layers take
            public double Zoom { get; set; } = 1;       // pixels per pixel of the filmed screen
            public double[] Cursor { get; set; } = { 0, 0 };
            public double[] Sel { get; set; }           // x, y, width, height
            public int Window { get; set; }             // the one under the pointer
            public string Tool { get; set; }
            public double[] Arrow { get; set; }         // x1, y1, x2, y2 and, when bent, where its middle is
            public double[] Blur { get; set; }          // x1, y1, x2, y2
            public int? BlurKind { get; set; }
            public bool Picked { get; set; }            // the last mark shows its handles
            public double[] TextAt { get; set; }
            public string Text { get; set; }

            public List<Annotation> Items()
            {
                var red = AnnotationSurface.Palette[0];
                var list = new List<Annotation>();
                if (Blur is { } b) list.Add(new BlurAnnotation { A = new Point(b[0], b[1]), B2 = new Point(b[2], b[3]), Kind = (BlurKind)(BlurKind ?? 0), SizeLevel = 2 });
                if (Arrow is { } a)
                {
                    var arrow = new ArrowAnnotation { Start = new Point(a[0], a[1]), End = new Point(a[2], a[3]), Color = red, SizeLevel = 2 };
                    if (a.Length > 4) arrow.SetHandle(2, new Point(a[4], a[5]), false);
                    list.Add(arrow);
                }
                if (TextAt is { } t) list.Add(new TextAnnotation { Position = new Point(t[0], t[1]), Text = Text ?? "", Color = red, SizeLevel = 2, Style = TextStyleKind.Outline, Editing = true });
                return list;
            }
        }

        sealed class Shot { public string File { get; set; } public string Window { get; set; } public double Scale { get; set; } }
        sealed class Clock { public string File { get; set; } public double Seconds { get; set; } public float Mic { get; set; } public double Zoom { get; set; } }

        sealed class Job
        {
            public string Screen { get; set; }          // picture of the frozen screen
            public double Scale { get; set; }
            public string Lang { get; set; }
            public double[][] Windows { get; set; } = Array.Empty<double[]>();
            public string[] Titles { get; set; } = Array.Empty<string>();
            public List<Moment> Moments { get; set; } = new();
            public List<Shot> Shots { get; set; } = new();     // windows to be cut out with their shadow
            public List<Clock> Clocks { get; set; } = new();   // the bar that runs during a recording
        }

        public static void Run(string jobFile, string outDir)
        {
            var o = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var job = JsonSerializer.Deserialize<Job>(File.ReadAllText(jobFile), o);
            L.Apply(job.Lang);
            Settings.Current.ShowMagnifier = true;
            Settings.Current.Hotkeys = Hotkeys.Defaults();
            Settings.Current.LastColor = "#FFFF3B30";
            Settings.Current.LastSize = 2;
            Settings.Current.TextStyle = 0;
            Settings.Current.WindowCorners = 1;

            var places = new Dictionary<string, double[]>();
            if (job.Moments.Count > 0)
            {
                double s = job.Scale;
                var screen = PixelImage.FromBitmap(Open(job.Screen), s);
                var all = new Int32Rect(0, 0, screen.Width, screen.Height);
                var mon = new MonitorInfo { Bounds = all, WorkArea = all, Scale = s, Primary = true };
                var windows = job.Windows.Select((w, i) => new WindowInfo { Bounds = new Int32Rect((int)(w[0] * s), (int)(w[1] * s), (int)(w[2] * s), (int)(w[3] * s)), Title = job.Titles.ElementAtOrDefault(i) ?? "" }).ToList();
                var session = new CaptureSession(new ScreenSnapshot { Image = screen, VirtualBounds = all, Monitors = new() { mon }, Windows = windows }, _ => { });
                var overlay = new OverlayWindow(session, mon, screen);
                foreach (var m in job.Moments)
                {
                    Save(overlay.PromoMoment(m, windows, out var at), Path.Combine(outDir, m.File));
                    places[m.File] = new[] { at.X, at.Y, at.Width, at.Height };
                    if (places.Count % 6 == 0) { GC.Collect(); GC.WaitForPendingFinalizers(); } // bitmaps live outside the managed heap: it doesn't know they pile up
                }
            }

            foreach (var c in job.Clocks)
            {
                var bar = new RecordingBar(true, null) { Live = true };
                bar.ShowTime(TimeSpan.FromSeconds(c.Seconds));
                bar.ShowMic(c.Mic, false, false);
                var look = (FrameworkElement)bar.Content;
                bar.Content = null;
                look.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                look.Arrange(new Rect(look.DesiredSize));
                look.UpdateLayout();
                var rtb = new RenderTargetBitmap((int)Math.Ceiling(look.DesiredSize.Width * c.Zoom), (int)Math.Ceiling(look.DesiredSize.Height * c.Zoom), 96 * c.Zoom, 96 * c.Zoom, PixelFormats.Pbgra32);
                rtb.Render(look);
                Save(rtb, Path.Combine(outDir, c.File));
                places[c.File] = new[] { 0, 0, look.DesiredSize.Width, look.DesiredSize.Height };
            }

            foreach (var w in job.Shots)
            {
                File.WriteAllBytes(Path.Combine(outDir, w.File), Output.EncodePng(WindowStyler.Style(PixelImage.FromBitmap(Open(w.Window), 1), w.Scale, true)));
                places[Path.GetFileNameWithoutExtension(w.File)] = new double[] { WindowStyler.SideMargin, WindowStyler.TopMargin };
            }

            File.WriteAllText(Path.ChangeExtension(jobFile, ".places.json"), JsonSerializer.Serialize(places));
        }

        static BitmapSource Open(string path) => BitmapDecoder.Create(new Uri(Path.GetFullPath(path)), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];

        static void Save(BitmapSource bmp, string path)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(path);
            enc.Save(fs);
        }
    }
}
