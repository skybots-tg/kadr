using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Kadr.Capture;
using Kadr.Editor;

namespace Kadr.Core
{
    /// <summary>
    /// Draws the real overlay moment by moment for the film (kadr --promo-film &lt;job.json&gt; &lt;out&gt;, see promo/film).
    /// The scenario decides what is selected, drawn and typed at every moment; coordinates are DIPs of the filmed screen.
    /// </summary>
    static class PromoFilm
    {
        internal sealed class Moment
        {
            public string File { get; set; }
            public string Phase { get; set; }           // idle, select, edit
            public double[] Cursor { get; set; }
            public double[] Sel { get; set; }           // x, y, width, height
            public double Dim { get; set; } = 1;
            public double Bar { get; set; } = 1;        // how far the toolbar has faded in
            public double BarShift { get; set; }
            public string Tool { get; set; }
            public double[] Arrow { get; set; }         // x1, y1, x2, y2 and, when bent, where its middle is
            public bool Picked { get; set; }            // the last mark shows its handles
            public double[] TextAt { get; set; }
            public string Text { get; set; }

            public List<Annotation> Items()
            {
                var red = AnnotationSurface.Palette[0];
                var list = new List<Annotation>();
                if (Arrow is { } a)
                {
                    var arrow = new ArrowAnnotation { Start = new Point(a[0], a[1]), End = new Point(a[2], a[3]), Color = red, SizeLevel = 2 };
                    if (a.Length > 4) arrow.SetHandle(2, new Point(a[4], a[5]), false);
                    list.Add(arrow);
                }
                if (Label() is { } t) list.Add(t);
                return list;
            }

            TextAnnotation Label() => TextAt == null ? null : new TextAnnotation { Position = new Point(TextAt[0], TextAt[1]), Text = Text ?? "", Color = AnnotationSurface.Palette[0], SizeLevel = 2, Style = TextStyleKind.Outline, Editing = true };

            /// <summary>Where the typing caret stands.</summary>
            public double[] Caret() => Label() is { } t ? new[] { string.IsNullOrEmpty(t.Text) ? t.Position.X : t.TextRect.Right, t.TextRect.Y, t.TextRect.Height } : null;
        }

        sealed class Job
        {
            public string Screen { get; set; }          // picture of the frozen screen
            public double Scale { get; set; }
            public string Lang { get; set; }
            public double[][] Windows { get; set; }     // front to back
            public List<Moment> Moments { get; set; }
            public Moment Result { get; set; }          // the finished shot; only one of the processes makes it
        }

        public static void Run(string jobFile, string outDir)
        {
            var o = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var job = JsonSerializer.Deserialize<Job>(File.ReadAllText(jobFile), o);
            L.Apply(job.Lang);
            Settings.Current.ShowMagnifier = true;
            Settings.Current.LastColor = "#FFFF3B30";
            Settings.Current.LastSize = 2;
            Settings.Current.TextStyle = 0;

            double s = job.Scale;
            var frame = BitmapDecoder.Create(new Uri(Path.GetFullPath(job.Screen)), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            var screen = PixelImage.FromBitmap(frame, s);
            var all = new Int32Rect(0, 0, screen.Width, screen.Height);
            var mon = new MonitorInfo { Bounds = all, WorkArea = all, Scale = s, Primary = true };
            var windows = job.Windows.Select(w => new WindowInfo { Bounds = new Int32Rect((int)(w[0] * s), (int)(w[1] * s), (int)(w[2] * s), (int)(w[3] * s)), Title = "" }).ToList();
            var session = new CaptureSession(new ScreenSnapshot { Image = screen, VirtualBounds = all, Monitors = new() { mon }, Windows = windows }, _ => { });
            var overlay = new OverlayWindow(session, mon, screen);

            var carets = new Dictionary<string, double[]>();
            foreach (var m in job.Moments)
            {
                Save(new JpegBitmapEncoder { QualityLevel = 96 }, overlay.PromoMoment(m), Path.Combine(outDir, m.File));
                if (m.Caret() is { } c) carets[m.File] = c;
            }
            File.WriteAllText(Path.ChangeExtension(jobFile, ".carets.json"), JsonSerializer.Serialize(carets));

            if (job.Result is not { } r) return;
            var crop = new Int32Rect((int)Math.Round(r.Sel[0] * s), (int)Math.Round(r.Sel[1] * s), (int)Math.Round(r.Sel[2] * s), (int)Math.Round(r.Sel[3] * s));
            var shot = screen.Crop(crop).CompositeOver(AnnotationSurface.RenderOverlay(r.Items(), new RenderEnv { Base = screen, BaseOrigin = new Point(0, 0) }, crop, s));
            File.WriteAllBytes(Path.Combine(outDir, "shot.png"), Output.EncodePng(shot));
        }

        static void Save(BitmapEncoder enc, BitmapSource bmp, string path)
        {
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(path);
            enc.Save(fs);
        }
    }
}
