// How things move and how they are measured: shared by the film and the loops.
const $ = q => document.querySelector(q), $$ = q => [...document.querySelectorAll(q)];
const clamp = (v, a = 0, b = 1) => Math.min(b, Math.max(a, v)), at = (t, a, b) => clamp((t - a) / (b - a)), mix = (a, b, u) => a + (b - a) * u, io = u => u < .5 ? 4 * u ** 3 : 1 - (2 - 2 * u) ** 3 / 2, out = u => 1 - (1 - u) ** 4, soft = u => u * u * (3 - 2 * u);
const spring = (t, f = 2.1, z = .62) => { if (t <= 0) return 0; const w = 2 * Math.PI * f, d = w * Math.sqrt(1 - z * z); return 1 - Math.exp(-z * w * t) * (Math.cos(d * t) + z * w / d * Math.sin(d * t)); };
const knock = (t, t0, a = 1, f = 3.2, k = 8) => t < t0 ? 0 : a * Math.exp(-k * (t - t0)) * Math.sin(2 * Math.PI * f * (t - t0));
const css = (e, o) => { for (const k in o) e.style[k] = o[k]; }, box = e => { const r = e.getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height, cx: r.x + r.width / 2, cy: r.y + r.height / 2 }; };
