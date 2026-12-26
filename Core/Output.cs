using System;
using System.IO;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Kadr.Core
{
    public static class Output
    {
        public static byte[] EncodePng(PixelImage img)
        {
            var enc = new PngBitmapEncoder();
            var src = BitmapSource.Create(img.Width, img.Height, 96 * img.Scale, 96 * img.Scale,
                img.HasTransparency() ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, img.Pixels, img.Stride);
            enc.Frames.Add(BitmapFrame.Create(src));
            using var ms = new MemoryStream();
            enc.Save(ms);
            return ms.ToArray();
        }

        /// <summary>False when another program keeps the clipboard locked.</summary>
        public static bool CopyToClipboard(PixelImage img)
        {
            var data = new DataObject();
            data.SetImage(img.FlattenOn(Colors.White));
            data.SetData("PNG", new MemoryStream(img.Png), false);
            return SetClipboard(data);
        }

        static bool SetClipboard(DataObject data)
        {
            // WPF already retries for about a second inside each call
            for (int i = 0; i < 2; i++)
            {
                try { Clipboard.SetDataObject(data, true); return true; }
                catch (Exception ex) { if (i == 1) App.Log(ex); else Thread.Sleep(60); }
            }
            return false;
        }

        public static string NewFileName()
        {
            var now = DateTime.Now;
            return L.En ? $"Screenshot {now:yyyy-MM-dd} at {now:HH.mm.ss}" : $"Снимок экрана {now:yyyy-MM-dd} в {now:HH.mm.ss}";
        }

        public static string NewVideoName()
        {
            var now = DateTime.Now;
            return L.En ? $"Screen Recording {now:yyyy-MM-dd} at {now:HH.mm.ss}" : $"Запись экрана {now:yyyy-MM-dd} в {now:HH.mm.ss}";
        }

        /// <summary>A free name for a new video in the folder, which is made if missing.</summary>
        public static string NewVideoPath(string folder)
        {
            Directory.CreateDirectory(folder);
            string name = NewVideoName(), path = Path.Combine(folder, name + ".mp4");
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{name} ({i}).mp4");
            using (File.Create(path)) { } // no access or a full disk shows up now, not after the recording
            return path;
        }

        /// <summary>The file itself, as if copied in Explorer: chats and mail take it as an attachment.</summary>
        public static bool CopyFileToClipboard(string file)
        {
            var data = new DataObject();
            data.SetFileDropList(new System.Collections.Specialized.StringCollection { file });
            return SetClipboard(data);
        }

        /// <summary>The chosen format, except that transparent window shots stay PNG: JPEG would paint their corners white.</summary>
        public static string ExtensionFor(PixelImage img) => Settings.Current.FileFormat == 1 && !img.HasTransparency() ? ".jpg" : ".png";

        static bool IsJpeg(string path) =>
            path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase);

        /// <summary>Encode by the file's extension.</summary>
        public static void WriteFile(string path, PixelImage img) =>
            File.WriteAllBytes(path, IsJpeg(path) ? Jpeg.Encode(img, Settings.Current.JpegQuality) : img.Png);

        public static string SaveToFolder(PixelImage img, string folder = null)
        {
            folder ??= Settings.Current.Folder;
            Directory.CreateDirectory(folder);
            string name = NewFileName(), ext = ExtensionFor(img);
            string path = Path.Combine(folder, name + ext);
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{name} ({i}){ext}");
            WriteFile(path, img);
            return path;
        }

        public static string SaveTemp(PixelImage img)
        {
            string dir = Path.Combine(Path.GetTempPath(), "Kadr");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, NewFileName() + ExtensionFor(img));
            WriteFile(path, img);
            return path;
        }

        /// <summary>Files made only for dragging a shot out: nobody needs them after a week.</summary>
        public static void CleanTemp()
        {
            try
            {
                var dir = new DirectoryInfo(Path.Combine(Path.GetTempPath(), "Kadr"));
                if (!dir.Exists) return;
                foreach (var f in dir.GetFiles()) if (f.LastWriteTime < DateTime.Now.AddDays(-7)) f.Delete();
            }
            catch (Exception ex) { App.Log(ex); }
        }

        public static string SaveAs(PixelImage img, Window owner)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = NewFileName(),
                DefaultExt = ExtensionFor(img),
                Filter = "PNG|*.png|JPEG|*.jpg;*.jpeg",
                FilterIndex = ExtensionFor(img) == ".jpg" ? 2 : 1,
                InitialDirectory = Settings.Current.Folder,
            };
            if (dlg.ShowDialog(owner) != true) return null;
            WriteFile(dlg.FileName, img);
            return dlg.FileName;
        }

        static byte[] _shutter;

        /// <summary>Soft synthesized camera shutter (two filtered clicks).</summary>
        public static void PlayShutter()
        {
            if (!Settings.Current.PlaySound) return;
            _shutter ??= SynthShutter();
            Task.Run(() =>
            {
                try { using var p = new SoundPlayer(new MemoryStream(_shutter)); p.PlaySync(); } catch { }
            });
        }

        static byte[] SynthShutter()
        {
            const int rate = 44100;
            int n = (int)(rate * 0.16);
            var samples = new short[n];
            var rnd = new Random(7);
            double lp = 0, lp2 = 0;
            void Click(int start, double amp, double decay, double tone)
            {
                for (int i = start; i < n; i++)
                {
                    double t = (i - start) / (double)rate;
                    double env = Math.Exp(-t * decay);
                    if (env < 0.001) break;
                    double noise = rnd.NextDouble() * 2 - 1;
                    lp += (noise - lp) * 0.35;
                    lp2 += (lp - lp2) * 0.5;
                    double body = Math.Sin(2 * Math.PI * tone * t) * 0.35;
                    double v = (lp2 * 0.9 + body) * env * amp;
                    samples[i] = (short)Math.Clamp(samples[i] + v * 32767, short.MinValue, short.MaxValue);
                }
            }
            Click(0, 0.55, 90, 1900);
            Click((int)(rate * 0.055), 0.42, 70, 1300);

            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            w.Write("RIFF"u8.ToArray()); w.Write(36 + n * 2); w.Write("WAVE"u8.ToArray());
            w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data"u8.ToArray()); w.Write(n * 2);
            foreach (var s in samples) w.Write(s);
            return ms.ToArray();
        }
    }
}
