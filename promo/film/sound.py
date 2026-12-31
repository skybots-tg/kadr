"""
The sound of the film, made from nothing: the water falls silent with the key and comes back once it is being filmed;
in between there are only soft chords on the cuts and the small sounds of a hand at work.
"""
import numpy as np
from pathlib import Path
import wave

R = 48000
rng = np.random.default_rng(7)


def band(x, lo, hi, soft=.35):
    """Keeps lo..hi Hz, with gentle shoulders."""
    n = len(x); f = np.fft.rfftfreq(n, 1 / R) + 1e-9; s = lambda v, c: 1 / (1 + (v / c) ** (2 / soft))
    return np.fft.irfft(np.fft.rfft(x) * s(f, hi) * (1 - s(f, lo) if lo else 1), n)


def ramp(n, pts):
    """An envelope through (second, level)."""
    t = np.arange(n) / R; x, y = zip(*pts); u = np.interp(t, x, y); return u * u * (3 - 2 * u) if max(y) <= 1 else u


def build(path, T, end):
    n = int((end + .4) * R); dry, wet = np.zeros((2, n)), np.zeros((2, n))

    def add(bus, sig, at, gain=1., pan=0.):
        i = int(at * R); sig = sig[:max(0, n - i)]; a = (pan + 1) * np.pi / 4
        bus[0, i:i + len(sig)] += sig * gain * np.cos(a) * 1.414; bus[1, i:i + len(sig)] += sig * gain * np.sin(a) * 1.414

    # the lake: a wide hush and small waves
    for ch in (0, 1):
        w = rng.standard_normal(n); hush = band(w, 180, 900) * .5 + band(rng.standard_normal(n), 900, 3800) * .10
        swell = band(rng.standard_normal(n), 0, .55); swell = swell / np.abs(swell).max(); laps = np.clip(band(rng.standard_normal(n), 0, 2.2), 0, None); laps /= laps.max()
        water = hush * (.45 + .35 * swell + 1.3 * laps ** 2); water /= np.sqrt((water ** 2).mean())
        open_ = ramp(n, [(0, .0), (.25, 1), (T['key'] - .06, 1), (T['key'] + .05, .28), (T['press'] + .08, .28), (T['back'], .85), (T['stop'], .85), (T['stop'] + .12, 0), (T['go'] + .02, 0), (T['go'] + .9, 1), (T['end'] - .2, 1), (T['end'] + 1.1, 0)])
        dry[ch] += water * .036 * open_; wet[ch] += water * .010 * open_

    # soft struck strings: a felt piano, more or less
    def note(f, long=3.2, bright=.5):
        t = np.arange(int(long * R)) / R; s = 0
        for k in range(1, 9):
            fk = f * k * np.sqrt(1 + .00035 * k * k)
            if fk > 9000: break
            s = s + np.sin(2 * np.pi * fk * t + rng.random() * 6) * bright ** (k - 1) / k ** .6 * np.exp(-t * (1.0 + .55 * k) * (f / 260) ** .35)
        knock = band(rng.standard_normal(len(t)), 90, 700) * np.exp(-t * 90) * .5
        return (s + knock) * (1 - np.exp(-t * 260)) * np.minimum(1, (long - t) / .3)

    def pad(freqs, long):
        t = np.arange(int(long * R)) / R; out = np.zeros((2, len(t)))
        for f in freqs:
            for ch in (0, 1):
                for d in (-.12, .05, .14): out[ch] += sum(np.sin(2 * np.pi * f * k * (1 + d / 100 * (1 if ch else -1)) * t + rng.random() * 6) * .5 ** k for k in (1, 2, 3))
        e = np.minimum(1, t / 1.5) * np.minimum(1, (long - t) / 1.6); return out * e * e * (3 - 2 * e) / len(freqs)

    hz = lambda m: 440 * 2 ** ((m - 69) / 12)
    chords = [(T['stop'] + .10, [38, 57, 62, 64, 69], 5.0), (T['lift'] + .15, [35, 54, 62, 66, 69], 5.2), (T['bank'], [31, 55, 62, 66, 71], 5.0), (T['desk'], [33, 57, 62, 64, 71], 5.6), (T['rec'], [31, 55, 62, 66, 69], 5.6), (T['end'] + .75, [38, 57, 62, 66, 69, 74], 4.4)]
    for i, (at, ms, long) in enumerate(chords):
        p = pad([hz(m) for m in ms[:4]], min(long, end - at + .4)); a = int(at * R); w = min(p.shape[1], n - a); wet[:, a:a + w] += p[:, :w] * .028; dry[:, a:a + w] += p[:, :w] * .012
        for j, m in enumerate(ms): v = note(hz(m), 3.6, .42 if m > 50 else .30); add(wet, v, at + j * .052, .050, (j - 2) * .16); add(dry, v, at + j * .052, .036, (j - 2) * .16)

    # the key: a click above, a knock of the case below; then the ground falls away
    def thock(g=1.):
        t = np.arange(int(.35 * R)) / R; return g * (band(rng.standard_normal(len(t)), 1400, 5200) * np.exp(-t * 210) * .42 + np.sin(2 * np.pi * (128 * t + 1.1 * (1 - np.exp(-t * 60)))) * np.exp(-t * 34) * .55 + band(rng.standard_normal(len(t)), 240, 900) * np.exp(-t * 70) * .75)
    add(dry, thock(), T['press'] + .075, .62, .15); add(wet, thock(), T['press'] + .075, .10)
    t = np.arange(int(2.2 * R)) / R; drop = np.sin(2 * np.pi * (39 * t + 20 * (1 - np.exp(-t * 3.2)) / 3.2)) * np.exp(-t * 2.3) * (1 - np.exp(-t * 90))
    add(dry, drop, T['stop'] - .02, .30); add(dry, drop, T['end'] + .75, .16)

    def click(hard=1.):
        t = np.arange(int(.09 * R)) / R; return hard * (band(rng.standard_normal(len(t)), 1800, 6500) * np.exp(-t * 420) * .5 + np.sin(2 * np.pi * 420 * t) * np.exp(-t * 130) * .16)
    for at in (T['down'], T['up'], T['a0'], T['a1'], T['b0'], T['b1'], T['h0'], T['h1'], T['k1'], T['k2'], T['click'], T['go']): add(dry, click(), at, .11 if at in (T['click'], T['go']) else .060, .2); add(wet, click(), at, .02)
    def air(long, lo, hi):
        t = np.arange(int(long * R)) / R; return band(rng.standard_normal(len(t)), lo, hi) * np.sin(np.pi * t / long) ** 2.4
    for at, long, lo, hi, g in ((T['lift'], 1.3, 180, 1100, .10), (T['click'] + .05, 1.1, 260, 1600, .085), (T['a0'], .62, 900, 4200, .020), (T['end'] - .1, 1.2, 200, 1300, .085)): add(wet, air(long, lo, hi), at, g * .7); add(dry, air(long, lo, hi), at, g)

    # a large quiet room
    m = int(2.8 * R); t = np.arange(m) / R; size = 1 << int(np.ceil(np.log2(n + m)))
    for ch in (0, 1):
        ir = band(rng.standard_normal(m), 140, 4200) * np.exp(-t * 2.4) * np.minimum(1, t / .018); ir /= np.sqrt((ir ** 2).sum())
        dry[ch] += np.fft.irfft(np.fft.rfft(wet[ch], size) * np.fft.rfft(ir, size), size)[:n] * 1.5
    out = dry * ramp(n, [(0, 1), (end - 1.0, 1), (end, 0), (end + .4, 0)]); out = np.tanh(out * 1.25); out *= .70 / np.abs(out).max()
    with wave.open(str(path), "wb") as f: f.setnchannels(2); f.setsampwidth(2); f.setframerate(R); f.writeframes((out.T * 32767).astype("<i2").tobytes())
