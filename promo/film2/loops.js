/*
Four short loops for the page: show, hide, record, pin. One scene each, everything is a function of the second: loop.seek(t); ?loop=show|hide|record|pin, ?lang=ru|en.
The stage is measured in the program's own units and shown 1.9 times larger.
*/
const Q = new URLSearchParams(location.search), NAME = Q.get('loop') || 'show', K = 1.9, W = 758, H = 426;
const T2 = RU ? { blur: ['Пиксели', 'Размытие', 'Закрасить', 'Фокус'], bill: 'Новый счёт', who: 'Клиент', phone: 'Телефон', sum: 'Сумма', note: ['Игорь Лаптев', '+7 900 000-77-31', 'Счёт на 4 950 ₽, пожалуйста'], fill: ['Игорь Лаптев', '+7 900 000-77-31', '4 950 ₽'] }
  : { blur: ['Pixelate', 'Blur', 'Redact', 'Focus'], bill: 'New invoice', who: 'Customer', phone: 'Phone', sum: 'Amount', note: ['Ian Lambert', '(555) 010-7731', 'An invoice for $49.50, please'], fill: ['Ian Lambert', '(555) 010-7731', '$49.50'] };
const stage = html => { $('#film').innerHTML = `<div class="stage">${html}<svg class="top" width="${W}" height="${H}" style="overflow:visible;left:0;top:0"></svg><svg class="hand" width="22" height="31" viewBox="0 0 20 28" style="filter:drop-shadow(0 2px 3px rgba(0,0,0,.4));left:0;top:0"><path d="M2 2v19.500l4.700-4.400 3 7.200 3.700-1.600-3-7H17Z" fill="#111" stroke="#fff" stroke-width="1.700" stroke-linejoin="round"/></svg></div>`; };
const INK = `<svg class="ink" width="${W}" height="${H}" style="overflow:visible;left:0;top:0"></svg>`;
const win = (c, html, x, y, w, h) => `<div class="win ${c}" style="left:${x}px;top:${y}px;width:${w}px;height:${h}px">${html}</div>`;
const go = (t, keys) => { let i = 0; while (i < keys.length - 1 && t >= keys[i + 1][0]) i++; const a = keys[i], b = keys[i + 1]; if (!b) return a.slice(1); const u = soft(at(t, a[0], b[0])) * .5 + io(at(t, a[0], b[0])) * .5; return [mix(a[1], b[1], u), mix(a[2], b[2], u)]; };
const press = (t, ...ts) => 1 - .16 * ts.reduce((s, c) => s + Math.exp(-(((t - c) / .06) ** 2)), 0);
const hand = (t, x, y, cross, clicks) => { const e = $('.hand'); css(e, { transform: `translate(${x - 2}px,${y - 2}px) scale(${press(t, ...clicks)})`, transformOrigin: '2px 2px', visibility: cross ? 'hidden' : 'visible' }); $('.top').innerHTML = cross ? `<path d="M${x - 11} ${y}h22M${x} ${y - 11}v22" stroke="#111" stroke-width="4" stroke-linecap="round"/><path d="M${x - 11} ${y}h22M${x} ${y - 11}v22" stroke="#fff" stroke-width="1.900" stroke-linecap="round"/>` : ''; };
const dotAt = (x, y, r = 5.5) => `<circle cx="${x}" cy="${y}" r="${r}" fill="#ff3b30"/>`;
// the frame of a selection: the rest of the screen goes dark, the line opens around the dot
const pick = (x, y, w, h, dim, line = 1) => `<mask id="pm" maskUnits="userSpaceOnUse" x="-99" y="-99" width="1999" height="1999"><rect x="-99" y="-99" width="1999" height="1999" fill="#fff"/><circle cx="${x + w + 5}" cy="${y + h + 5}" r="9.500"/></mask><path fill="rgba(16,16,18,${.72 * dim})" fill-rule="evenodd" d="M-9-9H${W + 9}V${H + 9}H-9Z${w ? `M${x} ${y}V${y + h}H${x + w}V${y}Z` : ''}"/>${w ? `<rect x="${x - 5}" y="${y - 5}" width="${w + 10}" height="${h + 10}" rx="2" fill="none" stroke="#fff" stroke-width="3" opacity="${dim * line}" mask="url(#pm)"/>` : ''}`;
const slot = (cell, open, w) => { css(cell.querySelector('.slot'), { width: w * open + 'px', opacity: at(open, .3, .8) }); cell.style.background = `rgba(255,255,255,${.17 * clamp(open)})`; };
const inner = c => c.querySelector('.slot > div').getBoundingClientRect().width + 4;

const LOOPS = {
  show: {
    length: 6.4, start: 4.1, build() {
      const w = win('c3', table(), 29, 24, 700, 420), F = [284, 36, 430, 200], k = 220 / F[2];
      stage(`${w}${INK}${panel()}<div class="thumb" style="left:520px;top:${H - 18 - F[3] * k}px;width:220px;height:${F[3] * k}px"><div style="position:absolute;left:0;top:0;transform-origin:0 0;transform:scale(${k}) translate(${-F[0]}px,${-F[1]}px);width:${W}px;height:${H}px">${w}<svg class="copy" width="${W}" height="${H}" style="position:absolute;left:0;top:0"></svg></div></div>`);
      css($('.panel'), { left: '29px', top: '254px' }); $$('.stage .win').forEach(e => e.style.position = 'absolute'); $('.stage > .thumb').style.position = 'absolute';
      const o = box($('.stage > .win .out')), c = $('[data-cell=arrow]'), n = inner(c), tip = [o.x + 1, o.cy], A = [336, 196], by = [332, o.cy + 4], a0 = box($('[data-b=arrow]'));
      $('.copy').innerHTML = arrow(...A, ...tip, by, 8.6);
      return t => {
        const u = soft(at(t, 1.1, 1.9)) * .6 + io(at(t, 1.1, 1.9)) * .4, dim = at(t, .5, .62) * (1 - at(t, 4.5, 4.72)), a = io(at(t, 3.1, 3.7)) * .6 + soft(at(t, 3.1, 3.7)) * .4, L = (p, q) => [mix(p[0], q[0], a), mix(p[1], q[1], a)], q1 = L(A, by), q2 = L(by, tip), end = L(q1, q2), open = spring(t - 2.55, 2.3, .74) * (t < 4.8 ? 1 : 0), go2 = { x: 29 + slotX.go + n, y: 280 };
        const up = spring(t - 1.92, 2.1, .7), gone = at(t, 4.46, 4.6), p = go(t, [[0, 600, 372], [.45, 600, 372], [1, F[0], F[1]], [1.1, F[0], F[1]]]);
        let xy = t < 1.1 ? p : t < 1.9 ? [F[0] + F[2] * u, F[1] + F[3] * u] : t < 3.1 ? go(t, [[1.9, F[0] + F[2], F[1] + F[3]], [2, F[0] + F[2], F[1] + F[3]], [2.46, a0.cx, a0.cy + 4], [2.64, a0.cx, a0.cy + 4], [3.04, ...A], [3.1, ...A]]) : t < 3.7 ? end : go(t, [[3.7, ...tip], [3.82, ...tip], [4.3, go2.x, go2.y], [4.62, go2.x, go2.y], [5.3, 600, 372], [6.4, 600, 372]]);
        const cross = t > .56 && t < 2.1 || t > 2.9 && t < 3.9;
        css($('.panel'), { transform: `translateY(${(1 - up) * 26}px) scale(${mix(.92, 1, up)})`, opacity: at(t, 1.92, 2.02) * (1 - gone), visibility: t < 1.92 || gone >= 1 ? 'hidden' : 'visible' }); slot(c, open, n); $('.go').style.transform = `scale(${press(t, 4.42)})`;
        const sh = spring(t - 4.62, 2, .72), out2 = io(at(t, 5.95, 6.3)); css($('.stage > .thumb'), { visibility: t < 4.62 || out2 >= 1 ? 'hidden' : 'visible', transform: `translateX(${(1 - sh) * 60 + out2 * 270}px)`, opacity: at(t, 4.62, 4.72) });
        $('.ink').innerHTML = (a > .02 && t < 4.6 ? `<g opacity="${1 - at(t, 4.5, 4.6)}">${arrow(...A, ...end, q1, 8.6 * mix(.35, 1, clamp(a * 1.6)))}</g>` : '') + (dim ? pick(F[0], F[1], F[2] * u, F[3] * u, dim) : '') + (u > 0 && t < 4.7 ? `<g opacity="${dim}">${dotAt(F[0] + F[2] * u + 5, F[1] + F[3] * u + 5, 6)}</g>` : ''); hand(t, ...xy, cross, [2.52, 4.42]);
      };
    },
  },
  hide: {
    length: 6.4, build() {
      const w = win('cp', table(), 29, 24, 700, 420); stage(`${w}<div class="soft" style="left:0;top:0;width:${W}px;height:${H}px">${w}</div><div class="mo" style="left:0;top:0;width:${W}px;height:${H}px"></div><div class="red" style="background:#161618;border-radius:6px"></div>${INK}${panel()}`); $$('.win').forEach(e => e.style.position = 'absolute');
      const ps = $$('.stage > .win .row .p').slice(0, 4), L = ps.map(e => { const r = document.createRange(); r.selectNodeContents(e); const b = r.getBoundingClientRect(); return [e.textContent, b.x, b.y + b.height / 2 + .5, b.width]; }), q = 7.5, A = { x: L[0][1] - 11, y: L[0][2] - 21, w: Math.ceil((L[0][3] + 22) / q) * q, h: 27 * q };
      $('.mo').append(mosaic(A.x, A.y, A.w, A.h, q, L, '400 15.5px "Segoe UI Variable Text"')); css($('.red'), { left: A.x + 'px', top: A.y + 'px', width: A.w + 'px', height: A.h + 'px' }); $('.soft .app').style.filter = 'blur(3.6px)';
      css($('.panel'), { left: '29px', top: '362px', transform: 'scale(.94)', transformOrigin: '0 0' }); const c = $('[data-cell=drop]'), tx = c.querySelector('.t'), ws = T2.blur.map(s => { tx.textContent = s; return inner(c) / .94; }), P = 1.6;
      const hole = (x, y, r, b) => `M${x} ${y}H${r}V${b}H${x}Z`;
      return t => {
        const i = Math.floor(t / P) % 4, s = t - i * P, u = io(at(s, P - .36, P)), n = (i + 1) % 4, x1 = A.x + A.w, y1 = A.y + A.h, cut = A.x + A.w * u, box2 = (k, a, b) => hole(a, A.y, b, y1); // the next look comes in from the left
        const part = k => k === i ? (u ? [cut, x1] : [A.x, x1]) : k === n ? [A.x, cut] : null, inset = p => p && p[1] - p[0] > .3 ? `inset(${A.y}px ${W - p[1]}px ${H - y1}px ${p[0]}px)` : null, set = (e, v) => css(e, { display: v ? 'block' : 'none', clipPath: v || 'none' });
        set($('.mo'), inset(part(0))); const rd = part(2); css($('.red'), { display: rd && rd[1] - rd[0] > .3 ? 'block' : 'none', left: rd ? rd[0] + 'px' : 0, width: rd ? rd[1] - rd[0] + 'px' : 0 });
        const f = i === 3 ? 1 - u : n === 3 ? u : 0, near = part(1); // focus: everything but the area
        if (f) { set($('.soft'), `path(evenodd, "M0 0H${W}V${H}H0Z${hole(A.x, A.y, x1, y1)}")`); $('.soft').style.opacity = f; } else { set($('.soft'), inset(near)); $('.soft').style.opacity = 1; }
        const h = s > P - .18 ? n : i, wd = mix(ws[i], ws[n], u); slot(c, 1, wd); tx.textContent = T2.blur[h]; tx.style.opacity = Math.abs(s - (P - .18)) < .18 ? Math.abs(s - (P - .18)) / .18 : 1;
        $('.ink').innerHTML = `${f ? `<path fill="rgba(0,0,0,${.18 * f})" fill-rule="evenodd" d="M29 38a14 14 0 0 1 14-14H715a14 14 0 0 1 14 14V${H}H29Z${hole(A.x, A.y, x1, y1)}"/>` : ''}<mask id="hm" maskUnits="userSpaceOnUse" x="0" y="0" width="${W}" height="${H}"><rect width="${W}" height="${H}" fill="#fff"/><circle cx="${x1}" cy="${y1}" r="9.500"/></mask><rect x="${A.x}" y="${A.y}" width="${A.w}" height="${A.h}" rx="${i === 2 && !u ? 6 : 0}" fill="none" stroke="#161618" stroke-width="1.800" mask="url(#hm)"/>${dotAt(x1, y1, 5.5 * (1 + knock(s, 0, .22, 3, 8)))}`; $('.hand').style.display = 'none';
      };
    },
  },
  record: {
    length: 6.6, start: 2.7, build() {
      const B = [104, 30, 550, 264], page = win('paybox', `<h2>${S.pay}</h2><p>${S.item}</p><div class="pb"><span>${S.button}</span></div><div class="pe">${S.error}</div>`, ...B), k = 220 / B[2];
      stage(`${page}${INK}<div class="bar" style="top:316px;left:0">${recorder()}</div><div class="thumb" style="left:520px;top:${H - 18 - B[3] * k}px;width:220px;height:${B[3] * k}px"><div style="position:absolute;left:0;top:0;transform-origin:0 0;transform:scale(${k}) translate(${-B[0]}px,${-B[1]}px)">${page}</div><div class="ply">${icon('play', 22)}</div><div class="tl">0:03</div></div>`); $$('.win').forEach(e => e.style.position = 'absolute'); $('.stage > .thumb').style.position = 'absolute'; $('.thumb .win').style.borderRadius = 0;
      const g = $('.bar .glass'), gw = box(g).w, x0 = (W - gw) / 2, pb = box($('.stage > .win .pb')), st = box($('.bar .stop')), rec = $('.bar .dot'); css($('.bar'), { left: x0 + 'px' }); const stop = [x0 + st.cx, st.cy], voice = s => s < .2 ? 0 : clamp(Math.abs(Math.sin(s * 9.1) * .55 + Math.sin(s * 23.7 + 1) * .3 + Math.sin(s * 41 + 2) * .2) * (.35 + .65 * Math.abs(Math.sin(s * 2.3 + .6))));
      return t => {
        const s = t - .5, on = spring(t - .35, 1.9, .74) * (1 - io(at(t, 3.98, 4.24))), w2 = mix(48, gw, on), line = at(t, .3, .42) * (1 - at(t, 3.96, 4.06)), reset = at(t, 6.1, 6.35);
        css(g, { width: w2 + 'px', overflow: 'hidden', opacity: at(t, .3, .42) * (1 - at(t, 4.12, 4.24)) }); rec.style.transform = `scale(${1 + .1 * Math.sin(s * 5.2)})`; g.querySelector('.time').textContent = `0:0${Math.floor(clamp(s, 0, 3.4))}`; g.querySelector('.time').style.opacity = at(on, .12, .3);
        [...g.querySelectorAll('.wave i')].forEach((b, i) => { b.style.height = 2.5 + 19.5 * voice(Math.min(s, 3.45) - (14 - i) * .085) + 'px'; }); g.querySelector('.stop').style.transform = `scale(${1 - .3 * Math.exp(-(((t - 3.92) / .06) ** 2))})`;
        const wait = at(t, 1.62, 1.75) * (1 - at(t, 2.2, 2.3)), er = spring(t - 2.26, 2, .72); css($('.stage > .win .pb'), { transform: `translateX(${knock(t, 2.22, 8, 5, 8)}px) scale(${1 - .03 * Math.exp(-(((t - 1.56) / .06) ** 2))})`, background: t > 1.54 && t < 2.24 ? '#dedee3' : '#ececef' }); $('.stage > .win .pb').firstChild.style.opacity = 1 - .65 * wait;
        css($('.stage > .win .pe'), { opacity: at(t, 2.26, 2.36) * (1 - reset), transform: `translateY(${(1 - er) * -10}px)` });
        const sh = spring(t - 4.3, 2, .72), gone = io(at(t, 6, 6.35)); css($('.stage > .thumb'), { visibility: t < 4.3 || gone >= 1 ? 'hidden' : 'visible', transform: `translateX(${(1 - sh) * 60 + gone * 270}px)`, opacity: at(t, 4.3, 4.4) });
        const xy = go(t, [[0, 420, 356 + 40], [.75, 420, 396], [1.45, pb.cx + 60, pb.cy + 8], [2.9, pb.cx + 60, pb.cy + 8], [3.8, stop[0], stop[1] + 2], [4.2, stop[0], stop[1] + 2], [4.9, 420, 396], [6.6, 420, 396]]);
        $('.ink').innerHTML = `<rect x="${B[0] - 1.5}" y="${B[1] - 1.5}" width="${B[2] + 3}" height="${B[3] + 3}" rx="15" fill="none" stroke="#ff3b30" stroke-width="3" opacity="${line}"/>`; hand(t, ...xy, false, [1.56, 3.92]);
      };
    },
  },
  pin: {
    length: 7, start: 5.5, build() {
      const f = win('form', `<h1>${T2.bill}</h1>${[T2.who, T2.phone, T2.sum].map(l => `<label>${l}</label><div class="field"></div>`).join('')}`, 29, 24, 700, 420), P = [250, 132];
      stage(`${f}${INK}<div class="pin" style="width:${P[0]}px;height:${P[1]}px;background:#18181a"><div style="position:absolute;left:14px;top:14px;width:222px;height:104px;border-radius:20px;background:#fff;padding:14px 17px;font:400 14.5px/25px 'Segoe UI Variable Text';letter-spacing:-.008em;white-space:nowrap">${T2.note.map((n, i) => `<div style="${i ? '' : 'font-weight:600'}">${n}</div>`).join('')}</div></div><div class="zoom">100%</div>`); $('.form').style.position = 'absolute';
      const fs = $$('.field'), zl = $('.zoom'), steps = [1, 1.1, 1.21, 1.33], when = [1.75, 1.9, 2.05];
      return t => {
        const [x, y] = go(t, [[0, 300, 190], [.75, 300, 190], [1.5, 545, 208], [7, 545, 208]]), n = when.filter(w => t >= w).length, z = n ? mix(steps[n - 1], steps[n], out(at(t, when[n - 1], when[n - 1] + .13))) : 1, up = spring(t - .2, 2.2, .7), off = at(t, 6.4, 6.7);
        css($('.pin'), { left: x - P[0] / 2 + 'px', top: y - P[1] / 2 + 'px', transform: `scale(${z * mix(.86, 1, up)})`, opacity: at(t, .2, .3) * (1 - off), visibility: t < .2 ? 'hidden' : 'visible' });
        zl.textContent = Math.round(steps[n] * 100) + '%'; css(zl, { left: x + 'px', top: y + 'px', transform: 'translate(-50%,-50%)', opacity: n ? 1 - at(t, 2.6, 2.72) : 0 });
        const w = [2.95, 3.95, 5.05]; fs.forEach((e, i) => { const s = T2.fill[i], c = Math.floor(clamp((t - w[i]) / .045, 0, s.length)), last = i === 2 ? 6.4 : w[i + 1] - .1, act = t >= w[i] - .12 && t < last; e.innerHTML = `<span style="opacity:${1 - off}">${s.slice(0, c)}</span>${act && (c < s.length && t >= w[i] || Math.floor((t - w[i]) * 2) % 2 === 0) ? '<span style="display:inline-block;width:2px;height:22px;background:#161618;vertical-align:-4px;margin-left:1px"></span>' : ''}`; e.style.borderColor = act ? '#161618' : '#dedee2'; });
        const h = go(t, [[0, 330, 214], [.75, 330, 214], [1.5, 575, 232], [2.4, 575, 232], [2.8, 300, 126], [6.4, 300, 126], [7, 330, 214]]); hand(t, ...h, false, [.7, 2.8]);
      };
    },
  },
};
const slotX = {}, L0 = LOOPS[NAME]; let draw;
// start: the first picture is what people see when moving pictures are off, so it shows the work done
const loop = window.loop = { fps: 30, length: L0.length, start: L0.start || 0, ready: Promise.all(['600 30px "Segoe UI Variable Display"', '600 13px "Segoe UI Variable Text"', '400 15.5px "Segoe UI Variable Text"'].map(f => document.fonts.load(f))).then(() => { draw = L0.build(); const g = $('.go'), p = $('.panel'); if (g) slotX.go = box(g).cx - box(p).x; $('.stage').style.transform = `scale(${K})`; }), seek: t => draw(t) };
if (!navigator.webdriver) loop.ready.then(() => { const q = Q.get('t'), f = () => { loop.seek((performance.now() / 1000) % loop.length); requestAnimationFrame(f); }; q ? loop.seek(+q) : f(); });
