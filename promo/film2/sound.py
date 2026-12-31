"""
The music of the film: one track of exactly 120 beats a minute, and the film is built on its beats. The bass comes in with the panel (4 s), leaves for the two seconds when
the payment fails (18 to 20), comes back fuller when the recording stops, and the last hit of the track falls on the card with the sign (26 s).

    python promo/film2/sound.py <out.wav>          the track: promo/film2/art/track.wav (made in Suno, not in the repository)
"""
import sys, wave
from pathlib import Path
import numpy as np
from scipy.ndimage import maximum_filter1d
from scipy.signal import butter, sosfilt, fftconvolve

R, FIRST, LAST, END = 48000, .0326, 26, 28.5  # FIRST: where the first beat of the track stands
TRACK = Path(__file__).parent / "art" / "track.wav"


def filt(x, kind, f, order=2): return sosfilt(butter(order, f, kind, fs=R, output="sos"), x, axis=-1)


def track():
    if not TRACK.exists(): raise SystemExit(f"no music: put a 48 kHz stereo track of 120 beats a minute at {TRACK}")
    with wave.open(str(TRACK)) as f:
        if (f.getframerate(), f.getnchannels(), f.getsampwidth()) != (R, 2, 2): raise SystemExit("the track has to be 48 kHz, stereo, 16 bit")
        return np.frombuffer(f.readframes(f.getnframes()), "<i2").reshape(-1, 2).T / 32768


def piece(out, src, at, to, beat, gain=1.):
    """The track from its second `beat` on, laid from `at` to `to`. It comes in a hair before the beat and leaves before the next one, so no hit is hurt and no cut is heard."""
    pre, a, b = int(.004 * R), int(at * R), int(to * R); a0 = max(0, a - pre); s = int((beat + FIRST) * R) - (a - a0); n = min(b - pre - a0, src.shape[1] - s, out.shape[1] - a0)
    e = np.ones(n); e[:pre] = np.linspace(0, 1, pre); e[-2 * pre:] *= np.linspace(1, 0, 2 * pre); out[:, a0:a0 + n] += src[:, s:s + n] * e * gain; return out


def hall(x, long, bright, seed=8):
    """A room: dense, quieter above, without a ring."""
    g = np.random.default_rng(seed); t = np.arange(int(long * 1.6 * R)) / R; out = []
    for ch in (0, 1):
        ir = filt(g.standard_normal(len(t)), "bandpass", [220, bright]) * np.exp(-t * 6.9 / long) + .6 * filt(g.standard_normal(len(t)), "bandpass", [220, 1400]) * np.exp(-t * 5.2 / long)
        ir *= np.minimum(1, t / .012); ir = np.concatenate([np.zeros(int(.018 * R)), ir]); out.append(fftconvolve(x[ch], ir / np.sqrt((ir ** 2).sum()))[:x.shape[1]])
    return np.stack(out)


def master(x, loud=-18):
    """The same loudness every time, and no peak above the ceiling."""
    k = filt(filt(x, "highpass", 60, 1), "highpass", 100, 1) + .55 * filt(x, "highpass", 1700, 1); p = (k ** 2).sum(0); w = int(.4 * R); c = np.concatenate([[0], np.cumsum(p)]); e = (c[w:] - c[:-w])[::4800] / w; e = e[e > e.max() * .02]
    x = x * 10 ** ((loud + .7 - 10 * np.log10(e.mean())) / 20); w = int(.004 * R); g = np.minimum(1, .7 / np.maximum(maximum_filter1d(np.abs(x).max(0), 2 * w + 1), 1e-9))
    rel = np.exp(-1 / (.09 * R / 64)); gg = np.empty(len(g) // 64 + 1); s = 1.; blocks = [g[i:i + 64].min() if i < len(g) else 1 for i in range(0, len(g) + 64, 64)]
    for i in range(len(gg)): s = min(blocks[i], blocks[min(i + 1, len(blocks) - 1)], 1 - (1 - s) * rel); gg[i] = s
    return x * np.interp(np.arange(x.shape[1]), np.arange(len(gg)) * 64, gg)


def build(path):
    src = track(); new = lambda: np.zeros((2, int(END * R))); t = np.arange(int(END * R)) / R
    first = piece(new(), src, 0, 4, 0, 1.2); body = piece(new(), src, 4, LAST, 4)
    # its own last hit, with the bass of the fullest bar under it, and a room to ring out in
    last = piece(new(), src, LAST, END, 44, 1.15) + piece(new(), src, LAST, LAST + .5, 28, .75) * np.interp(t, [LAST, LAST + .12, LAST + .48], [1, .9, 0])
    out = master(first + body + last + hall(last, 4.2, 3600) * .8) * np.clip((END - t) / 1.2, 0, 1) ** 1.5
    with wave.open(str(path), "wb") as f: f.setnchannels(2); f.setsampwidth(2); f.setframerate(R); f.writeframes((np.clip(out, -.98, .98).T * 32767).astype("<i2").tobytes())


if __name__ == "__main__": build(sys.argv[1])
