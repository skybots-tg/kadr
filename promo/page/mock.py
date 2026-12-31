"""How the repository will look with the new README: puts README.md and README.ru.md of this folder into a page shaped like GitHub's.   python promo/page/mock.py  ->  index.html"""
import html, re
from pathlib import Path
from markdown_it import MarkdownIt
here = Path(__file__).resolve().parent
ABOUT = "Screenshots and screen recording for Windows: select, point, hide, record, send. Free and open source"
TOPICS = "windows windows-11 screenshot screenshot-tool screen-recorder screen-capture annotation snipping-tool sharex-alternative cleanshot open-source free wpf dotnet csharp desktop-app".split()
DIRS, FILES = "Assets Capture Core Editor Record UI docs promo tests".split(), ".gitignore App.xaml App.xaml.cs Kadr.csproj LICENSE NativeMethods.json NativeMethods.txt README.md README.ru.md app.manifest release.py".split()
FOLDER = '<svg viewBox="0 0 16 16" width="16" height="16" fill="#54aeff"><path d="M1.700 2.500h4l1.500 1.700h7.100c.6 0 1 .4 1 1v7.300c0 .6-.4 1-1 1H1.700c-.6 0-1-.4-1-1v-9c0-.6.4-1 1-1Z"/></svg>'
SHEET = '<svg viewBox="0 0 16 16" width="16" height="16" fill="none" stroke="currentColor" stroke-width="1.400" stroke-linejoin="round"><path d="M3.500 1.700h5.700l3.300 3.300v9.300h-9ZM9 1.900v3.300h3.300"/></svg>'


def readme(name, lang):
    s = MarkdownIt("commonmark", {"html": True}).enable("table").render((here / name).read_text(encoding="utf-8"))
    # GitHub picks the picture by the system's theme; here the page's theme decides
    s = re.sub(r'<picture>\s*<source media="[^"]*" srcset="([^"]*)">\s*<img src="([^"]*)"([^>]*)>\s*</picture>', r'<img class="lt" src="\2"\3><img class="dk" src="\1"\3>', s)
    s = s.replace("<!-- film -->", f'<video controls playsinline preload="none" poster="film-{lang}.jpg" src="film-{lang}.mp4"></video>').replace("<table>", '<div class="scroll"><table>').replace("</table>", "</table></div>")
    return s.replace('href="README.md"', 'href="#en"').replace('href="README.ru.md"', 'href="#ru"')


rows = "".join(f"<li>{FOLDER if n in DIRS else SHEET}<span>{html.escape(n)}</span></li>" for n in DIRS + FILES)
page = f"""<!DOCTYPE html>
<html lang="ru"><head><meta charset="utf-8"><title>Макет страницы Кадра на GitHub</title>
<meta name="claude:search" content="A mock-up of the GitHub page of Kadr, a screenshot and screen recording program for Windows: a new README with a film, four looping demos, install steps and hotkeys, in Russian and English, plus the About column and the link preview picture.">
<meta name="viewport" content="width=device-width, initial-scale=1">
<style>
:root{{color-scheme:light dark;--bg:light-dark(#fff,#0d1117);--ink:light-dark(#1f2328,#f0f6fc);--mute:light-dark(#59636e,#9198a1);--line:light-dark(#d1d9e0,#3d444d);--soft:light-dark(#f6f8fa,#151b23);--link:light-dark(#0969da,#4493f8);--code:light-dark(#818b981f,#656c7633);--tag:light-dark(#ddf4ff,#388bfd1a)}}
:root[data-theme=light]{{color-scheme:light}}:root[data-theme=dark]{{color-scheme:dark}}
*{{box-sizing:border-box;min-width:0}}
body{{margin:0;background:var(--bg);color:var(--ink);font:16px/1.5 -apple-system,BlinkMacSystemFont,"Segoe UI","Noto Sans",Helvetica,Arial,sans-serif;overflow-x:clip}}
a{{color:var(--link);text-decoration:none}}a:hover{{text-decoration:underline}}
.note{{background:#18181a;color:#fff;padding:14px 24px;display:flex;flex-wrap:wrap;gap:10px 20px;align-items:center}}.note p{{margin:0;flex:1 1 300px;font-size:15px;color:#c9c9ce}}.note b{{color:#fff;font-weight:600}}
.note nav{{display:flex;background:#333337;border-radius:22px}}.note nav a{{color:#d5d5da;padding:0 18px;line-height:44px;border-radius:22px;font-size:15px;font-weight:600}}.note nav a:hover{{text-decoration:none;color:#fff}}.note nav a[aria-current=true]{{background:#fff;color:#161618}}
main{{max-width:1280px;margin:0 auto;padding:24px 32px 56px}}.repo{{font-size:20px;margin:0 0 16px;font-weight:400}}.repo b{{font-weight:600}}
.cols{{display:grid;grid-template-columns:minmax(0,1fr) 296px;gap:24px;align-items:start}}
.files{{list-style:none;margin:0 0 16px;padding:0;border:1px solid var(--line);border-radius:6px;font-size:14px}}.files li{{display:flex;gap:10px;align-items:center;padding:9px 16px;color:var(--ink)}}.files li+li{{border-top:1px solid var(--line)}}.files svg{{flex:none;color:var(--mute)}}.files .more{{display:none}}
.box{{border:1px solid var(--line);border-radius:6px}}.tab{{border-bottom:1px solid var(--line);padding:0 16px;font-size:14px;font-weight:600}}.tab span{{display:inline-block;padding:12px 8px;box-shadow:inset 0 -2px #fd8c73}}
.md{{padding:32px;max-width:1012px;margin:0 auto}}.md[hidden]{{display:none}}.md>:first-child{{margin-top:0}}.md img{{max-width:100%}}.md p,.md ul,.md ol,.md details,.md .scroll{{margin:0 0 16px}}.md ul,.md ol{{padding-left:2em}}.md li+li{{margin-top:.25em}}
.md h2{{font-size:24px;line-height:1.25;font-weight:600;margin:24px 0 16px;padding-bottom:7px;border-bottom:1px solid var(--line)}}.md h3{{font-size:20px;line-height:1.25;font-weight:600;margin:24px 0 16px}}
.md code{{font:85%/1.45 ui-monospace,SFMono-Regular,Consolas,monospace;background:var(--code);padding:.2em .4em;border-radius:6px;overflow-wrap:anywhere}}.md pre{{background:var(--soft);padding:16px;border-radius:6px;overflow-x:auto;margin:0 0 16px}}.md pre code{{background:none;padding:0}}
.md table{{border-collapse:collapse}}.md th,.md td{{border:1px solid var(--line);padding:6px 13px;text-align:left}}.md tr:nth-child(2n) td{{background:var(--soft)}}.md summary{{cursor:pointer;padding:4px 0}}.scroll{{overflow-x:auto}}
.md video{{display:block;width:100%;aspect-ratio:16/9;border:1px solid var(--line);border-radius:6px;background:#18181a;margin:0 0 16px}}
.dk{{display:none}}@media(prefers-color-scheme:dark){{:root:not([data-theme=light]) .dk{{display:inline}}:root:not([data-theme=light]) .lt{{display:none}}}}:root[data-theme=dark] .dk{{display:inline}}:root[data-theme=dark] .lt{{display:none}}
aside h2,.after h2{{font-size:16px;margin:0 0 12px;font-weight:600}}aside p{{margin:0 0 14px}}.tags{{display:flex;flex-wrap:wrap;gap:6px;margin:0 0 20px}}.tags span{{background:var(--tag);color:var(--link);border-radius:20px;padding:1px 10px;font-size:13px;font-weight:500}}.rel{{border-top:1px solid var(--line);padding-top:16px;font-size:14px;color:var(--mute)}}.rel b{{display:block;color:var(--ink);font-size:15px}}
.after{{margin-top:40px;padding-top:24px;border-top:1px solid var(--line)}}.after p{{color:var(--mute);max-width:62ch;margin:0 0 16px}}.after img{{display:block;width:100%;height:auto;max-width:640px;border-radius:12px}}
@media(max-width:820px){{main{{padding:16px 16px 40px}}.cols{{grid-template-columns:minmax(0,1fr)}}aside{{order:-1}}.tags,.rel{{display:none}}.files li:nth-child(n+4):not(.more){{display:none}}.files .more{{display:block;text-align:center;color:var(--link)}}.md{{padding:24px 16px}}.note{{padding:14px 16px}}}}
</style></head><body>
<div class="note"><p><b>Макет.</b> Так репозиторий будет выглядеть после замены. На GitHub пока ничего не изменено.</p><nav aria-label="Язык страницы"><a href="#ru">Русская</a><a href="#en">Английская</a></nav></div>
<main><h1 class="repo"><a href="https://github.com/skybots-tg/kadr">skybots-tg</a> / <b>kadr</b></h1>
<div class="cols"><div><ul class="files">{rows}<li class="more">View all files</li></ul>
<div class="box"><div class="tab"><span>README</span></div><article class="md" id="md-ru" lang="ru">{readme("README.ru.md", "ru")}</article><article class="md" id="md-en" lang="en" hidden>{readme("README.md", "en")}</article></div></div>
<aside><h2>About</h2><p>{ABOUT}</p><div class="tags">{"".join(f"<span>{t}</span>" for t in TOPICS)}</div><div class="rel"><b>Кадр 1.6.0</b>Latest release</div></aside></div>
<section class="after"><h2>Как ссылка на репозиторий выглядит в чате</h2><p>Эту картинку показывают Telegram, Slack и соцсети, когда кто-то присылает ссылку.</p><img src="docs/social.png" alt="Kadr: Screenshots and screen recording, Free for Windows" width="1280" height="640"></section></main>
<script>{{
const show = () => {{ const l = location.hash === '#en' ? 'en' : 'ru'; for (const x of ['ru', 'en']) {{ const a = document.getElementById('md-' + x); a.hidden = x !== l; if (a.hidden) a.querySelector('video').pause(); }} document.querySelectorAll('.note nav a').forEach(a => a.setAttribute('aria-current', a.hash === '#' + l)); }};
addEventListener('hashchange', show); show();
}}</script></body></html>"""
(here / "index.html").write_text(page, encoding="utf-8"); print("index.html", len(page) // 1024, "KB")
