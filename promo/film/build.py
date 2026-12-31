"""
Shoots the film about Kadr. Three things are drawn apart and meet in promo/film/film.html:
the keyboard and the lake (path traced and ray marched on the graphics card, *.glsl.js), the real interface of the
program, layer by layer (Kadr.exe --promo-film), and the words, the camera and the light (film.js). sound.py makes the sound. ffmpeg puts it together.

    python promo/film/build.py [--lang en|ru] [--art] [--keep] [--at 1.0,5.2] [--part 7.9,12.3] [--encode]

Needs: pip install playwright pillow numpy, ffmpeg in PATH, a Release build of Kadr.
--at saves single moments for a look, --part shoots a piece. Output: promo/film/out/<lang>/film-<music>.mp4 and the light kadr-film-<lang>-<music>.mp4.
"""
import argparse, functools, http.server, io, json, shutil, subprocess, threading, time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import numpy as np
from PIL import Image, ImageFilter
from playwright.sync_api import sync_playwright
import sound

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
KADR = REPO / "bin" / "Release" / "net8.0-windows" / "Kadr.exe"
GPU = ["--use-angle=vulkan", "--enable-gpu", "--ignore-gpu-blocklist", "--force-color-profile=srgb"]
ART = HERE / "art"
MORNING = dict(seed=12.4, cabin=0, sun=[-75, 10], warm=1.0, fog=.7, cam=[0, 3, 10], look=[0, 7], fov=.5)


class Quiet(http.server.SimpleHTTPRequestHandler):
    def log_message(self, *a): pass


def serve():
    s = http.server.ThreadingHTTPServer(("127.0.0.1", 0), functools.partial(Quiet, directory=str(HERE)))
    threading.Thread(target=s.serve_forever, daemon=True).start()
    return f"http://127.0.0.1:{s.server_port}"


def page(b, url, w=1920, h=1080, scale=1):
    pg = b.new_page(viewport={"width": w, "height": h}, device_scale_factor=scale)
    pg.on("pageerror", lambda e: print("page error:", str(e)[:600])); pg.goto(url)
    return pg


def art(url):
    """The pictures that don't depend on the language."""
    ART.mkdir(exist_ok=True)
    with sync_playwright() as p:
        b = p.chromium.launch(args=GPU)
        pg = page(b, f"{url}/film.html"); look, t, piece = pg.evaluate("[film.LAKE, film.lakeStill, film.piece]"); pg.close()
        def lake(name, look, t, w, h, clip=None):
            pg = page(b, f"{url}/lake.glsl.js"); pg.set_content(f"<canvas id=c width={w} height={h}></canvas>"); pg.add_script_tag(path=str(HERE / "lake.glsl.js"))
            data = pg.evaluate("""([look, t, clip]) => { Lake.make(c, look)(t); const [x, y, w, h] = clip || [0, 0, c.width, c.height], o = document.createElement('canvas'); o.width = w; o.height = h;
                o.getContext('2d').drawImage(c, -x, -y); return fetch(o.toDataURL('image/png')).then(r => r.blob()).then(b => new Promise(k => { const f = new FileReader(); f.onload = () => k(f.result.split(',')[1]); f.readAsDataURL(b); })); }""", [look, t, clip])
            import base64; im = Image.open(io.BytesIO(base64.b64decode(data))).convert("RGB"); im.save(ART / name, quality=96); pg.close()
        lake("lake.png", look, t, 3840, 2160)
        k = 4.8; lake("piece.jpg", look, t, 7680, 4320, [round(v * k) for v in piece])
        lake("morning.jpg", MORNING, 0, 1560, 1060)
        b.close()


def grain(path):
    """How rough every little square of a picture is."""
    im = Image.open(path).convert("L"); a, m = (np.asarray(i, np.float32) for i in (im, im.filter(ImageFilter.MedianFilter(3))))
    return np.abs(a - m)[:1072].reshape(67, 16, 120, 16).mean((1, 3))


def spoiled(files):
    """Which pictures of a slow shot lost samples: a patch of snow that their neighbours don't have. (The key that moves is no snow.)"""
    with ThreadPoolExecutor(6) as pool: g = np.stack(list(pool.map(grain, files)))
    g[:, 24:56, 58:] = 0
    return [i for i in range(len(g)) if (g[i] - np.median(g[[j for j in range(max(0, i - 4), min(len(g), i + 5)) if j != i]], 0)).max() > 1.9]


def keys(url, only=None):
    """The key, frame by frame, alone on the graphics card. What came out spoiled is drawn again."""
    (ART / "key").mkdir(parents=True, exist_ok=True); name = lambda f: ART / "key" / f"{f:04d}.jpg"
    with sync_playwright() as p:
        b = p.chromium.launch(args=GPU); pg = page(b, f"{url}/film.html"); n = pg.evaluate("film.keys"); shots = pg.evaluate("n => Array.from({ length: n }, (_, f) => keyShot(f))", n); pg.close()
        pg = page(b, f"{url}/key.glsl.js"); pg.set_content("<style>*{margin:0}canvas{display:block}</style><canvas id=c width=1920 height=1080></canvas>")
        pg.add_script_tag(path=str(HERE / "key.glsl.js")); pg.evaluate("window.d = Key.make(c)")
        todo = list(only if only is not None else range(n))
        for _ in range(5):
            for f in todo: pg.evaluate("o => d(o)", shots[f]); pg.screenshot(path=str(name(f)), type="jpeg", quality=97)
            todo = spoiled([name(f) for f in range(n)])
            if not todo: break
            print("again:", todo, flush=True)
        b.close()
    if todo: raise SystemExit(f"spoiled keyboard frames: {todo}")


def interface(url, lang, out, workers, span):
    """Everything the program draws for the film."""
    shutil.rmtree(out / "kadr", ignore_errors=True); (out / "kadr").mkdir(parents=True)
    with sync_playwright() as p:
        b = p.chromium.launch(args=GPU); pg = page(b, f"{url}/film.html?lang={lang}")
        jobs, card, win = pg.evaluate("s => film.jobs(...s)", span), *pg.evaluate("[film.card, film.windows[2]]"); pg.close()
        pg = page(b, f"{url}/film.html?lang={lang}&only=card&x={card[0]}&y={card[1]}", 1600, 900, 3); pg.wait_for_timeout(300); pg.screenshot(path=str(out / "bank.png")); pg.close()
        pg = page(b, f"{url}/film.html?lang={lang}&only=weather&x=0&y=0", win[2], win[3], 3); pg.wait_for_timeout(500); pg.screenshot(path=str(out / "weather.png")); pg.close()
        b.close()
    Image.new("RGB", (4800, 2700), "#f5f5f7").save(out / "desk.png")
    screens = {"lake": ART / "lake.png", "bank": out / "bank.png", "desk": out / "desk.png"}
    runs, places = [], {}
    for name in screens:
        j = jobs[name]; todo = j["moments"]; n = min(workers, 1 + len(todo) // 25)
        for i in range(n):
            f = out / f"job-{name}{i}.json"; extra = {}
            if name == "desk": extra = {"clocks": jobs["clocks"], "shots": [{"file": "window.png", "window": str(out / "weather.png"), "scale": 3}]}
            f.write_text(json.dumps(j | extra | {"screen": str(screens[name]), "lang": lang, "moments": todo[i::n]}, ensure_ascii=False), encoding="utf-8")
            runs.append((f, subprocess.Popen([str(KADR), "--promo-film", str(f), str(out / "kadr")])))
    for f, r in runs: r.wait(300)
    err = out / "kadr" / "error.txt"
    if err.exists(): raise SystemExit(err.read_text(encoding="utf-8"))
    for f, _ in runs: places |= json.loads(f.with_suffix(".places.json").read_text(encoding="utf-8"))
    (out / "kadr" / "places.json").write_text(json.dumps(places), encoding="utf-8")
    print(f"{lang}: {len(places)} pictures of the interface")


def shoot(url, lang, out, todo):
    """todo: (file, moment). A fast moment is several exposures in one frame (never across a cut), added up as light, not as numbers."""
    with sync_playwright() as p:
        b = p.chromium.launch(args=GPU); pg = page(b, f"{url}/film.html?lang={lang}"); pg.evaluate(f"film.load('out/{lang}/kadr')"); fps = pg.evaluate("film.fps")
        for name, t in todo:
            n = pg.evaluate("t => film.shutter(t)", t); path = out / name
            if n == 1: pg.evaluate("t => film.seek(t)", t); pg.screenshot(path=str(path), type="jpeg", quality=98); continue
            light = 0
            for i in range(n):
                pg.evaluate("t => film.seek(t)", t + (i + .5) / n * .55 / fps)
                light = light + (np.asarray(Image.open(io.BytesIO(pg.screenshot(type="jpeg", quality=100))).convert("RGB"), np.float32) / 255) ** 2.2
            Image.fromarray((np.clip((light / n) ** (1 / 2.2), 0, 1) * 255 + .5).astype(np.uint8)).save(path, quality=98, subsampling=0)
        b.close()


# the exact way from a picture to a video: the quick one turns a clean light grey greenish
COLOUR = "format=gbrp,scale=out_color_matrix=bt709:out_range=tv:flags=lanczos+accurate_rnd+full_chroma_int+full_chroma_inp,format=yuv420p,setparams=range=tv:colorspace=bt709:color_primaries=bt709:color_trc=bt709"


def encode(out, T, first=0, fps=60, music=("pulse",)):
    """The picture, then the music under it: a master and a light copy (GitHub plays videos of up to 10 MB) for every style asked for."""
    ff = lambda *a: subprocess.run(["ffmpeg", "-v", "error", "-y", *map(str, a)], check=True)
    ff("-framerate", fps, "-start_number", first, "-i", out / "frames" / "%05d.jpg", "-c:v", "libx264", "-preset", "slow", "-crf", 17, "-x264-params", "aq-mode=3:aq-strength=0.9:deblock=-1,-1", "-vf", COLOUR, out / "picture.mp4")
    if first: return
    light = ["-c:v", "libx264", "-preset", "slow", "-b:v", "2300k", "-pix_fmt", "yuv420p", "-x264-params", "aq-mode=3:rc-lookahead=60:vbv-maxrate=9000:vbv-bufsize=14000", "-passlogfile", out / "light", "-an"]
    ff("-i", out / "picture.mp4", *light, "-pass", 1, "-f", "null", "-"); ff("-i", out / "picture.mp4", *light, "-pass", 2, out / "light.mp4")
    for style in music:
        sound.build(out / f"{style}.wav", T, T["stop2"], style)
        for video, name in (("picture.mp4", f"film-{style}.mp4"), ("light.mp4", f"kadr-film-{out.name}-{style}.mp4")):
            ff("-i", out / video, "-i", out / f"{style}.wav", "-map", "0:v", "-map", "1:a", "-c:v", "copy", "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", out / name); print(f"{name}: {(out / name).stat().st_size / 1e6:.1f} MB")


def main():
    a = argparse.ArgumentParser(); a.add_argument("--lang", default="en", choices=["en", "ru"]); a.add_argument("--at"); a.add_argument("--part")
    a.add_argument("--music", default="pulse", help="pulse, warm, drums: one or several, with commas")
    a.add_argument("--art", action="store_true", help="draw the landscapes again"); a.add_argument("--keys", action="store_true", help="draw the keyboard again")
    a.add_argument("--keep", action="store_true", help="use the interface drawn last time"); a.add_argument("--encode", action="store_true", help="only put together the frames shot last time"); a.add_argument("--workers", type=int, default=4)
    o = a.parse_args(); out, url, t0 = HERE / "out" / o.lang, serve(), time.time(); out.mkdir(parents=True, exist_ok=True)
    lap = lambda what: print(f"{what}: {time.time() - t0:.0f} s", flush=True)
    if o.art or not (ART / "morning.jpg").exists(): art(url); lap("landscapes")
    if o.keys: keys(url); lap("keyboard")
    with sync_playwright() as p: b = p.chromium.launch(args=GPU); pg = page(b, f"{url}/film.html"); fps, end, T = pg.evaluate("[film.fps, film.end, film.T]"); b.close()
    music = o.music.split(",")
    if o.encode: return encode(out, T, music=music)
    if o.at: todo = [(f"looks/{float(t):05.2f}.jpg", float(t)) for t in o.at.split(",")]
    else:
        lo, hi = map(float, o.part.split(",")) if o.part else (0, end); todo = [(f"frames/{f:05d}.jpg", f / fps) for f in range(round(lo * fps), round(hi * fps))]
    if not o.keep: interface(url, o.lang, out, o.workers, [0, end]); lap("interface")
    where = out / ("looks" if o.at else "frames"); where.mkdir(exist_ok=True)
    if not o.part: [f.unlink() for f in where.glob("*.jpg")]
    w = min(o.workers, len(todo))
    with ThreadPoolExecutor(w) as pool: list(pool.map(lambda i: shoot(url, o.lang, out, todo[i::w]), range(w)))
    lap(f"{len(todo)} frames")
    if not o.at: encode(out, T, int(todo[0][0][7:12]), music=music); lap("film")


if __name__ == "__main__":
    main()
