"""
Shoots the film about Kadr: promo/film2/film.html is a page where everything is a function of the second (film.js), Chrome draws it frame by frame, sound.py cuts the music,
ffmpeg puts it together. Open film.html in a browser to watch it live (?lang=en, ?t=8.5 stops at a moment).

    python promo/film2/build.py [--lang en|ru] [--part 7.9,12.3] [--fps 30] [--encode] [--sound]

Needs: pip install playwright pillow numpy scipy, ffmpeg in PATH, the track (see sound.py). Output: promo/film2/out/<lang>/kadr-film-<lang>.mp4.
"""
import argparse, io, subprocess, time
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
import numpy as np
from PIL import Image
from playwright.sync_api import sync_playwright
import sound

HERE = Path(__file__).resolve().parent
LIGHT = ((np.arange(256) / 255) ** 2.2).astype(np.float32)
GPU = ["--use-angle=vulkan", "--enable-gpu", "--ignore-gpu-blocklist", "--force-color-profile=srgb"]


def shoot(lang, todo, blur=True):
    """todo: (file, moment). A fast moment is several exposures in one frame, added up as light, not as numbers."""
    with sync_playwright() as p:
        b = p.chromium.launch(args=GPU); pg = b.new_page(viewport={"width": 1920, "height": 1080}); pg.on("pageerror", lambda e: print("page error:", str(e)[:600]))
        pg.goto((HERE / "film.html").as_uri() + f"?lang={lang}"); pg.evaluate("film.ready"); fps = pg.evaluate("film.fps")
        for path, t in todo:
            n = pg.evaluate("t => film.shutter(t)", t) if blur else 1
            if n == 1: pg.evaluate("t => film.seek(t)", t); pg.screenshot(path=str(path), type="jpeg", quality=98); continue
            light = 0
            for i in range(n):
                pg.evaluate("t => film.seek(t)", t + (i + .5) / n * .55 / fps)
                light = light + LIGHT[np.asarray(Image.open(io.BytesIO(pg.screenshot(type="jpeg", quality=100))).convert("RGB"))]
            Image.fromarray((np.clip((light / n) ** (1 / 2.2), 0, 1) * 255 + .5).astype(np.uint8)).save(path, quality=98, subsampling=0)
        b.close()


# the exact way from a picture to a video: the quick one turns a clean light grey greenish
COLOUR = "format=gbrp,scale=out_color_matrix=bt709:out_range=tv:flags=lanczos+accurate_rnd+full_chroma_int+full_chroma_inp,format=yuv420p,setparams=range=tv:colorspace=bt709:color_primaries=bt709:color_trc=bt709"


def encode(out, fps, picture=True):
    """The picture, then the music under it. GitHub plays videos of up to 10 MB, and this one is calm enough to stay below that without a second, poorer copy."""
    ff = lambda *a: subprocess.run(["ffmpeg", "-v", "error", "-y", *map(str, a)], check=True)
    if picture: ff("-framerate", fps, "-i", out / "frames" / "%05d.jpg", "-c:v", "libx264", "-preset", "slow", "-crf", 16, "-x264-params", "aq-mode=3:aq-strength=0.9:deblock=-1,-1", "-vf", COLOUR, out / "picture.mp4")
    sound.build(out / "sound.wav"); film = out / f"kadr-film-{out.name}.mp4"
    ff("-i", out / "picture.mp4", "-i", out / "sound.wav", "-map", "0:v", "-map", "1:a", "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", film); print(f"{film.name}: {film.stat().st_size / 1e6:.1f} MB")


def main():
    a = argparse.ArgumentParser(); a.add_argument("--lang", default="en", choices=["en", "ru"]); a.add_argument("--part", help="only the frames of these seconds, no video"); a.add_argument("--fps", type=int, default=60, help="fewer frames, without the blur: a quick look")
    a.add_argument("--encode", action="store_true", help="only put together the frames shot last time"); a.add_argument("--sound", action="store_true", help="only put the music under the picture made last time"); a.add_argument("--workers", type=int, default=4)
    o = a.parse_args(); out, t0 = HERE / "out" / o.lang, time.time()
    if o.encode or o.sound: return encode(out, o.fps, o.encode)
    frames = out / "frames"; frames.mkdir(parents=True, exist_ok=True); lo, hi = map(float, o.part.split(",")) if o.part else (0, sound.END); todo = [(frames / f"{f:05d}.jpg", f / o.fps) for f in range(round(lo * o.fps), round(hi * o.fps))]
    if not o.part: [f.unlink() for f in frames.glob("*.jpg")]
    # neighbours go to different windows: every window gets its share of the slow frames
    with ProcessPoolExecutor(o.workers) as pool: [r.result() for r in [pool.submit(shoot, o.lang, todo[i::o.workers], o.fps == 60) for i in range(o.workers)]]
    print(f"{o.lang}: {len(todo)} frames, {time.time() - t0:.0f} s", flush=True)
    if not o.part: encode(out, o.fps)


if __name__ == "__main__": main()
