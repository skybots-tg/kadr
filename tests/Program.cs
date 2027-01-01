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
using Kadr.Record;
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
            if (args.Length > 0 && args[0] == "--film") return Film(args);
            if (args.Length > 2 && args[0] == "--session") { Hotkeys.Normalize(Settings.Current); _ = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; FilmOwnWindow(args[1], int.Parse(args[2]), args.Contains("pause"), args.Contains("cover")); return 0; }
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
            ["bars"] = new (string, Action)[] { ("Markup bar", Bars) },
            ["overlay"] = new (string, Action)[] { ("Overlay", Overlay), ("Selection frame", SelectionFrame) },
            ["video"] = new (string, Action)[] { ("Recording clock", ClockRules), ("Recording sound", SoundRules), ("Recording places", PlaceRules), ("Recording windows", RecordLooks) },
            ["video-area"] = new (string, Action)[] { ("Choosing what to film", RecordOverlay) },
            ["windows"] = new (string, Action)[] { ("Window shot", WindowShot), ("Windows and menus", Looks) },
            ["screen"] = new (string, Action)[] { ("Visible desktop", Desktop), ("Keyboard hook", Hook) },
            ["film"] = new (string, Action)[] { ("Live recording", LiveRecording), ("From countdown to preview", LiveApp) },
            ["focus"] = new (string, Action)[] { ("Focus", Focus) },
            ["online"] = new (string, Action)[] { ("Updates from GitHub", UpdatesLive) },
        };

        static int RunGroups(bool screen)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var runs = Groups.Keys.Where(g => g is not ("screen" or "focus" or "film" or "online") || screen).Select(g =>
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

            string sha = new string('a', 64);
            string Json(string version, string size, string hash) => $"{{\"version\":\"{version}\",\"size\":{size},\"sha256\":\"{hash}\",\"notes\":\"## Кадр\\n- раз\",\"url\":\"https://example.com/x.exe\"}}";
            var r = Updater.ParseManifest(Json("9.8.7", "123", sha));
            Check("the release's own description is enough to update", r is { Tag: "v9.8.7", Size: 123, Notes: "## Кадр\n- раз" } && r.Version == new Version(9, 8, 7) && r.Sha256 == sha && Updater.IsNewer(r));
            Check("the file comes from our releases whatever the description says", r.DownloadUrl == "https://github.com/skybots-tg/kadr/releases/download/v9.8.7/Kadr.exe");
            Check("a description without a checksum doesn't count", Updater.ParseManifest(Json("9.8.7", "123", "")) == null && Updater.ParseManifest(Json("9.8.7", "0", sha)) == null && Updater.ParseManifest(Json("next", "123", sha)) == null);
            Check("nor does something else entirely", Updater.ParseManifest("<html>") == null && Updater.ParseManifest("{}") == null && Updater.ParseManifest("[]") == null && Updater.ParseManifest("{\"version\":1}") == null);
        }

        /// <summary>Against the real GitHub: what the latest release says about itself matches the file it offers.</summary>
        static void UpdatesLive()
        {
            var (v, r) = System.Threading.Tasks.Task.Run(async () => { var v = await Updater.PeekLatestAsync(); return (v, await Updater.FetchManifestAsync(v)); }).GetAwaiter().GetResult();
            Check("the latest release describes itself without the API", r != null && r.Version == v, $"{v}, {r?.Tag ?? "none"}");
            if (r == null) return;
            using var c = new System.Net.Http.HttpClient();
            using var resp = c.Send(new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Head, r.DownloadUrl));
            Check("and its file is there, of that size", resp.IsSuccessStatusCode && resp.Content.Headers.ContentLength == r.Size, $"{(int)resp.StatusCode}, {resp.Content.Headers.ContentLength}");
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

        /// <summary>The screen under the bar: desk.png next to the output folder, or a checkerboard.</summary>
        static PixelImage Desk(string name = "desk")
        {
            string desk = Path.Combine(_out, "..", name + ".png");
            return File.Exists(desk)
                ? PixelImage.FromBitmap(BitmapDecoder.Create(new Uri(Path.GetFullPath(desk)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0], _scale)
                : Checker(2560, 1440, _scale);
        }

        static (CaptureSession, OverlayWindow, Kadr.UI.Toolbar, AnnotationSurface) OpenOverlay(PixelImage img, Rect area)
        {
            var mon = new MonitorInfo { Bounds = new Int32Rect(-6000, 0, img.Width, img.Height), WorkArea = new Int32Rect(-6000, 0, img.Width, img.Height), Scale = _scale };
            var session = new CaptureSession(new ScreenSnapshot { Image = img, VirtualBounds = mon.Bounds, Monitors = new() { mon }, Windows = new() }, _ => { });
            var o = new OverlayWindow(session, mon, img) { ShowActivated = false };
            ((List<OverlayWindow>)Get(session, "_overlays")).Add(o);
            o.Show(); Pump(150);
            o.SelectArea(area); Pump(500);
            return (session, o, (Kadr.UI.Toolbar)Get(o, "_toolbar"), (AnnotationSurface)Get(o, "_surface"));
        }

        static IEnumerable<T> All<T>(DependencyObject d) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is T hit) yield return hit;
                foreach (var x in All<T>(c)) { yield return x; }
            }
        }

        static void Press(DependencyObject bar, string tip)
        {
            var el = All<FrameworkElement>(bar).First(e => e.ToolTip is string t && t.StartsWith(tip));
            if (el is ToolButton b) ((Action)Get(b, "Click"))();
            else el.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        }

        static void Bars()
        {
            void Shot(Window w, Kadr.UI.Toolbar t, string name)
            {
                var root = (FrameworkElement)w.Content;
                var r = t.Main.TransformToAncestor(root).TransformBounds(new Rect(t.Main.RenderSize));
                r.Inflate(30, 30); r.Intersect(new Rect(root.RenderSize));
                File.WriteAllBytes(Path.Combine(_out, name + ".png"), Drawn(root, new Rect(Math.Floor(r.X * _scale) / _scale, Math.Floor(r.Y * _scale) / _scale, r.Width, r.Height)).Png);
            }
            Settings.Current.LastColor = AnnotationSurface.Palette[0].ToString();
            foreach (var (lang, desk) in new[] { ("ru", "desk"), ("en", "desk_dark") })
            {
                L.Apply(lang);
                var (session, o, bar, s) = OpenOverlay(Desk(desk), new Rect(500, 260, 1500, 700));
                string ru(string r, string e) => lang == "ru" ? r : e;
                double left() => Canvas.GetLeft(bar.Main);
                double middle() => left() + bar.Main.ActualWidth / 2;
                Check($"the bar stands in the middle under the area ({lang})", Math.Abs(middle() - 1250 / _scale) < 1.5, $"{middle() * _scale:F0}");
                Shot(o, bar, $"bar_{lang}_0");
                s.Tool = Tool.Arrow; s.Color = AnnotationSurface.Palette[0]; s.SizeLevel = 1; Pump(400);
                Shot(o, bar, $"bar_{lang}_1_arrow");
                double was = left(), wide = bar.Main.ActualWidth;
                s.Tool = Tool.Pen; Pump(80); double during = bar.Main.ActualWidth; Pump(400);
                Check($"another tool doesn't move or stretch the bar ({lang})", Math.Abs(left() - was) < 0.01 && Math.Abs(bar.Main.ActualWidth - wide) < 1.1 && Math.Abs(during - wide) < 2.1, $"{wide:F1} {during:F1} {bar.Main.ActualWidth:F1}");
                Press(bar.Main, ru("Цвет — 1…9", "Color — 1…9")); Pump(400);
                Shot(o, bar, $"bar_{lang}_2_colours");
                Check($"the colours open in place, the bar keeps its left end ({lang})", bar.Main.ActualWidth > wide + 100 && Math.Abs(left() - was) < 0.01);
                Press(bar.Main, ru("Цвет — 5", "Color — 5")); Pump(400);
                Check($"a picked colour folds them back ({lang})", s.Color == AnnotationSurface.Palette[4] && Math.Abs(bar.Main.ActualWidth - wide) < 1.1);
                Press(bar.Main, ru("Толщина", "Thickness"));
                Check($"a click on the thickness goes one step up ({lang})", s.SizeLevel == 2);
                Press(bar.Main, ru("Толщина", "Thickness"));
                Check($"and round to the thinnest ({lang})", s.SizeLevel == 0);
                s.SizeLevel = 1;
                s.Tool = Tool.Text; Pump(400); Shot(o, bar, $"bar_{lang}_3_text");
                Press(bar.Main, ru("Вид текста", "Text style")); Pump(400); Shot(o, bar, $"bar_{lang}_4_styles");
                s.Tool = Tool.Counter; Pump(400); Shot(o, bar, $"bar_{lang}_5_counter");
                s.Tool = Tool.Blur; Pump(400); Shot(o, bar, $"bar_{lang}_6_blur");
                Press(bar.Main, ru("Чем закрыть", "How to hide")); Pump(400); Shot(o, bar, $"bar_{lang}_7_kinds");
                bar.CloseChoice(); Pump(400);
                Check($"a press on the picture folds the choice ({lang})", (string)Get(bar, "_choice") == null && (string)Get(bar, "_optionsKind") == "blur");
                session.Cancel();
            }
            L.Apply("ru");

            foreach (var desk in new[] { "desk", "desk_dark" })
            {
                var (c, o, bar, s) = OpenOverlay(Desk(desk), new Rect(260, 150, 2040, 940));
                s.Load(new Annotation[] { new ArrowAnnotation { Start = new Point(900, 430), End = new Point(1370, 150), Color = AnnotationSurface.Palette[0], SizeLevel = 2 }, new BlurAnnotation { A = new Point(740, 330), B2 = new Point(960, 780), Kind = BlurKind.Pixelate, SizeLevel = 1 } });
                s.Tool = Tool.Arrow; s.Select(s.Items[0]); Pump(400);
                File.WriteAllBytes(Path.Combine(_out, $"bar_whole_{desk}.png"), Print(o).img.Png);
                c.Cancel();
            }

            // the settings belong to the selected mark, whatever tool is in hand
            var (ses, ov, tb, sf) = OpenOverlay(Desk(), new Rect(500, 260, 1500, 700));
            sf.Load(new Annotation[] { new BlurAnnotation { A = new Point(500, 300), B2 = new Point(700, 400), Kind = BlurKind.Gaussian, SizeLevel = 0 } });
            sf.Tool = Tool.Arrow; sf.Select(sf.Items[0]); Pump(400);
            Shot(ov, tb, "bar_selected");
            Check("a selected mark opens its own tool", (string)Get(tb, "_optionsKind") == "blur" && All<TextBlock>(tb.Main).Any(t => t.Text == "Размытие"));
            ses.Cancel();

            var small = Desk().Crop(new Int32Rect(0, 0, (int)(853 * _scale), (int)(480 * _scale)));
            (ses, ov, tb, sf) = OpenOverlay(small, new Rect(0, 0, small.Width, small.Height));
            sf.Tool = Tool.Arrow; Pump(300); Press(tb.Main, "Цвет — 1…9"); Pump(400);
            Shot(ov, tb, "bar_small");
            var end = tb.Main.TransformToAncestor((Visual)ov.Content).TransformBounds(new Rect(tb.Main.RenderSize));
            Check("on a small screen the whole bar is in reach", end.Left >= 0 && end.Right <= 853.5, $"{end.Left:F0}…{end.Right:F0}");
            ses.Cancel();

            var ed = OffScreenEditor(Checker(700, 380, _scale));
            Pump(300);
            var eb = (Kadr.UI.Toolbar)Get(ed, "_toolbar");
            Check("no button for filming in the editor", !All<FrameworkElement>(eb.Main).Any(e => e.ToolTip is string t && t.StartsWith("Записать")));
            Shot(ed, eb, "bar_editor");
            double x0 = eb.Main.Margin.Left;
            Press(eb.Main, "Цвет — 1…9"); Pump(400);
            Check("the editor's bar grows to the right too", Math.Abs(eb.Main.Margin.Left - x0) < 0.01 && eb.Main.ActualWidth + x0 < ed.ActualWidth, $"{x0:F1} {eb.Main.Margin.Left:F1} {eb.Main.ActualWidth:F0} of {ed.ActualWidth:F0}");
            Shot(ed, eb, "bar_editor_colours");
            ed.Close();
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

        /// <summary>Eight white circles, all alike and even, and a line that runs through to every corner.</summary>
        static void SelectionFrame()
        {
            var px = new byte[1000 * 800 * 4];
            for (int i = 0; i < px.Length; i++) px[i] = (byte)(i % 4 == 3 ? 255 : 100);
            var sel = new Rect(133, 151, 601, 403); // odd sides: the middle of each falls inside a pixel
            var (_, o, _, _) = OpenOverlay(new PixelImage(1000, 800, px, _scale), sel);
            var shot = Print(o).img;
            o.CloseQuietly();
            File.WriteAllBytes(Path.Combine(_out, "selection_frame.png"), shot.Png);

            double size = (double)o.GetType().GetProperty("HandlePx", F).GetValue(o), ring = Math.Max(1, Math.Round(0.8 * _scale));
            int half = (int)(size / 2) + 2;
            int x0 = (int)sel.X, x1 = (int)Math.Round(sel.X + sel.Width / 2), x2 = (int)sel.Right, y0 = (int)sel.Y, y1 = (int)Math.Round(sel.Y + sel.Height / 2), y2 = (int)sel.Bottom;
            // a circle half a pixel off, or of another size or colour, has pixels inside its ring that are not white
            int Dull(int cx, int cy)
            {
                int n = 0;
                for (int y = -half; y < half; y++)
                    for (int x = -half; x < half; x++)
                        if (Math.Sqrt((x + 0.5) * (x + 0.5) + (y + 0.5) * (y + 0.5)) <= size / 2 - ring - 0.4)
                            for (int c = 0, i = ((cy + y) * shot.Width + cx + x) * 4; c < 3; c++) if (shot.Pixels[i + c] < 225) { n++; break; }
                return n;
            }
            var dull = new[] { Dull(x0, y0), Dull(x1, y0), Dull(x2, y0), Dull(x2, y1), Dull(x2, y2), Dull(x1, y2), Dull(x0, y2), Dull(x0, y1) };
            Check("the eight handles are the same white circle on whole pixels", dull.All(n => n == 0), $"({string.Join(" ", dull)})");
            bool grey = true;
            for (int i = 0; i < shot.Pixels.Length; i += 4)
                if (i / 4 / shot.Width <= y2 + half && i / 4 / shot.Width >= y0 && Math.Abs(shot.Pixels[i] - shot.Pixels[i + 2]) > 8) grey = false;
            Check("the frame has no colour of its own", grey);
            bool whole = true;
            for (int y = y2 - 40; y < y2 - half; y++) whole &= shot.Pixels[(y * shot.Width + x2) * 4] > 230;
            for (int x = x2 - 40; x < x2 - half; x++) whole &= shot.Pixels[(y2 * shot.Width + x) * 4] > 230;
            Check("the line runs to the corner", whole);
        }

        static void Overlay()
        {
            var img = Desk();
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

        const long Sec = 10_000_000;

        static void ClockRules()
        {
            var c = new RecordClock();
            Check("nothing before the start", c.LengthAt(5 * Sec) == 0 && c.Place(5 * Sec) == null && !c.Running);
            c.Start(10 * Sec); c.Pause(14 * Sec);
            Check("a pause stops the time", c.LengthAt(20 * Sec) == 4 * Sec && c.Place(15 * Sec) == null && !c.Running);
            c.Start(20 * Sec);
            Check("and it goes on where it stopped", c.LengthAt(21 * Sec) == 5 * Sec && c.Place(21 * Sec) == 5 * Sec);
            Check("late sound still finds its place before the pause", c.Place(13 * Sec) == 3 * Sec && c.Place(9 * Sec) == null);
        }

        static void SoundRules()
        {
            float[] Tone(int n, float v) => Enumerable.Repeat(v, n * 2).ToArray();
            float[] Mix(SoundLane l, long from, int n) { var m = new float[n * 2]; l.Take(from, m); return m; }

            var a = new SoundLane();
            a.Put(1000, Tone(480, 0.5f)); a.Put(1481, Tone(480, 0.5f)); // the second one a sample late: just clock noise
            var got = Mix(a, 0, 3000);
            Check("packets join without a gap", Enumerable.Range(1000, 960).All(i => got[i * 2] == 0.5f) && got[999 * 2] == 0 && got[1960 * 2] == 0);
            Check("taken sound isn't played twice", Mix(a, 3000, 3000).All(v => v == 0));

            var b = new SoundLane();
            b.Put(0, Tone(480, 0.5f)); b.Put(20000, Tone(480, 0.25f));
            got = Mix(b, 0, 24000);
            Check("sound after a silence lands where it was heard", got[19999 * 2] == 0 && got[20000 * 2] == 0.25f && got[1000 * 2] == 0);

            // a sound card running 0.05 % fast for ten minutes: the drift must stay below what the eye notices
            var d = new SoundLane();
            long at = 0, taken = 0; double worst = 0;
            for (int i = 0; i < 60_000; i++)
            {
                double real = i * 480 / 1.0005;
                d.Put((long)real, Tone(480, 0.1f));
                at = (long)Get(d, "_next");
                worst = Math.Max(worst, Math.Abs(at - (real + 480)));
                if (at - taken > 9600) { Mix(d, taken, 4800); taken += 4800; }
            }
            Check("a sound card with its own clock doesn't drift away", worst < 48 * 5, $"{worst / 48:F1} ms at most");
            Check("loud sounds bend instead of wrapping", SoundLane.ToPcm(1.9f) is > 32000 and <= 32767 && SoundLane.ToPcm(-1.9f) is < -32000 and >= -32767 && Math.Abs(SoundLane.ToPcm(0.5f) - 16384) <= 1);
        }

        static void PlaceRules()
        {
            var mon = new Int32Rect(0, 0, 2560, 1440);
            Check("the whole screen is filmed as it is", ScreenRecorder.Fit(mon, mon) == mon);
            Check("odd edges become even", ScreenRecorder.Fit(new Int32Rect(11, 13, 801, 601), mon) == new Int32Rect(11, 13, 800, 600));
            var t = ScreenRecorder.Fit(new Int32Rect(2550, 1435, 8, 4), mon);
            Check("a tiny area grows and stays on the screen", t.Width == 64 && t.Height == 64 && t.X + t.Width <= 2560 && t.Y + t.Height <= 1440, $"{t}");
            Check("a second screen to the left works too", ScreenRecorder.Fit(new Int32Rect(-1920, 0, 1920, 1080), new Int32Rect(-1920, 0, 1920, 1080)).X == -1920);
            Check("5K and ultrawide are scaled to what H.264 takes", VideoWriter.FrameSize(5120, 2880) == (4096, 2304) && VideoWriter.FrameSize(5120, 1440) == (4096, 1152) && VideoWriter.FrameSize(3840, 2160) == (3840, 2160));

            var work = new Int32Rect(0, 0, 2560, 1380);
            var (_, y, over) = RecordingBar.PlaceFor(new Int32Rect(300, 300, 800, 600), work, 200, 40, 14);
            Check("the bar goes under the area", y == 914 && !over);
            (_, y, over) = RecordingBar.PlaceFor(new Int32Rect(300, 700, 800, 680), work, 200, 40, 14);
            Check("above it when there is no room below", y == 646 && !over);
            (_, y, over) = RecordingBar.PlaceFor(new Int32Rect(0, 0, 2560, 1440), work, 200, 40, 14);
            Check("and above the taskbar over a full screen", y == 1326 && over);

            var s = new Settings { Hotkeys = new() { new(HotkeyAction.Region, 0x71, Mods.None) }, HotkeysCustomized = true };
            Hotkeys.Normalize(s);
            Check("old settings get the recording shortcut, own keys stay", s.Hotkeys.Count == 2 && s.Hotkeys[0].Vk == 0x71 && s.Hotkeys[1].Action == HotkeyAction.Record);
            s.Hotkeys.RemoveAt(1); Hotkeys.Normalize(s);
            Check("removed once, it stays removed", s.Hotkeys.Count == 1);
            s = new Settings { Hotkeys = new() { new(HotkeyAction.Window, 0x36, Mods.Ctrl | Mods.Shift) }, HotkeysCustomized = true };
            Hotkeys.Normalize(s);
            Check("keys already in use aren't taken over", s.Hotkeys.Count == 1);
        }

        static void RecordLooks()
        {
            Off.Scale = _scale;
            foreach (var lang in new[] { "ru", "en" })
            {
                L.Apply(lang);
                var bar = new RecordingBar(true, "Ctrl+Shift+6");
                bar.ShowBy(new Int32Rect(-4600, 100, 600, 400), Off);
                bar.Live = true; bar.ShowTime(TimeSpan.FromSeconds(754)); bar.ShowMic(0.3f, false, false); Pump(150);
                Save(bar, $"rec_bar_{lang}");
                bar.ShowPaused(true); bar.ShowMic(0, true, false); Pump(80);
                Save(bar, $"rec_bar_{lang}_paused");
                int dropped = 0; bar.DropClicked += () => dropped++;
                Call(bar, "AskDrop"); Pump(80);
                Save(bar, $"rec_bar_{lang}_sure");
                Check($"deleting asks first ({lang})", dropped == 0);
                Call(bar, "AskDrop");
                Check($"and deletes on the second click ({lang})", dropped == 1);
                bar.ShowSaving(); Pump(80);
                Save(bar, $"rec_bar_{lang}_saving");
                bar.Close();
            }
            L.Apply("ru");
            var count = new CountdownWindow();
            count.ShowOver(new Int32Rect(-4600, 100, 600, 400), _scale); Pump(400);
            Save(count, "rec_count");
            count.CallOff();
            var frame = new RecordingFrame();
            frame.ShowAround(new Int32Rect(-4600, 100, 300, 200), _scale); Pump(100);
            var r = Rc(frame);
            int thick = Math.Max(2, (int)Math.Round(2 * _scale));
            Check("the outline stays outside the filmed pixels", r.Left == -4600 - thick && r.Top == 100 - thick && r.Width == 300 + 2 * thick && r.Height == 200 + 2 * thick);
            frame.Close();

            var img = Checker(1200, 700, _scale);
            var t = new ThumbnailWindow(new CaptureResult { Image = img, Base = img, Monitor = Off, VideoPath = "x.mp4", VideoLength = TimeSpan.FromSeconds(83) });
            t.ShowAnimated(); Pump(500);
            Save(t, "rec_thumb");
            var hover = (Grid)Get(t, "_hoverLayer"); hover.BeginAnimation(UIElement.OpacityProperty, null); hover.Opacity = 1;
            var mark = (Grid)Get(t, "_playMark"); mark.BeginAnimation(UIElement.OpacityProperty, null); mark.Opacity = 0; Pump(80);
            Save(t, "rec_thumb_hover");
            t.Dismiss(false);

            foreach (int size in new[] { 16, 20, 32 })
                using (var icon = (System.Drawing.Icon)typeof(Tray).GetMethod("StopIcon", F).Invoke(null, new object[] { size }))
                using (var b = icon.ToBitmap()) b.Save(Path.Combine(_out, $"rec_tray_{size}.png"));
        }

        /// <summary>A click on a button of the bar under the area to be filmed.</summary>
        static void ClickBar(OverlayWindow o, string caption)
        {
            var buttons = ((RecordPanel)Get(o, "_record")).Panel.Children.OfType<GlassPanel>().SelectMany(p => ((StackPanel)p.Content.Child).Children.OfType<ToolButton>());
            ((Action)Get(buttons.Single(b => Find<TextBlock>(b)?.Text == caption), "Click"))();
        }

        static void RecordOverlay()
        {
            var img = Desk();
            var mon = new MonitorInfo { Bounds = new Int32Rect(-6000, 0, img.Width, img.Height), WorkArea = new Int32Rect(-6000, 0, img.Width, img.Height), Scale = _scale };
            var snap = new ScreenSnapshot { Image = img, VirtualBounds = mon.Bounds, Monitors = new() { mon }, Windows = new() };
            (MonitorInfo m, Int32Rect a, bool countdown) asked = default;
            (CaptureSession, OverlayWindow) Open(bool record)
            {
                var session = new CaptureSession(snap, _ => { }, (m, a, c) => asked = (m, a, c));
                Set(session, "<Record>k__BackingField", record);
                var ov = new OverlayWindow(session, mon, img) { ShowActivated = false };
                ((List<OverlayWindow>)Get(session, "_overlays")).Add(ov);
                ov.Show(); Pump(150);
                return (session, ov);
            }
            void Picture(OverlayWindow w, string name) { Pump(450); File.WriteAllBytes(Path.Combine(_out, name + ".png"), Print(w).img.Png); }

            Settings.Current.LastRecordArea = null;
            var (s, o) = Open(true);
            Check("no last area the first time", s.LastArea() == null);
            Call(o, "ShowHint");
            Picture(o, "rec_overlay_hint");
            o.SelectArea(new Rect(333, 251, 1201, 703));
            Picture(o, "rec_overlay_area");
            Check("the bar for video replaces the markup tools", ((RecordPanel)Get(o, "_record")).Panel.IsVisible && !((Kadr.UI.Toolbar)Get(o, "_toolbar")).Main.IsVisible);
            ClickBar(o, "Через 3 с");
            Check("the countdown button starts with a countdown", asked.m == mon && asked.countdown);
            asked = default;
            (s, o) = Open(true);
            o.SelectArea(new Rect(333, 251, 1201, 703)); Pump(50);
            ClickBar(o, "Записать");
            Check("the red button films at once", asked.m == mon && !asked.countdown);
            Check("the selected area goes to the recorder", asked.m == mon && asked.a == new Int32Rect(-6000 + 333, 251, 1201, 703), $"{asked.a}");

            (s, o) = Open(true);
            Check("the last area is remembered", s.LastArea() is var (lo, la) && lo == o && la == asked.a);
            o.SelectArea(new Rect(0, 0, img.Width, img.Height));
            Picture(o, "rec_overlay_full");
            s.Cancel();

            (s, o) = Open(false);
            o.PromoEditing(new Rect(400, 300, 900, 500), new List<Annotation> { new ArrowAnnotation { Start = new Point(400, 300), End = new Point(600, 400), Color = AnnotationSurface.Palette[0], SizeLevel = 1 } }, Tool.Arrow);
            Picture(o, "rec_overlay_before");
            s.SetRecord(true); Pump(50);
            Check("switching to video keeps the area and drops the marks", ((AnnotationSurface)Get(o, "_surface")).Items.Count == 0 && ((RecordPanel)Get(o, "_record")).Panel.IsVisible && (Rect)Get(o, "_sel") == new Rect(400, 300, 900, 500));
            s.SetRecord(false); Pump(50);
            Check("and back again", Get(o, "_record") == null && ((Kadr.UI.Toolbar)Get(o, "_toolbar")).Main.IsVisible);
            s.Cancel();
            Settings.Current.LastRecordArea = "nonsense";
            (s, o) = Open(true);
            Check("a damaged setting is no obstacle", s.LastArea() == null);
            s.Cancel();
        }

        /// <summary>
        /// A small window of our own in the corner of the real screen, filmed the way the app does it. Once a second its
        /// middle flashes white together with a beep too quiet to hear, which shows how picture and sound line up.
        /// </summary>
        static (RecordingResult r, List<double> flashes) FilmOwnWindow(string path, int seconds, bool pause, bool cover)
        {
            var mon = ScreenCapture.GetMonitors().First(m => m.Primary);
            var area = new Int32Rect(mon.WorkArea.X + 80, mon.WorkArea.Y + 80, 480, 320);
            var middle = new Border { Width = 100, Height = 80, Background = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition());
            g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition());
            for (int i = 0; i < 4; i++)
            {
                var q = new Border { Background = new SolidColorBrush(LiveColors[i]) };
                Grid.SetColumn(q, i % 2); Grid.SetRow(q, i / 2); g.Children.Add(q);
            }
            var w = new FloatingWindow(transparent: false, clickThrough: true, filmed: true) { Content = new Grid { Children = { g, middle } } };
            w.Show();
            int square = 1; Native.DwmSetWindowAttribute(w.Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref square, 4);
            w.MoveTo(area.X, area.Y, area.Width, area.Height);
            Pump(200);

            using var beep = new System.Media.SoundPlayer(new MemoryStream(Beep(0.1, 1000, 0.004)));
            beep.Load();
            var flashes = new List<double>();
            RecordingResult result = null;
            var s = new RecordingSession(new RecordOptions { Monitor = mon, Area = area, Path = path, Fps = 60, Quality = 1, Cursor = false, SystemSound = true }, r => result = r);
            s.Start(countdown: false);
            for (int i = 0; i < 300 && !s.Filming; i++) Pump(20);
            var bar = (RecordingBar)Get(s, "_bar");
            if (cover && bar != null) bar.MoveTo(area.X + 20, area.Y + 20);
            double nextFlash = 0.5;
            while (s.Filming && s.Elapsed.TotalSeconds < seconds)
            {
                if (s.Elapsed.TotalSeconds >= nextFlash)
                {
                    nextFlash += 1;
                    middle.Background = Brushes.White; beep.Play();
                    flashes.Add(s.Elapsed.TotalSeconds);
                    Pump(100);
                    middle.Background = Brushes.Black;
                    if (pause) { pause = false; Pump(200); Call(s, "TogglePause"); Pump(1200); Call(s, "TogglePause"); }
                }
                Pump(5);
            }
            s.Stop();
            for (int i = 0; i < 500 && result == null; i++) Pump(20);
            w.Close();
            Console.WriteLine($"        filmed {result?.Length.TotalSeconds:F2} s, {flashes.Count} flashes, problem: {result?.Problem?.Message ?? "none"}");
            return (result, flashes);
        }

        static readonly Color[] LiveColors = { Color.FromRgb(220, 40, 40), Color.FromRgb(40, 180, 60), Color.FromRgb(40, 80, 220), Color.FromRgb(240, 240, 240) };

        static byte[] Beep(double seconds, double hz, double loud)
        {
            int n = (int)(48000 * seconds);
            var ms = new MemoryStream();
            var b = new BinaryWriter(ms);
            b.Write("RIFF"u8); b.Write(36 + n * 2); b.Write("WAVEfmt "u8); b.Write(16); b.Write((short)1); b.Write((short)1); b.Write(48000); b.Write(96000); b.Write((short)2); b.Write((short)16); b.Write("data"u8); b.Write(n * 2);
            for (int i = 0; i < n; i++) b.Write((short)(Math.Sin(i * hz * 2 * Math.PI / 48000) * loud * 32767));
            return ms.ToArray();
        }

        static void LiveRecording()
        {
            string path = Path.Combine(_out, "live.mp4");
            var (r, _) = FilmOwnWindow(path, 3, pause: true, cover: true);
            Check("a recording ends in a file", r?.Path == path && r.Problem == null && new FileInfo(path).Length > 10_000);
            Check("the pause isn't in it", r.Length.TotalSeconds is > 2.9 and < 3.3, $"{r.Length.TotalSeconds:F2} s");
            Check("nothing is left on the screen", RecordingSession.Current == null && !System.Windows.Application.Current.Windows.OfType<FloatingWindow>().Any());
            var f = r.FirstFrame;
            bool Is(int x, int y, Color c)
            {
                int i = (y * f.Width + x) * 4;
                return Math.Abs(f.Pixels[i] - c.B) < 8 && Math.Abs(f.Pixels[i + 1] - c.G) < 8 && Math.Abs(f.Pixels[i + 2] - c.R) < 8;
            }
            Check("the first frame has the right size and colours", f.Width == 480 && f.Height == 320 && Is(30, 30, LiveColors[0]) && Is(450, 30, LiveColors[1]) && Is(30, 290, LiveColors[2]) && Is(450, 290, LiveColors[3]));
        }

        static void LiveApp()
        {
            var app = App.Instance;
            var s = Settings.Current;
            s.Folder = Path.Combine(_out, "film"); s.CopyToClipboard = s.PlaySound = false; // the user's clipboard stays theirs
            if (Directory.Exists(s.Folder)) Directory.Delete(s.Folder, true);
            var mon = ScreenCapture.GetMonitors().First(m => m.Primary);
            var area = new Int32Rect(mon.WorkArea.X + 80, mon.WorkArea.Y + 80, 301, 201);
            string[] Files() => Directory.Exists(s.Folder) ? Directory.GetFiles(s.Folder) : Array.Empty<string>();
            void Wait(Func<bool> until, int ms = 6000) { for (int i = 0; i < ms / 20 && !until(); i++) Pump(20); }

            Call(app, "BeginRecording", mon, area, true); Pump(500);
            Check("a countdown comes first", RecordingSession.Current is { CountingDown: true, Filming: false } && app.Windows.OfType<CountdownWindow>().Any() && app.Windows.OfType<RecordingBar>().Any());
            app.ToggleRecording();
            Wait(() => RecordingSession.Current == null);
            Check("the shortcut calls the countdown off without a trace", RecordingSession.Current == null && Files().Length == 0 && !app.Windows.OfType<FloatingWindow>().Any());

            Call(app, "BeginRecording", mon, area, true); Pump(100);
            Call(app.Windows.OfType<CountdownWindow>().Single(), "Finish"); // a click on the number
            Wait(() => RecordingSession.Current.Filming);
            Pump(700);
            Check("a click on the number starts at once", RecordingSession.Current.Filming && RecordingSession.Current.Elapsed.TotalSeconds is > 0.4 and < 1.5);
            app.ApplyUpdate(null, "none");
            Check("an update waits for the end of the recording", RecordingSession.Current.Filming && Get(app, "_pendingUpdate") != null);
            Set(app, "_pendingUpdate", null);
            app.ToggleRecording();
            Wait(() => app.Windows.OfType<ThumbnailWindow>().Any());
            var t = app.Windows.OfType<ThumbnailWindow>().SingleOrDefault();
            Check("the preview shows the video", t != null && Get(t, "_playMark") != null && Files().Length == 1 && Files()[0].EndsWith(".mp4") && new FileInfo(Files()[0]).Length > 1000, string.Join(", ", Files().Select(Path.GetFileName)));
            t?.Dismiss(false);

            Call(app, "BeginRecording", mon, area, false);
            Check("without a countdown there is none", RecordingSession.Current is { CountingDown: false } && !app.Windows.OfType<CountdownWindow>().Any());
            Wait(() => RecordingSession.Current.Filming); Pump(500);
            RecordingSession.Current.Drop();
            Wait(() => RecordingSession.Current == null);
            Pump(200);
            Check("a discarded recording leaves no file", Files().Length == 1 && !app.Windows.OfType<ThumbnailWindow>().Any());

            Call(app, "BeginRecording", mon, area, false);
            Wait(() => RecordingSession.Current.Filming); Pump(500);
            RecordingSession.Current.StopForExit(4000);
            Check("closing the program keeps the video", RecordingSession.Current == null && Files().Length == 2 && Files().All(f => new FileInfo(f).Length > 1000));

            // the whole way: shortcut, area, red button
            app.ToggleRecording(); Pump(300);
            var overlay = CaptureSession.Current.Overlays.First(o => o.Monitor.Primary);
            overlay.SelectArea(new Rect(area.X - mon.Bounds.X, area.Y - mon.Bounds.Y, area.Width, area.Height)); Pump(100);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            ClickBar(overlay, "Записать");
            bool counted = app.Windows.OfType<CountdownWindow>().Any();
            Wait(() => RecordingSession.Current.Filming);
            Check("the red button films without counting", !counted && RecordingSession.Current.Filming && clock.ElapsedMilliseconds < 2500, $"{clock.ElapsedMilliseconds} ms");
            RecordingSession.Current.Drop();
            Wait(() => RecordingSession.Current == null);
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

        /// <summary>--film out.mp4 seconds [x,y,w,h] [fps] [quality] [sound]: a real recording for looking at by eye or with ffprobe.</summary>
        static int Film(string[] a)
        {
            App.Headless = true;
            Settings.TestDir = Path.GetTempPath();
            var mon = ScreenCapture.GetMonitors().Find(m => m.Primary);
            var r = a.Length > 3 && a[3] != "-" ? Int32Rect.Parse(a[3]) : mon.Bounds;
            var rec = new ScreenRecorder(new RecordOptions
            {
                Monitor = mon, Area = r, Path = Path.GetFullPath(a[1]), Fps = a.Length > 4 ? int.Parse(a[4]) : 60, Quality = a.Length > 5 ? int.Parse(a[5]) : 1,
                SystemSound = a.Contains("sound"), Microphone = a.Contains("mic"), Software = a.Contains("soft"),
            });
            Exception problem = null;
            var started = new System.Threading.ManualResetEventSlim();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            rec.Started += () => { Console.WriteLine($"started after {clock.ElapsedMilliseconds} ms"); started.Set(); };
            rec.Finished += ex => { problem = ex; started.Set(); };
            var cpu = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime;
            rec.Prepare(); rec.Begin();
            started.Wait();
            double s = double.Parse(a[2], System.Globalization.CultureInfo.InvariantCulture);
            if (a.Contains("pause")) { System.Threading.Thread.Sleep((int)(s * 500)); rec.SetPaused(true); System.Threading.Thread.Sleep(1500); rec.SetPaused(false); System.Threading.Thread.Sleep((int)(s * 500)); }
            else System.Threading.Thread.Sleep((int)(s * 1000));
            clock.Restart();
            rec.Stop();
            rec.WaitUntilDone(20000);
            cpu = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime - cpu;
            Console.WriteLine($"stopped in {clock.ElapsedMilliseconds} ms, {rec.Length}, {rec.Frames} frames, {rec.Skipped} skipped, card {rec.Hardware}, cpu {cpu.TotalSeconds:F2} s, mic {rec.MicProblem?.Message}");
            if (rec.FirstFrame != null) File.WriteAllBytes(Path.ChangeExtension(a[1], ".png"), rec.FirstFrame.Png);
            if (problem != null) Console.WriteLine(problem);
            return problem == null ? 0 : 1;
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

        /// <summary>A part of a window drawn by WPF itself, at the scale of the screen.</summary>
        static PixelImage Drawn(FrameworkElement root, Rect part)
        {
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen()) dc.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = part }, null, new Rect(part.Size));
            RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.NearestNeighbor);
            var b = new RenderTargetBitmap((int)Math.Round(part.Width * _scale), (int)Math.Round(part.Height * _scale), 96 * _scale, 96 * _scale, PixelFormats.Pbgra32);
            b.Render(v);
            return PixelImage.FromBitmap(b, _scale);
        }

        /// <summary>While the monitor sleeps Windows shows no contents of ordinary windows, not even to PrintWindow: then WPF draws them itself.</summary>
        static readonly Lazy<bool> Asleep = new(() =>
        {
            var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 60, Width = 60, Height = 60, Background = Brushes.Red };
            w.Show();
            bool drawn = false;
            for (int i = 0; i < 10 && !drawn; i++)
            {
                Pump(100);
                var r = Rc(w); // in pixels: at a scale other than 100 % they are not the units of the window
                var img = (PixelImage)typeof(ScreenCapture).GetMethod("PrintWindowImage", F).Invoke(null, new object[] { new WindowInteropHelper(w).Handle, new Int32Rect(r.Left, r.Top, r.Width, r.Height) });
                int mid = img == null ? 0 : (img.Height / 2 * img.Width + img.Width / 2) * 4;
                drawn = img != null && img.Pixels[mid + 2] == 255 && img.Pixels[mid] == 0;
            }
            w.Close();
            return !drawn;
        });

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
            for (int i = 0; i < 15 && img == null && (w.AllowsTransparency || !Asleep.Value); i++)
            {
                if (i > 0) Pump(200);
                img = (PixelImage)typeof(ScreenCapture).GetMethod("PrintWindowImage", F).Invoke(null, new object[] { h, at });
            }
            if (img == null && w.Content is FrameworkElement root)
            {
                var o = root.PointToScreen(new Point(0, 0));
                var b = new RenderTargetBitmap((int)Math.Round(root.ActualWidth * _scale), (int)Math.Round(root.ActualHeight * _scale), 96 * _scale, 96 * _scale, PixelFormats.Pbgra32);
                b.Render(root);
                img = PixelImage.FromBitmap(b, _scale);
                at = new Int32Rect((int)Math.Round(o.X), (int)Math.Round(o.Y), img.Width, img.Height);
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
