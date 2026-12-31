"""
Shoots the film about Kadr: promo/film2/film.html is a page where everything is a function of the second (film.js), Chrome draws it frame by frame, sound.py cuts the music,
ffmpeg puts it together. Open film.html in a browser to watch it live (?lang=en, ?t=8.5 stops at a moment).

    python promo/film2/build.py [--lang en|ru] [--part 7.9,12.3] [--fps 30] [--encode] [--sound]
    python promo/film2/build.py --loops <folder>        the four short loops of the page (loops.js), <folder>/<lang>/<name>.webp

Needs: pip install playwright pillow numpy scipy, ffmpeg in PATH, the track (see sound.py). Output: promo/film2/out/<lang>/kadr-film-<lang>.mp4.
"""
import argparse, io, subprocess, time
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
import numpy as np
from PIL import Image
from playwright.sync_api import sync_playwright

HERE = Path(__file__).resolve().parent
LIGHT = ((np.arange(256) / 255) ** 2.2).astype(np.float32)
GPU = ["--use-angle=vulkan", "--enable-gpu", "--ignore-gpu-blocklist", "--force-color-profile=srgb"]


def snap(pg, **how):
    """A busy graphics card sometimes refuses a picture: ask again."""
    for left in (3, 2, 1, 0):
        try: return Image.open(io.BytesIO(pg.screenshot(**how)))
        except Exception:
            if not left: raise
            time.sleep(.5)


def shoot(lang, todo, blur=True):
    """todo: (file, moment). A fast moment is several exposures in one frame, added up as light, not as numbers."""
    with sync_playwright() as p:
        b = p.chromium.launch(args=GPU); pg = b.new_page(viewport={"width": 1920, "height": 1080}); pg.on("pageerror", lambda e: print("page error:", str(e)[:600]))
        pg.goto((HERE / "film.html").as_uri() + f"?lang={lang}"); pg.evaluate("film.ready"); fps = pg.evaluate("film.fps")
        for path, t in todo:
            n = pg.evaluate("t => film.shutter(t)", t) if blur else 1
            if n == 1: pg.evaluate("t => film.seek(t)", t); snap(pg, path=str(path), type="jpeg", quality=98); continue
            light = 0
            for i in range(n):
                pg.evaluate("t => film.seek(t)", t + (i + .5) / n * .55 / fps)
                light = light + LIGHT[np.asarray(snap(pg, type="jpeg", quality=100).convert("RGB"))]
            Image.fromarray((np.clip((light / n) ** (1 / 2.2), 0, 1) * 255 + .5).astype(np.uint8)).save(path, quality=98, subsampling=0)
        b.close()


# the exact way from a picture to a video: the quick one turns a clean light grey greenish
COLOUR = "format=gbrp,scale=out_color_matrix=bt709:out_range=tv:flags=lanczos+accurate_rnd+full_chroma_int+full_chroma_inp,format=yuv420p,setparams=range=tv:colorspace=bt709:color_primaries=bt709:color_trc=bt709"


def encode(out, fps, picture=True):
    """The picture, then the music under it. GitHub plays videos of up to 10 MB, and this one is calm enough to stay below that without a second, poorer copy."""
    ff = lambda *a: subprocess.run(["ffmpeg", "-v", "error", "-y", *map(str, a)], check=True)
    if picture: ff("-framerate", fps, "-i", out / "frames" / "%05d.jpg", "-c:v", "libx264", "-preset", "slow", "-crf", 16, "-x264-params", "aq-mode=3:aq-strength=0.9:deblock=-1,-1", "-vf", COLOUR, out / "picture.mp4")
    import sound  # only here: the windows that draw do without scipy and its memory
    sound.build(out / "sound.wav"); film = out / f"kadr-film-{out.name}.mp4"
    ff("-i", out / "picture.mp4", "-i", out / "sound.wav", "-map", "0:v", "-map", "1:a", "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", film); print(f"{film.name}: {film.stat().st_size / 1e6:.1f} MB")


def loops(lang, name, folder):
    """An endless picture with see-through corners."""
    path = Path(folder) / lang / f"{name}.webp"; path.parent.mkdir(parents=True, exist_ok=True)
    with sync_playwright() as p:
        b = p.chromium.launch(args=GPU); pg = b.new_page(viewport={"width": 1440, "height": 810}); pg.on("pageerror", lambda e: print("page error:", str(e)[:600]))
        pg.goto((HERE / "loops.html").as_uri() + f"?lang={lang}&loop={name}"); pg.evaluate("loop.ready"); fps, length, start = pg.evaluate("[loop.fps, loop.length, loop.start]"); shots, ms = [], []
        for f in range(round(length * fps)):
            pg.evaluate("t => loop.seek(t)", (start + f / fps) % length); s = snap(pg, omit_background=True).convert("RGBA"); at = round((f + 1) * 1000 / fps) - round(f * 1000 / fps)
            if shots and s.tobytes() == shots[-1].tobytes(): ms[-1] += at  # nothing moved: the last one stays longer
            else: shots.append(s); ms.append(at)
        b.close()
    shots[0].save(path, save_all=True, append_images=shots[1:], duration=ms, loop=0, quality=82, method=4, alpha_quality=80, allow_mixed=True); return f"{path}: {path.stat().st_size / 1e6:.2f} MB, {len(shots)} pictures, {sum(ms) / 1000:.1f} s"


def main():
    a = argparse.ArgumentParser(); a.add_argument("--lang", default="en", choices=["en", "ru"]); a.add_argument("--part", help="only the frames of these seconds, no video"); a.add_argument("--fps", type=int, default=60, help="fewer frames, without the blur: a quick look")
    a.add_argument("--encode", action="store_true", help="only put together the frames shot last time"); a.add_argument("--sound", action="store_true", help="only put the music under the picture made last time"); a.add_argument("--workers", type=int, default=4); a.add_argument("--loops", help="only the short loops, into this folder"); a.add_argument("--only", default="show,hide,record,pin", help="which of the loops")
    o = a.parse_args(); out, t0 = HERE / "out" / o.lang, time.time()
    if o.loops:
        with ProcessPoolExecutor(o.workers) as pool: [print(r.result()) for r in [pool.submit(loops, l, n, o.loops) for l in ("ru", "en") for n in o.only.split(",")]]
        return
    if o.encode or o.sound: return encode(out, o.fps, o.encode)
    from sound import END
    frames = out / "frames"; frames.mkdir(parents=True, exist_ok=True); lo, hi = map(float, o.part.split(",")) if o.part else (0, END); todo = [(frames / f"{f:05d}.jpg", f / o.fps) for f in range(round(lo * o.fps), round(hi * o.fps))]
    if not o.part: [f.unlink() for f in frames.glob("*.jpg")]
    # neighbours go to different windows: every window gets its share of the slow frames
    with ProcessPoolExecutor(o.workers) as pool: [r.result() for r in [pool.submit(shoot, o.lang, todo[i::o.workers], o.fps == 60) for i in range(o.workers)]]
    print(f"{o.lang}: {len(todo)} frames, {time.time() - t0:.0f} s", flush=True)
    if not o.part: encode(out, o.fps)


if __name__ == "__main__": main()
