"""
The music of the film. One track, exactly 120 beats a minute, cut so that it obeys the screen: its beat is about to come
in when the key stops it, as one stops a record; it is silent while everything stands still, comes back from afar while
a part of the screen is chosen and breaks out with the lifted picture; it holds its breath over the red button and starts
again, up to speed, together with the water. Between 8 and 20 seconds nothing is cut: its own turns fall on the scenes.

    python promo/film/sound.py <out.wav>          the track: promo/film/art/track.wav (made in Suno, not in the repository)
"""
import re, sys, wave
from pathlib import Path
import numpy as np
from scipy.ndimage import maximum_filter1d
from scipy.signal import butter, sosfilt, fftconvolve

R = 48000
TRACK = Path(__file__).parent / "art" / "track.wav"
FIRST = .0326  # where the first beat of the track stands


def filt(x, kind, f, order=2): return sosfilt(butter(order, f, kind, fs=R, output="sos"), x, axis=-1)


def track():
    if not TRACK.exists(): raise SystemExit(f"no music: put a 48 kHz stereo track of 120 beats a minute at {TRACK}")
    with wave.open(str(TRACK)) as f:
        if (f.getframerate(), f.getnchannels(), f.getsampwidth()) != (R, 2, 2): raise SystemExit("the track has to be 48 kHz, stereo, 16 bit")
        return np.frombuffer(f.readframes(f.getnframes()), "<i2").reshape(-1, 2).T / 32768


def piece(out, src, at, to, beat, gain=1.):
    """The track from its second `beat` on, laid from `at` to `to`. It comes in a hair before the beat and leaves before the next one, so no hit is hurt and no cut is heard."""
    pre, a, b = int(.004 * R), int(at * R), int(to * R); a0 = max(0, a - pre); s = int((beat + FIRST) * R) - (a - a0); n = min(b - pre - a0, src.shape[1] - s, out.shape[1] - a0)
    e = np.ones(n); e[:pre] = np.linspace(0, 1, pre); e[-2 * pre:] *= np.linspace(1, 0, 2 * pre); out[:, a0:a0 + n] += src[:, s:s + n] * e * gain


def fade(x, pts):
    """Loudness through (second, gain)."""
    return x * np.interp(np.arange(x.shape[1]) / R, [p[0] for p in pts], [p[1] for p in pts])


def hall(x, long=1.6, bright=4200, seed=5):
    """A room: dense, quieter above, without a ring."""
    g = np.random.default_rng(seed); t = np.arange(int(long * 1.6 * R)) / R; out = []
    for ch in (0, 1):
        ir = filt(g.standard_normal(len(t)), "bandpass", [220, bright]) * np.exp(-t * 6.9 / long) + .6 * filt(g.standard_normal(len(t)), "bandpass", [220, 1400]) * np.exp(-t * 5.2 / long)
        ir *= np.minimum(1, t / .012); ir = np.concatenate([np.zeros(int(.018 * R)), ir]); out.append(fftconvolve(x[ch], ir / np.sqrt((ir ** 2).sum()))[:x.shape[1]])
    return np.stack(out)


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


def master(x, loud=-15.9):
    """The same loudness every time, and no peak above the ceiling."""
    k = filt(filt(x, "highpass", 60, 1), "highpass", 100, 1) + .55 * filt(x, "highpass", 1700, 1); p = (k ** 2).sum(0); w = int(.4 * R); c = np.concatenate([[0], np.cumsum(p)]); e = (c[w:] - c[:-w])[::4800] / w; e = e[e > e.max() * .02]
    x = x * 10 ** ((loud + .7 - 10 * np.log10(e.mean())) / 20)
    top = .84; w = int(.004 * R); g = np.minimum(1, top / np.maximum(maximum_filter1d(np.abs(x).max(0), 2 * w + 1), 1e-9))
    rel = np.exp(-1 / (.09 * R / 64)); gg = np.empty(len(g) // 64 + 1); s = 1.; blocks = [g[i:i + 64].min() if i < len(g) else 1 for i in range(0, len(g) + 64, 64)]
    for i in range(len(gg)): s = min(blocks[i], blocks[min(i + 1, len(blocks) - 1)], 1 - (1 - s) * rel); gg[i] = s
    return x * np.interp(np.arange(x.shape[1]), np.arange(len(gg)) * 64, gg)


def build(path, T, end):
    src = track(); new = lambda: np.zeros((2, int(end * R))); press = T["press"] + .085; again = T["go"] + .5; logo = T["end"] + .9  # the key is down; the first beat of the recording; the last hit
    # it plays, the beat comes in with the key, and the key stops it
    first = new(); piece(first, src, 0, press + 1, 0, 1.2); first = record_stop(first, press + .07, .5); first[:, int((press + .57) * R):] = 0
    # from afar, clearer and clearer, while the corner is dragged: a snap when it is set, a snap when it is let go
    far = new(); piece(far, src, T["lift"] - 2, T["lift"], 2, 1.2); far = fade(muffle(far, [(0, 420), (T["down"] - .1, 420), (T["lift"] - .1, 15000), (end, 15000)]), [(0, .4), (T["down"], .5), (T["lift"], 1)])
    # the lifted picture, the card, the window: one piece of the track as it is
    main = new(); piece(main, src, T["lift"], T["rec"], 8)
    # over the red button: one hit, and only the ticking goes on, behind a wall
    wait = new(); piece(wait, src, T["rec"], T["go"] - .06, 32); wait = fade(muffle(wait, [(0, 15000), (T["rec"] + .05, 15000), (T["rec"] + .5, 900), (T["go"] - .3, 900), (T["go"], 2600), (end, 2600)]), [(0, 1), (T["rec"] + .4, .8), (T["rec"] + .6, .55), (end, .55)])
    # the button: from standstill up to speed, and the fullest part of the track up to the last hit
    turn = new(); piece(turn, src, T["go"], again, 19.5, 1.2); turn = record_start(turn, again, .46); turn[:, :int((again - .46) * R)] = 0
    full = new(); piece(full, src, again, logo, 28)
    last = new(); piece(last, src, logo, end, 44, 1.15); under = new(); piece(under, src, logo, logo + .5, 28, .75); last += fade(under, [(logo, 1), (logo + .12, .9), (logo + .48, 0)])  # its own last hit, with the bass of the fullest bar under it
    out = first + far + main + wait + turn + full + last + hall(fade(first, [(press, 0), (press + .05, 1)]), 1.8) * .22 + hall(last, 4.6, 3600, 8) * .8
    out = master(out) * np.clip((end - np.arange(out.shape[1]) / R) / 1.2, 0, 1) ** 1.5
    with wave.open(str(path), "wb") as f: f.setnchannels(2); f.setsampwidth(2); f.setframerate(R); f.writeframes((np.clip(out, -.98, .98).T * 32767).astype("<i2").tobytes())
    return out


def times():
    s = (Path(__file__).parent / "film.js").read_text(encoding="utf-8"); b = s[s.index("const T = {") + 11:]; b = re.sub(r"//.*", "", b[:b.index("};")]); return {k: float(v) for k, v in re.findall(r"(\w+): ([\d.]+)", b)}


if __name__ == "__main__": T = times(); build(sys.argv[1], T, T["stop2"])
