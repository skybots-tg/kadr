// The new face of the program and the screens it is shown on. Icons on a 24 grid, one weight; the same as in UI/Icons.cs.
const I = {
  arrow: 'M6 18 17.6 6.4M8.8 6H18v9.2', rect: 'M7.5 4.8h9a2.7 2.7 0 0 1 2.7 2.7v9a2.7 2.7 0 0 1-2.7 2.7h-9a2.7 2.7 0 0 1-2.7-2.7v-9a2.7 2.7 0 0 1 2.7-2.7Z', oval: 'M12 4.4a7.6 7.6 0 1 1 0 15.2 7.6 7.6 0 0 1 0-15.2Z',
  pen: 'M4.6 19.4l1-4.1L15.9 5a2.2 2.2 0 0 1 3.1 3.1L8.7 18.4l-4.1 1ZM14 6.9 17.1 10', marker: 'M9.2 13.8 5 18v1.6h5.4l1.8-1.8M20 11.6l-4.4 4.4a2 2 0 0 1-2.8 0l-4.8-4.8a2 2 0 0 1 0-2.8L12.4 4',
  text: 'M5.6 7.8V5.4h12.8v2.4M12 5.4v13.2M9.4 18.6h5.2', num: 'M12 4.4a7.6 7.6 0 1 1 0 15.2 7.6 7.6 0 0 1 0-15.2ZM10.3 10.1 12.4 8.7v6.6', drop: 'M12 3.8s-6.2 6-6.2 10.4a6.2 6.2 0 0 0 12.4 0C18.2 9.8 12 3.8 12 3.8Z', undo: 'M8.6 13.6 4.4 9.4l4.2-4.2M4.4 9.4h9.4a5 5 0 0 1 0 10h-3',
  pin: 'M12 16v4.6M8.8 4h6.4M9.7 4v5.6c0 1.3-3.3 2.2-3.3 5.2V16h11.2v-1.2c0-3-3.3-3.9-3.3-5.2V4', video: 'M5.6 6.8h7.6a2.6 2.6 0 0 1 2.6 2.6v5.2a2.6 2.6 0 0 1-2.6 2.6H5.6A2.6 2.6 0 0 1 3 14.6V9.4a2.6 2.6 0 0 1 2.6-2.6ZM15.8 11l5.2-3v8l-5.2-3',
  save: 'M12 4v11M7.4 10.6 12 15.2l4.6-4.6M4.6 19.6h14.8', copy: 'M10.8 8.6h6.4a2.2 2.2 0 0 1 2.2 2.2v6.4a2.2 2.2 0 0 1-2.2 2.2h-6.4a2.2 2.2 0 0 1-2.2-2.2v-6.4a2.2 2.2 0 0 1 2.2-2.2ZM5.8 15.3a2.2 2.2 0 0 1-1.2-1.9V6.8a2.2 2.2 0 0 1 2.2-2.2h6.6c.8 0 1.5.5 1.9 1.2',
  close: 'M6.8 6.8l10.4 10.4M17.2 6.8 6.8 17.2', mic: 'M12 3.8a2.9 2.9 0 0 1 2.9 2.9v4.8a2.9 2.9 0 0 1-5.8 0V6.7A2.9 2.9 0 0 1 12 3.8ZM5.8 11.4a6.2 6.2 0 0 0 12.4 0M12 17.6v2.8',
  pause: 'M8.8 6.4v11.2M15.2 6.4v11.2', trash: 'M5 7.2h14M9.4 7V5.2c0-.6.5-1.1 1.1-1.1h3c.6 0 1.1.5 1.1 1.1V7M6.8 7.4l.7 10.5a2 2 0 0 0 2 1.9h5a2 2 0 0 0 2-1.9l.7-10.5', filter: 'M4.6 7h14.8M7.6 12h8.8M10.4 17h3.2', play: 'M8.4 5.6 18.4 12 8.4 18.4Z',
};
const icon = (n, s = 20, w = 1.6) => `<svg width="${s}" height="${s}" viewBox="0 0 24 24" fill="${n === 'play' ? 'currentColor' : 'none'}" stroke="currentColor" stroke-width="${w}" stroke-linecap="round" stroke-linejoin="round"><path d="${I[n]}"/></svg>`;
const b = n => `<div class="b" data-b="${n}"><i></i>${icon(n)}</div>`, TOOLS = ['arrow', 'rect', 'oval', 'pen', 'marker', 'text', 'num', 'drop'];

const LANG = new URLSearchParams(location.search).get('lang') === 'en' ? 'en' : 'ru', RU = LANG === 'ru';
const S = RU ? {
  ask: 'Где выгрузка заказов?', askSize: 146, thanks: 'Вижу, спасибо!', app: 'Чем ты это снимаешь?', name: 'Кадр', what: 'Скриншоты и запись экрана', free: 'Бесплатно для Windows', copy: 'Копировать', blur: 'Пиксели',
  orders: 'Заказы', out: 'Выгрузить', filter: 'Фильтры', head: ['Номер', 'Клиент', 'Телефон', 'Сумма', 'Статус'],
  rows: [['1048', 'Анна Вершинина', '+7 900 000-42-17', '12 400 ₽', 'Новый'], ['1047', 'Студия «Север»', '+7 900 000-18-05', '86 000 ₽', 'Оплачен'], ['1046', 'Игорь Лаптев', '+7 900 000-77-31', '4 950 ₽', 'Оплачен'], ['1045', 'Кофейня «Угол»', '+7 900 000-63-90', '31 200 ₽', 'Отправлен'], ['1044', 'Мария Гордеева', '+7 900 000-25-48', '9 870 ₽', 'Отправлен'], ['1043', 'Павел Руднев', '+7 900 000-09-62', '15 300 ₽', 'Получен'], ['1042', 'ООО «Маяк»', '+7 900 000-51-74', '142 000 ₽', 'Получен'], ['1041', 'Ольга Сомова', '+7 900 000-36-29', '7 600 ₽', 'Получен']],
  pay: 'Оплата заказа', item: 'Букет «Пионы», доставка сегодня', button: 'Оплатить 4 950 ₽', error: 'Не получилось. Ошибка 500',
} : {
  ask: 'Where’s the export?', askSize: 158, thanks: 'Found it, thanks!', app: 'What app is that?', name: 'Kadr', what: 'Screenshots and screen recording', free: 'Free for Windows', copy: 'Copy', blur: 'Pixelate',
  orders: 'Orders', out: 'Export', filter: 'Filters', head: ['Number', 'Customer', 'Phone', 'Amount', 'Status'],
  rows: [['1048', 'Anna Whitfield', '(555) 010-4217', '$124.00', 'New'], ['1047', 'North Studio', '(555) 010-1805', '$860.00', 'Paid'], ['1046', 'Ian Lambert', '(555) 010-7731', '$49.50', 'Paid'], ['1045', 'Corner Coffee', '(555) 010-6390', '$312.00', 'Shipped'], ['1044', 'Maria Gordon', '(555) 010-2548', '$98.70', 'Shipped'], ['1043', 'Paul Redner', '(555) 010-0962', '$153.00', 'Delivered'], ['1042', 'Beacon Ltd', '(555) 010-5174', '$1,420.00', 'Delivered'], ['1041', 'Olga Somers', '(555) 010-3629', '$76.00', 'Delivered']],
  pay: 'Checkout', item: 'Peony bouquet, delivery today', button: 'Pay $49.50', error: 'That didn’t work. Error 500',
};

const settings = { arrow: '<span class="dot"></span><span class="th"></span>', drop: `<span class="t">${S.blur}</span><span class="lv"></span>` };
const panel = () => `<div class="panel"><div class="glass">${TOOLS.map(t => `<div class="cell" data-cell="${t}">${b(t)}${settings[t] ? `<div class="slot"><div>${settings[t]}</div></div>` : ''}</div>`).join('')}</div><div class="glass">${b('undo')}${b('pin')}${b('video')}${b('save')}<div class="go">${icon('copy', 18, 1.7)}${S.copy}</div></div><div class="glass">${b('close')}</div></div>`;
const recorder = () => `<div class="glass rec"><span class="dot"></span><span class="time">0:00</span>${icon('mic', 18)}<span class="wave">${'<i></i>'.repeat(15)}</span><div class="b">${icon('pause', 20, 2.5)}</div><div class="b"><span class="stop"></span></div>${b('trash')}</div>`;
const table = () => `<div class="app"><header><h1>${S.orders}</h1><div class="btn out">${icon('save', 18)}${S.out}</div><div class="btn">${icon('filter', 18)}${S.filter}</div></header><div class="row h">${S.head.map((h, i) => `<span class="${i === 3 ? 's' : ''}">${h}</span>`).join('')}</div>${S.rows.map((o, i) => `<div class="row"><span>${o[0]}</span><span>${o[1]}</span><span class="p">${o[2]}</span><span class="s">${o[3]}</span><span class="st ${i ? '' : 'new'}">${o[4]}</span></div>`).join('')}</div>`;

// Kadr's arrow: thin at the start, thicker to the head
const arrow = (x0, y0, x1, y1, [mx, my], w) => {
  const N = 60, L = [], R = [], P = t => [(1 - t) ** 2 * x0 + 2 * t * (1 - t) * mx + t * t * x1, (1 - t) ** 2 * y0 + 2 * t * (1 - t) * my + t * t * y1], D = t => { const a = P(Math.max(0, t - .002)), c = P(Math.min(1, t + .002)), l = Math.hypot(c[0] - a[0], c[1] - a[1]) || 1; return [(c[0] - a[0]) / l, (c[1] - a[1]) / l]; };
  let cut = 1, q = P(1), l = 0; while (l < w * 2.7 && cut > .02) { const n = P(cut -= .004); l += Math.hypot(n[0] - q[0], n[1] - q[1]); q = n; }
  for (let i = 0; i <= N; i++) { const t = cut * i / N, p = P(t), d = D(t), h = w * (.22 + .28 * t / cut); L.push([p[0] - d[1] * h, p[1] + d[0] * h]); R.unshift([p[0] + d[1] * h, p[1] - d[0] * h]); }
  const e = P(1), d = D(.985), W = w * 1.62, H = w * 3.5, bx = e[0] - d[0] * H, by = e[1] - d[1] * H, z = v => v.toFixed(2);
  return `<circle cx="${z(x0)}" cy="${z(y0)}" r="${z(w * .22)}" fill="#ff3b30"/><path d="M${L.concat(R).map(p => p.map(z)).join('L')}Z" fill="#ff3b30"/><path d="M${e.map(z)}L${z(bx - d[1] * W)} ${z(by + d[0] * W)}L${z(e[0] - d[0] * H * .8)} ${z(e[1] - d[1] * H * .8)}L${z(bx + d[1] * W)} ${z(by - d[0] * W)}Z" fill="#ff3b30" stroke="#ff3b30" stroke-width="${z(w * .22)}" stroke-linejoin="round"/>`;
};

// what Kadr's mosaic does: every square is the mean of what was under it. lines: [text, x, middle y] on white, all in the units of the page
const mosaic = (x, y, w, h, q, lines, font) => {
  const k = 4, nx = Math.ceil(w / q), ny = Math.ceil(h / q), a = document.createElement('canvas'), c = document.createElement('canvas'); a.width = nx * q * k; a.height = ny * q * k; c.width = nx; c.height = ny;
  const g = a.getContext('2d'), o = c.getContext('2d'); g.fillStyle = '#fff'; g.fillRect(0, 0, a.width, a.height); g.scale(k, k); g.fillStyle = '#161618'; g.font = font; g.textBaseline = 'middle'; lines.forEach(([s, X, Y]) => g.fillText(s, X - x, Y - y));
  const d = g.getImageData(0, 0, a.width, a.height).data, Q = q * k;
  for (let j = 0; j < ny; j++) for (let i = 0; i < nx; i++) { const s = [0, 0, 0]; let n = 0; for (let v = Math.round(j * Q); v < Math.round((j + 1) * Q); v++) for (let u = Math.round(i * Q); u < Math.round((i + 1) * Q); u++) { const m = (v * a.width + u) * 4; for (let z = 0; z < 3; z++) s[z] += d[m + z]; n++; } o.fillStyle = `rgb(${s.map(z => Math.round(z / n))})`; o.fillRect(i, j, 1, 1); }
  c.className = 'mosaic'; c.style.cssText = `left:${x}px;top:${y}px;width:${nx * q}px;height:${ny * q}px`; return c;
};

// the sign, as Assets/make_icon.py draws it: a tile of 256 with a frame; the dot belongs to the film
const TILE = (() => { const r = 116, e = .62, q = r * e, n = 2.6, o = []; for (const [sx, sy, back] of [[1, 1, 0], [-1, 1, 1], [-1, -1, 0], [1, -1, 1]]) { const p = Array.from({ length: 41 }, (_, i) => { const a = Math.PI / 2 * i / 40; return [r - q + q * Math.cos(a) ** (2 / n), r - q + q * Math.abs(Math.sin(a)) ** (2 / n)]; }); (back ? p.reverse() : p).forEach(([x, y]) => o.push([128 + sx * x, 128 + sy * y].map(v => v.toFixed(2)))); } return 'M' + o.join('L') + 'Z'; })();
const sign = `<svg class="sign" viewBox="0 0 256 256"><defs><linearGradient id="tb" x1="0" y1="0" x2="0" y2="1"><stop stop-color="#3b3b3f"/><stop offset="1" stop-color="#131315"/></linearGradient><linearGradient id="te" x1="0" y1="0" x2="0" y2="1"><stop stop-color="#fff" stop-opacity=".44"/><stop offset="1" stop-color="#fff" stop-opacity=".06"/></linearGradient><mask id="tm"><rect width="256" height="256" fill="#fff"/><circle cx="178" cy="178" r="24" fill="#000"/></mask></defs><path d="${TILE}" fill="url(#tb)"/><path d="${TILE}" fill="none" stroke="url(#te)" stroke-width="1.8" transform="translate(1.2 1.2) scale(.9906)"/><g mask="url(#tm)"><path class="line" pathLength="1" d="M178 178V72H72V178Z" fill="none" stroke="#fff" stroke-width="18" stroke-linejoin="round"/></g></svg>`;
