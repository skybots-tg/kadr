"""Single moments on one sheet:  python promo/film2/look.py out.png [en] 0.3 1.2 ..."""
import io, sys
from pathlib import Path
from PIL import Image, ImageDraw
from playwright.sync_api import sync_playwright
here = Path(__file__).resolve().parent; a = sys.argv[1:]; dest = a.pop(0); lang = a.pop(0) if a[0] in ("en", "ru") else "ru"; ts = [float(x) for x in a]
with sync_playwright() as p:
    b = p.chromium.launch(); g = b.new_page(viewport={"width": 1920, "height": 1080}); g.on("pageerror", lambda e: print("ERROR", e)); g.on("console", lambda m: print(m.text))
    g.goto((here / "film.html").as_uri() + f"?lang={lang}"); g.evaluate("film.ready"); n = 1 if len(ts) == 1 else 3; w = 1920 // n if n > 1 else 1920; h = w * 9 // 16
    sheet = Image.new("RGB", (w * n, h * -(-len(ts) // n)), "#c0c"); d = ImageDraw.Draw(sheet)
    for i, t in enumerate(ts):
        g.evaluate("t => film.seek(t)", t); im = Image.open(io.BytesIO(g.screenshot())).convert("RGB").resize((w, h), Image.LANCZOS); sheet.paste(im, (i % n * w, i // n * h)); d.text((i % n * w + 6, i // n * h + 4), f"{t}", fill="#f0f")
    sheet.save(dest); b.close()
