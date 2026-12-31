"""Pictures of the parts of a page:   python promo/film2/shoot.py panel.html [ids]   ->  promo/film2/out/<id>.png"""
import sys
from pathlib import Path
from playwright.sync_api import sync_playwright

here = Path(__file__).parent; out = here / "out"; out.mkdir(exist_ok=True)
with sync_playwright() as p:
    b = p.chromium.launch(channel="chrome"); g = b.new_page(viewport={"width": 1920, "height": 1080})
    g.on("console", lambda m: print(m.text)); g.on("pageerror", lambda e: print("ERROR", e))
    g.goto((here / sys.argv[1]).as_uri()); g.evaluate("document.fonts.ready")
    for i in (sys.argv[2].split(",") if len(sys.argv) > 2 else g.evaluate("[...document.querySelectorAll('[data-shot]')].map(e => e.id)")): g.locator("#" + i).screenshot(path=out / f"{i}.png")
    b.close()
