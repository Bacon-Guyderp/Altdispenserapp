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


def track(keys, n):
    """Piecewise-linear parameter track: keys = [(seconds, value), ...] sampled at SR, n samples long."""
    ks = np.array(keys, dtype=float)
    return np.interp(np.arange(n) / SR, ks[:, 0], ks[:, 1])


def formant_voice(sec, f0, amp, breath, sub, jit, formants, bubble=None):
    """Source-filter voice. A Rosenberg glottal pulse train (with jitter, shimmer and period-doubling
    'sub' for a strained, rough scream) plus aspiration noise that pulses with each cycle, through
    a cascade of time-varying formant resonators. Every argument after sec is a per-sample track;
    formants is a list of (freq track, bandwidth track). bubble: per-sample depth of a wet, random
    bubbling chop (the death rattle)."""
    n = int(sec * SR)
    jitter = lowpass(rng.standard_normal(n), 40)
    jitter /= np.std(jitter) + 1e-9
    t = np.arange(n) / SR
    drift = lowpass(rng.standard_normal(n), 3)
    drift /= np.std(drift) + 1e-9
    tremor = 0.025 * np.sin(2 * np.pi * 5.5 * t + 2.5 * np.sin(2 * np.pi * 0.8 * t)) + 0.02 * drift   # an unsteady, shaking voice
    f = f0 * (1 + jit * jitter + tremor)
    cyc = np.cumsum(f) / SR
    p = cyc % 1.0
    # Rosenberg pulse: opens over 40% of the cycle, closes over the next 20%, closed after
    g = np.where(p < 0.4, 0.5 * (1 - np.cos(np.pi * p / 0.4)), np.where(p < 0.6, np.cos(np.pi * (p - 0.4) / 0.4), 0.0))
    src = np.diff(g, prepend=0.0) * 40                          # radiated: the pulse's slope
    idx = np.floor(cyc).astype(int)
    shimmer = 1 + 0.12 * rng.standard_normal(idx.max() + 2)
    src *= shimmer[idx]
    flip = (lowpass(rng.standard_normal(n), 12) > 0).astype(float)         # the rasp comes and goes
    src *= 1 - sub * (0.35 + 0.5 * flip) * (idx % 2)            # every other pulse weaker: the vocal crack/rasp
    noise = bandpass(rng.standard_normal(n), 2500, 0.7) * (0.4 + 0.6 * g)
    x = src * amp + noise * breath
    if bubble is not None:
        chop = (lowpass(rng.standard_normal(n), 22) > 0.0).astype(float)
        chop = lowpass(chop, 60)
        x *= 1 - bubble * (1 - chop)
    out = x
    for ft, bt in formants:                                     # cascade of 2-pole resonators
        r = np.exp(-np.pi * bt / SR)
        b1 = 2 * r * np.cos(2 * np.pi * ft / SR)
        b2 = -r * r
        g0 = 1 - r
        y = np.zeros(n)
        y1 = y2 = 0.0
        for i in range(n):
            o = g0[i] * out[i] + b1[i] * y1 + b2[i] * y2
            y2, y1 = y1, o
            y[i] = o
        out = y
    return out / (np.max(np.abs(out)) + 1e-9)


def reverb(x, wet=0.16):
    """A small Schroeder room (4 combs, 2 all-passes) so it sounds like it happened somewhere."""
    def comb(x, d, g):
        y = np.copy(x)
        for i in range(d, len(y)):
            y[i] += g * y[i - d]
        return y

    def allpass(x, d, g):
        y = np.zeros_like(x)
        for i in range(len(x)):
            xd = x[i - d] if i >= d else 0.0
            yd = y[i - d] if i >= d else 0.0
            y[i] = -g * x[i] + xd + g * yd
        return y
    tail = np.concatenate([x, np.zeros(int(0.6 * SR))])
    w = sum(comb(tail, int(SR * ms / 1000), 0.72) for ms in (29.7, 37.1, 41.1, 43.7)) / 4
    w = allpass(allpass(w, int(SR * 0.005), 0.7), int(SR * 0.0017), 0.7)
    return tail + wet * w / (np.max(np.abs(w)) + 1e-9) * np.max(np.abs(x))


def death():
    """A human death scream: a sharp gasp, a ragged full-throated "AAAAAGH" that cracks, strangles
    into choking, a wet death rattle, a last breath out, and the body hitting the floor."""
    sec = 3.9
    n = int(sec * SR)
    f0 = track([(0, 300), (0.26, 340), (0.42, 560), (0.7, 610), (1.05, 640), (1.18, 880), (1.28, 650),   # crack at 1.2 s
                (1.6, 600), (1.9, 560), (2.05, 330), (2.2, 160), (2.3, 95), (2.9, 78), (3.2, 70), (3.9, 65)], n)
    amp = track([(0, 0), (0.24, 0), (0.3, 0.8), (0.45, 1.0), (1.6, 0.95), (1.9, 0.8), (1.98, 0.2), (2.04, 0.55),
                 (2.12, 0.08), (2.18, 0.25), (2.28, 0.1), (2.9, 0.07), (3.1, 0.01), (3.9, 0)], n)
    breath = track([(0, 0), (0.03, 2.2), (0.2, 1.6), (0.26, 0.2), (0.5, 0.35), (1.9, 0.45), (2.2, 0.3), (2.9, 0.25),
                    (3.05, 0.45), (3.6, 0.1), (3.9, 0)], n)
    sub = track([(0, 0), (0.4, 0.15), (1.0, 0.35), (1.6, 0.55), (1.95, 0.9), (2.3, 0.6), (3.9, 0.6)], n)
    jit = track([(0, 0.004), (1.0, 0.008), (1.8, 0.015), (2.0, 0.04), (2.3, 0.08), (3.9, 0.1)], n)
    bubble = track([(0, 0), (2.2, 0), (2.3, 0.85), (2.9, 0.9), (3.05, 0.3), (3.9, 0)], n)
    # vowels: gasp "hh", then "AA" opening toward a strained "AE", choking back to "UH", gurgling "O", breath out
    F1 = track([(0, 500), (0.3, 800), (0.5, 980), (1.6, 1000), (1.95, 760), (2.2, 520), (2.9, 400), (3.9, 450)], n)
    F2 = track([(0, 1500), (0.3, 1300), (0.5, 1450), (1.2, 1650), (1.6, 1550), (1.95, 1250), (2.2, 950), (2.9, 800), (3.9, 1200)], n)
    F3 = track([(0, 2600), (0.5, 2700), (1.6, 2850), (2.2, 2500), (3.9, 2500)], n)
    F4 = track([(0, 3500), (3.9, 3600)], n)
    B = lambda a, b: track([(0, a), (2.0, a), (2.3, b), (3.9, b)], n)
    v = formant_voice(sec, f0, amp, breath, sub, jit,
                      [(F1, B(90, 160)), (F2, B(110, 200)), (F3, B(170, 300)), (F4, B(250, 400))], bubble)
    v = np.tanh(v * 1.3)                                         # a throat pushed to its limit
    # the body hits the floor during the gurgle
    th = t_axis(0.5)
    thud = np.sin(sweep(th, 95, 38, 0.5)) * env(th, 0.002, 0.11) * 0.45
    thud += lowpass(rng.standard_normal(len(th)), 450) * env(th, 0.001, 0.05) * 0.3
    s0 = int(2.35 * SR)
    v[s0:s0 + len(th)] += thud[:n - s0]
    return reverb(v)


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


def human_scream(sec, f0_keys, amp_keys, F1k, F2k, sub=0.3, seed_breath=0.35):
    """An adult human screaming (for the Other Side): a real-sized voice through formant_voice."""
    n = int(sec * SR)
    f0 = track(f0_keys, n)
    amp = track(amp_keys, n)
    breath = track([(0, 1.6), (0.12, seed_breath), (sec, seed_breath)], n)
    sb = track([(0, 0.1), (sec * 0.5, sub), (sec, sub * 1.4)], n)
    jit = track([(0, 0.006), (sec, 0.02)], n)
    F1 = track(F1k, n)
    F2 = track(F2k, n)
    F3 = track([(0, 2700), (sec, 2800)], n)
    F4 = track([(0, 3600), (sec, 3700)], n)
    v = formant_voice(sec, f0, amp, breath, sb, jit, [(F1, 110 + F1 * 0), (F2, 130 + F2 * 0), (F3, 200 + F3 * 0), (F4, 300 + F4 * 0)])
    return reverb(np.tanh(v * 1.4), 0.25)


def giggle():
    """An evil little Fluffy giggle: "hee-hee-hee-hehehe", each syllable a bit lower."""
    sec = 1.5
    n = int(sec * SR)
    starts = [0.0, 0.17, 0.34, 0.5, 0.62, 0.74, 0.86, 0.98]
    f0k, ampk, brk = [], [], []
    for i, s0 in enumerate(starts):
        f = 900 - i * 38
        f0k += [(s0, f * 1.08), (s0 + 0.09, f)]
        ampk += [(s0, 0), (s0 + 0.025, 0), (s0 + 0.04, 1.0 - i * 0.06), (s0 + 0.09, 0.6), (s0 + 0.11, 0)]
        brk += [(s0, 0), (s0 + 0.012, 1.4), (s0 + 0.035, 0.15), (s0 + 0.11, 0)]
    f0k.append((sec, 600)); ampk.append((sec, 0)); brk.append((sec, 0))
    v = formant_voice(sec, track(f0k, n), track(ampk, n), track(brk, n), track([(0, 0.05), (sec, 0.05)], n),
                      track([(0, 0.006), (sec, 0.006)], n),
                      [(track([(0, 450), (sec, 450)], n), track([(0, 90), (sec, 90)], n)),
                       (track([(0, 2300), (sec, 2300)], n), track([(0, 140), (sec, 140)], n)),
                       (track([(0, 3200), (sec, 3200)], n), track([(0, 220), (sec, 220)], n))])
    return reverb(v, 0.12)


def drone():
    """The Other Side's air: a low, uneasy hum with a slow beat and a moaning wind. Loops seamlessly."""
    sec = 8.0
    t = t_axis(sec)
    hum = sum(a * np.sin(2 * np.pi * f * t) for f, a in ((41.0, 0.5), (41.5, 0.4), (61.5, 0.25), (82.25, 0.15), (123.0, 0.06)))
    n = len(t)
    wind = rng.standard_normal(n)
    # filter three copies end to end and keep the middle one, so the filtered noise loops seamlessly
    loop = lambda f: f(np.tile(wind, 3))[n:2 * n]
    moan = loop(lambda x: bandpass(x, 420, 6)) * (0.6 + 0.4 * np.sin(2 * np.pi * t / sec * 2)) * 0.9
    low = loop(lambda x: lowpass(x, 180)) * 0.8
    return hum * 0.6 + moan + low


def black_hole_hum():
    """A black hole's roar: a deep, slowly beating sub-bass with a hiss of infalling gas. Loops."""
    sec = 6.0
    t = t_axis(sec)
    n = len(t)
    hum = sum(a * np.sin(2 * np.pi * f * t + ph) for f, a, ph in ((30.0, 0.7, 0), (30.5, 0.6, 1.0), (45.0, 0.3, 2.0), (60.5, 0.15, 0.5)))
    noise = rng.standard_normal(n)
    loop = lambda f: f(np.tile(noise, 3))[n:2 * n]
    rumble = loop(lambda x: lowpass(x, 90)) * 1.4
    hiss = loop(lambda x: bandpass(x, 1800, 1.5)) * 0.12 * (0.7 + 0.3 * np.sin(2 * np.pi * t / sec * 3))
    return hum + rumble + hiss


def swallow():
    """Something crossing the event horizon: a falling whoosh, a stretched groan, a deep boom."""
    sec = 2.2
    t = t_axis(sec)
    sw = np.sin(sweep(t, 900, 40, 0.6)) * np.exp(-t * 1.2) * 0.6
    air = lowpass(rng.standard_normal(len(t)), 2500) * np.exp(-((t - 0.3) / 0.25) ** 2) * 0.5
    boom_t = np.clip(t - 0.75, 0, None)
    boom = np.sin(sweep(boom_t, 70, 22, 0.5)) * np.exp(-boom_t * 2.2) * (t > 0.75) * 1.0
    boom += lowpass(rng.standard_normal(len(t)), 200) * np.exp(-boom_t * 3) * (t > 0.75) * 0.5
    return reverb(sw + air + boom, 0.3)


def washer_loop():
    """An industrial washer mid-cycle: motor hum, water sloshing back and forth as the drum turns. Loops."""
    sec = 4.0
    t = t_axis(sec)
    n = len(t)
    noise = rng.standard_normal(n)
    loop = lambda f: f(np.tile(noise, 3))[n:2 * n]
    motor = sum(a * np.sin(2 * np.pi * f * t) for f, a in ((50.0, 0.4), (100.0, 0.25), (150.0, 0.08)))
    slosh_env = np.clip(np.sin(2 * np.pi * t / 1.0), 0, None) ** 2      # one slosh a second (the drum turns)
    slosh = loop(lambda x: bandpass(x, 600, 1.2)) * (0.15 + 0.85 * slosh_env)
    gurgle = loop(lambda x: bandpass(x, 1400, 4)) * 0.3 * (0.5 + 0.5 * np.sin(2 * np.pi * 7 * t))
    return motor * 0.5 + slosh + gurgle * slosh_env


def dryer_loop():
    """A big tumble dryer: a low rumble, rushing hot air, and something heavy thumping round. Loops."""
    sec = 3.0
    t = t_axis(sec)
    n = len(t)
    noise = rng.standard_normal(n)
    loop = lambda f: f(np.tile(noise, 3))[n:2 * n]
    rumble = loop(lambda x: lowpass(x, 120)) * 1.2 + 0.3 * np.sin(2 * np.pi * 45 * t)
    air = loop(lambda x: bandpass(x, 2200, 0.8)) * 0.25
    thumps = np.zeros(n)
    th = t_axis(0.25)
    one = np.sin(sweep(th, 120, 50, 0.5)) * env(th, 0.003, 0.06)
    for k in range(4):                                   # four thumps per loop: once a turn
        s0 = int((k * 0.75 + 0.1) * SR)
        thumps[s0:s0 + len(one)] += one * (0.9 if k % 2 == 0 else 0.7)
    return rumble + air + thumps * 1.4


def ding():
    """The cycle's done: a bright two-note chime."""
    t = t_axis(1.4)
    a = np.sin(2 * np.pi * 1318.5 * t) * env(t, 0.003, 0.5)
    b = np.sin(2 * np.pi * 1046.5 * t) * env(np.clip(t - 0.22, 0, None), 0.003, 0.6) * (t > 0.22)
    return (a + b + 0.2 * np.sin(2 * np.pi * 2637 * t) * env(t, 0.003, 0.2)) * 0.6


def saw_loop():
    """A circular saw blade spinning free: a high whine with a buzzing edge. Loops."""
    sec = 2.0
    t = t_axis(sec)
    n = len(t)
    whine = sum(a * np.sin(2 * np.pi * f * t) for f, a in ((440.0, 0.5), (880.0, 0.35), (1320.0, 0.2), (2200.0, 0.1)))
    buzz = ((t * 110.0) % 1.0) * 2 - 1
    noise = rng.standard_normal(n)
    hiss = lowpass(np.tile(noise, 3), 6000)[n:2 * n] * 0.15
    wob = 1 + 0.15 * np.sin(2 * np.pi * 4 * t)
    return np.tanh((whine + 0.25 * buzz) * wob * 1.5) + hiss


def buzzer():
    """A harsh game-show 'wrong' buzzer."""
    t = t_axis(0.8)
    x = np.sign(np.sin(2 * np.pi * 110 * t)) * 0.6 + np.sign(np.sin(2 * np.pi * 116 * t)) * 0.4
    return lowpass(x, 3000) * np.clip((0.8 - t) / 0.05, 0, 1) * np.clip(t / 0.01, 0, 1)


def music_box():
    """A sweet little music-box tune for 'GREEN: go'. Four bars, original."""
    notes = [72, 76, 79, 76, 74, 77, 81, 77, 76, 79, 84, 79, 77, 74, 72, 72]
    step = 0.22
    sec = step * len(notes) + 1.0
    t = t_axis(sec)
    out = np.zeros(len(t))
    for i, m in enumerate(notes):
        f = 440 * 2 ** ((m - 69) / 12)
        s0 = int(i * step * SR)
        tt = t[:len(t) - s0]
        tone = (np.sin(2 * np.pi * f * tt) + 0.3 * np.sin(2 * np.pi * f * 2.01 * tt) + 0.1 * np.sin(2 * np.pi * f * 4.2 * tt))
        out[s0:] += tone * env(tt, 0.002, 0.35)
    return out


def coins():
    """A shower of coins: lots of little metallic pings."""
    sec = 1.6
    t = t_axis(sec)
    out = np.zeros(len(t))
    for k in range(26):
        s0 = int(rng.uniform(0, 1.1) * SR)
        f = rng.uniform(2500, 5200)
        tt = t[:len(t) - s0]
        out[s0:] += (np.sin(2 * np.pi * f * tt) + 0.5 * np.sin(2 * np.pi * f * 1.48 * tt)) * env(tt, 0.001, 0.08) * rng.uniform(0.3, 1)
    return out


def fanfare():
    """A cheesy jackpot fanfare: a rising arpeggio and a held chord."""
    seq = [(60, 0.0, 0.15), (64, 0.15, 0.15), (67, 0.3, 0.15), (72, 0.45, 1.2), (76, 0.45, 1.2), (79, 0.45, 1.2)]
    sec = 2.0
    t = t_axis(sec)
    out = np.zeros(len(t))
    for m, st, ln in seq:
        f = 440 * 2 ** ((m - 69) / 12)
        s0 = int(st * SR)
        tt = t[:len(t) - s0]
        saw_ = ((tt * f) % 1.0) * 2 - 1
        e = np.clip(tt / 0.01, 0, 1) * np.clip((ln - tt) / 0.1, 0, 1)
        out[s0:] += lowpass(saw_, 2500) * e
    return out


def tick():
    """One click of a prize wheel's flapper."""
    t = t_axis(0.06)
    return (lowpass(rng.standard_normal(len(t)), 4000) * 0.6 + np.sin(2 * np.pi * 1800 * t)) * env(t, 0.0005, 0.012)


def zap():
    """An electric zap: crackling, buzzing, a falling hum."""
    t = t_axis(0.9)
    crackle = rng.standard_normal(len(t)) * (rng.random(len(t)) < 0.08) * 2.5
    buzz = np.sign(np.sin(sweep(t, 160, 60, 1))) * 0.5
    return lowpass(crackle + buzz, 7000) * env(t, 0.003, 0.35)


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
    # the Other Side (new sounds go last so the random draws above, and the older files, stay the same)
    save("HumanScream1", human_scream(2.4, [(0, 190), (0.15, 240), (0.4, 420), (1.4, 460), (1.6, 520), (2.0, 380), (2.4, 300)],
                                      [(0, 0), (0.12, 0), (0.2, 0.9), (1.8, 1.0), (2.2, 0.5), (2.4, 0)],
                                      [(0, 600), (0.3, 850), (2.4, 800)], [(0, 1300), (0.3, 1250), (1.5, 1500), (2.4, 1200)]), 0.85)
    save("HumanScream2", human_scream(2.0, [(0, 380), (0.15, 520), (0.5, 760), (1.2, 820), (1.6, 700), (2.0, 520)],
                                      [(0, 0), (0.1, 0), (0.16, 1.0), (0.6, 0.7), (0.7, 1.0), (1.2, 0.75), (1.3, 1.0), (1.8, 0.6), (2.0, 0)],
                                      [(0, 500), (0.3, 900), (2.0, 850)], [(0, 1800), (0.3, 1500), (1.2, 2000), (2.0, 1700)], sub=0.2), 0.85)
    save("HumanScream3", human_scream(1.6, [(0, 260), (0.1, 330), (0.3, 300), (0.5, 340), (0.8, 290), (1.1, 330), (1.6, 240)],
                                      [(0, 0), (0.08, 0.9), (0.3, 0.2), (0.38, 1.0), (0.6, 0.15), (0.7, 0.9), (1.0, 0.2), (1.1, 0.8), (1.6, 0)],
                                      [(0, 400), (0.2, 500), (1.6, 450)], [(0, 900), (0.2, 1000), (1.6, 900)], sub=0.45), 0.8)   # "NO, NO, NO-"
    save("Giggle", giggle(), 0.75)
    save("OtherSideDrone", drone(), 0.55, fade_out=False)
    save("BlackHoleHum", black_hole_hum(), 0.7, fade_out=False)
    save("Swallow", swallow(), 0.9)
    save("WasherLoop", washer_loop(), 0.6, fade_out=False)
    save("DryerLoop", dryer_loop(), 0.6, fade_out=False)
    save("Ding", ding(), 0.6)
    save("SawLoop", saw_loop(), 0.55, fade_out=False)
    save("Buzzer", buzzer(), 0.7)
    save("MusicBox", music_box(), 0.6)
    save("Coins", coins(), 0.7)
    save("Fanfare", fanfare(), 0.7)
    save("Tick", tick(), 0.6)
    save("Zap", zap(), 0.8)


if __name__ == "__main__":
    main()
