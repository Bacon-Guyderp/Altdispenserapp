"""Synthesize Fluff Fight's sound effects (no samples, so nothing to license).

  python make_sounds.py        writes Assets/FluffFight/Audio/*.wav (44.1 kHz mono, 16-bit)

Every sound is built from sine waves, noise and simple filters, with a fixed
random seed so the files come out the same each run.
"""
import os
import wave

import numpy as np

SR = 44100
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(os.path.dirname(HERE), "Assets", "FluffFight", "Audio")
rng = np.random.default_rng(7)


def t_axis(sec):
    return np.arange(int(sec * SR)) / SR


def env(t, attack, decay):
    """Fast attack, exponential decay."""
    a = np.clip(t / max(attack, 1e-4), 0, 1)
    return a * np.exp(-np.maximum(t - attack, 0) / decay)


def lowpass(x, cutoff):
    """One-pole low-pass, run twice for a steeper slope."""
    k = np.exp(-2 * np.pi * cutoff / SR)
    for _ in range(2):
        y = np.empty_like(x)
        acc = 0.0
        for i, v in enumerate(x):
            acc = (1 - k) * v + k * acc
            y[i] = acc
        x = y
    return x


def bandpass(x, f, q):
    """RBJ biquad band-pass at f with quality q."""
    w = 2 * np.pi * f / SR
    alpha = np.sin(w) / (2 * q)
    b0, b1, b2 = alpha, 0.0, -alpha
    a0, a1, a2 = 1 + alpha, -2 * np.cos(w), 1 - alpha
    y = np.zeros_like(x)
    x1 = x2 = y1 = y2 = 0.0
    for i, v in enumerate(x):
        o = (b0 * v + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2) / a0
        x2, x1, y2, y1 = x1, v, y1, o
        y[i] = o
    return y


def sweep(t, f0, f1, curve=1.0):
    """Phase of a sine gliding from f0 to f1 over the length of t."""
    u = (t / t[-1]) ** curve
    f = f0 + (f1 - f0) * u
    return 2 * np.pi * np.cumsum(f) / SR


def punch(variant):
    t = t_axis(0.35)
    f0 = [140, 120, 165][variant]
    body = np.sin(sweep(t, f0, 45, 0.5)) * env(t, 0.002, 0.07)
    noise = lowpass(rng.standard_normal(len(t)), [1800, 1400, 2200][variant]) * env(t, 0.001, 0.025) * 2.5
    fluff = lowpass(rng.standard_normal(len(t)), 5000) * env(t, 0.004, 0.06) * 0.25   # the fur "fwump"
    return body + noise + fluff


def bonk():
    t = t_axis(1.1)
    hit = lowpass(rng.standard_normal(len(t)), 3000) * env(t, 0.001, 0.01) * 2
    ring = sum(a * np.sin(2 * np.pi * f * t) * env(t, 0.001, d)
               for f, a, d in [(523, 0.6, 0.45), (1187, 0.35, 0.3), (1873, 0.25, 0.18), (2950, 0.15, 0.1)])
    thud = np.sin(sweep(t, 180, 60, 0.4)) * env(t, 0.002, 0.06)
    return hit + ring + thud


def squeak():
    t = t_axis(0.42)
    ph = sweep(t, 900, 1500, 0.6) + 18 * np.sin(2 * np.pi * 28 * t)
    tone = np.sign(np.sin(ph)) * 0.35 + np.sin(ph) * 0.5
    e = np.clip(t / 0.03, 0, 1) * np.clip((t[-1] - t) / 0.08, 0, 1)
    return bandpass(tone, 1400, 1.2) * e * 2.5


def thwack():
    t = t_axis(0.3)
    slap = bandpass(rng.standard_normal(len(t)), 900, 0.8) * env(t, 0.001, 0.03) * 3
    body = np.sin(sweep(t, 220, 80, 0.5)) * env(t, 0.001, 0.05) * 0.7
    return slap + body


def voice(f0, f1, vowel, sec, wobble=0.0):
    """A squeaky cartoon vocal: a gliding buzz pushed through two vowel formants."""
    t = t_axis(sec)
    ph = sweep(t, f0, f1, 0.7) + wobble * np.sin(2 * np.pi * 9 * t)
    buzz = ((ph / (2 * np.pi)) % 1.0) * 2 - 1
    fa, fb = {"ow": (700, 1100), "oo": (380, 900), "ah": (850, 1350), "eh": (600, 1800)}[vowel]
    v = bandpass(buzz, fa * 1.4, 4) + 0.6 * bandpass(buzz, fb * 1.4, 5)
    e = np.clip(t / 0.02, 0, 1) * np.clip((t[-1] - t) / 0.12, 0, 1)
    return v * e * 3


def ko():
    t = t_axis(1.6)
    whistle = np.sin(sweep(t, 1500, 180, 1.4)) * np.clip((1.6 - t) / 0.3, 0, 1) * 0.5
    crash_t = t_axis(0.8)
    crash = lowpass(rng.standard_normal(len(crash_t)), 1200) * env(crash_t, 0.002, 0.18) * 1.6
    crash += np.sin(sweep(crash_t, 90, 35, 0.5)) * env(crash_t, 0.002, 0.2)
    out = np.zeros(len(t) + len(crash_t) // 2)
    out[:len(t)] += whistle
    start = int(1.15 * SR)
    end = min(len(out), start + len(crash_t))
    out[start:end] += crash[:end - start]
    return out


def revive():
    notes = [523.25, 659.25, 783.99, 1046.5]
    out = np.zeros(int(0.9 * SR))
    for i, f in enumerate(notes):
        t = t_axis(0.5)
        tone = (np.sin(2 * np.pi * f * t) + 0.3 * np.sin(4 * np.pi * f * t)) * env(t, 0.005, 0.18)
        s = int(i * 0.09 * SR)
        out[s:s + len(t)] += tone[:len(out) - s] * 0.6
    return out


def boing():
    t = t_axis(0.6)
    ph = sweep(t, 140, 420, 0.5) + 6 * np.sin(2 * np.pi * 14 * t) * np.exp(-t * 3)
    return np.sin(ph) * env(t, 0.004, 0.25)


def save(name, x, gain=0.8):
    x = np.asarray(x, dtype=np.float64)
    peak = np.max(np.abs(x)) or 1.0
    x = x / peak * gain
    fade = min(len(x), int(0.01 * SR))
    x[-fade:] *= np.linspace(1, 0, fade)
    data = (np.clip(x, -1, 1) * 32767).astype("<i2").tobytes()
    path = os.path.join(OUT, name + ".wav")
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data)
    print(f"  {name}.wav  {len(x) / SR:.2f}s")


def main():
    os.makedirs(OUT, exist_ok=True)
    for i in range(3):
        save(f"Punch{i + 1}", punch(i), 0.9)
    save("Bonk", bonk(), 0.85)
    save("Squeak", squeak(), 0.7)
    save("Thwack", thwack(), 0.85)
    save("Ow1", voice(620, 380, "ow", 0.45), 0.6)
    save("Ow2", voice(780, 520, "oo", 0.35, wobble=6), 0.6)
    save("Ow3", voice(540, 900, "eh", 0.3), 0.6)
    save("Ow4", voice(900, 300, "ah", 0.55, wobble=10), 0.6)
    save("KO", ko(), 0.85)
    save("Revive", revive(), 0.7)
    save("Boing", boing(), 0.7)


if __name__ == "__main__":
    main()
