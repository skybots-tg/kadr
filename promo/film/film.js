const q = new URLSearchParams(location.search), ru = q.get('lang') === 'ru', L = (en, r) => ru ? r : en;
const FPS = 60, $ = id => document.getElementById(id);
for (const e of document.querySelectorAll('[data-t]')) e.textContent = e.dataset.t.split('|')[ru ? 1 : 0];

// ---------------------------------------------------------------- motion
const clamp = (x, a = 0, b = 1) => Math.min(b, Math.max(a, x)), part = (t, a, b) => clamp((t - a) / (b - a));
function curve(x1, y1, x2, y2) { // as cubic-bezier() in CSS
  const f = (a, b, s) => 3 * a * s * (1 - s) ** 2 + 3 * b * s * s * (1 - s) + s ** 3;
  return x => { if (x <= 0 || x >= 1) return clamp(x); let lo = 0, hi = 1; for (let i = 0; i < 30; i++) { const m = (lo + hi) / 2; f(x1, x2, m) < x ? lo = m : hi = m; } return f(y1, y2, lo); };
}
const settle = curve(.16, 1, .3, 1), move = curve(.66, 0, .12, 1), hand = curve(.45, .05, .2, 1), leave = curve(.5, 0, .9, .4), soft = curve(.4, 0, .3, 1);
const mix = (a, b, k) => Array.isArray(a) ? a.map((v, i) => v + (b[i] - v) * k) : a + (b - a) * k, r2 = x => Math.round(x * 100) / 100;

// ---------------------------------------------------------------- when everything happens
// The music has 120 beats a minute, so a beat is half a second and exactly 30 frames. The cuts stand on it.
const T = {
  key: 2, press: 3.915, back: 4.25, stop: 4.5,                        // the lake, the key, the lake again: it stops
  words2: 4.65, words2out: 6.10, down: 6.5, up: 7.5, bar: 7.55,        // choosing a part of it
  lift: 8, lifted: 9.3, a0: 9.5, a1: 10, b0: 10.25, b1: 10.75,         // the part comes out, an arrow on it
  bank: 12, h0: 13, h1: 13.75, k1: 14.5, k2: 15.25,                    // hiding a number
  desk: 16, over: 16.45, click: 17,                                    // one window
  rec: 20, go: 21.5,                                                   // and a film
  end: 25.1, name: 26.25, stop2: 30 };
const LAKE = { dusk: 1, seed: 66.47, sun: [-10, 3], fog: 1, cam: [3, 2.6, 8], look: [-6, 5], fov: .40 };
const S = [330, 330, 760, 430], A = [936, 694], B = [652, 576], MID = [772, 678];
const CARD = [500, 236, 600, 378], C = [450, 190, 700, 470], HIDE = [[530, 442], [1012, 512]];
const W = [410, 200, 780, 530], WINDOWS = [[210, 90, 520, 470], [930, 350, 560, 480], W], FULL = [90, 60, 1420, 700];
const F0 = 4.0; // the moment of the lake that stays

function speech(id, words, t, a, b) {
  const e = $(id); if (!e.dataset.on) { e.innerHTML = words.split('\n').map(l => `<div>${l.split(' ').map(w => `<span>${w}</span>`).join('')}</div>`).join(''); e.dataset.on = 1; }
  e.style.display = t > a && t < b ? 'block' : 'none';
  [...e.querySelectorAll('span')].forEach((s, i) => { const k = settle(part(t, a + i * .10, a + i * .10 + 1.15)), o = soft(part(t, a + i * .10, a + i * .10 + .55)), g = leave(part(t, b - .32, b));
    s.style.opacity = o * (1 - g); s.style.transform = `translateY(${(1 - k) * 46 - g * 14}px)`; const f = (1 - o) * 14 + g * 8; s.style.filter = f > .05 ? `blur(${f}px)` : ''; });
}
// the world is 1600 × 900; a view says which point of it is in the middle of the picture, how big and how turned it is
function view(el, v) { const [x, y, z, rx, ry, rz] = v; el.style.transform = `translate3d(960px, 540px, 0) rotateX(${rx}deg) rotateY(${ry}deg) rotateZ(${rz}deg) scale(${z}) translate(${-x}px, ${-y}px)`; }

// ---------------------------------------------------------------- what the program draws
const jobs = { lake: { screen: 'art/lake.png', scale: 2.4, moments: [] }, bank: { screen: 'art/bank.png', scale: 3, moments: [] }, desk: { screen: 'art/desk.png', scale: 3, windows: WINDOWS, titles: [L('Notes', 'Заметки'), L('Calendar', 'Календарь'), L('Weather', 'Погода')], moments: [] } };
const known = new Map(); let places = {}, dir = null;
function layer(job, m) { const k = job + JSON.stringify(m); if (!known.has(k)) { const f = `${job}${String(known.size).padStart(4, '0')}.png`; known.set(k, f); jobs[job].moments.push({ file: f, ...m }); } return known.get(k); }
const px = (p, s) => p.map(v => Math.round(v * s) / s);

const imgs = new Map();
// puts a drawn layer into its place, dz above the picture
function put(world, name, file, dz = 0, o = 1, shift = [0, 0]) {
  let e = imgs.get(world + name); if (!e) { e = new Image(); imgs.set(world + name, e); $(world).append(e); e.style.position = 'absolute'; }
  if (!file || o <= 0 || !places[file]) { e.style.display = 'none'; return; }
  const [x, y, w, h] = places[file]; e.style.display = 'block';
  if (e.dataset.f !== file) { e.dataset.f = file; e.src = `${dir}/${file}`; waits.push(e.decode()); }
  e.style.width = w + 'px'; e.style.height = h + 'px'; e.style.opacity = o; e.style.transform = `translate3d(${x + shift[0]}px, ${y + shift[1]}px, ${dz}px)`;
}
function pointer(world, kind, p, dz = 0, o = 1, size = 1) {
  let e = imgs.get(world + kind); if (!e) { const d = document.createElement('div'); d.innerHTML = kind === 'cross'
    ? '<svg class="cross" viewBox="0 0 25 25"><g fill="none"><path d="M12.5 1.5v8M12.5 15.5v8M1.500 12.500h8M15.500 12.500h8" stroke="rgba(255,255,255,.9)" stroke-width="3"/><path d="M12.500 1.500v8M12.500 15.500v8M1.500 12.500h8M15.500 12.500h8" stroke="#141414" stroke-width="1"/></g></svg>'
    : '<svg class="arrow" viewBox="0 0 20 28"><path d="M1.200 1.200v20.300l4.700-4.500 3.300 7.600 3.500-1.500-3.300-7.500h6.600z" fill="#fff" stroke="#111" stroke-width="1.300" stroke-linejoin="round"/></svg>'; e = d.firstChild; e.style.position = 'absolute'; e.style.transformOrigin = '0 0'; imgs.set(world + kind, e); $(world).append(e); }
  e.style.display = p && o > 0 ? 'block' : 'none'; if (!p) return; const c = kind === 'cross' ? 12.5 : 1.2;
  e.style.opacity = o; e.style.transform = `translate3d(${p[0]}px, ${p[1]}px, ${dz}px) scale(${size}) translate(${-c}px, ${-c}px)`;
}
let waits = [], dryRun = false;

// ---------------------------------------------------------------- scenes
const S0 = [S[0], S[1]], E = [S[0] + S[2], S[1] + S[3]];
let drawn = null; const paint = Lake.make($('water'), LAKE);
function lakeTime(t) { // the water runs, stops with the key, and runs again once it is being filmed
  if (t < T.stop) return F0 - .05 - (T.stop - t) * 1.5; if (t < T.stop + .30) return F0 - .05 + .05 * settle(part(t, T.stop, T.stop + .30));
  if (t < T.go) return F0; const u = t - T.go; return F0 + (u < .7 ? u * u / 1.4 : u - .35) * 1.5; }

const lakeViews = [[0, [800, 450, 1.2, 0, 0, 0]], [T.back, [800, 450, 1.235, 0, 0, 0]], [T.lift, [770, 475, 1.31, 0, 0, 0]], [T.lifted, [482, 584, 1.35, 8, -20, 2.4]], [T.bank, [484, 582, 1.42, 5, -12, 1.3]]];
function lakeView(t) {
  if (t >= T.rec) return mix(mix([842, 640, 2.20, 5, -9, 1.0], [872, 655, 2.42, 3, -4, .4], soft(part(t, T.rec, T.go + .1))), [800, 450, 1.2, 0, 0, 0], move(part(t, T.go + .06, T.go + 1.9))); // close to the button, then away from it
  if (t < T.back) return mix(lakeViews[0][1], [800, 450, 1.225, 0, 0, 0], part(t, 0, T.key));
  if (t < T.lift) return mix(lakeViews[1][1], lakeViews[2][1], part(t, T.back, T.lift) ** 1.6);
  if (t < T.lifted) return mix(lakeViews[2][1], lakeViews[3][1], move(part(t, T.lift, T.lifted)));
  return mix(lakeViews[3][1], lakeViews[4][1], soft(part(t, T.lifted - .02, T.bank + .4)));
}
const tick = t => Math.floor(t * FPS + 1e-3) / FPS;
function lakeScene(t) {
  const cam = t; t = tick(t);
  const on = t < T.key || t >= T.back && t < T.bank || t >= T.rec && t < T.end + .9; $('lake').style.display = on ? 'block' : 'none'; if (!on) return;
  const w = lakeTime(t); if (drawn !== w && !dryRun) { paint(w); drawn = w; }
  view($('lakeIn'), lakeView(cam));
  const film = t >= T.rec, z = film ? 0 : move(part(cam, T.lift, T.lifted)), gone = film ? 0 : soft(part(t, T.lift, T.lift + .75));

  // everything but the chosen part goes dark, then goes away
  const c = px(film ? [0, 0] : t < T.down ? mix([1240, 640], S0, move(part(t, T.words2out - .1, T.down - .06))) : mix(S0, E, hand(part(t, T.down, T.up - .04))), 2.4);
  const hole = film ? FULL : t < T.down ? null : t < T.up ? [S[0], S[1], Math.max(.5, c[0] - S[0]), Math.max(.5, c[1] - S[1])] : S;
  $('veilPath').setAttribute('d', 'M-900-900h3400v2700h-3400z' + (hole ? `M${hole[0]} ${hole[1]}v${hole[3]}h${hole[2]}v${-hole[3]}z` : ''));
  const deep = t < T.words2out ? .22 * soft(part(t, T.words2 - .15, T.words2 + .5)) * (1 - soft(part(t, T.words2out - .3, T.words2out + .1))) : 0; // words need a calmer ground
  $('veil').style.opacity = film ? .36 * (1 - soft(part(t, T.go + .05, T.go + .6))) : t < T.back ? 0 : Math.max(.36 * soft(part(t, T.stop, T.stop + .14)) + deep, gone);
  $('veil').style.transform = 'translateZ(.2px)';
  const p = $('piece'); p.style.display = !film && t >= T.lift ? 'block' : 'none'; p.style.left = S[0] + 'px'; p.style.top = S[1] + 'px'; p.style.width = S[2] + 'px'; p.style.height = S[3] + 'px'; p.style.transform = 'translateZ(.4px)';
  p.style.boxShadow = `0 0 ${140 * z}px rgba(70,100,150,${.16 * z})`;

  const sel = hole && !film && t < T.up ? hole.map(r2) : S, still = t >= T.up;
  put('lakeIn', 'frame', film ? null : t < T.down ? null : layer('lake', { phase: still ? 'edit' : 'select', layers: still ? ['frame', 'size'] : ['frame', 'size'], sel, cursor: c, zoom: still ? 1.6 : 1 }), z * 8 + .6, 1 - .0 * z);
  put('lakeIn', 'loupe', film || t < T.words2out || t >= T.up ? null : layer('lake', { phase: 'select', layers: ['loupe'], sel, cursor: c, zoom: 1.2 }), .8, soft(part(t, T.words2out, T.words2out + .2)));
  const up = soft(part(t, T.bar, T.bar + .16)), rise = 8 * (1 - settle(part(t, T.bar, T.bar + .4)));
  const armed = t >= T.lift + .55;
  put('lakeIn', 'bar', film || t < T.bar ? null : layer('lake', { phase: 'edit', layers: ['bar'], sel: S, tool: armed ? 'Arrow' : 'None', zoom: 1.6 }), z * 74 + 1, up, [0, rise + z * 6]);
  put('lakeIn', 'options', film || !armed ? null : layer('lake', { phase: 'edit', layers: ['options'], sel: S, tool: 'Arrow', zoom: 1.6 }), z * 100 + 1, soft(part(t, T.lift + .55, T.lift + .8)), [0, z * 8]);

  let at = c, arrow = null;
  if (!film && t >= T.up) { at = t < T.a0 ? mix(E, A, move(part(t, T.up + .2, T.a0 - .05))) : t < T.b0 - .02 ? mix(A, B, hand(part(t, T.a0, T.a1))) : at;
    const chord = mix(A, B, .5); if (t > T.a1 + .02) at = t < T.b0 ? mix(B, chord, soft(part(t, T.a1 + .02, T.b0 - .02))) : mix(chord, MID, hand(part(t, T.b0, T.b1)));
    if (t > T.b1 + .1) at = mix(MID, [1010, 720], soft(part(t, T.b1 + .1, T.b1 + 1.1)));
    at = px(at, 2.4); if (t > T.a0 + .06) { arrow = [...A, ...(t < T.a1 ? at : B)]; if (t >= T.b0) arrow.push(...(t < T.b1 ? at : MID)); } }
  put('lakeIn', 'marks', arrow ? layer('lake', { phase: 'edit', layers: ['marks'], sel: S, tool: 'Arrow', arrow, picked: t < T.b1 + .12, clip: S, zoom: 1.7 }) : null, z * 26 + .7);
  pointer('lakeIn', 'cross', !film && t >= T.words2out && t < T.bank ? at : null, z * 27 + .9, soft(part(t, T.words2out, T.words2out + .2)) * (1 - soft(part(t, T.b1 + .16, T.b1 + .42))));

  // the film
  const out = soft(part(t, T.end - .25, T.end + .15));
  put('lakeIn', 'recframe', film && t < T.go ? layer('lake', { phase: 'record', layers: ['frame', 'size'], sel: FULL, zoom: 1 }) : null, .5);
  put('lakeIn', 'recbar', film && t < T.go + .25 ? layer('lake', { phase: 'record', layers: ['bar'], sel: FULL, zoom: 1.6 }) : null, 1, soft(part(t, T.rec + .25, T.rec + .5)) * (1 - soft(part(t, T.go, T.go + .16))), [0, 14 * (1 - settle(part(t, T.rec + .25, T.rec + .9)))]);
  const run = film && t >= T.go + .14 ? `clock${Math.floor(t - T.go)}.png` : null;
  put('lakeIn', 'clock', run, 1, soft(part(t, T.go + .14, T.go + .36)) * (1 - out), [800 - (places[run]?.[2] ?? 0) / 2, 787]);
  const btn = [982, 799] /* Record, not the countdown beside it */; let q = null;
  if (film) q = mix([1090, 880], btn, move(part(t, T.rec + .25, T.go - .22))); if (t > T.go + .25) q = mix(btn, [1180, 1010], move(part(t, T.go + .3, T.go + 1.4)));
  pointer('lakeIn', 'arrow', film ? q : null, 2, 1, 1.15 * (t > T.go - .07 && t < T.go + .08 ? .9 : 1));

  speech('say2', L('Everything stops.', 'И всё замирает.'), t, T.words2, T.words2out);
  speech('say3', L('Make\nyour point.', 'Покажите\nглавное.'), t, T.lifted - .35, T.bank + 1);
  speech('say6', L('Or let it move.', 'Или снимите видео.'), t, T.go + .95, T.end + .05);
  const dark = soft(part(t, T.end - .1, T.end + .75)); $('lake').style.opacity = 1; $('water').style.opacity = film ? 1 - dark : 1 - gone; // under the black: its edge would shine through
}

function keyScene(t) {
  const on = t >= T.key && t < T.back; $('key').style.display = on ? 'block' : 'none'; if (!on || dryRun) return;
  const f = Math.min(KEYS - 1, Math.round((t - T.key) * FPS)), e = $('keyImg'), s = `art/key/${String(f).padStart(4, '0')}.jpg`; if (e.dataset.f !== s) { e.dataset.f = s; e.src = s; waits.push(e.decode()); }
  speech('say1', L('One key.', 'Одна клавиша.'), t, T.key + .28, T.back + 9);
}
const KEYS = Math.round((T.back - T.key) * FPS);
// the light comes up, the lens finds the key, the key goes down
window.keyShot = f => { const t = f / FPS, u = t / (T.back - T.key), at = x => { const s = T.press - T.key; return part(x, s, s + .085) ** 1.6 * (1 - .16 * soft(part(x, s + .085, s + .2))); };
  return { spp: 1440, seed: f + 1, cam: mix([2.5, 3.0, 7.0], [1.75, 2.62, 6.15], u), at: mix([-1.55, .45, 0], [-1.28, .45, 0], u), fov: .36, aperture: .27, glow: .10, shift: [mix(1.5, 5.2, u), 0], light: .12 + .88 * soft(part(t, 0, .7)), rack: -2.6 * (1 - soft(part(t, .15, 1.0))), press: [at(t - .5 / FPS), at(t + .3 / FPS)] }; };

function bankScene(t) {
  const cam = t; t = tick(t);
  const on = t >= T.bank && t < T.desk; $('bank').style.display = on ? 'block' : 'none'; if (!on) return;
  const u = cam - T.bank, k = settle(part(u, 0, 1.7)); view($('bankIn'), mix(mix([640, 440, 1.20, 28, -34, 8], [552, 486, 1.44, 8, -19, 2.4], k), [554, 486, 1.51, 5, -11, 1.2], part(cam, T.bank, T.desk)));
  for (const [id, z] of [['card', 0], ['cardShade', -1], ['sheen', 2.5]]) $(id).style.transform = `translate3d(${CARD[0]}px, ${CARD[1]}px, ${z}px)`;
  $('sheenIn').style.transform = `translateX(${mix(-430, 420, part(u, .1, 3.6))}px)`;
  const z = 1, inn = soft(part(u, .35, .7)), kind = t < T.k1 ? 0 : t < T.k2 ? 1 : 2, c = px(t < T.h0 ? mix([1130, 640], HIDE[0], move(part(t, T.bank + .1, T.h0 - .04))) : t < T.h1 ? mix(HIDE[0], HIDE[1], hand(part(t, T.h0, T.h1))) : HIDE[1], 3);
  put('bankIn', 'frame', layer('bank', { phase: 'edit', layers: ['frame', 'size'], sel: C, zoom: 1.3 }), 6, inn);
  put('bankIn', 'bar', layer('bank', { phase: 'edit', layers: ['bar'], sel: C, tool: 'Blur', zoom: 1.3 }), 60, inn, [0, 26 * (1 - settle(part(u, .35, 1.2)))]);
  put('bankIn', 'options', layer('bank', { phase: 'edit', layers: ['options'], sel: C, tool: 'Blur', blurKind: kind, zoom: 1.3 }), 84, soft(part(u, .5, .85)), [0, 34 * (1 - settle(part(u, .5, 1.35)))]);
  const drag = t > T.h0 + .05; put('bankIn', 'marks', drag ? layer('bank', { phase: 'edit', layers: ['marks'], sel: C, tool: 'Blur', blurKind: kind, blur: [...HIDE[0], ...(t < T.h1 ? c : HIDE[1])], picked: t < T.h1 + .25, clip: [500, 420, 540, 120], zoom: 1.3 }) : null, 1.5);
  pointer('bankIn', 'cross', c, 14, inn * (1 - soft(part(t, T.h1 + .15, T.h1 + .4))));
  speech('say4', L('Keep\nyour secrets.', 'Скройте\nлишнее.'), t, T.bank + .15, T.desk + 9);
}

function deskScene(t) {
  const on = t >= T.desk && t < T.rec; $('desk').style.display = on ? 'block' : 'none'; if (!on) return;
  const u = t - T.desk, f = move(part(t, T.click, T.click + 1.25)), drift = part(t, T.click, T.rec);
  const v0 = mix([800, 470, 1.24, 12, -10, 2], [800, 466, 1.30, 7, -5, 1], settle(part(u, 0, 2.4)));
  view($('deskIn'), mix(v0, mix([536, 470, 1.24, 9, -27, 3.2], [540, 468, 1.28, 5, -14, 1.6], drift), f));
  [['notes', -90], ['cal', -45]].forEach(([id, z], i) => { const e = $(id), [x, y] = WINDOWS[i]; e.style.transform = `translate3d(${x - f * (i ? -260 : 260)}px, ${y + f * 60}px, ${z - f * 700}px)`; e.style.opacity = 1 - soft(part(t, T.click + .05, T.click + .75)); e.style.filter = f > .001 ? `blur(${f * 16}px)` : ''; });
  $('weather').style.transform = `translate3d(${W[0]}px, ${W[1]}px, ${f * 60}px)`; const cut = $('cut'), on2 = t >= T.click;
  $('weather').style.visibility = on2 ? 'hidden' : 'visible'; $('weather').style.boxShadow = '0 0 0 1px rgba(0,0,0,.10), 0 28px 70px rgba(30,36,50,.24)';
  if (dir) { const w = cut.naturalWidth / 3, h = cut.naturalHeight / 3, m = places.window; cut.style.display = on2 ? 'block' : 'none'; cut.style.width = w + 'px'; cut.style.height = h + 'px'; cut.style.transform = `translate3d(${W[0] - (m?.[0] ?? 0)}px, ${W[1] - (m?.[1] ?? 0)}px, ${f * 60}px)`; }
  const over = soft(part(t, T.over + .22, T.over + .34)) * (1 - soft(part(t, T.click, T.click + .12)));
  put('deskIn', 'hover', layer('desk', { phase: 'window', window: 2, layers: ['window'], zoom: 1 }), 3, over);
  put('deskIn', 'title', layer('desk', { phase: 'window', window: 2, layers: ['title'], zoom: 1.2 }), 40, over);
  pointer('deskIn', 'arrow', mix([1330, 300], [905, 560], move(part(t, T.desk - .1, T.click - .25))), 44, 1 - soft(part(t, T.click + .15, T.click + .4)), 1.2 * (Math.abs(t - T.click) < .07 ? .9 : 1));
  speech('say5', L('Lift\nany window.', 'Окно\nцеликом.'), t, T.click + .35, T.rec + 9);
}

// the corners of the frame that was being filmed close in and join, and the red dot of the recording takes the last corner: the sign of the program (Assets/make_icon.py, 256 units wide)
const TILE = (() => { // straight sides, corners that begin gently
  const r = 116, q = r * .62, n = 2 / 2.6, p = []; for (const [sx, sy, back] of [[1, 1, 0], [-1, 1, 1], [-1, -1, 0], [1, -1, 1]]) { const c = Array.from({ length: 29 }, (_, i) => { const a = Math.PI / 2 * i / 28; return [sx * (r - q + q * Math.max(0, Math.cos(a)) ** n), sy * (r - q + q * Math.sin(a) ** n)]; }); p.push(...(back ? c.reverse() : c)); }
  return 'M' + p.map(v => v.map(x => x.toFixed(2)).join(' ')).join('L') + 'Z';
})();
function endScene(t) {
  const on = t >= T.end - .25; $('end').style.display = on ? 'block' : 'none'; if (!on) return; $('end').style.background = 'none';
  const u = 236 / 256, cx = 960, cy = 402, hit = T.end + .9 /* the last beat */, k = move(part(t, T.end - .1, hit + .1)), j = move(part(t, T.end - .05, hit + .06));
  const half = mix([FULL[2] * .6, FULL[3] * .6], [53 * u, 53 * u], k), c0 = mix([960, 540 + (FULL[1] + FULL[3] / 2 - 450) * 1.2], [cx - 3 * u, cy - 3 * u], k), w = mix(5, 18 * u, k), rr = mix(1, 9 * u, k), join = soft(part(k, .55, 1));
  $('corners').setAttribute('stroke-width', w); $('corners').style.opacity = soft(part(t, T.end - .25, T.end + .05));
  [[-1, -1], [1, -1], [-1, 1], [1, 1]].forEach(([x, y], i) => { const X = c0[0] + x * half[0], Y = c0[1] + y * half[1], ax = mix(Math.min(70, half[0] * .7), half[0] + 1, join), ay = mix(Math.min(70, half[1] * .7), half[1] + 1, join); $('corners').children[i].setAttribute('d', `M${X} ${Y - y * ay}V${Y - y * rr}A${rr} ${rr} 0 0 ${x * y > 0 ? 1 : 0} ${X - x * rr} ${Y}H${X - x * ax}`); });
  if (join > .999) [...$('corners').children].forEach((e, i) => { const [x0, y0, x1, y1] = [c0[0] - half[0], c0[1] - half[1], c0[0] + half[0], c0[1] + half[1]], bend = `A${rr} ${rr} 0 0 1 `; e.setAttribute('d', i ? '' : `M${x0 + rr} ${y0}H${x1 - rr}${bend}${x1} ${y0 + rr}V${y1 - rr}${bend}${x1 - rr} ${y1}H${x0 + rr}${bend}${x0} ${y1 - rr}V${y0 + rr}${bend}${x0 + rr} ${y0}Z`); }); /* joined: one line, no seams */
  const d = $('dot'), from = [849, 991] /* the red dot of the recording bar */, p = mix(from, [cx + 50 * u, cy + 50 * u], j), r = mix(6, 15 * u, j) * (1 + .3 * Math.sin(Math.PI * part(t, hit - .04, hit + .32))); d.setAttribute('cx', p[0]); d.setAttribute('cy', p[1]); d.setAttribute('r', r); d.setAttribute('fill', '#ff3b30'); d.style.opacity = soft(part(t, T.end - .2, T.end));
  const hole = $('hole'); hole.setAttribute('cx', p[0]); hole.setAttribute('cy', p[1]); hole.setAttribute('r', r + 9 * u * j);
  const g = settle(part(t, hit - .12, hit + .8)), z = u * mix(.86, 1, g), tile = $('tile'); tile.setAttribute('d', TILE); tile.setAttribute('transform', `translate(${cx} ${cy}) scale(${z})`); tile.style.opacity = soft(part(t, hit - .12, hit + .3));
  [['name', 0], [$('name').nextElementSibling, .16], ['free', .42]].forEach(([e, lag]) => { e = typeof e === 'string' ? $(e) : e; const a = T.name + lag, y = settle(part(t, a, a + 1.2)), o = soft(part(t, a, a + .7)); e.style.opacity = o; e.style.transform = `translateY(${(1 - y) * 30}px)`; e.style.filter = o < .99 ? `blur(${(1 - o) * 10}px)` : ''; });
}

$('hours').innerHTML = [[L('Now', 'Сейчас'), 0, 14], ['11', 0, 14], ['12', 1, 15], ['13', 1, 17], ['14', 2, 18], ['15', 2, 19], ['16', 2, 19], ['17', 1, 18]].map(([h, i, d]) => `<span>${h}<svg viewBox="0 0 27 27" fill="none" stroke="#fff" stroke-width="1.700" stroke-linecap="round">${['<path d="M4 9h15M7 13.500h16M4 18h13"/>', '<path d="M8 20a4.300 4.300 0 0 1 .3-8.600 5.600 5.600 0 0 1 10.700 1.300A3.700 3.700 0 0 1 19 20z"/><path d="M17 6.500a3.600 3.600 0 0 1 4.300 5"/>', '<circle cx="13.500" cy="13.500" r="4.600"/><path d="M13.500 3.200v2.300M13.500 21.500v2.300M3.200 13.500h2.300M21.500 13.500h2.300M6.200 6.200l1.600 1.600M19.200 19.200l1.600 1.600M6.200 20.800l1.600-1.600M19.200 7.800l1.600-1.600"/>'][i]}</svg><b>${d}°</b></span>`).join('');
$('days').innerHTML = L('Mo Tu We Th Fr Sa Su', 'пн вт ср чт пт сб вс').split(' ').map(d => `<span class="h">${d}</span>`).join('') + Array.from({ length: 30 }, (_, i) => `<span class="${i === 11 ? 't' : i % 7 > 4 ? 'w' : ''}">${i + 1}</span>`).join('');

window.film = {
  T, fps: FPS, end: T.stop2, keys: KEYS, lakeStill: F0, LAKE, piece: S, windows: WINDOWS, card: CARD,
  // where things move fast the shutter shows: this many moments go into one frame
  shutter: t => [[T.lift + .1, T.lifted - .15, 10], [T.bank, T.bank + .7, 8], [T.desk, T.desk + .4, 8], [T.click, T.click + 1.1, 10], [T.go + .3, T.go + 1.7, 8], [T.end - .1, T.end + 1, 14]].find(([a, b]) => t >= a && t <= b)?.[2] ?? 1,
  jobs(from = 0, to = T.stop2) { for (let f = Math.round(from * FPS); f < to * FPS; f++) this.seek(f / FPS, true); return { ...jobs, clocks: [0, 1, 2, 3].map(s => ({ file: `clock${s}.png`, seconds: s, mic: [.3, .55, .4, .6][s], zoom: 3 })) }; },
  async load(d) { this.jobs(); dir = d; places = await (await fetch(d + '/places.json')).json(); $('cut').src = d + '/window.png'; await document.fonts.ready; await Promise.all([...document.images].filter(i => i.getAttribute('src')).map(i => i.decode())); },
  async seek(t, dry) { waits = []; dryRun = !!dry; lakeScene(t); keyScene(t); bankScene(t); deskScene(t); endScene(t); if (!dry) await Promise.all(waits.map(w => w.catch(() => {}))); },
};
// one of the windows, or the card on its page, alone: for the pictures the program works on
if (q.get('only')) { const id = q.get('only'), e = $(id); document.body.style.background = id === 'card' ? '#f5f5f7' : 'none'; document.querySelectorAll('.scene').forEach(s => s.remove()); document.body.append(e); e.style.position = 'absolute'; e.style.left = q.get('x') + 'px'; e.style.top = q.get('y') + 'px'; }
