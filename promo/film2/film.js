/*
The film about Kadr: one shot, led by the red dot of the sign. It is the unread mark of a question, pulls the frame, becomes the colour of the arrow, draws it, hides the
phones, presses "Copy", is the light of a recording and ends as the corner of the sign. Everything is a function of the second: film.seek(t).
Coordinates: the table with the frame and the panel is a world of its own (its units are the program's), a view of it is { x, y, s }: screen = (world - [x, y]) * s. The rest is in pixels.
*/
const FPS = 60, END = 28.5, RED = '#ff3b30', $ = q => document.querySelector(q), $$ = q => [...document.querySelectorAll(q)];
const clamp = (v, a = 0, b = 1) => Math.min(b, Math.max(a, v)), at = (t, a, b) => clamp((t - a) / (b - a)), mix = (a, b, u) => a + (b - a) * u, io = u => u < .5 ? 4 * u ** 3 : 1 - (2 - 2 * u) ** 3 / 2, out = u => 1 - (1 - u) ** 4, soft = u => u * u * (3 - 2 * u);
const spring = (t, f = 2.1, z = .62) => { if (t <= 0) return 0; const w = 2 * Math.PI * f, d = w * Math.sqrt(1 - z * z); return 1 - Math.exp(-z * w * t) * (Math.cos(d * t) + z * w / d * Math.sin(d * t)); };
const knock = (t, t0, a = 1, f = 3.2, k = 8) => t < t0 ? 0 : a * Math.exp(-k * (t - t0)) * Math.sin(2 * Math.PI * f * (t - t0));
const beat = t => 1 + knock(t, .5, .3, 1.5, 6) + knock(t, 1, .3, 1.5, 6);
const css = (e, o) => { for (const k in o) e.style[k] = o[k]; }, box = e => { const r = e.getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height, cx: r.x + r.width / 2, cy: r.y + r.height / 2 }; };

// ---------------------------------------------------------------- what is there
const F = { x: 424, y: 4, w: 764, h: 334 }, PAN = { x: 448, y: 362 }, ARROW = { from: [718.7, 195.7], to: [886, 47.4], by: [717, 56.5], w: 12.2 }, M = { x: 434, y: 128.5, w: 150, h: 202.5, q: 7.5 };
const R = 54, CORNER = .293, CARD = { x: 625, y: 293, w: 1126 }, CARD2 = { x: 851, y: 287, w: 900 }, REC = 4.9;
const world = id => `<div class="world" id="${id}">${table()}<svg class="abs" width="1180" height="900"></svg><div class="abs frame"></div></div>`;
$('#film').innerHTML = `${world('w')}
<div id="shot" class="full">${world('w2')}</div><div id="q" class="msg">${S.ask}</div><div id="sheet"></div>
<div id="thanks" class="msg">${S.thanks}</div>
<div id="page" class="page full"><h2>${S.pay}</h2><p>${S.item}</p><div class="pay"><span>${S.button}</span></div><div class="err">${S.error}</div></div>
<div id="len" class="len">${icon('play', 44)}0:03</div>
<div id="app" class="msg">${S.app}</div><div id="link" class="link">${sign}<div><b>${S.name}</b><span>${S.what}</span><span>${S.free}</span></div></div>
<div id="ask" class="ask"><span style="font-size:${S.askSize}px">${S.ask}</span></div><div id="count" class="count"></div>
<div id="rec" style="transform-origin:0 0">${recorder()}</div>
<svg id="mouse" width="74" height="104" viewBox="0 0 20 28" style="filter:drop-shadow(0 7px 9px rgba(0,0,0,.35))"><path d="M2 2v19.500l4.700-4.400 3 7.200 3.700-1.600-3-7H17Z" fill="#111" stroke="#fff" stroke-width="1.700" stroke-linejoin="round"/></svg>
<div id="dot"><i></i></div>`;
$('#w').insertAdjacentHTML('beforeend', panel()); css($('#w .panel'), { left: PAN.x + 'px', top: PAN.y + 'px' });
const cells = Object.fromEntries($$('#w .cell').map(c => [c.dataset.cell, c])), slots = {}, buttons = [], size = {};

function measure() {
  for (const k of ['arrow', 'drop']) slots[k] = cells[k].querySelector('.slot > div').getBoundingClientRect().width + 4;
  for (const e of $$('#w .b, #w .go')) { const r = box(e); buttons.push({ e, x: r.cx }); }          // in the world's own units: nothing is moved yet
  const o = box($('#w .out')); ARROW.to[0] = o.x + 1; const p = $$('#w .row .p'), lines = p.map((e, i) => { const r = document.createRange(); r.selectNodeContents(e); const b = r.getBoundingClientRect(); M.w = Math.ceil((b.width + 20) / M.q) * M.q; return [e.textContent, b.x, b.y + b.height / 2 + .5]; });
  for (const e of $$('#w, #w2')) e.querySelector('.app').after(mosaic(M.x, M.y, M.w, M.h, M.q, lines, '400 15.5px "Segoe UI Variable Text"'));
  for (const id of ['q', 'thanks', 'app', 'link']) size[id] = box($('#' + id)); size.rec = box($('#rec')).w; size.ask = box($('#ask span')).w;
}

// ---------------------------------------------------------------- the camera over the world
const zoom = (a, b, u) => { const s = a.s * (b.s / a.s) ** u, k = Math.abs(Math.log(b.s / a.s)) < .02 ? u : (1 / s - 1 / a.s) / (1 / b.s - 1 / a.s), c = v => [v.x + 960 / v.s, v.y + 540 / v.s], [ax, ay] = c(a), [bx, by] = c(b); return { s, x: mix(ax, bx, k) - 960 / s, y: mix(ay, by, k) - 540 / s }; };
const V = { far: { x: 420, y: 4, s: 2.6 }, all: { x: 385, y: -20.6, s: 2.28 }, bar: { x: 430.9, y: 325, s: 8.8 }, arrow: { x: 660, y: -8.7, s: 4.6 }, phones: { x: 365.4, y: 104, s: 3.5 }, copy: { x: 520, y: 12, s: 2.6 }, card: { s: CARD.w / F.w, x: F.x - CARD.x * F.w / CARD.w, y: F.y - CARD.y * F.w / CARD.w } };
const rollX = t => mix(F.x + F.w, PAN.x + 53, soft(soft(at(t, 4.85, 6.86)) * .5 + at(t, 4.85, 6.86) * .5));
function view(t) {
  if (t < 4.7) return zoom(V.far, V.all, out(at(t, 1.9, 3.1)));
  if (t < 7.75) { const u = io(at(t, 4.7, 5.95)), v = zoom(V.all, V.bar, u), s = v.s, k = (1 / s - 1 / V.all.s) / (1 / V.bar.s - 1 / V.all.s), cx = mix(V.all.x + 960 / V.all.s, rollX(t) + (V.bar.x + 960 / 8.8 - PAN.x - 53), k); return { s, x: cx - 960 / s, y: v.y }; }
  if (t < 9.7) { const v = zoom(V.bar, V.arrow, io(at(t, 7.75, 8.55))); return v; }
  if (t < 11.62) return zoom(V.arrow, V.phones, io(at(t, 9.7, 10.5)));
  if (t < 12.55) return zoom(V.phones, V.copy, io(at(t, 11.62, 12.36)));
  return zoom(V.copy, V.card, io(at(t, 12.55, 13.5)));
}

// ---------------------------------------------------------------- the dot: where it is at home, and how it gets from one home to the next
const drag = u => soft(u) * .6 + io(u) * .4;
function homes(v) { // every home is a function of the second: homes move too
  const W = (x, y) => [(x - v.x) * v.s, (y - v.y) * v.s], c = (r, rad = R) => [r.x + r.w - rad * CORNER, r.y + r.h - rad * CORNER];
  return {
    ask: () => { const r = box($('#ask')); return [...c(r, 120), 52]; },
    frame: t => { const u = drag(at(t, 2.62, 3.98)); return [...W(F.x + F.w * u, F.y + F.h * u), 26]; },
    roll: t => { const x = rollX(t), y0 = F.y + F.h, rim = PAN.y - 7, y = mix(y0, rim, soft(clamp((F.x + F.w - x) / 30))), u = t - 6.85, d = PAN.y + 24 - rim, h = u < 0 ? 0 : u < .15 ? d * (u / .15) ** 2 : d - 6 * Math.abs(Math.sin(Math.PI * (u - .15) / .2)) * Math.exp(-7 * (u - .15)); return [...W(x, y + h), mix(26, 7 * v.s, soft(clamp((F.x + F.w - x) / 60)))]; },
    tail: () => [...W(...ARROW.from), 31],
    phones: t => { const u = drag(at(t, 10.55, 11.48)); return [...W(M.x + M.w * u, M.y + M.h * u), 28]; },
    copy: () => { const r = box($('#w .go')); return [r.cx, r.cy, 30]; },
    shot: t => { const u = io(at(t, 12.55, 13.5)); return [(F.x + F.w - v.x) * v.s - R * u * CORNER, (F.y + F.h - v.y) * v.s - R * u * CORNER, 21]; },
    thanks: () => [...c(box($('#thanks'))), 21],
    rec: () => { const r = box($('#rec')); return [r.x + 24 * REC, r.y + 24 * REC, 7 * REC]; },
    page: () => [...c(box($('#page'))), 21],
    app: () => [...c(box($('#app'))), 21],
    sign: () => { const r = box($('#link .sign')), k = r.w / 256; return [r.x + 178 * k, r.y + 178 * k, 15 * k]; },
  };
}
// [home, leaves for it, is there, how high it flies on the way]
const PATH = [['ask', 0, 0, 0], ['frame', 1.78, 2.5, 150], ['roll', 4.85, 4.86, 0], ['tail', 7.75, 8.45, 190], ['phones', 9.75, 10.42, -120], ['copy', 11.7, 12.5, 170], ['shot', 12.56, 12.98, 130], ['thanks', 14.36, 14.78, 210], ['rec', 15.8, 16.46, 160], ['page', 20.3, 20.98, -90], ['app', 21.88, 22.28, 170], ['sign', 23.48, 24, 200]];
function dot(t, v) {
  const h = homes(v); let i = PATH.length - 1; while (i && t < PATH[i][1]) i--;
  const [name, a, b, up] = PATH[i], to = h[name](t); let p = to;
  if (i && t < b) { const from = h[PATH[i - 1][0]](t), u = at(t, a, b), e = io(u) * .55 + soft(u) * .45; p = [mix(from[0], to[0], e), mix(from[1], to[1], e) - up * Math.sin(Math.PI * e), mix(from[2], to[2], e)]; }
  let r = p[2] * (i ? 1 : beat(t)), q = 0; for (const [, , l] of PATH.slice(1)) if (t >= l && l !== 4.86) q += knock(t, l, .2, 4.2, 10);
  q += knock(t, 7, .25, 4.2, 10) + knock(t, 4, .16, 4.2, 10) + knock(t, 11.5, .16, 4.2, 10); const w = r * (1 + q), H = r * (1 - q);
  css($('#dot'), { transform: `translate(${p[0]}px,${p[1]}px)` }); css($('#dot i'), { width: 2 * w + 'px', height: 2 * H + 'px', left: -w + 'px', top: r - 2 * H + 'px' }); return [p[0], p[1], r];
}
// a white thing gives way to the dot on its corner
const hole = (e, x, y, r) => { e.style.webkitMaskImage = r > .5 ? `radial-gradient(circle at ${x}px ${y}px, transparent ${r - .6}px, #000 ${r + .6}px)` : 'none'; };
const gap = (t, from, to, g = 11) => (21 + g) * clamp(spring(t - from, 2.6, .7)) * (1 - out(at(t, to, to + .22)));
const pop = (e, t, t0, x, y, dy = 0) => { const u = spring(t - t0, 2.3, .66); css(e, { visibility: t < t0 ? 'hidden' : 'visible', opacity: at(t, t0, t0 + .08), transform: `translate(${x}px,${y + dy}px) scale(${mix(.5, 1, u)})` }); };

// ---------------------------------------------------------------- the scenes
// the talk scrolls up to make room for the answer, and leaves it alone at the end
const lift = t => -643 * io(at(t, 22.95, 23.7)) - 460 * io(at(t, 25.1, 26.1));
function askScene(t) {
  const e = $('#ask'), on = t < 2.6; e.style.display = on ? 'block' : 'none'; if (!on) return;
  const w = size.ask + 210, h = 404, u = io(at(t, 1.62, 2.24)), s = 1 + .012 * t, x = 150, y = 336;
  const r = { x: mix(x, -140, u), y: mix(y + h * (1 - s), -140, u), w: mix(w * s, 2200, u), h: mix(h * s, 1360, u) }, k = mix(s, 1, u);
  css(e, { left: r.x + 'px', top: r.y + 'px', width: r.w + 'px', height: r.h + 'px', borderRadius: mix(120 * s, 0, u) + 'px', opacity: 1 - at(t, 2, 2.3) });
  css(e.firstChild, { left: x - r.x + 102 * k + 'px', top: y - r.y + h * (1 - s) + 84 * k + 'px', lineHeight: '236px', transform: `scale(${k})`, transformOrigin: '0 0', opacity: 1 - at(t, 1.62, 1.86) });
  const c = 120 * CORNER; hole(e, r.w - c, r.h - c, (26 + 52 * beat(t)) * (1 - out(at(t, 1.62, 1.85))));
}

function worldScene(t, v) {
  const on = t > 2 && t < 13; css($('#w'), { display: on ? 'block' : 'none' }); if (!on) return;
  css($('#w'), { transform: `translate(${-v.x * v.s}px,${-v.y * v.s}px) scale(${v.s})`, opacity: 1 - at(t, 12.55, 12.8) });
  // the frame
  const u = drag(at(t, 2.62, 3.98)), w = F.w * u, h = F.h * u, X = F.x + w, Y = F.y + h, k = 1 / v.s, line = (22 + knock(t, 4, 7, 3, 8)) / 2.28, air = 13, show = at(t, 2.5, 2.66) * (1 - at(t, 4.85, 5.5)), g = Math.max(.1, (42 / 2.28) * (1 - out(at(t, 4.85, 5.05)))), frameE = $('#w .frame');
  if (show > 0) frameE.innerHTML = `<svg style="overflow:visible" width="1" height="1"><mask id="fm" maskUnits="userSpaceOnUse" x="-999" y="-999" width="3999" height="3999"><rect x="-999" y="-999" width="3999" height="3999" fill="#fff"/><circle cx="${X}" cy="${Y}" r="${g}"/></mask><g opacity="${show}"><path fill="rgba(20,20,22,.9)" fill-rule="evenodd" d="M-999-999H2999V2999H-999ZM${F.x} ${F.y}V${Y}H${X}V${F.y}Z"/>${u > .02 ? `<rect x="${F.x}" y="${F.y}" width="${w}" height="${h}" fill="none" stroke="#2b2b2d" stroke-width="${air * 2 * at(u, 0, .06)}"/><rect x="${F.x}" y="${F.y}" width="${w}" height="${h}" rx="5" fill="none" stroke="#fff" stroke-width="${line}" mask="url(#fm)"/>` : ''}</g></svg>`; else frameE.textContent = '';
  // the area for the mosaic
  const m = drag(at(t, 10.55, 11.48)), edge = at(t, 10.5, 10.6) * (1 - at(t, 11.6, 11.85)), mo = $('#w .mosaic'); css(mo, { clipPath: `inset(0 ${(1 - m) * 100}% ${(1 - m) * 100}% 0)`, display: m ? 'block' : 'none' });
  // the arrow
  const a = io(at(t, 8.46, 9)) * .7 + soft(at(t, 8.46, 9)) * .3, L = (p, q) => [mix(p[0], q[0], a), mix(p[1], q[1], a)], q1 = L(ARROW.from, ARROW.by), q2 = L(ARROW.by, ARROW.to), tip = L(q1, q2);
  $('#w > svg').innerHTML = (a > .02 ? arrow(...ARROW.from, ...tip, q1, ARROW.w * mix(.35, 1, clamp(a * 1.6))) : '') + (edge ? `<mask id="mm" maskUnits="userSpaceOnUse" x="0" y="0" width="1180" height="900"><rect width="1180" height="900" fill="#fff"/><circle cx="${M.x + M.w * m}" cy="${M.y + M.h * m}" r="${41 / v.s}"/></mask><rect x="${M.x}" y="${M.y}" width="${M.w * m}" height="${M.h * m}" fill="none" stroke="#161618" stroke-width="${6 * k}" opacity="${edge}" mask="url(#mm)"/>` : '');
  css($('#w .out'), { transform: `scale(${1 + knock(t, 8.97, .16, 2.6, 7)})` });
  // the panel; its close-up stands on white
  $('#w .app').style.opacity = 1 - at(t, 4.95, 5.5) * (1 - at(t, 7.8, 8.3));
  const up = spring(t - 3.98, 2, .68); css($('#w .panel'), { transform: `translateY(${(1 - up) * 90}px) scale(${mix(.9, 1, up)})`, opacity: at(t, 3.98, 4.1), visibility: t < 3.98 ? 'hidden' : 'visible' });
  const open = { arrow: spring(t - 6.6, 2.3, .72) * (1 - io(at(t, 10.12, 10.4))), drop: io(at(t, 10.12, 10.4)) };
  for (const c in open) { css(cells[c].querySelector('.slot'), { width: slots[c] * open[c] + 'px', opacity: at(open[c], .3, .8) }); cells[c].style.background = `rgba(255,255,255,${.17 * clamp(open[c])})`; }
  css(cells.arrow.querySelector('.dot'), { visibility: t < 7.78 ? 'hidden' : 'visible' }); css(cells.arrow.querySelector('.th'), { transform: `scaleX(${spring(t - 7.1, 2.6, .55)})`, transformOrigin: '0 50%' });
  const x = rollX(t), rolling = at(t, 4.95, 5.2) * (1 - at(t, 6.66, 6.9));
  for (const o of buttons) { const near = rolling * Math.max(0, 1 - Math.abs(o.x - x + PAN.x - buttons[0].x + 24) / 40), i = o.e.querySelector(':scope > i'); if (i) i.style.opacity = .2 * soft(near); const p = o.e.classList.contains('go') ? knock(t, 12.47, .12, 3, 9) : 0; o.e.style.transform = `scale(${1 - .07 * soft(near) - p})`; }
}

function countScene(t, v) {
  const u = drag(at(t, 2.62, 3.98)), e = $('#count'), on = u > .01 && t < 4.2; e.style.display = on ? 'block' : 'none'; if (!on) return;
  e.textContent = `${Math.round(F.w * u * 2)} × ${Math.round(F.h * u * 2)}`; css(e, { transform: `translate(${(F.x - v.x) * v.s - 11}px,${(F.y + F.h * u - v.y) * v.s + 38}px)`, opacity: at(u, .02, .12) * (1 - at(t, 3.98, 4.1)) });
}

function chatScene(t, v) {
  const on = t > 12.5 && t < 16.6; for (const id of ['shot', 'q']) $('#' + id).style.display = on ? 'block' : 'none';
  if (on) {
    const u = io(at(t, 12.55, 13.5)), rad = R * u / v.s; css($('#w2'), { transform: `translate(${-v.x * v.s}px,${-v.y * v.s}px) scale(${v.s})`, clipPath: `inset(${F.y}px ${1180 - F.x - F.w}px ${900 - F.y - F.h}px ${F.x}px round ${rad}px)` });
    $('#w2 > svg').innerHTML ||= arrow(...ARROW.from, ...ARROW.to, ARROW.by, ARROW.w); const bx = (F.x + F.w - v.x) * v.s - R * u * CORNER, by = (F.y + F.h - v.y) * v.s - R * u * CORNER; hole($('#shot'), bx, by, gap(t, 12.9, 14.36));
    const q = spring(t - 12.98, 1.7, .8); css($('#q'), { transform: `translate(170px,${154 - (1 - q) * 330}px)`, visibility: t < 12.98 ? 'hidden' : 'visible', opacity: at(t, 12.98, 13.15) });
  }
  // the answer to it; the second time it scrolls in from above
  const th = $('#thanks'), again = t > 18, a = spring(t - 20.4, 1.7, .8), up = lift(t);
  if (!again) pop(th, t, 14.46, 170, 806); else css(th, { transform: `translate(170px,${148 - (1 - a) * 330 + up}px)`, opacity: at(t, 20.4, 20.6), visibility: t < 20.4 ? 'hidden' : 'visible' });
  th.style.display = again || t < 16.6 ? 'block' : 'none'; if (t < 16.6) { const s = size.thanks; hole(th, s.w - R * CORNER, s.h - R * CORNER, gap(t, 14.71, 15.8)); th.style.color = `rgba(22,22,24,${1 - at(t, 15.8, 15.98)})`; } else { hole(th, 0, 0, 0); th.style.color = ''; }
  // and becomes the next screen
  const s = size.thanks, g = io(at(t, 15.82, 16.44)); css($('#sheet'), { display: t > 15.82 && t < 17 ? 'block' : 'none', background: '#fff', left: mix(170, -100, g) + 'px', top: mix(806, -100, g) + 'px', width: mix(s.w, 2120, g) + 'px', height: mix(s.h, 1280, g) + 'px', borderRadius: mix(R, 0, g) + 'px' });
}

function pageScene(t) {
  const on = t > 16.2, u = io(at(t, 20.12, 20.98)), k = mix(1, CARD2.w / 1920, u), up = lift(t), P = $('#page'), x = CARD2.x * u, y = CARD2.y * u + up; css(P, { display: on ? 'block' : 'none' }); if (!on) { $('#len').style.display = 'none'; return; }
  css(P, { transform: `translate(${x}px,${y}px) scale(${k})`, borderRadius: R * u / k + 'px', background: t < 16.8 ? 'transparent' : '#fff' }); const c = R * CORNER / k; hole(P, 1920 - c, 1080 - c, gap(t, 20.9, 21.88) / k);
  [...P.children].slice(0, 3).forEach((e, i) => { const a = spring(t - 16.28 - i * .07, 1.7, .85); css(e, { opacity: at(t, 16.28 + i * .07, 16.5 + i * .07), transform: `translateY(${(1 - a) * 90}px)` }); });
  const pay = $('.pay'), wait = at(t, 18.1, 18.25) * (1 - at(t, 18.62, 18.74)); if (t > 17) css(pay, { transform: `translateX(${knock(t, 18.66, 26, 5, 8)}px) scale(${1 - .03 * Math.exp(-(((t - 18.03) / .07) ** 2))})`, background: t > 17.98 && t < 18.7 ? '#dedee3' : '#ececef' }); pay.firstChild.style.opacity = 1 - .65 * wait;
  const er = spring(t - 18.72, 2, .7); css($('.err'), { opacity: at(t, 18.72, 18.84), transform: `translateY(${(1 - er) * -34}px)` });
  const l = spring(t - 20.94, 2.4, .66); css($('#len'), { display: t > 20.94 ? 'flex' : 'none', transform: `translate(${CARD2.x + 34}px,${CARD2.y + CARD2.w * .5625 - 114 + up}px) scale(${l})` });
}

// how loud the voice is at a moment of the recording
const voice = s => { if (s < .25 || s > 3.35) return 0; const v = Math.abs(Math.sin(s * 9.1) * .55 + Math.sin(s * 23.7 + 1) * .3 + Math.sin(s * 41 + 2) * .2); return clamp(v * (.35 + .65 * Math.abs(Math.sin(s * 2.3 + .6)))); };
function recScene(t) {
  const e = $('#rec'), on = t > 15.6 && t < 20.7; e.style.display = on ? 'block' : 'none'; if (!on) return;
  const open = spring(t - 16.44, 1.7, .74) * (1 - io(at(t, 20.04, 20.36))), w = mix(48, size.rec, open), glass = e.firstChild, s = t - 16.6; css(e, { transform: `translate(${(1920 - size.rec * REC) / 2}px,772px) scale(${REC})` });
  css(glass, { width: w + 'px', overflow: 'hidden', opacity: at(t, 16.4, 16.52) * (1 - at(t, 20.3, 20.46)) }); css(glass.querySelector('.dot'), { visibility: 'hidden' });
  const time = glass.querySelector('.time'); time.style.opacity = at(open, .12, .3); time.textContent = `0:0${Math.floor(clamp(s, 0, 3.5))}`; [...glass.querySelectorAll('.wave i')].forEach((b, i) => { b.style.height = 2.5 + 19.5 * voice(Math.min(s, 3.5) - (14 - i) * .085) + 'px'; });
  css(glass.querySelector('.stop'), { transform: `scale(${1 - .3 * Math.exp(-(((t - 20.03) / .07) ** 2))})` });
}

function mouseScene(t) {
  const on = t > 17.1 && t < 20.7, e = $('#mouse'); e.style.display = on ? 'block' : 'none'; if (!on) return; const st = box($('#rec .stop')), a = io(at(t, 17.15, 17.9)), b = io(at(t, 19.1, 19.86)), away = io(at(t, 20.12, 20.6));
  const x = mix(mix(2000, 1180, a), st.cx - 8, b) + 300 * away, y = mix(mix(760, 432, a), st.cy - 6, b) - 70 * Math.sin(Math.PI * a) - 60 * Math.sin(Math.PI * b) + 160 * away, p = 1 - .14 * (Math.exp(-(((t - 18.02) / .07) ** 2)) + Math.exp(-(((t - 20.02) / .07) ** 2))); css(e, { transform: `translate(${x}px,${y}px) scale(${p})`, transformOrigin: '8px 8px', opacity: 1 - at(t, 20.2, 20.45) });
}

function endScene(t) {
  const up = io(at(t, 22.95, 23.7)), away = io(at(t, 25.1, 26.1)), a = $('#app'); a.style.display = t > 22 ? 'block' : 'none'; pop(a, t, 22, 170, mix(813, 247, up) - 460 * away); a.style.opacity = at(t, 22, 22.08) * (1 - at(t, 25.25, 25.65)); const s = size.app; hole(a, s.w - R * CORNER, s.h - R * CORNER, gap(t, 22.21, 23.48));
  const l = $('#link'), L = size.link, x0 = 1751 - L.w, on = t > 23.2; l.style.display = on ? 'flex' : 'none'; if (!on) return;
  const u = spring(t - 23.2, 1.9, .7), k = mix(.7, 1, u) * mix(1, Math.min(1.24, 1700 / L.w), away) * (1 + .012 * at(t, 26, END)), cx = mix(x0 + L.w / 2, 960, away), cy = mix(390 + L.h / 2, 540, away) + 643 + lift(Math.min(t, 24)); css(l, { transformOrigin: '50% 50%', opacity: at(t, 23.2, 23.26), transform: `translate(${cx - L.w / 2}px,${cy - L.h / 2}px) scale(${k})` });
  const d = io(at(t, 23.4, 24)); css($('#link .line'), { strokeDasharray: `${d} 2`, opacity: d ? 1 : 0 }); css($('#link .sign'), { transform: `scale(${1 - knock(t, 24, .07, 3, 8)})` });
}

const film = window.film = {
  fps: FPS, end: END,
  // where things move fast the shutter shows: this many moments go into one frame
  fast: [[1.6, 2.45], [2.65, 3.85], [4.02, 4.4], [4.7, 7.2], [7.7, 9.05], [9.7, 11.3], [11.5, 13.6], [14.36, 14.9], [15.7, 16.9], [17.2, 17.9], [18.66, 18.9], [19.1, 19.9], [20.04, 21.2], [21.88, 22.4], [22.95, 24.1], [25.15, 26.05]],
  shutter: t => film.fast.some(([a, b]) => t >= a && t <= b) ? 10 : 1,
  ready: Promise.all(['600 100px "Segoe UI Variable Display"', '600 13px "Segoe UI Variable Text"', '400 15.5px "Segoe UI Variable Text"'].map(f => document.fonts.load(f))).then(() => document.fonts.ready).then(measure),
  seek(t) { const v = view(t); askScene(t); worldScene(t, v); countScene(t, v); chatScene(t, v); pageScene(t); recScene(t); endScene(t); mouseScene(t); dot(t, v); },
};
// open the page in a browser: it plays; ?t=8.5 stops at a moment
if (!navigator.webdriver) film.ready.then(() => { const q = new URLSearchParams(location.search).get('t'), t0 = performance.now(), f = () => { film.seek(((performance.now() - t0) / 1000) % (END + .5)); requestAnimationFrame(f); }; q ? film.seek(+q) : f(); });
