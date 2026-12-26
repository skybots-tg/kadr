using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Kadr.Capture;
using Kadr.Core;
using Kadr.Editor;
using Kadr.UI;

namespace Kadr.Tests
{
    /// <summary>
    /// Checks without a test framework: dotnet run --project tests -c Release [-- outDir [--screen]]
    /// The app's real windows are shown far off screen and read back pixel by pixel, so nothing disturbs the user.
    /// --screen adds what needs the live desktop: a preview in the corner for half a second, and the keyboard hook
    /// with F24, a key no keyboard has and no program listens to.
    /// Groups of checks don't depend on each other, so each runs in its own process, all at the same time.
    /// </summary>
    static class Program
    {
        static readonly List<string> Failed = new();
        static int _passed;

        static void Check(string name, bool ok, string detail = "")
        {
            if (ok) _passed++; else Failed.Add(name);
            Console.WriteLine($"{(ok ? "  ok  " : " FAIL ")} {name}{(detail == "" ? "" : "  (" + detail + ")")}");
        }

        /// <summary>For what a window shows: a loaded machine may draw it late, but it has to get there within five seconds.</summary>
        static void Settles(string name, Func<bool> ok)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool done;
            while (!(done = ok()) && clock.ElapsedMilliseconds < 5000) Pump(150);
            Check(name, done, $"{clock.ElapsedMilliseconds} ms");
        }

        static void Section(string name, Action body)
        {
            Console.WriteLine(name);
            try { body(); } catch (Exception ex) { Check(name + " threw", false, ex.ToString()); }
        }

        static string _out;
        static double _scale;

        [STAThread]
        static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            if (args.Contains("--two-windows")) return HostTwoWindows();
            _out = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : Path.Combine(Path.GetTempPath(), "KadrTests");
            Directory.CreateDirectory(_out);
            int only = Array.IndexOf(args, "--group");
            if (only < 0) return RunGroups(args.Contains("--screen"));
            string group = args[only + 1];
            Settings.TestDir = Path.Combine(_out, "settings-" + group);
            if (Directory.Exists(Settings.TestDir)) Directory.Delete(Settings.TestDir, true);
            App.Headless = true;
            var app = new App();
            app.InitializeComponent();
            Pump(50);
            Settings.Load(); // the defaults: every group starts from its own empty folder
            L.Apply("ru");
            _scale = ScreenCapture.GetMonitors()[0].Scale;

            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var (name, body) in Groups[group])
            {
                clock.Restart();
                Section(name, body);
                Console.WriteLine($"        {name}: {clock.Elapsed.TotalSeconds:F1} s");
            }
            Console.WriteLine($"={_passed} {Failed.Count}");
            return Failed.Count == 0 ? 0 : 1;
        }

        static readonly Dictionary<string, (string, Action)[]> Groups = new()
        {
            ["core"] = new (string, Action)[] { ("Pixels", Pixels), ("File formats", Formats), ("Hotkeys", HotkeyRules), ("Updates", Updates), ("Settings file", SettingsFile), ("Toolbar", ToolbarStrip) },
            ["sharp"] = new (string, Action)[] { ("Pinned picture", Pin), ("Editor", EditorSharp) },
            ["preview"] = new (string, Action)[] { ("Preview", Preview) },
            ["column"] = new (string, Action)[] { ("Preview column", PreviewColumn) },
            ["cards"] = new (string, Action)[] { ("Preview cards", PreviewLooks) },
            ["overlay"] = new (string, Action)[] { ("Overlay", Overlay) },
            ["windows"] = new (string, Action)[] { ("Window shot", WindowShot), ("Windows and menus", Looks) },
            ["screen"] = new (string, Action)[] { ("Visible desktop", Desktop), ("Keyboard hook", Hook) },
            ["focus"] = new (string, Action)[] { ("Focus", Focus) },
        };

        static int RunGroups(bool screen)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var runs = Groups.Keys.Where(g => g is not ("screen" or "focus") || screen).Select(g =>
            {
                var i = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath) { RedirectStandardOutput = true, UseShellExecute = false, StandardOutputEncoding = System.Text.Encoding.UTF8 };
                foreach (var a in new[] { Path.GetFullPath(_out), "--group", g }) i.ArgumentList.Add(a);
                var p = System.Diagnostics.Process.Start(i);
                return (g, p, text: p.StandardOutput.ReadToEndAsync());
            }).ToList();
            int passed = 0, failed = 0;
            foreach (var (g, p, text) in runs)
            {
                // nothing here takes a minute: a stuck group is a failure, not something to wait for
                if (!text.Wait(TimeSpan.FromSeconds(Math.Max(1, 60 - clock.Elapsed.TotalSeconds)))) p.Kill();
                var lines = text.Result.TrimEnd().Split('\n');
                if (!p.WaitForExit(1000)) p.Kill();
                var sum = lines[^1].StartsWith("=") ? lines[^1][1..].Trim().Split(' ') : null;
                if (sum == null) { failed++; Console.WriteLine($" FAIL  group {g} stopped half-way (exit code {p.ExitCode})"); }
                else { passed += int.Parse(sum[0]); failed += int.Parse(sum[1]); }
                foreach (var l in lines) if (!l.StartsWith("=")) Console.WriteLine(l.TrimEnd());
            }
            Console.WriteLine($"\n{passed} passed, {failed} failed in {clock.Elapsed.TotalSeconds:F0} s");
            return failed == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------ checks

        static void Pixels()
        {
            var im = Checker(10, 8, 1);
            var c = im.Crop(new Int32Rect(10, 8, 1, 1));
            Check("crop past the far corner stays inside", c.Width == 1 && c.Height == 1);
            c = im.Crop(new Int32Rect(-5, -5, 100, 100));
            Check("oversized crop is clamped", c.Width == 10 && c.Height == 8);
            var back = Decode(im.Png);
            Check("PNG is lossless", Same(im, back));
        }

        static void Formats()
        {
            // red strokes one pixel wide: the case where halved colour resolution shows
            int w = 120, h = 80;
            var px = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                bool red = i % w % 4 == 0;
                px[i * 4] = px[i * 4 + 1] = (byte)(red ? 40 : 255); px[i * 4 + 2] = 255; px[i * 4 + 3] = 255;
            }
            var img = new PixelImage(w, h, px, 1.25);
            double[] err = new double[3];
            int[] size = new int[3];
            for (int q = 0; q < 3; q++) { var b = Jpeg.Encode(img, q); size[q] = b.Length; err[q] = MeanError(img, Decode(b)); }
            Check("JPEG levels go from finest to lightest", err[0] < err[1] && err[1] < err[2] && size[0] > size[1] && size[1] > size[2],
                $"error {err[0]:F2}/{err[1]:F2}/{err[2]:F2}, bytes {size[0]}/{size[1]}/{size[2]}");
            var wpf = new JpegBitmapEncoder { QualityLevel = 92 };
            wpf.Frames.Add(BitmapFrame.Create(img.FlattenOn(Colors.White)));
            var ms = new MemoryStream(); wpf.Save(ms);
            Check("full colour beats the stock encoder at the same quality", err[1] < MeanError(img, Decode(ms.ToArray())) / 2, $"{err[1]:F2} vs {MeanError(img, Decode(ms.ToArray())):F2}");
            var frame = BitmapDecoder.Create(new MemoryStream(Jpeg.Encode(img, 1)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            Check("JPEG keeps the capture DPI", Math.Abs(frame.DpiX - 120) < 1, $"{frame.DpiX}");

            string dir = Path.Combine(_out, "shots");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Settings.Current.FileFormat = 0;
            Check("PNG by default", Output.SaveToFolder(img, dir).EndsWith(".png") && Same(img, Decode(File.ReadAllBytes(Directory.GetFiles(dir)[0]))));
            Settings.Current.FileFormat = 1;
            var a = Output.SaveToFolder(img, dir); var b2 = Output.SaveToFolder(img, dir);
            Check("JPEG when chosen, and names never clash", a.EndsWith(".jpg") && b2.EndsWith(".jpg") && a != b2);
            Check("transparent shots stay PNG", Output.SaveToFolder(WindowStyler.Style(img, 1.25, true), dir).EndsWith(".png"));
            Settings.Current.FileFormat = 0;
        }

        static void HotkeyRules()
        {
            var k = new HeldKeys();
            Check("first press fires", k.Press(0x2C, 1000));
            Check("auto-repeat doesn't", !k.Press(0x2C, 1500) && !k.Press(0x2C, 1530));
            Check("release, then press fires", k.Release(0x2C) && k.Press(0x2C, 1700));
            Check("a lost key-up doesn't eat the next press", k.Press(0x2C, 9000));
            Check("key clock wrap-around is fine", new HeldKeys() is var z && z.Press(1, uint.MaxValue - 10) && !z.Press(1, 20));
            Check("function keys and PrtSc work alone", Hotkeys.IsUsable(0x71, Mods.None) && Hotkeys.IsUsable(0x2C, Mods.None) && Hotkeys.IsUsable(0x2C, Mods.Shift));
            Check("typing keys need a modifier", !Hotkeys.IsUsable('A', Mods.None) && !Hotkeys.IsUsable('A', Mods.Shift) && !Hotkeys.IsUsable(0x20, Mods.None) && Hotkeys.IsUsable('A', Mods.Ctrl));
            Check("every default is allowed", Hotkeys.Defaults().All(b => Hotkeys.IsUsable(b.Vk, b.Mods)));
        }

        static void Updates()
        {
            Check("version from the redirect", Updater.VersionFromUrl("https://github.com/skybots-tg/kadr/releases/tag/v1.4.0") == new Version(1, 4, 0));
            Check("no version, no guess", Updater.VersionFromUrl("https://github.com/skybots-tg/kadr/releases") == null && Updater.VersionFromUrl(null) == null);
        }

        static void SettingsFile()
        {
            string file = Path.Combine(Settings.TestDir, "settings.json");
            Settings.Current.LastSize = 2;
            Settings.Save();
            Check("saved whole, no leftovers", File.Exists(file) && !File.Exists(file + ".tmp"));
            Settings.Current.LastSize = 0;
            Settings.Load();
            Check("read back", Settings.Current.LastSize == 2);
            File.WriteAllText(file, "{ \"LastSize\": 1, ");
            Settings.Load();
            Check("a broken file is kept aside", File.Exists(file + ".broken") && Settings.Current.LastSize == 1);
            L.Apply("ru");
        }

        static void ToolbarStrip()
        {
            var s = new AnnotationSurface();
            var bar = new Kadr.UI.Toolbar(s);
            s.Color = AnnotationSurface.Palette[0];
            s.Tool = Tool.Arrow;
            s.OnDown(new Point(10, 10), ModifierKeys.None, 1); s.OnMove(new Point(100, 100), ModifierKeys.None); s.OnUp(new Point(100, 100));
            s.Tool = Tool.Blur;
            Check("blur options right after drawing an arrow", (string)Get(bar, "_optionsKind") == "blur");
            s.Tool = Tool.Rect;
            s.Color = AnnotationSurface.Palette[4];
            Check("a new colour doesn't repaint the last arrow", s.Items[0].Color == AnnotationSurface.Palette[0]);
        }

        static void Pin()
        {
            foreach (var (w, h) in new[] { (400, 300), (401, 303) })
            {
                var img = Checker(w, h, _scale);
                var win = new PinWindow(img, new Int32Rect(-3000, 100, w, h)) { ShowActivated = false };
                win.Show(); Pump(200);
                Settles($"pinned {w}×{h} is pixel for pixel", () =>
                {
                    var (shot, at) = Print(win);
                    return Same(img, shot.Crop(new Int32Rect(-3000 - at.X, 100 - at.Y, w, h)));
                });
                win.Close();
            }
        }

        static void EditorSharp()
        {
            foreach (var (w, h) in new[] { (400, 300), (401, 300), (400, 301), (403, 303) })
            {
                var img = Checker(w, h, _scale);
                var ed = OffScreenEditor(img);
                Settles($"editor shows {w}×{h} pixel for pixel", () =>
                {
                    var (shot, at) = Print(ed);
                    var o = ((FrameworkElement)Get(ed, "_picture")).PointToScreen(new Point(0, 0));
                    return Same(img, shot.Crop(new Int32Rect((int)Math.Round(o.X) - at.X, (int)Math.Round(o.Y) - at.Y, w, h)));
                });
                ed.Close();
            }
            var plain = OffScreenEditor(Checker(300, 200, _scale));
            Check("closing untouched asks nothing", (bool)Call(plain, "ConfirmClose"));
            plain.Close();
        }

        static EditorWindow OffScreenEditor(PixelImage img)
        {
            var ed = new EditorWindow(new CaptureResult { Image = img, Base = img }) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 60 };
            ed.Show(); Pump(250);
            return ed;
        }

        static readonly MonitorInfo Off = new() { Bounds = new Int32Rect(-5000, 0, 1000, 900), WorkArea = new Int32Rect(-5000, 0, 1000, 900) };

        static ThumbnailWindow Thumb(PixelImage img, bool window = false, int wait = 500)
        {
            Off.Scale = _scale;
            var t = new ThumbnailWindow(new CaptureResult { Image = img, Base = img, Monitor = Off, IsWindow = window });
            t.ShowAnimated(); Pump(wait);
            return t;
        }

        static void Preview()
        {
            var a = Thumb(Checker(100, 60, _scale)); var b = Thumb(Checker(300, 200, _scale)); var c = Thumb(Checker(300, 200, _scale));
            Check("previews stack without overlap", Bottom(b) <= Top(a) + Shared && Bottom(c) <= Top(b) + Shared, $"{Top(a)} {Top(b)} {Top(c)}");
            a.Dismiss(false); Pump(350);
            var d = Thumb(Checker(300, 200, _scale));
            Check("the gap closes and the next one doesn't cover others", Bottom(c) <= Top(b) + Shared && Bottom(d) <= Top(c) + Shared, $"{Top(b)} {Top(c)} {Top(d)}");

            // swipe: press, drag to the right, let go. Never through mouse events: they would capture the user's real mouse
            var tt = (TranslateTransform)Get(b, "_tt");
            Call(b, "Press", new Point(0, 0));
            tt.X = 30;
            Check("the card follows the swipe", tt.X == 30, $"{tt.X}");
            Call(b, "EndSwipe"); Pump(350);
            Check("a short swipe slides back", b.IsVisible && tt.X == 0, $"{tt.X}");
            Call(b, "Press", new Point(0, 0));
            tt.X = 40;
            Call(b, "CancelPress"); Pump(350);
            Check("a lost press slides back and the countdown goes on", b.IsVisible && tt.X == 0 && ((DispatcherTimer)Get(b, "_timer")).IsEnabled);
            Call(b, "Press", new Point(0, 0));
            tt.X = 80;
            Call(b, "EndSwipe"); Pump(400);
            Check("a swipe dismisses the preview", !b.IsVisible);
        }

        static void PreviewColumn()
        {
            for (int i = 0; i < 9; i++) Thumb(Checker(300, 200, _scale), wait: 30);
            var open = ((IEnumerable<ThumbnailWindow>)typeof(ThumbnailWindow).GetField("Open", F).GetValue(null)).ToList();
            Check("a full column never leaves the screen", open.All(t => Top(t) >= -40), $"{open.Count} open, top {open.Min(Top)}");
            ThumbnailWindow.DismissAll();

            var small = Checker(100, 60, _scale);
            var th = Thumb(small);
            Settles("a small shot is shown at its own size", () =>
            {
                var (shot, at) = Print(th);
                var o = Find<Image>(th).PointToScreen(new Point(0, 0));
                return Same(small, shot.Crop(new Int32Rect((int)Math.Round(o.X) - at.X, (int)Math.Round(o.Y) - at.Y, 100, 60)));
            });
            th.Dismiss(false);
        }

        static void PreviewLooks()
        {
            string desk = Path.Combine(_out, "..", "desk.png");
            if (!File.Exists(desk)) return;
            var full = PixelImage.FromBitmap(BitmapDecoder.Create(new Uri(Path.GetFullPath(desk)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0], _scale);
            foreach (var (n, r, win) in new[]
            {
                ("normal", new Int32Rect(320, 120, 1300, 800), false), ("wide", new Int32Rect(320, 120, 1200, 60), false), ("tall", new Int32Rect(1650, 120, 120, 900), false),
                ("tiny", new Int32Rect(340, 160, 60, 30), false), ("window", new Int32Rect(320, 120, 1300, 800), true),
            })
            {
                var im = full.Crop(r); im = new PixelImage(im.Width, im.Height, im.Pixels, _scale);
                var t = Thumb(win ? WindowStyler.Style(im, _scale, true) : im, win);
                Save(t, $"thumb_{n}");
                var hover = (Grid)Get(t, "_hoverLayer"); hover.BeginAnimation(UIElement.OpacityProperty, null); hover.Opacity = 1; Pump(80);
                Save(t, $"thumb_{n}_hover");
                t.Dismiss(false);
            }
        }

        static void Overlay()
        {
            string desk = Path.Combine(_out, "..", "desk.png");
            var img = File.Exists(desk)
                ? PixelImage.FromBitmap(BitmapDecoder.Create(new Uri(Path.GetFullPath(desk)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0], _scale)
                : Checker(2560, 1440, _scale);
            var mon = new MonitorInfo { Bounds = new Int32Rect(-6000, 0, img.Width, img.Height), WorkArea = new Int32Rect(-6000, 0, img.Width, img.Height), Scale = _scale };
            var snap = new ScreenSnapshot { Image = img, VirtualBounds = mon.Bounds, Monitors = new() { mon }, Windows = new() };
            foreach (var kind in new[] { "edit", "select", "hint" })
            {
                CaptureResult result = null;
                var session = new CaptureSession(snap, r => result = r);
                var ov = new OverlayWindow(session, mon, img) { ShowActivated = false };
                ov.Show(); Pump(200);
                var sel = new Rect(333, 251, 1201, 703);
                if (kind == "edit") ov.PromoEditing(sel, new List<Annotation>(), Tool.Arrow);
                else if (kind == "select") ov.PromoSelecting(sel, new Point(sel.Right / _scale, sel.Bottom / _scale));
                else { session.SetWindowMode(true); Call(ov, "ShowHint"); }
                Pump(450);
                var (shot, at) = Print(ov);
                File.WriteAllBytes(Path.Combine(_out, $"overlay_{kind}.png"), shot.Png);
                if (kind == "edit")
                {
                    var inner = new Int32Rect(360, 300, 1100, 600);
                    Check("the frozen screen is pixel for pixel", Same(img.Crop(inner), shot.Crop(inner)));
                    Call(ov, "Finish", FinishAction.Copy);
                    Check("the shot is exactly the selected pixels", result != null && Same(img.Crop(new Int32Rect(333, 251, 1201, 703)), result.Image));
                }
                ov.CloseQuietly();
            }
        }

        static void WindowShot()
        {
            var img = Checker(640, 400, 1);
            var s = WindowStyler.Style(img, _scale, true);
            int ml = (s.Width - 638) / 2, mt = (int)Math.Round(32 * _scale);
            Check("window pixels are untouched inside the frame", Same(img.Crop(new Int32Rect(41, 41, 500, 300)), s.Crop(new Int32Rect(ml + 40, mt + 40, 500, 300))));
            Check("corners are transparent, edges anti-aliased", s.GetPixel(0, 0).A == 0 && Enumerable.Range(0, 30).Any(i => s.GetPixel(ml + i, mt).A is > 40 and < 215));
            Check("the shadow fades out before the picture ends", Enumerable.Range(0, s.Width).All(x => s.GetPixel(x, 0).A <= 2 && s.GetPixel(x, s.Height - 1).A <= 3));

        }

        /// <summary>Nothing to assert here beyond "it opens": the pictures are for a look by eye.</summary>
        static void Looks()
        {
            Window sw;
            foreach (var (fmt, lang) in new[] { (0, "ru"), (1, "ru"), (1, "en") })
            {
                Settings.Current.FileFormat = fmt; L.Apply(lang);
                sw = (Window)Activator.CreateInstance(typeof(SettingsWindow), true);
                Shot(sw, $"settings_{lang}_{fmt}", 1500);
            }
            L.Apply("ru");
            Settings.Current.FileFormat = 0;
            Shot(new ConfirmWindow("Сохранить пометки?", "Снимок обновится в папке и в буфере обмена.", "Сохранить", "Не сохранять", "Отмена"), "confirm");
            Shot(InstallWindow.ForInstall(), "install");

            // the tray menu, drawn without putting an icon into the user's tray
            var tray = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Tray));
            Set(tray, "_app", App.Instance);
            var menu = (System.Windows.Forms.ContextMenuStrip)Call(tray, "BuildMenu");
            typeof(System.Windows.Forms.ContextMenuStrip).BaseType.GetMethod("OnOpening", F).Invoke(menu, new object[] { new System.ComponentModel.CancelEventArgs() });
            menu.CreateControl(); menu.PerformLayout();
            using var bmp = new System.Drawing.Bitmap(menu.Width, menu.Height);
            menu.Items[0].Select();
            menu.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, menu.Width, menu.Height));
            bmp.Save(Path.Combine(_out, "tray.png"));
            Console.WriteLine($"        menu {menu.Size} display {menu.DisplayRectangle} item {menu.Items[0].Bounds}");
            Check("settings, dialogs and the tray menu open", bmp.Width > 100);
        }

        static void Shot(Window w, string name, double height = 0)
        {
            w.ShowActivated = false; w.ShowInTaskbar = false; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -4000; w.Top = 20;
            if (height > 0) { w.MaxHeight = height; w.Height = height; }
            w.Show(); Pump(350);
            Save(w, name);
            w.Close();
        }

        static void Desktop()
        {
            var mon = ScreenCapture.GetMonitors()[0];
            // a flat magenta picture is easy to spot if it leaks into a capture
            var px = new byte[300 * 200 * 4];
            for (int i = 0; i < px.Length; i += 4) { px[i] = 255; px[i + 2] = 255; px[i + 3] = 255; }
            var img = new PixelImage(300, 200, px, mon.Scale);
            var t = new ThumbnailWindow(new CaptureResult { Image = img, Base = img, Monitor = mon });
            t.ShowAnimated(); Pump(500);
            var full = ScreenCapture.CaptureRect(mon.Bounds);
            int hits = 0;
            for (int i = 0; i < full.Pixels.Length; i += 4) if (full.Pixels[i] == 255 && full.Pixels[i + 1] == 0 && full.Pixels[i + 2] == 255) hits++;
            Check("the preview doesn't get into the next shot", hits < 500, $"{hits} px");
            Check("and isn't offered as a window", !ScreenCapture.EnumerateWindows().Any(w => w.Handle == new WindowInteropHelper(t).Handle));
            t.Dismiss(false);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

        static void Hook()
        {
            const byte F24 = 0x87;
            int fired = 0;
            void Down() { keybd_event(F24, 0, 0, UIntPtr.Zero); Pump(60); }
            void Up() { keybd_event(F24, 0, 2, UIntPtr.Zero); Pump(60); }

            var hook = new HotkeyHook(Dispatcher.CurrentDispatcher);
            hook.SetBindings(new (int, Mods, Action)[] { (F24, Mods.None, () => fired++) });
            hook.Start();
            Down(); Up();
            Check("a press reaches the app", fired == 1, $"{fired}");
            Down(); Down(); Down(); Up();
            Check("holding the key fires once", fired == 2, $"{fired}");
            for (int i = 0; i < 5; i++) Call(hook, "Renew");
            Pump(150);
            Down(); Up();
            Check("a renewed hook fires once, not twice", fired == 3, $"{fired}");
            (int vk, Mods mods) got = default;
            hook.Record((vk, mods) => got = (vk, mods));
            Down(); Up();
            Check("recording takes the key instead of firing", fired == 3 && got.vk == F24, $"{fired} {got}");
            hook.Dispose(); Pump(150);
            Down(); Up();
            Check("silent after shutdown", fired == 3, $"{fired}");

            ScreenCapture.TakeSnapshot(); // the first one also pays for loading code
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var snap = ScreenCapture.TakeSnapshot();
            Check("the whole desktop is grabbed at full size", snap.Image.Width == snap.VirtualBounds.Width && snap.Image.Height == snap.VirtualBounds.Height && snap.Windows.Count > 0,
                $"{snap.Image.Width}×{snap.Image.Height}, {snap.Windows.Count} windows, {clock.ElapsedMilliseconds} ms");
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct LastInput { public int Size; public int Time; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput i);

        /// <summary>Takes the keyboard for two seconds, so it only runs while nobody is typing, and gives it back.</summary>
        static void Focus()
        {
            var li = new LastInput { Size = 8 };
            GetLastInputInfo(ref li);
            if (Environment.TickCount - li.Time < 15000) { Console.WriteLine("        skipped: someone is at the computer"); return; }
            var users = Native.GetForegroundWindow();
            // Which window Windows picks by itself depends on everything open on the desktop and can't be staged here.
            // So the checks are about what the fix promises: focus is handed over while our window still exists.
            var info = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath, "--two-windows") { RedirectStandardOutput = true, RedirectStandardInput = true, UseShellExecute = false };
            using var host = System.Diagnostics.Process.Start(info);
            IntPtr hBelow = (IntPtr)long.Parse(host.StandardOutput.ReadLine()), hFront = (IntPtr)long.Parse(host.StandardOutput.ReadLine());
            Pump(200);
            Check("the test holds the keyboard", Native.GetForegroundWindow() == hFront);

            var img = Checker(300, 200, _scale);
            var mon = new MonitorInfo { Bounds = new Int32Rect(-6000, 0, 300, 200), WorkArea = new Int32Rect(-6000, 0, 300, 200), Scale = _scale };
            var snap = new ScreenSnapshot { Image = img, VirtualBounds = mon.Bounds, Monitors = new() { mon }, Windows = new() };
            var s = new CaptureSession(snap, _ => { });
            s.Show(); Pump(150);
            Check("the capture takes the keyboard", CaptureSession.Current == s && Native.GetForegroundWindow() == s.Overlays[0].Handle);
            IntPtr atClosing = default;
            s.Overlays[0].Closing += (_, _) => atClosing = Native.GetForegroundWindow();
            s.Cancel();
            Check("cancelling hands it over before the overlay goes", atClosing == hFront);
            Pump(150);
            Check("and it stays with the window in front", Native.GetForegroundWindow() == hFront);

            s = new CaptureSession(snap, _ => { });
            s.Show(); Pump(150);
            Native.SetForegroundWindow(hBelow); Pump(80);
            s.Cancel(); Pump(150);
            Check("a window picked meanwhile keeps it", Native.GetForegroundWindow() == hBelow);

            Native.ForceForeground(hFront); Pump(80);
            var pin = new PinWindow(img, new Int32Rect(-6000, 0, 300, 200));
            pin.Show(); Native.ForceForeground(new WindowInteropHelper(pin).Handle); Pump(150);
            pin.Closing += (_, _) => atClosing = Native.GetForegroundWindow();
            atClosing = default;
            pin.Close();
            Check("closing a pin hands it over too", atClosing == hFront);
            Native.ForceForeground(users);
            host.StandardInput.Close();
            if (!host.WaitForExit(3000)) host.Kill();
        }

        static int HostTwoWindows()
        {
            foreach (var name in new[] { "below", "front" })
            {
                var w = new Window { Width = 200, Height = 120, Left = -7000, Top = 100, ShowActivated = false, Title = name };
                w.Show();
                var h = new WindowInteropHelper(w).Handle;
                Native.ForceForeground(h);
                Pump(100);
                Console.WriteLine((long)h);
            }
            var ui = Dispatcher.CurrentDispatcher;
            new System.Threading.Thread(() => { Console.In.ReadToEnd(); ui.InvokeShutdown(); }) { IsBackground = true }.Start();
            Dispatcher.Run();
            return 0;
        }

        // ------------------------------------------------------------------ helpers

        const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        static object Get(object o, string f) => o.GetType().GetField(f, F).GetValue(o);
        static void Set(object o, string f, object v) => o.GetType().GetField(f, F).SetValue(o, v);
        static object Call(object o, string m, params object[] a) => o.GetType().GetMethod(m, F).Invoke(o, a);

        static int Shared => (int)Math.Ceiling(20 * _scale) + 1; // neighbours share the transparent margin
        static Native.RECT Rc(Window w) { Native.GetWindowRect(new WindowInteropHelper(w).Handle, out var r); return r; }
        static int Top(Window w) => Rc(w).Top;
        static int Bottom(Window w) => Rc(w).Bottom;

        static void Pump(int ms)
        {
            var f = new DispatcherFrame();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += (_, _) => { t.Stop(); f.Continue = false; };
            t.Start();
            Dispatcher.PushFrame(f);
        }

        static PixelImage Checker(int w, int h, double s)
        {
            var px = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    px[i] = px[i + 1] = px[i + 2] = (byte)(((x + y) & 1) * 255);
                    px[i + 3] = 255;
                }
            return new PixelImage(w, h, px, s);
        }

        static (PixelImage img, Int32Rect at) Print(Window w)
        {
            // windows hidden from capture come out black: lift that for the picture
            var h = new WindowInteropHelper(w).Handle;
            Native.SetWindowDisplayAffinity(h, 0);
            Pump(60);
            var r = Rc(w);
            var at = new Int32Rect(r.Left, r.Top, r.Width, r.Height);
            PixelImage img = null;
            // a busy machine may need a moment before the first frame is there
            for (int i = 0; i < 15 && img == null; i++)
            {
                if (i > 0) Pump(200);
                img = (PixelImage)typeof(ScreenCapture).GetMethod("PrintWindowImage", F).Invoke(null, new object[] { h, at });
            }
            return (img ?? throw new InvalidOperationException("the window didn't draw"), at);
        }

        static void Save(Window w, string name) => File.WriteAllBytes(Path.Combine(_out, name + ".png"), Print(w).img.Png);

        static T Find<T>(DependencyObject d) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is T t) return t;
                if (Find<T>(c) is { } deep) return deep;
            }
            return null;
        }

        static PixelImage Decode(byte[] b) => PixelImage.FromBitmap(BitmapDecoder.Create(new MemoryStream(b), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], 1);

        static bool Same(PixelImage a, PixelImage b)
        {
            if (a.Width != b.Width || a.Height != b.Height) return false;
            int bad = 0;
            for (int i = 0; i < a.Pixels.Length; i++) if (i % 4 != 3 && Math.Abs(a.Pixels[i] - b.Pixels[i]) > 1) bad++;
            return bad == 0;
        }

        static double MeanError(PixelImage a, PixelImage b)
        {
            double sum = 0;
            for (int i = 0; i < a.Pixels.Length; i++) if (i % 4 != 3) sum += Math.Abs(a.Pixels[i] - b.Pixels[i]);
            return sum / (a.Pixels.Length * 3 / 4);
        }
    }
}
