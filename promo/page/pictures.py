"""The still pictures of the page: the head, the download button (for a light and a dark page) and the picture that a link to the repository shows.   python promo/page/pictures.py"""
import base64
from pathlib import Path
from playwright.sync_api import sync_playwright
here = Path(__file__).resolve().parent; icon = "data:image/png;base64," + base64.b64encode((here.parent.parent / "Assets" / "kadr.png").read_bytes()).decode()
DISPLAY, TEXT = "'Segoe UI Variable Display'", "'Segoe UI Variable Text'"
SAVE = '<svg width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 4v11M7.400 10.600 12 15.200l4.600-4.600M4.600 19.600h14.800"/></svg>'
head = lambda name, ink: f'<div style="display:flex;align-items:center;gap:20px;width:330px;justify-content:center;color:{ink}"><img src="{icon}" width="112" height="112"><span style="font:600 84px/112px {DISPLAY};letter-spacing:-.05em;margin-top:-10px">{name}</span></div>'
button = lambda text, ink, paper: f'<div style="display:flex;align-items:center;justify-content:center;gap:10px;width:264px;height:56px;border-radius:28px;background:{paper};color:{ink};font:600 18px {TEXT};letter-spacing:-.01em">{SAVE}{text}</div>'
card = lambda name, a, b: f'<div style="width:1280px;height:640px;background:#18181a;display:grid;place-items:center"><div style="display:flex;align-items:center;gap:64px"><img src="{icon}" width="340" height="340"><div style="color:#fff;font:400 40px/1.36 {TEXT};letter-spacing:-.012em"><b style="display:block;font:600 128px/1.08 {DISPLAY};letter-spacing:-.045em;margin:-10px 0 14px -5px">{name}</b><span style="color:#b9b9bf">{a}</span><br><b style="font-weight:600">{b}</b></div></div></div>'
with sync_playwright() as p:
    b = p.chromium.launch()
    def shot(path, html, scale):
        g = b.new_page(viewport={"width": 1400, "height": 800}, device_scale_factor=scale); g.set_content(f'<body style="margin:0;background:transparent"><div id="x" style="width:max-content">{html}</div>'); g.wait_for_timeout(150)
        path.parent.mkdir(parents=True, exist_ok=True); g.locator("#x").screenshot(path=str(path), omit_background=True); g.close(); print(path.relative_to(here), path.stat().st_size // 1024, "KB")
    for lang, name, get in (("ru", "Кадр", "Скачать бесплатно"), ("en", "Kadr", "Download for free")):
        d = here / "docs" / lang
        shot(d / "head.png", head(name, "#161618"), 3); shot(d / "head-dark.png", head(name, "#ffffff"), 3); shot(d / "download.png", button(get, "#fff", "#161618"), 3); shot(d / "download-dark.png", button(get, "#161618", "#fff"), 3)
    shot(here / "docs" / "social.png", card("Kadr", "Screenshots and screen recording", "Free for Windows"), 1)
    b.close()
