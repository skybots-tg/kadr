"""
The music of the film, 120 beats a minute, made here from nothing. It obeys the screen: it plays, the key stops it
as one stops a record, it waits while a part of the screen is chosen, comes back on the beat with the lifted picture,
holds its breath over the red button and starts again, up to speed, together with the water.

    python promo/film/sound.py <style> <out.wav>          styles: pulse, warm, drums
"""
import re, sys, wave
from functools import lru_cache
from pathlib import Path
import numpy as np
from scipy.ndimage import maximum_filter1d
from scipy.signal import butter, sosfilt, fftconvolve

R = 48000
BEAT, STEP = .5, .125
rng = np.random.default_rng(11)
hz = lambda m: 440 * 2 ** ((m - 69) / 12)
tt = lambda sec: np.arange(int(sec * R)) / R


def filt(x, kind, f, order=2): return sosfilt(butter(order, f, kind, fs=R, output="sos"), x, axis=-1)
def noise(sec): return rng.standard_normal(int(sec * R))
def edge(x, a=.002, r=.01):
    """No clicks at the ends."""
    n = x.shape[-1]; a, r = max(1, int(a * R)), max(1, int(r * R)); e = np.ones(n); e[:a] = np.linspace(0, 1, a) ** 2; e[-r:] *= np.linspace(1, 0, r); return x * e


# ---------------------------------------------------------------- instruments
@lru_cache(None)
def saws(m, long, cut0, cut1, fall, body, voices=3, spread=9, low=0., seed=0):
    """Saw waves through a closing filter, harmonic by harmonic, so nothing aliases. Stereo."""
    t, f, g = tt(long), hz(m), np.random.default_rng(seed + int(m * 7)); fc = cut1 + (cut0 - cut1) * np.exp(-t / fall); out = np.zeros((2, len(t)))
    amp = np.exp(-t / body)
    for v in range(voices):
        d = 0 if voices == 1 else (v / (voices - 1) - .5) * 2; fv = f * 2 ** (d * spread / 1200); pan = d * .75; ph = g.random() * 6.28
        s = np.zeros(len(t))
        for k in range(1, int(min(48, 9000 / fv)) + 1):
            s += np.sin(2 * np.pi * fv * k * t + ph * k) / k / np.sqrt(1 + (fv * k / fc) ** 6)
        out[0] += s * np.sqrt((1 - pan) / 2); out[1] += s * np.sqrt((1 + pan) / 2)
    if low: out += low * np.sin(2 * np.pi * f * t) * .7
    return edge(out * amp / np.sqrt(voices), .003, .03)


@lru_cache(None)
def keys(m, long, hard=.6):
    """An electric piano: two sines, one bending the other, and the ting of the tine."""
    t, f = tt(long), hz(m); body = np.exp(-t / (1.5 * (60 / m) ** 2)); s = 0
    for d, p in ((-1.5, 0), (1.5, 1.7)):
        fv = f * 2 ** (d / 1200); s = s + np.sin(2 * np.pi * fv * t + (hard * 2.3 * np.exp(-t / .30) + .35) * np.sin(2 * np.pi * fv * t + p))
    ting = np.sin(2 * np.pi * f * 7.02 * t) * np.exp(-t / .06) * .22 * hard if f * 7 < 9000 else 0
    trem = .16 * np.sin(2 * np.pi * 4.2 * t); s = (s * .5 + ting) * body
    return edge(np.stack([s * (1 + trem), s * (1 - trem)]), .003, .08)


@lru_cache(None)
def wood(m, long=.5, dull=1.):
    """A bar of wood under a soft mallet."""
    t, f = tt(long), hz(m); s = np.sin(2 * np.pi * f * t) * np.exp(-t / (.16 * dull)) + .22 * np.sin(2 * np.pi * f * 3.93 * t) * np.exp(-t / .035) + .06 * np.sin(2 * np.pi * f * 9.2 * t) * np.exp(-t / .012)
    return edge(np.stack([s, s]), .0015, .02)


@lru_cache(None)
def bass(m, long, bite=.5):
    t, f = tt(long + .06), hz(m); fc = 260 + 1700 * bite * np.exp(-t / .07)
    s = np.sin(2 * np.pi * f * t) * 1.0
    for k in range(2, 24): s = s + bite * np.sin(2 * np.pi * f * k * t) / k / np.sqrt(1 + (f * k / fc) ** 5) * 1.5
    return edge(np.tanh(s * 1.25) * np.exp(-t / 1.1), .004, .06)


@lru_cache(None)
def boom(m, long=1.1, drive=2.2):
    """The long low drum. Driven, so that small speakers have something to play."""
    t, f = tt(long), hz(m); ph = 2 * np.pi * (f * t + f * 1.4 * .035 * (1 - np.exp(-t / .035))); return edge(np.tanh(np.sin(ph) * drive) * np.exp(-t / (long * .30)) * .8, .001, .08)


@lru_cache(None)
def kick(deep=48, long=.30):
    t = tt(long); ph = 2 * np.pi * (deep * t + 95 * .028 * (1 - np.exp(-t / .028)) + 260 * .004 * (1 - np.exp(-t / .004)))
    return edge(np.tanh(1.7 * np.sin(ph) * np.exp(-t / (long * .42))) * .9, .0005, .03)


@lru_cache(None)
def snap(seed=0):
    """Fingers: a dry crack with a hollow hand under it."""
    g = np.random.default_rng(seed); t = tt(.16); n = g.standard_normal(len(t)); out = []
    for side in (0, 1):
        x = filt(n if side else np.roll(n, 9), "bandpass", [1500, 3400]) * (np.exp(-t / .011) + .22 * np.exp(-t / .045)) * 1.6
        x += np.sin(2 * np.pi * 1180 * t) * np.exp(-t / .010) * .5 + np.sin(2 * np.pi * 2130 * t) * np.exp(-t / .007) * .35
        out.append(x)
    return edge(np.stack(out), .0006, .03)


@lru_cache(None)
def clap(seed=0):
    g = np.random.default_rng(seed); t = tt(.26); out = []
    for side in (0, 1):
        e = sum(np.where(t >= d, np.exp(-(t - d) / .006), 0) for d in (0, .009 + side * .001, .019)) + np.where(t >= .027, np.exp(-(t - .027) / .055), 0) * .8
        out.append(filt(g.standard_normal(len(t)), "bandpass", [850, 3000]) * e)
    return edge(np.stack(out), .0005, .04)


@lru_cache(None)
def hat(long=.03, seed=0): t = tt(long * 5); x = filt(np.random.default_rng(seed).standard_normal(len(t)), "bandpass", [5600, 9500]) * np.exp(-t / long); return edge(np.stack([x, np.roll(x, 5)]), .001, .01)
@lru_cache(None)
def rim(f=1650): t = tt(.07); return edge((np.sin(2 * np.pi * f * t) + .6 * np.sin(2 * np.pi * f * .52 * t)) * np.exp(-t / .011), .0004, .01)
@lru_cache(None)
def pop(f=420): t = tt(.12); return edge(np.sin(2 * np.pi * (f * t + f * 1.3 * t * t / .12 * .5)) * np.exp(-t / .028), .002, .02)
@lru_cache(None)
def tock():
    """The key itself: plastic on a plate."""
    t = tt(.2); g = np.random.default_rng(3); return edge(filt(g.standard_normal(len(t)), "bandpass", [1200, 4200]) * np.exp(-t / .004) * .9 + np.sin(2 * np.pi * 185 * t) * np.exp(-t / .028) * .9 + np.sin(2 * np.pi * 92 * t) * np.exp(-t / .05) * .7, .0004, .03)


# ---------------------------------------------------------------- the desk
class Desk:
    """Buses: drums, low (gives way to the kick), notes (gives way too), front (the sounds of the screen)."""
    def __init__(self, n): self.n = n; self.bus = {k: np.zeros((2, n)) for k in ("drums", "low", "notes", "front")}; self.room = {k: np.zeros((2, n)) for k in self.bus}; self.echo = np.zeros((2, n)); self.kicks = []

    def put(self, bus, x, at, gain=1., pan=0., room=0., echo=0.):
        if x.ndim == 1: x = np.stack([x, x])
        i = int(round(at * R)); x = x[:, :max(0, self.n - i)]; g = gain * np.array([[np.sqrt((1 - pan) / 2)], [np.sqrt((1 + pan) / 2)]]) * 1.414; y = x * g; s = slice(i, i + x.shape[1])
        self.bus[bus][:, s] += y; self.room[bus][:, s] += y * room; self.echo[:, s] += y * echo
        if x is not None and bus == "drums" and gain >= .5 and room == 0: self.kicks.append(at)

    def duck(self, depth, back=.16):
        g = np.ones(self.n)
        for k in self.kicks: i = int(k * R); t = tt(.6)[:self.n - i]; g[i:i + len(t)] = np.minimum(g[i:i + len(t)], 1 - depth * np.exp(-(t / back) ** 1.6))
        return g


def hall(x, long=1.6, bright=4200, seed=5):
    """A room: dense, quieter above, without a ring."""
    g = np.random.default_rng(seed); t = tt(long * 1.6); out = []
    for ch in (0, 1):
        ir = filt(g.standard_normal(len(t)), "bandpass", [220, bright]) * np.exp(-t * 6.9 / long) + .6 * filt(g.standard_normal(len(t)), "bandpass", [220, 1400]) * np.exp(-t * 5.2 / long)
        ir *= np.minimum(1, t / .012); ir = np.concatenate([np.zeros(int(.018 * R)), ir]); out.append(fftconvolve(x[ch], ir / np.sqrt((ir ** 2).sum()))[:x.shape[1]])
    return np.stack(out)


def bounce(x, step=3 * STEP, keep=.42, times=5):
    """An echo that walks from side to side and gets duller."""
    out = np.zeros_like(x); y = x.copy()
    for k in range(1, times + 1):
        y = filt(filt(y, "lowpass", 2600, 1), "highpass", 260, 1) * keep; d = int(k * step * R)
        if d < x.shape[1]: s = y[::-1] if k % 2 else y; out[:, d:] += s[:, :-d]
    return out


def record_stop(x, at, long):
    """A hand on the record: from here on it turns slower and slower."""
    i, n = int(at * R), int(long * R); u = np.arange(n) / n; pos = i + long * R * (u - u ** 2 / 2); j = pos.astype(int); f = pos - j; y = x.copy()
    y[:, i:i + int(.6 * R)] = 0; y[:, i:i + n] = (x[:, j] * (1 - f) + x[:, j + 1] * f) * (1 - u) ** .6; return y


def record_start(x, to, long):
    """And up to speed again: what sounds just before the moment is drawn out from standstill."""
    e, n = int(to * R), int(long * R); u = np.arange(n) / n; pos = e - long * R / 2 + long * R * u ** 2 / 2; j = pos.astype(int); f = pos - j; y = x.copy()
    y[:, e - n:e] = (x[:, j] * (1 - f) + x[:, j + 1] * f) * u ** .7; return y


def muffle(x, pts):
    """A low pass filter that moves, through (second, hertz)."""
    steps = np.geomspace(260, 15000, 13); t = np.arange(x.shape[1]) / R; f = np.exp(np.interp(t, [p[0] for p in pts], np.log([p[1] for p in pts]))); at = np.interp(np.log(f), np.log(steps), np.arange(13)); out = np.zeros_like(x)
    for i, s in enumerate(steps):
        w = np.clip(1 - np.abs(at - i), 0, 1)
        if w.any(): out += (x if i == 12 else filt(x, "lowpass", s, 2)) * w
    return out


def master(x, loud=-15.5):
    air = filt(x, "highpass", 3200, 1); x = x + .45 * air
    x = filt(x, "highpass", 28); x = filt(x, "lowpass", 15500, 1)
    k = filt(filt(x, "highpass", 60, 1), "highpass", 100, 1) + .55 * filt(x, "highpass", 1700, 1); p = (k ** 2).sum(0); w = int(.4 * R); c = np.concatenate([[0], np.cumsum(p)]); e = (c[w:] - c[:-w])[::4800] / w; e = e[e > e.max() * .02]
    x = x * 10 ** ((loud + .7 - 10 * np.log10(e.mean())) / 20)
    top = .80; peak = np.abs(x).max(0); w = int(.004 * R); from_ = maximum_filter1d(peak, 2 * w + 1); g = np.minimum(1, top / np.maximum(from_, 1e-9))
    rel = np.exp(-1 / (.09 * R / 64)); gg = np.empty(len(g) // 64 + 1); s = 1.; blocks = [g[i:i + 64].min() if i < len(g) else 1 for i in range(0, len(g) + 64, 64)]
    for i in range(len(gg)): s = min(blocks[i], blocks[min(i + 1, len(blocks) - 1)], 1 - (1 - s) * rel); gg[i] = s
    return x * np.interp(np.arange(x.shape[1]), np.arange(len(gg)) * 64, gg)


# ---------------------------------------------------------------- the pieces
def human(v=.1): return 1 + rng.uniform(-v, v)
def late(ms=3): return rng.uniform(0, ms / 1000)


def pulse(d, bars):
    """Light and quick: plucked synths that answer each other, fingers, a round bass."""
    G, A, B, F, D = (31, (59, 62, 66, 69)), (33, (61, 64, 66, 71)), (35, (62, 66, 69, 73)), (30, (61, 64, 66, 69)), (26, (57, 62, 66, 69))
    plan = {0: (G, 1), 1: (A, 1), 4: (G, 2), 5: (A, 2), 6: (B, 3), 7: (F, 3), 8: (G, 3), 9: (A, 3), 11: (G, 4), 12: (B, 4)}
    walk = [(0, 0), (3, 2), (6, 1), (8, 3), (11, 2), (14, 1)], [(0, 1), (3, 3), (6, 2), (8, 0), (10, 3), (13, 2), (15, 1)]
    tune = {11: ((0, 78), (3, 76), (6, 74), (10, 76), (12, 78)), 12: ((0, 81), (3, 78), (6, 76), (10, 74), (12, 76))}
    for bar, ((low, up), full) in plan.items():
        t0 = bar * 2
        for s, i in walk[bar % 2]: v = (.30 if s in (0, 8) else .22) * human(); d.put("notes", saws(up[i] + 12, .42, 7500 if full > 2 else 5200, 900, .06, .12, 2, 7), t0 + s * STEP + late(), v, (-.35, .3, -.1, .4)[i], .22, .30)
        for s in (0, 6, 10) if full > 1 else (0,):
            for i, m in enumerate(up): d.put("notes", saws(m, .5 if s else .7, 3200 + 900 * full, 700, .10, .16 if s else .30, 3, 14), t0 + s * STEP + i * .004, (.085 if s else .12) * (1 + .15 * (full == 4)), 0, .30, .10)
        for s, o, l in ((0, 0, .30), (3, 0, .16), (6, 12, .12), (10, 0, .22), (13, 7, .10)): d.put("low", bass(low + 12 + o, l, .75), t0 + s * STEP, .40 if full > 1 else .30)
        for b in range(4):
            if full > 1 or b % 2 == 0: d.put("drums", kick(50), t0 + b * BEAT, .82 if full > 1 else .55)
            if b % 2: d.put("drums", snap(b + bar), t0 + b * BEAT + .004, .30 if full > 1 else .20, .08, .35)
            if full > 2: d.put("drums", hat(.022, b), t0 + b * BEAT + .25, .16, .2, .02)
            if full > 3: [d.put("drums", hat(.012, s), t0 + b * BEAT + s * STEP + (.008 if s % 2 else 0), .07 * human(.3), -.25, .02) for s in (1, 3)]
        if full == 4: d.put("drums", clap(bar), t0 + BEAT, .16, 0, .3); d.put("drums", clap(bar + 9), t0 + 3 * BEAT, .16, 0, .3)
        for s, m in tune.get(bar, ()): d.put("notes", wood(m, .7, 1.7), t0 + s * STEP, .20, .1, .35, .35); d.put("notes", saws(m, .5, 8500, 1200, .08, .18, 2, 8), t0 + s * STEP, .11, -.1, .3, .3)
    return dict(hold=(55, 59, 62, 66), end=D, last=(74, 81), wait=(62, 66, 69), voice=lambda m, l: saws(m, l, 900, 420, .5, 9, 3, 12))


def warm(d, bars):
    """Unhurried: electric piano, a lazy beat with the weight on three, a bass that sings along."""
    C, H, A, S, E, G = (36, (52, 55, 59, 62)), (35, (54, 57, 62, 66)), (33, (55, 59, 60, 64)), (38, (55, 60, 64, 69)), (40, (55, 59, 62, 66)), (31, (59, 62, 66, 69))
    plan = {0: (C, 1), 1: (H, 1), 4: (C, 2), 5: (H, 2), 6: (A, 3), 7: (S, 3), 8: (C, 3), 9: (H, 3), 11: (C, 4), 12: (E, 4)}
    sing = {5: ((6, 74), (8, 71), (11, 69)), 7: ((6, 76), (8, 74), (11, 72), (14, 71)), 9: ((6, 78), (8, 74), (11, 71)), 11: ((0, 74), (3, 76), (6, 79), (11, 78), (14, 76)), 12: ((0, 78), (4, 74), (7, 71), (11, 74))}
    lazy = lambda s: .022 if s % 2 else 0
    for bar, ((low, up), full) in plan.items():
        t0 = bar * 2
        for s, l, v in ((0, 1.1, 1), (7, .35, .62), (10, .8, .8)):
            for i, m in enumerate(up): d.put("notes", keys(m, l, .55 + .1 * full), t0 + s * STEP + lazy(s) + i * .007, .150 * v * human(.06), (i - 1.5) * .18, .26, .06)
        for s, o, l in ((0, 0, .55), (7, 0, .16), (10, 0, .30), (14, 7, .14)): d.put("low", bass(low + o, l, .5), t0 + s * STEP + lazy(s), .50 if full > 1 else .36)
        for s, v in ((0, .85), (7, .6), (10, .75)) if full > 1 else ((0, .6),): d.put("drums", kick(47, .34), t0 + s * STEP + lazy(s), v)
        d.put("drums", snap(bar), t0 + 8 * STEP + .010, .36 if full > 1 else .22, .05, .45)
        if full > 2: d.put("drums", clap(bar), t0 + 8 * STEP + .012, .13, 0, .4)
        if full > 1: [d.put("drums", hat(.03 if s % 4 == 2 else .014, s), t0 + s * STEP + lazy(s), (.14 if s % 4 == 2 else .08) * human(.25), .22, .03) for s in (range(0, 16, 2) if full < 4 else range(16)) if s != 8]
        if full > 2: d.put("drums", rim(), t0 + 13 * STEP + lazy(13), .09, -.4, .3)
        for s, m in sing.get(bar, ()): d.put("notes", keys(m, .9, .9), t0 + s * STEP + lazy(s), .17 * human(.08), .15, .35, .38)
    return dict(hold=(55, 59, 60, 64), end=G, last=(74, 78), wait=(59, 62, 66), voice=lambda m, l: saws(m, l, 700, 360, .5, 9, 3, 10))


def drums(d, bars):
    """Hardly a note: hands, wood and one long low drum."""
    lows = {0: 38, 1: 38, 4: 38, 5: 41, 6: 36, 7: 33, 8: 38, 9: 41, 11: 38, 12: 36}; full = {0: 1, 1: 1, 4: 2, 5: 2, 6: 3, 7: 3, 8: 3, 9: 3, 11: 4, 12: 4}
    tap = [(2, 62), (5, 69), (7, 65), (10, 62), (13, 57)], [(1, 69), (3, 65), (6, 62), (10, 72), (11, 69), (14, 65)]
    for bar, low in lows.items():
        t0, f = bar * 2, full[bar]
        for s, l in ((0, .8), (6, .35), (10, .6)) if f > 1 else ((0, .8), (10, .4)): d.put("low", boom(low, l), t0 + s * STEP, .42)
        for s, v in ((0, .9), (6, .7), (10, .8)) if f > 1 else ((0, .65),): d.put("drums", kick(46, .26), t0 + s * STEP, v)
        for s in (4, 12): d.put("drums", snap(s + bar), t0 + s * STEP, .34, -.1, .3); f > 1 and d.put("drums", clap(s + bar), t0 + s * STEP + .003, .24, .1, .35)
        if f > 2: d.put("drums", clap(77), t0 + 15 * STEP, .10, .3, .5)
        for s, m in tap[bar % 2]: d.put("notes", wood(m, .4, .7), t0 + s * STEP + late(), .30 * human(), (-.45, .4)[s % 2], .22, .16)
        if f > 2: [d.put("drums", rim(1500 + 160 * (s % 3)), t0 + s * STEP, .07 * human(.3), .35, .15) for s in (2, 5, 8, 11, 14)]
        if f > 1: [d.put("drums", pop(330 + 60 * (s % 5)), t0 + s * STEP, .16, -.2, .2) for s in ((7, 14) if bar % 2 else (9,))]
        if f == 4: [d.put("drums", hat(.014, s), t0 + s * STEP, .09 * human(.3), .1, .02) for s in range(0, 16, 2)]
    return dict(hold=(50, 57), end=(26, (50, 57, 62)), last=(74, 69), wait=(62, 69, 74), voice=lambda m, l: saws(m, l, 500, 300, .5, 9, 3, 8))


def build(path, T, end, style="pulse"):
    n = int(end * R); press = T["press"] + .085; d = Desk(n); start = T["go"] + .5  # the beat after the button
    end_hit = 26.0; look = {"pulse": pulse, "warm": warm, "drums": drums}[style](d, None)
    # what the record would have played on: it is heard slowing down, and later getting up to speed
    for bus in ("drums", "low", "notes"):
        for b in (d.bus[bus], d.room[bus]):
            a, w = int(press * R), int(.5 * R); b[:, a:a + w] = b[:, int(2 * R):int(2 * R) + w]; b[:, a + w:int(T["lift"] * R) - 1] *= 0
            s = int(start * R); b[:, s - w:s] = b[:, s + int(1.5 * R):s + int(1.5 * R) + w]
    d.echo[:, int(press * R):int(T["lift"] * R) - 1] = 0; d.kicks = [k for k in d.kicks if not press < k < T["lift"] - .01]
    duck = d.duck(.62 if style == "pulse" else .5); room = {k: d.room[k] for k in d.room}
    def turn(x): return record_start(record_stop(x, press, .42), start, .5)
    band = d.bus["low"] * duck + (d.bus["notes"] + bounce(d.echo)) * (1 - .55 * (1 - duck)) + d.bus["drums"]
    band = turn(muffle(band, [(0, 15000), (T["key"] - .02, 15000), (T["key"] + .05, 1500), (press, 620), (press + .5, 620), (press + .6, 15000), (T["rec"] - .1, 15000), (T["rec"], 15000), (end, 15000)]))
    wet = hall(turn(room["notes"] + room["drums"]), 1.5)

    # between the two: almost nothing. One low hit when the picture stands still, a note where the corner is set and where it is let go
    front = Desk(n); voice = look["voice"]
    front.put("front", tock(), press, .55, .15, .25); front.put("front", boom(look["end"][0] + 12, 1.6, 1.4), T["stop"], .34, 0, .1)
    for at, m in ((T["down"], look["wait"][0]), (T["up"], look["wait"][2])): front.put("front", wood(m + 12, .8, 1.6), at, .16, 0, .7, .4)
    def swell(notes, at, to, gain):
        """A chord that arrives from nowhere and is cut by the beat."""
        x = sum(voice(m, to - at) for m in notes); u = np.linspace(0, 1, x.shape[1]); front.put("front", filt(x, "lowpass", 2400) * u ** 2.6 * np.minimum(1, (1 - u) * 60), at, gain, 0, .35)
    swell(look["hold"], T["words2out"] - .3, T["lift"], .11); swell(look["hold"], T["rec"] + .2, T["go"] + .1, .10)
    for m in look["hold"]: front.put("front", keys(m, 2.2, .3) if style == "warm" else saws(m, 2.2, 1300, 260, .25, .7, 3, 12), T["rec"], .11 if style != "warm" else .13, 0, .6)
    front.put("front", boom(look["end"][0] + 12, 1.2, 1.4), T["rec"], .30)
    for at in (T["click"], T["go"]): front.put("front", rim(2100), at, .10, .1, .1)
    low, up = look["end"]; front.put("front", kick(47, .4), end_hit, .8); front.put("front", boom(low + 12, 2.4, 1.5), end_hit, .42, 0, .1)
    for i, m in enumerate(up):
        x = keys(m, 3.6, .8) if style == "warm" else saws(m, 3.6, 2600, 300, .5, 1.1, 3, 13); front.put("front", x, end_hit + i * .012, .17 if style == "warm" else .13, 0, .6)
    if style != "drums": [front.put("front", keys(m, 2.6, .8) if style == "warm" else wood(m, 1.2, 2.4), end_hit + k * .375, .16, .2 * (1, -1)[k % 2], .6, .5) for k, m in enumerate(look["last"])]
    front.put("front", snap(4), end_hit + 1.0, .24, .1, .9, .5)

    out = band + wet * .55 + front.bus["front"] + hall(front.room["front"], 2.6, 3600, 8) * .7 + bounce(front.echo)
    t = np.arange(n) / R; out = master(out) * np.clip((end - t) / 1.2, 0, 1) ** 1.5
    with wave.open(str(path), "wb") as f: f.setnchannels(2); f.setsampwidth(2); f.setframerate(R); f.writeframes((np.clip(out, -.98, .98).T * 32767).astype("<i2").tobytes())
    return out


def times():
    s = (Path(__file__).parent / "film.js").read_text(encoding="utf-8"); b = s[s.index("const T = {") + 11:]; b = re.sub(r"//.*", "", b[:b.index("};")]); return {k: float(v) for k, v in re.findall(r"(\w+): ([\d.]+)", b)}


if __name__ == "__main__": T = times(); build(sys.argv[2], T, T["stop2"], sys.argv[1])
