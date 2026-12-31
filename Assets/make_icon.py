"""
The sign of the program: a frame that is being pulled by its corner, and the corner is the red dot of a recording.
Draws kadr.ico and kadr.png beside this file:   python Assets/make_icon.py        (needs pillow)
"""
import math
from pathlib import Path
from PIL import Image, ImageChops, ImageDraw

HERE, Q = Path(__file__).parent, 16                       # drawn 16 times larger, then brought down
WHITE, RED, TOP, BOTTOM = (255, 255, 255), (255, 59, 48), (59, 59, 63), (19, 19, 21)

# the small ones are drawn by hand, on whole pixels: margin of the tile, frame from, to, its line, center of the dot, its radius, the gap around
SMALL = {16: (0, 3, 12, 2, 11.5, 1.5, 1), 20: (0, 4, 15, 2, 14, 2, 1), 24: (0, 5, 18, 2, 17, 2, 1), 32: (1, 7, 24, 3, 22.5, 2.5, 1.5)}


def shape(size):
    if size in SMALL: return SMALL[size]
    k = size / 256; line, dot, gap = (22, 19, 10) if size <= 40 else (20, 17, 9.5) if size <= 48 else (18, 15, 9)
    return 12 * k, (72 - line / 2) * k, (178 + line / 2) * k, line * k, 178 * k, dot * k, gap * k


def tile(c, r, e=.62, n=2.6, steps=40):
    """A square with straight sides and corners that begin gently."""
    q, out = r * e, []
    for sx, sy, back in ((1, 1, 0), (-1, 1, 1), (-1, -1, 0), (1, -1, 1)):
        a = [math.pi / 2 * i / steps for i in range(steps + 1)]; p = [(r - q + q * math.cos(x) ** (2 / n), r - q + q * abs(math.sin(x)) ** (2 / n)) for x in a]
        out += [(c + sx * x, c + sy * y) for x, y in (p[::-1] if back else p)]
    return out


def fall(S, a, b, mode):
    """From a at the top to b at the bottom."""
    im = Image.new(mode, (1, S)); [im.putpixel((0, y), tuple(round(p + (q - p) * y / (S - 1)) for p, q in zip(a, b)) if mode != "L" else round(a + (b - a) * y / (S - 1))) for y in range(S)]; return im.resize((S, S))


def make(size):
    S = size * Q; edge, a, b, line, dot, r, gap = (v * Q for v in shape(size))
    def mask(draw): m = Image.new("L", (S, S), 0); draw(ImageDraw.Draw(m)); return m
    body = mask(lambda d: d.polygon(tile(S / 2 - .5, S / 2 - edge - .5), fill=255)); img = fall(S, TOP, BOTTOM, "RGB")
    if size >= 40:  # light along the upper edge
        inner = mask(lambda d: d.polygon(tile(S / 2 - .5, S / 2 - edge - .5 - S * .0068), fill=255)); img.paste(WHITE, (0, 0), ImageChops.multiply(ImageChops.subtract(body, inner), fall(S, 112, 16, "L")))
    def frame(d): d.rounded_rectangle([a, a, b - 1, b - 1], line, fill=255); d.rectangle([a + line, a + line, b - line - 1, b - line - 1], fill=0); d.ellipse([dot - r - gap, dot - r - gap, dot + r + gap - 1, dot + r + gap - 1], fill=0)
    img.paste(WHITE, (0, 0), mask(frame)); img.paste(RED, (0, 0), mask(lambda d: d.ellipse([dot - r, dot - r, dot + r - 1, dot + r - 1], fill=255))); img.putalpha(body)
    return img.convert("RGBa").resize((size, size), Image.BOX if size in SMALL else Image.LANCZOS).convert("RGBA")


if __name__ == "__main__":
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]; all_ = [make(s) for s in sizes]
    all_[-1].save(HERE / "kadr.ico", sizes=[(s, s) for s in sizes], append_images=all_[:-1]); all_[-1].save(HERE / "kadr.png")
