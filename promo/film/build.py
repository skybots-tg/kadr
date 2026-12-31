"""
Shoots the film about Kadr: the program draws its own interface moment by moment (Kadr.exe --promo-film),
a headless Chrome adds the desktop behind it, the camera, the pointer and the keys, ffmpeg puts it together.

    python promo/film/build.py [--lang en|ru] [--frames 0,60,120] [--art] [--keep] [--encode]

Needs: pip install playwright, ffmpeg in PATH, a Release build of Kadr. --frames saves single frames for a look.
Output: promo/film/out/<lang>/film.mp4 and film.webp.
"""
import argparse, base64, functools, http.server, json, os, shutil, subprocess, threading, time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from playwright.sync_api import sync_playwright

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
KADR = REPO / "bin" / "Release" / "net8.0-windows" / "Kadr.exe"
GPU = ["--use-angle=vulkan", "--enable-gpu", "--ignore-gpu-blocklist", "--force-color-profile=srgb"]
SCALE = 2.5  # pixels per unit of the filmed screen: sharp at the closest shot
ART = {
    "wall": ((3200, 1800), dict(seed=59.34, cabin=0, sun=[-62, 9], warm=.8, fog=1.25, look=[-2, 7])),
    "bay": ((640, 400), dict(seed=30.82, sun=[-100, 34], warm=.1, fog=.6, cam=[-6, 6, 24], look=[-9, 4])),
    "shore": ((640, 400), dict(seed=9.43, sun=[-140, 22], warm=.7, fog=.8, cam=[4, 4, 30], look=[-20, 4])),
    "dawn": ((640, 400), dict(seed=23.69, sun=[-34, 9], warm=1, fog=1.1, cam=[-12, 5, 12], look=[-3, 5])),
}


class Quiet(http.server.SimpleHTTPRequestHandler):
    def log_message(self, *a): pass


def serve():
    s = http.server.ThreadingHTTPServer(("127.0.0.1", 0), functools.partial(Quiet, directory=str(HERE)))
    threading.Thread(target=s.serve_forever, daemon=True).start()
    return f"http://127.0.0.1:{s.server_port}"


def art(url):
    (HERE / "art").mkdir(exist_ok=True)
    shutil.copy(REPO / "Assets" / "kadr.png", HERE / "art" / "kadr.png")
    with sync_playwright() as p:
        b = p.chromium.launch(args=GPU)
        for name, ((w, h), look) in ART.items():
            pg = b.new_page(viewport={"width": w, "height": h})
            pg.goto(url + "/lake.glsl.js")
            pg.set_content(f"<style>*{{margin:0}}canvas{{display:block}}</style><canvas id=c width={w} height={h}></canvas>")
            pg.add_script_tag(path=str(HERE / "lake.glsl.js"))
            pg.evaluate(f"Lake.make(c, {json.dumps(look)})(0)")
            pg.screenshot(path=str(HERE / "art" / f"{name}.jpg"), type="jpeg", quality=93)
            pg.close()
        b.close()


def interface(url, lang, out, workers):
    """The frozen screen, then every state of the overlay on top of it."""
    shutil.rmtree(out / "kadr", ignore_errors=True)
    (out / "kadr").mkdir(parents=True)
    with sync_playwright() as p:
        b = p.chromium.launch(args=GPU)
        pg = b.new_page(viewport={"width": 1600, "height": 900}, device_scale_factor=SCALE)
        pg.goto(f"{url}/film.html?lang={lang}")
        job, freeze = pg.evaluate("film.job()"), pg.evaluate("film.freeze")
        state = pg.evaluate("film.desk(film.freeze)")
        pg.goto(f"{url}/desk.html?lang={lang}")
        pg.evaluate("s => desk.load().then(() => desk.set(s))", state)
        pg.screenshot(path=str(out / "screen.png"))
        b.close()
    job |= {"screen": str(out / "screen.png"), "scale": SCALE, "lang": lang}
    todo, result, runs = job["moments"], job["result"], []
    for i in range(workers):
        f = out / f"job{i}.json"
        f.write_text(json.dumps(job | {"moments": todo[i::workers], "result": result if i == 0 else None}, ensure_ascii=False), encoding="utf-8")
        runs.append(subprocess.Popen([str(KADR), "--promo-film", str(f), str(out / "kadr")]))
    for r in runs: r.wait(600)
    err = out / "kadr" / "error.txt"
    if err.exists(): raise SystemExit(err.read_text(encoding="utf-8"))
    carets = {}
    for i in range(workers): carets |= json.loads((out / f"job{i}.carets.json").read_text(encoding="utf-8"))
    (out / "kadr" / "carets.json").write_text(json.dumps(carets), encoding="utf-8")
    print(f"{lang}: {len(todo)} states of the interface")


def shoot(url, lang, out, frames):
    with sync_playwright() as p:
        b = p.chromium.launch(args=GPU)
        pg = b.new_page(viewport={"width": 1920, "height": 1080})
        pg.on("pageerror", lambda e: print("page error:", e))
        pg.goto(f"{url}/film.html?lang={lang}")
        pg.evaluate(f"film.load('out/{lang}/kadr')")
        pg.evaluate("film.seek(0)")
        first = base64.b64encode(pg.screenshot(type="jpeg", quality=98)).decode()
        pg.evaluate("s => film.loop(s)", "data:image/jpeg;base64," + first)
        for f in frames:
            pg.evaluate("f => film.seek(f)", f)
            pg.screenshot(path=str(out / "frames" / f"{f:05d}.jpg"), type="jpeg", quality=98)
        b.close()


def encode(out, fps):
    """GitHub takes up to 10 MB of either: the MP4 for a player, the WebP for a picture that plays by itself."""
    ff = lambda *x: subprocess.Popen(["ffmpeg", "-v", "error", "-y", "-framerate", str(fps), "-i", str(out / "frames" / "%05d.jpg"), *x])
    runs = [ff("-c:v", "libx264", "-preset", "slow", "-crf", "21", "-pix_fmt", "yuv420p", "-vf", "scale=out_color_matrix=bt709:out_range=tv",
               "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709", "-movflags", "+faststart", str(out / "film.mp4")),
            ff("-vf", "fps=30,scale=1080:-2:flags=lanczos", "-c:v", "libwebp_anim", "-q:v", "62", "-compression_level", "4", "-loop", "0", str(out / "film.webp"))]
    if any([r.wait() for r in runs]): raise SystemExit("ffmpeg failed")
    print({f.name: f"{f.stat().st_size / 1e6:.1f} MB" for f in (out / "film.mp4", out / "film.webp")})


def main():
    a = argparse.ArgumentParser(); a.add_argument("--lang", default="en", choices=["en", "ru"]); a.add_argument("--frames"); a.add_argument("--art", action="store_true", help="draw the landscapes again")
    a.add_argument("--encode", action="store_true", help="only put together the frames shot last time")
    a.add_argument("--keep", action="store_true", help="use the interface drawn last time"); a.add_argument("--workers", type=int, default=6)
    o = a.parse_args()
    out, url, t0 = HERE / "out" / o.lang, serve(), time.time()
    if o.encode: return encode(out, 60)
    lap = lambda what: print(f"{what}: {time.time() - t0:.0f} s")
    if o.art or not (HERE / "art" / "wall.jpg").exists(): art(url); lap("pictures")
    if not o.keep: interface(url, o.lang, out, o.workers); lap("interface")
    with sync_playwright() as p:
        b = p.chromium.launch(); pg = b.new_page(); pg.goto(f"{url}/film.html?lang={o.lang}"); n, fps = pg.evaluate("[film.frames, film.fps]"); b.close()
    shutil.rmtree(out / "frames", ignore_errors=True); (out / "frames").mkdir(parents=True)
    todo = [int(x) for x in o.frames.split(",")] if o.frames else list(range(n))
    w = min(o.workers, len(todo))
    with ThreadPoolExecutor(w) as pool: list(pool.map(lambda i: shoot(url, o.lang, out, todo[i::w]), range(w)))
    lap(f"{len(todo)} frames")
    if o.frames: return
    encode(out, fps); lap("film")


if __name__ == "__main__":
    main()
