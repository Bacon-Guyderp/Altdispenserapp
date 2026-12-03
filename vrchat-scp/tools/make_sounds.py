"""Synthesises every sound effect in the world (no recordings, so nothing to license):

  siren    breach klaxon (loops)          door     pneumatic door hiss + clunk
  zap      stun-gun shot                  beep     sound-decoy beep
  click    console button                 machine  SCP-914's clockwork running (8 s)
  scream   SCP-096 triggered              growl    SCP-682 / SCP-939
  death    "you died" sting               sting    infected / dragged away sting
  scrape   SCP-173's concrete scrape      laugh    SCP-106's low rumble

Writes 22 kHz mono 16-bit WAVs to Assets/SCPFoundation/Audio/ (Unity compresses them to Vorbis).

  python make_sounds.py
"""
import os, wave
import numpy as np

SR = 22050
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(os.path.dirname(HERE), "Assets", "SCPFoundation", "Audio")
rng = np.random.default_rng(19)


def t(sec):
    return np.arange(int(SR * sec)) / SR


def env(n, attack=0.01, release=0.1):
    e = np.ones(n)
    a, r = int(SR * attack), int(SR * release)
    if a: e[:a] = np.linspace(0, 1, a)
    if r: e[-r:] = np.minimum(e[-r:], np.linspace(1, 0, r))
    return e


def tone(freq, x):
    phase = 2 * np.pi * np.cumsum(np.broadcast_to(freq, x.shape)) / SR
    return np.sin(phase)


def lowpass(x, k):
    k = max(1, int(k))
    return np.convolve(x, np.ones(k) / k, mode="same")


def noise(n):
    return rng.uniform(-1, 1, n)


def save(name, x, gain=0.8):
    x = np.asarray(x, dtype=np.float64)
    x = x / (np.max(np.abs(x)) + 1e-9) * gain
    data = (x * 32767).astype("<i2").tobytes()
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data)


def main():
    os.makedirs(OUT, exist_ok=True)

    # siren: two-tone klaxon that loops seamlessly (2 s, whole cycles)
    x = t(2.0)
    f = np.where((x % 1.0) < 0.5, 620.0, 470.0)
    s = 0.6 * np.sign(tone(f, x)) * 0.5 + 0.5 * tone(f, x) + 0.2 * tone(f * 2, x)
    save("siren", lowpass(s, 6), 0.7)

    # door: hiss sweeping down, then a clunk
    x = t(0.9)
    hiss = lowpass(noise(len(x)), 3) * np.exp(-x * 3.5) * env(len(x), 0.02, 0.2)
    clunk = np.zeros(len(x))
    c0 = int(SR * 0.7)
    cx = t(0.2)
    clunk[c0:c0 + len(cx)] = tone(70 * np.exp(-cx * 4), cx) * np.exp(-cx * 25)
    save("door", hiss * 0.6 + clunk, 0.7)

    # zap
    x = t(0.25)
    save("zap", (np.sign(tone(1800 * np.exp(-x * 9) + 200, x)) * 0.5 + noise(len(x)) * 0.4) * np.exp(-x * 14), 0.6)

    # spray: a fire extinguisher's short hiss
    x = t(0.4)
    save("spray", lowpass(noise(len(x)), 1.5) * env(len(x), 0.01, 0.15), 0.5)

    # beep
    x = t(0.18)
    save("beep", tone(1400, x) * env(len(x), 0.005, 0.04), 0.7)

    # click
    x = t(0.06)
    save("click", lowpass(noise(len(x)), 2) * np.exp(-x * 90) + tone(2400, x) * np.exp(-x * 120) * 0.5, 0.6)

    # machine: ticking clockwork + grinding hum + a bell at the end (8 s)
    x = t(8.0)
    tick = np.zeros(len(x))
    for k in range(int(8.0 * 6)):
        i = int(SR * k / 6)
        n = min(len(x) - i, int(SR * 0.05))
        tick[i:i + n] += noise(n) * np.exp(-np.arange(n) / SR * 120) * (1.0 if k % 2 else 0.6)
    grind = lowpass(noise(len(x)), 40) * (0.5 + 0.5 * np.sin(2 * np.pi * 1.5 * x)) * 2.5
    hum = tone(55 + 5 * np.sin(2 * np.pi * 0.3 * x), x) * 0.4
    bell = np.zeros(len(x))
    b0 = int(SR * 7.2)
    bx = t(0.8)
    bell[b0:b0 + len(bx)] = (tone(880, bx) + 0.5 * tone(1320, bx)) * np.exp(-bx * 5)
    save("machine", (tick + grind + hum) * env(len(x), 0.3, 0.5) + bell * 0.8, 0.75)

    # scream: harsh, wavering high wail with noise
    x = t(3.0)
    f = 520 + 140 * np.sin(2 * np.pi * 5.5 * x) + 200 * x
    s = np.tanh(3 * (tone(f, x) + 0.6 * tone(f * 1.5, x))) + lowpass(noise(len(x)), 2) * 0.5
    save("scream", s * env(len(x), 0.15, 0.6), 0.85)

    # growl: low rough rumble
    x = t(1.8)
    f = 65 + 15 * np.sin(2 * np.pi * 3 * x)
    s = np.tanh(2.5 * tone(f, x)) * (0.6 + 0.4 * lowpass(noise(len(x)), 300) * 4) + lowpass(noise(len(x)), 25) * 1.5
    save("growl", s * env(len(x), 0.1, 0.5), 0.8)

    # death sting: descending dissonant chord
    x = t(1.6)
    s = sum(tone(f0 * np.exp(-x * 0.6), x) for f0 in (220, 233, 311)) * np.exp(-x * 2)
    save("death", s + lowpass(noise(len(x)), 4) * np.exp(-x * 8) * 0.8, 0.75)

    # sting: short high stab
    x = t(0.9)
    s = (tone(740, x) + tone(784, x) + 0.5 * tone(1480, x)) * np.exp(-x * 4)
    save("sting", s, 0.6)

    # scrape: gritty concrete on concrete
    x = t(0.7)
    s = lowpass(noise(len(x)), 8) * (0.6 + 0.4 * np.abs(np.sin(2 * np.pi * 23 * x))) * env(len(x), 0.05, 0.25)
    save("scrape", s, 0.7)

    # laugh: SCP-106's deep, slow, wet rumble
    x = t(2.5)
    pulses = (np.sin(2 * np.pi * 3.2 * x) > 0.3).astype(float)
    pulses = lowpass(pulses, SR * 0.03)
    s = (tone(48 + 6 * np.sin(2 * np.pi * 0.7 * x), x) + lowpass(noise(len(x)), 60) * 3) * pulses
    save("laugh", s * env(len(x), 0.2, 0.6), 0.8)

    # guns (their own random stream, so the sounds above don't change)
    g = np.random.default_rng(207)
    x = t(0.35)
    crack = g.uniform(-1, 1, len(x)) * np.exp(-x * 30)
    thump = tone(110 * np.exp(-x * 6), x) * np.exp(-x * 18)
    save("shot", lowpass(crack, 2) * 0.8 + thump * 0.7, 0.85)
    x = t(0.6)
    crack = g.uniform(-1, 1, len(x)) * np.exp(-x * 14)
    thump = tone(70 * np.exp(-x * 4), x) * np.exp(-x * 9)
    save("heavyshot", lowpass(crack, 4) * 0.8 + thump, 0.9)
    x = t(0.7)
    r = np.zeros(len(x))
    for at, f in ((0.05, 900), (0.45, 1300)):
        i, n = int(SR * at), int(SR * 0.08)
        cx = t(0.08)
        r[i:i + n] += lowpass(g.uniform(-1, 1, n), 2) * np.exp(-cx * 60) + tone(f, cx) * np.exp(-cx * 80) * 0.6
    save("reload", r, 0.6)
    x = t(0.08)
    save("dry", tone(2000, x) * np.exp(-x * 120) + lowpass(g.uniform(-1, 1, len(x)), 2) * np.exp(-x * 150) * 0.5, 0.5)

    names = sorted(os.listdir(OUT))
    print("wrote", ", ".join(names), f"({sum(os.path.getsize(os.path.join(OUT, n)) for n in names) / 1e6:.1f} MB)")


if __name__ == "__main__":
    main()
