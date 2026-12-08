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


VOWELS = {"ow": (700, 1100), "oo": (380, 900), "ah": (850, 1350), "eh": (600, 1800), "ee": (330, 2300)}


def scream(sec, pitch, vowels, vib=7.0, vib_depth=0.04, rough=0.0, breath=0.12, stutter=0.0, shape=None):
    """A cartoon scream: a buzzy voice with trembling vibrato and jitter, the vowel morphing from one
    to the next (crossfaded formant filters), a breathy edge, and soft-clipped so it sounds strained.

    pitch: (t_normalised -> Hz) function. vowels: list of vowel names spread over the length.
    stutter: depth of a 6-9 Hz amplitude chop (panicked "AH-AH-AH"). shape: (t_norm -> 0..1) loudness."""
    t = t_axis(sec)
    u = t / t[-1]
    jitter = lowpass(rng.standard_normal(len(t)), 30) * 0.6
    f = pitch(u) * (1 + vib_depth * np.sin(2 * np.pi * vib * t + 2 * np.sin(2 * np.pi * 1.3 * t)) + 0.02 * jitter)
    ph = 2 * np.pi * np.cumsum(f) / SR
    buzz = ((ph / (2 * np.pi)) % 1.0) * 2 - 1
    buzz += rough * np.sign(np.sin(ph * 0.5))             # a subharmonic rasp
    noise = rng.standard_normal(len(t)) * breath
    src = buzz + noise
    n = len(vowels)
    out = np.zeros(len(t))
    for i, vw in enumerate(vowels):
        fa, fb = VOWELS[vw]
        filt = bandpass(src, fa * 1.5, 3.5) + 0.7 * bandpass(src, fb * 1.4, 4.5) + 0.12 * bandpass(src, 3000, 3)
        centre = i / max(n - 1, 1)
        w = np.clip(1 - np.abs(u - centre) * (n - 1), 0, 1) if n > 1 else np.ones(len(t))
        out += filt * w
    loud = shape(u) if shape is not None else np.ones(len(t))
    if stutter > 0:
        rate = 6.5 + 2.5 * u
        chop = 0.5 + 0.5 * np.sin(2 * np.pi * np.cumsum(rate) / SR)
        loud = loud * (1 - stutter + stutter * chop ** 0.6)
    e = np.clip(t / 0.03, 0, 1) * np.clip((t[-1] - t) / 0.15, 0, 1)
    return lowpass(np.tanh(out * loud * e * 2), 5500)


def death():
    """The death cry: a scream that climbs, chokes off into a wet gurgle, then the body hits the floor."""
    cry = scream(0.95, lambda u: 780 + 700 * u ** 0.8, ["ah", "eh", "ee"], vib=10, vib_depth=0.05, rough=0.3)
    cry[-int(0.04 * SR):] *= np.linspace(1, 0, int(0.04 * SR))       # choked off
    t = t_axis(0.9)
    burble = 0.5 + 0.5 * np.sign(np.sin(2 * np.pi * (14 + 8 * np.sin(2 * np.pi * 1.7 * t)) * t))
    gurgle = lowpass(rng.standard_normal(len(t)), 700) * burble * 2.2
    gurgle += 0.6 * np.sin(sweep(t, 190, 90, 0.6)) * burble
    gurgle *= np.clip(t / 0.03, 0, 1) * np.exp(-t * 2.2)
    th = t_axis(0.5)
    thud = np.sin(sweep(th, 110, 40, 0.5)) * env(th, 0.002, 0.12) * 1.4
    thud += lowpass(rng.standard_normal(len(th)), 500) * env(th, 0.001, 0.05)
    out = np.zeros(len(cry) + int(0.1 * SR) + len(t) + int(0.15 * SR))
    out[:len(cry)] += cry
    g0 = len(cry) + int(0.1 * SR)
    out[g0:g0 + len(t)] += gurgle * 0.9
    s0 = g0 + int(0.55 * SR)
    out[s0:s0 + len(th)] += thud[:len(out) - s0]
    return out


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


def gunshot():
    t = t_axis(0.6)
    crack = rng.standard_normal(len(t)) * env(t, 0.0005, 0.012) * 3
    boom = lowpass(rng.standard_normal(len(t)), 900) * env(t, 0.001, 0.09) * 2.5
    thump = np.sin(sweep(t, 160, 50, 0.4)) * env(t, 0.001, 0.05)
    return crack + boom + thump


def rocket_launch():
    t = t_axis(1.0)
    hiss = bandpass(rng.standard_normal(len(t)), 2500, 0.7) * np.clip(t / 0.05, 0, 1) * np.exp(-t * 2.5) * 2
    thump = np.sin(sweep(t, 120, 40, 0.4)) * env(t, 0.002, 0.08) * 1.2
    roar = lowpass(rng.standard_normal(len(t)), 500) * env(t, 0.02, 0.4)
    return hiss + thump + roar


def explosion():
    t = t_axis(2.2)
    crack = rng.standard_normal(len(t)) * env(t, 0.001, 0.02) * 2
    body = lowpass(rng.standard_normal(len(t)), 400) * env(t, 0.004, 0.5) * 4
    sub = np.sin(sweep(t, 70, 25, 0.5)) * env(t, 0.004, 0.35) * 1.5
    debris = lowpass(rng.standard_normal(len(t)), 3000) * env(t, 0.01, 0.25) * 0.4
    return crack + body + sub + debris


def cannon():
    t = t_axis(2.0)
    boom = lowpass(rng.standard_normal(len(t)), 250) * env(t, 0.002, 0.45) * 4
    sub = np.sin(sweep(t, 55, 28, 0.6)) * env(t, 0.002, 0.5) * 2
    crack = rng.standard_normal(len(t)) * env(t, 0.0005, 0.015) * 1.5
    return boom + sub + crack


def catapult():
    t = t_axis(1.0)
    creak = bandpass(np.sign(np.sin(sweep(t, 60, 90, 1.0))) * 0.5, 600, 3) * np.clip(t / 0.25, 0, 1) * np.clip((0.35 - t) / 0.05, 0, 1)
    thunk_t = t_axis(0.65)
    thunk = np.sin(sweep(thunk_t, 110, 45, 0.5)) * env(thunk_t, 0.001, 0.08) * 1.5
    thunk += lowpass(rng.standard_normal(len(thunk_t)), 1500) * env(thunk_t, 0.001, 0.03)
    out = np.zeros(len(t))
    out += creak * 2
    s = int(0.33 * SR)
    out[s:s + len(thunk_t)] += thunk[:len(out) - s]
    return out


def blender_loop():
    """Two seconds of motor whine that loops without a click: every partial fits a whole number of cycles."""
    sec = 2.0
    t = t_axis(sec)
    out = np.zeros(len(t))
    for f, a in [(120, 1.0), (240, 0.6), (360, 0.5), (480, 0.25), (960, 0.15)]:
        out += a * np.sign(np.sin(2 * np.pi * f * t)) * 0.3 + a * np.sin(2 * np.pi * f * t)
    out *= 1 + 0.15 * np.sin(2 * np.pi * 3 * t)            # wobble, 6 whole cycles in 2 s
    grind = rng.standard_normal(len(t))
    grind = np.real(np.fft.ifft(np.fft.fft(grind) * (np.abs(np.fft.fftfreq(len(t), 1 / SR)) < 1800)))  # periodic low-pass
    return out * 0.6 + grind * 0.9


def stab():
    t = t_axis(0.5)
    shing = bandpass(rng.standard_normal(len(t)), 4200, 6) * env(t, 0.001, 0.12) * 3
    squish = lowpass(rng.standard_normal(len(t)), 700) * env(t, 0.003, 0.07) * 2
    return shing + squish


def splat():
    t = t_axis(0.8)
    smack = lowpass(rng.standard_normal(len(t)), 1600) * env(t, 0.001, 0.06) * 3
    squelch = bandpass(rng.standard_normal(len(t)), 500, 2) * env(t, 0.01, 0.2) * 2
    thud = np.sin(sweep(t, 90, 35, 0.5)) * env(t, 0.002, 0.12) * 1.5
    return smack + squelch + thud


def whoosh():
    t = t_axis(0.7)
    n = rng.standard_normal(len(t))
    out = np.zeros(len(t))
    centers = 400 + 2600 * np.sin(np.pi * t / t[-1])
    for i in range(0, len(t), 2205):                       # sweep a band-pass in 50 ms chunks
        out[i:i + 2205] = bandpass(n[i:i + 2205], centers[i], 1.5)
    return out * np.sin(np.pi * t / t[-1]) ** 2 * 3


def shred():
    """A grinding crunch: rapid clicks of teeth biting through fluff."""
    t = t_axis(0.4)
    out = np.zeros(len(t))
    for k in range(14):
        s = int((k * 0.026 + rng.uniform(0, 0.008)) * SR)
        n = int(0.02 * SR)
        if s + n > len(out):
            break
        bite = bandpass(rng.standard_normal(n), rng.uniform(900, 2200), 2) * np.exp(-np.arange(n) / (0.004 * SR))
        out[s:s + n] += bite * 2.5
    out += lowpass(rng.standard_normal(len(t)), 300) * env(t, 0.01, 0.15) * 1.5
    return out


def save(name, x, gain=0.8, fade_out=True):
    x = np.asarray(x, dtype=np.float64)
    peak = np.max(np.abs(x)) or 1.0
    x = x / peak * gain
    if fade_out:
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
    save("Gunshot", gunshot(), 0.9)
    save("RocketLaunch", rocket_launch(), 0.85)
    save("Explosion", explosion(), 0.95)
    save("Cannon", cannon(), 0.95)
    save("Catapult", catapult(), 0.85)
    save("BlenderLoop", blender_loop(), 0.6, fade_out=False)
    save("Stab", stab(), 0.85)
    save("Splat", splat(), 0.9)
    save("Whoosh", whoosh(), 0.7)
    save("Shred", shred(), 0.85)
    # screams (each Fluffy plays them at its own pitch)
    save("Scream1", scream(1.3, lambda u: 720 + 330 * np.sin(np.minimum(u * 2.2, 1) * np.pi / 2) - 120 * u ** 3,
                           ["ah", "ah", "ow"], vib=7, vib_depth=0.05, rough=0.15), 0.8)
    save("Scream2", scream(1.15, lambda u: 820 + 750 * u ** 0.6, ["ah", "eh", "ee", "ee"],
                           vib=9, vib_depth=0.035, breath=0.18), 0.8)
    save("ScreamFall", scream(2.6, lambda u: 1150 - 620 * u ** 1.3, ["ah", "ah", "ow", "oo"],
                              vib=6, vib_depth=0.05, rough=0.1, shape=lambda u: 1 - 0.55 * u), 0.85)
    save("ScreamPanic", scream(1.7, lambda u: 950 + 180 * np.sin(2 * np.pi * 1.8 * u) + 120 * u,
                               ["ee", "ah", "ee", "ah", "ee"], vib=11, vib_depth=0.06, rough=0.25, stutter=0.7), 0.8)
    save("Yelp", scream(0.55, lambda u: 700 + 650 * np.sin(np.minimum(u * 3, 1) * np.pi / 2) - 300 * u,
                        ["ah", "ee"], vib=8, vib_depth=0.03, shape=lambda u: np.exp(-u * 1.5)), 0.75)
    save("Death", death(), 0.9)


if __name__ == "__main__":
    main()
