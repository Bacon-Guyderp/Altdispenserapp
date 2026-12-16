'use strict';
// WAV reading/writing, synthesized sound effects and background music, and the final mix.
// Everything is generated here so the app ships with no audio files of its own.

const SR = 44100;

function readWav(buf) {
  if (buf.toString('ascii', 0, 4) !== 'RIFF' || buf.toString('ascii', 8, 12) !== 'WAVE') throw new Error('Not a WAV file');
  let off = 12;
  let fmt = null;
  let data = null;
  while (off + 8 <= buf.length) {
    const id = buf.toString('ascii', off, off + 4);
    let size = buf.readUInt32LE(off + 4);
    const body = off + 8;
    if (body + size > buf.length) size = buf.length - body; // tolerate streaming writers that leave size unset
    if (id === 'fmt ') {
      let format = buf.readUInt16LE(body);
      if (format === 0xfffe && size >= 26) format = buf.readUInt16LE(body + 24);
      fmt = { format, channels: buf.readUInt16LE(body + 2), sampleRate: buf.readUInt32LE(body + 4), bits: buf.readUInt16LE(body + 14) };
    } else if (id === 'data') {
      data = buf.subarray(body, body + size);
    }
    off = body + size + (size & 1);
  }
  if (!fmt || !data) throw new Error('WAV missing fmt or data');
  const bytes = fmt.bits / 8;
  const frames = Math.floor(data.length / (bytes * fmt.channels));
  const out = new Float32Array(frames);
  for (let i = 0; i < frames; i++) {
    let sum = 0;
    for (let c = 0; c < fmt.channels; c++) {
      const p = (i * fmt.channels + c) * bytes;
      let v;
      if (fmt.format === 3 && fmt.bits === 32) v = data.readFloatLE(p);
      else if (fmt.bits === 16) v = data.readInt16LE(p) / 32768;
      else if (fmt.bits === 8) v = (data[p] - 128) / 128;
      else if (fmt.bits === 24) v = data.readIntLE(p, 3) / 8388608;
      else if (fmt.bits === 32) v = data.readInt32LE(p) / 2147483648;
      else v = 0;
      sum += v;
    }
    out[i] = sum / fmt.channels;
  }
  return { sampleRate: fmt.sampleRate, samples: out };
}

function resample(samples, from, to = SR) {
  if (from === to) return samples;
  const ratio = from / to;
  const n = Math.floor(samples.length / ratio);
  const out = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    const x = i * ratio;
    const i0 = Math.floor(x);
    const f = x - i0;
    const a = samples[i0] || 0;
    const b = samples[i0 + 1] !== undefined ? samples[i0 + 1] : a;
    out[i] = a + (b - a) * f;
  }
  return out;
}

// Stereo 16-bit PCM WAV from left/right Float32 arrays (right may equal left).
function writeWav(left, right = left, sampleRate = SR) {
  const n = left.length;
  const buf = Buffer.alloc(44 + n * 4);
  buf.write('RIFF', 0, 'ascii');
  buf.writeUInt32LE(36 + n * 4, 4);
  buf.write('WAVE', 8, 'ascii');
  buf.write('fmt ', 12, 'ascii');
  buf.writeUInt32LE(16, 16);
  buf.writeUInt16LE(1, 20);
  buf.writeUInt16LE(2, 22);
  buf.writeUInt32LE(sampleRate, 24);
  buf.writeUInt32LE(sampleRate * 4, 28);
  buf.writeUInt16LE(4, 32);
  buf.writeUInt16LE(16, 34);
  buf.write('data', 36, 'ascii');
  buf.writeUInt32LE(n * 4, 40);
  for (let i = 0; i < n; i++) {
    buf.writeInt16LE(Math.round(Math.max(-1, Math.min(1, left[i])) * 32767), 44 + i * 4);
    buf.writeInt16LE(Math.round(Math.max(-1, Math.min(1, right[i])) * 32767), 46 + i * 4);
  }
  return buf;
}

// Where speech starts and ends (skips the silence TTS engines pad with).
function speechBounds(samples, sampleRate) {
  const win = Math.floor(sampleRate * 0.02);
  const thr = 0.015;
  let start = 0;
  let end = samples.length;
  for (let i = 0; i + win < samples.length; i += win) {
    let peak = 0;
    for (let j = 0; j < win; j++) peak = Math.max(peak, Math.abs(samples[i + j]));
    if (peak > thr) { start = i; break; }
  }
  for (let i = samples.length - win; i > start; i -= win) {
    let peak = 0;
    for (let j = 0; j < win; j++) peak = Math.max(peak, Math.abs(samples[i + j]));
    if (peak > thr) { end = i + win; break; }
  }
  return { start: start / sampleRate, end: end / sampleRate };
}

// ------------------------------------------------------------------ synthesis

function rng(seed) {
  let s = seed >>> 0 || 1;
  return () => {
    s ^= s << 13; s >>>= 0;
    s ^= s >>> 17;
    s ^= s << 5; s >>>= 0;
    return (s / 4294967296) * 2 - 1;
  };
}

function lowpass(samples, cutoffFn) {
  let y = 0;
  for (let i = 0; i < samples.length; i++) {
    const fc = typeof cutoffFn === 'function' ? cutoffFn(i / SR) : cutoffFn;
    const a = 1 - Math.exp((-2 * Math.PI * fc) / SR);
    y += a * (samples[i] - y);
    samples[i] = y;
  }
  return samples;
}

const SFX = {
  whoosh() {
    const d = 0.7, n = Math.floor(d * SR), out = new Float32Array(n), r = rng(7);
    for (let i = 0; i < n; i++) out[i] = r();
    lowpass(out, (t) => 300 + 3500 * Math.sin(Math.PI * Math.min(1, t / d)));
    for (let i = 0; i < n; i++) { const t = i / n; out[i] *= Math.sin(Math.PI * t) ** 2 * 1.6; }
    return out;
  },
  thud() {
    const d = 0.6, n = Math.floor(d * SR), out = new Float32Array(n), r = rng(3);
    let ph = 0;
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      ph += (2 * Math.PI * (40 + 70 * Math.exp(-t * 18))) / SR;
      out[i] = Math.sin(ph) * Math.exp(-t * 7) + r() * 0.3 * Math.exp(-t * 40);
    }
    return out;
  },
  pop() {
    const d = 0.18, n = Math.floor(d * SR), out = new Float32Array(n);
    let ph = 0;
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      ph += (2 * Math.PI * (900 - 2500 * t)) / SR;
      out[i] = Math.sin(ph) * Math.exp(-t * 30) * 0.7;
    }
    return out;
  },
  boom() {
    const d = 2.2, n = Math.floor(d * SR), out = new Float32Array(n), r = rng(11);
    for (let i = 0; i < n; i++) out[i] = r();
    lowpass(out, (t) => 120 + 2500 * Math.exp(-t * 5));
    let ph = 0;
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      ph += (2 * Math.PI * (30 + 50 * Math.exp(-t * 6))) / SR;
      out[i] = (out[i] * 2.2 + Math.sin(ph) * 0.9) * Math.exp(-t * 2.2) * Math.min(1, t * 200);
    }
    return out;
  },
  ding() {
    const d = 1.2, n = Math.floor(d * SR), out = new Float32Array(n);
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      out[i] = (Math.sin(2 * Math.PI * 1318 * t) * 0.5 + Math.sin(2 * Math.PI * 2637 * t) * 0.2 + Math.sin(2 * Math.PI * 1976 * t) * 0.15) * Math.exp(-t * 4) * 0.6;
    }
    return out;
  },
  riser() {
    const d = 2.0, n = Math.floor(d * SR), out = new Float32Array(n), r = rng(5);
    let ph = 0;
    for (let i = 0; i < n; i++) out[i] = r() * 0.5;
    lowpass(out, (t) => 200 + 5000 * (t / d) ** 2);
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      ph += (2 * Math.PI * (150 + 650 * (t / d) ** 2)) / SR;
      out[i] = (out[i] + Math.sin(ph) * 0.25) * (t / d) ** 1.5;
    }
    return out;
  },
  crunch() {
    const d = 0.45, n = Math.floor(d * SR), out = new Float32Array(n), r = rng(19);
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const grain = Math.sin(t * 160) > 0.2 ? 1 : 0.2;
      out[i] = r() * grain * Math.exp(-t * 8) * 0.8;
    }
    return lowpass(out, 3000);
  },
  splash() {
    const d = 1.0, n = Math.floor(d * SR), out = new Float32Array(n), r = rng(23);
    for (let i = 0; i < n; i++) out[i] = r();
    lowpass(out, (t) => 4000 * Math.exp(-t * 3) + 300);
    for (let i = 0; i < n; i++) { const t = i / SR; out[i] *= Math.exp(-t * 3.5) * Math.min(1, t * 60); }
    return out;
  },
  heartbeat() {
    const d = 1.6, n = Math.floor(d * SR), out = new Float32Array(n);
    const beat = (t0, amp) => {
      let ph = 0;
      for (let i = Math.floor(t0 * SR); i < n; i++) {
        const t = i / SR - t0;
        if (t > 0.3) break;
        ph += (2 * Math.PI * (55 + 40 * Math.exp(-t * 30))) / SR;
        out[i] += Math.sin(ph) * Math.exp(-t * 18) * amp;
      }
    };
    beat(0, 1); beat(0.25, 0.7); beat(0.8, 1); beat(1.05, 0.7);
    return out;
  },
  glitch() {
    const d = 0.5, n = Math.floor(d * SR), out = new Float32Array(n), r = rng(31);
    for (let i = 0; i < n; i++) {
      const seg = Math.floor(i / (SR * 0.04));
      const tone = Math.sin((2 * Math.PI * (200 + (seg % 5) * 180) * i) / SR) > 0 ? 0.4 : -0.4;
      out[i] = (seg % 3 === 0 ? r() * 0.5 : tone) * (1 - i / n);
    }
    return out;
  },
};

// Procedural background music: a slow pad over a pulse, in a minor or major key.
function music(mood, duration) {
  const n = Math.ceil(duration * SR);
  const L = new Float32Array(n);
  const R = new Float32Array(n);
  if (mood === 'none') return { L, R };
  const cfg = {
    mystery: { bpm: 80, root: 110, prog: [[0, 3, 7], [-4, 0, 3], [-2, 2, 5], [-5, -2, 2]], pulse: 0.35, bright: 900 },
    tense: { bpm: 100, root: 98, prog: [[0, 3, 7], [1, 4, 8], [0, 3, 7], [-1, 3, 6]], pulse: 0.5, bright: 700 },
    upbeat: { bpm: 112, root: 130.8, prog: [[0, 4, 7], [-3, 0, 4], [5, 9, 12], [7, 11, 14]], pulse: 0.45, bright: 2200 },
    epic: { bpm: 90, root: 98, prog: [[0, 3, 7], [-4, 0, 3], [-7, -3, 0], [-2, 2, 5]], pulse: 0.55, bright: 1400 },
  }[mood] || null;
  if (!cfg) return { L, R };
  const beat = 60 / cfg.bpm;
  const bar = beat * 4;
  const hz = (semi) => cfg.root * Math.pow(2, semi / 12);
  const r = rng(99);
  let lp = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    const chord = cfg.prog[Math.floor(t / (bar * 2)) % cfg.prog.length];
    let pad = 0;
    for (let k = 0; k < chord.length; k++) {
      const f = hz(chord[k]);
      pad += Math.sin(2 * Math.PI * f * t + k) * 0.5 + Math.sin(2 * Math.PI * f * 1.003 * t) * 0.35 + Math.sin(2 * Math.PI * f * 2 * t) * 0.12;
    }
    pad /= chord.length;
    // gentle swell per chord
    const cpos = (t % (bar * 2)) / (bar * 2);
    pad *= 0.55 + 0.45 * Math.sin(Math.PI * Math.min(1, cpos * 1.2 + 0.05));
    // bass pulse on each eighth note
    const e = (t % (beat / 2)) / (beat / 2);
    const bass = Math.sin(2 * Math.PI * hz(chord[0] - 12) * t) * Math.exp(-e * 5) * cfg.pulse;
    // soft hi-hat-ish noise on off-beats
    const ob = ((t + beat / 2) % beat) / beat;
    const hat = mood === 'mystery' ? 0 : r() * Math.exp(-ob * 60) * 0.08;
    // high arpeggio
    const step = Math.floor(t / (beat / 2));
    const note = chord[step % chord.length] + 12 * (1 + (step % 8 < 4 ? 0 : 1));
    const ae = (t % (beat / 2)) / (beat / 2);
    const arp = Math.sin(2 * Math.PI * hz(note) * t) * Math.exp(-ae * 6) * 0.18;
    let s = pad * 0.6 + bass + arp;
    const a = 1 - Math.exp((-2 * Math.PI * cfg.bright) / SR);
    lp += a * (s - lp);
    s = lp + hat;
    const fade = Math.min(1, t / 1.5, (duration - t) / 1.5);
    L[i] = s * fade * (1 + 0.15 * Math.sin(t * 0.7));
    R[i] = s * fade * (1 - 0.15 * Math.sin(t * 0.7));
  }
  return { L, R };
}

// Mixes narration clips, sound effects and music into one stereo track.
// clips: [{start, samples(Float32 @44.1k)}]  sfx: [{start, name}]
function mix({ duration, clips = [], sfx = [], mood = 'mystery', musicVolume = 0.22, sfxVolume = 0.55 }) {
  const n = Math.ceil(duration * SR);
  const L = new Float32Array(n);
  const R = new Float32Array(n);
  const voice = new Float32Array(n);
  for (const c of clips) {
    const o = Math.floor(c.start * SR);
    for (let i = 0; i < c.samples.length && o + i < n; i++) voice[o + i] += c.samples[i];
  }
  // normalize narration to a consistent loudness
  let peak = 0;
  for (let i = 0; i < n; i++) peak = Math.max(peak, Math.abs(voice[i]));
  const vg = peak > 0 ? 0.85 / peak : 1;
  // ducking envelope follows the voice
  const duck = new Float32Array(n);
  let env = 0;
  for (let i = 0; i < n; i++) {
    const v = Math.abs(voice[i]) * vg;
    env = v > env ? env + (v - env) * 0.01 : env + (v - env) * 0.00008;
    duck[i] = 1 - Math.min(0.6, env * 2.5);
  }
  const m = music(mood, duration);
  for (let i = 0; i < n; i++) {
    const v = voice[i] * vg;
    L[i] = v + m.L[i] * musicVolume * duck[i];
    R[i] = v + m.R[i] * musicVolume * duck[i];
  }
  for (const s of sfx) {
    const gen = SFX[s.name];
    if (!gen) continue;
    const samples = gen();
    const o = Math.floor(s.start * SR);
    for (let i = 0; i < samples.length && o + i < n; i++) {
      if (o + i < 0) continue;
      L[o + i] += samples[i] * sfxVolume;
      R[o + i] += samples[i] * sfxVolume;
    }
  }
  // soft limiter: transparent below 0.8, never exceeds 1.0
  const soft = (x) => { const a = Math.abs(x); return a <= 0.8 ? x : Math.sign(x) * (0.8 + 0.2 * Math.tanh((a - 0.8) / 0.2)); };
  for (let i = 0; i < n; i++) {
    L[i] = soft(L[i]);
    R[i] = soft(R[i]);
  }
  return { L, R };
}

module.exports = { SR, readWav, writeWav, resample, speechBounds, mix, music, SFX };
