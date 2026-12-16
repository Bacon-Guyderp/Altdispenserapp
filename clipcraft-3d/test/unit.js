// Plain-Node checks for the parts that don't need a window: storyboard writer/validator and audio.
'use strict';
const assert = require('assert');
const sb = require('../src/shared/storyboard');
const audio = require('../src/main/audio');

let n = 0;
function test(name, fn) { fn(); n++; console.log('ok -', name); }

test('quick script for a what-if prompt', () => {
  const s = sb.planFromPrompt('What happens if you swallow gum?', { length: 'standard' });
  assert.ok(s.scenes.length >= 6);
  assert.match(s.scenes[0].narration, /swallow gum\?$/);
  assert.ok(s.scenes.some((x) => x.effect === 'xray' && x.actors.some((a) => a.inside && a.model === 'builtin:gum')));
  assert.ok(s.scenes.some((x) => x.setting === 'body'));
});

test('quick script picks settings and props from words', () => {
  const s = sb.planFromPrompt('What if you fell into a volcano', { length: 'short' });
  assert.strictEqual(s.scenes.length, 4);
  assert.ok(s.scenes.every((x) => x.setting === 'volcano'));
  const c = sb.planFromPrompt('How does a car crash test work?', {});
  assert.ok(c.scenes.some((x) => x.actors.some((a) => a.model === 'builtin:car')));
});

test('library models are matched by name and tag', () => {
  const lib = [{ id: 'shark-abc123', name: 'Great White', tags: ['shark'] }];
  const s = sb.planFromPrompt('What if a shark lived in your pool?', { library: lib });
  assert.ok(s.scenes.some((x) => x.actors.some((a) => a.model === 'lib:shark-abc123')));
  assert.strictEqual(sb.resolveModel('Great White', lib), 'lib:shark-abc123');
  assert.strictEqual(sb.resolveModel('person', lib), 'builtin:human');
  assert.strictEqual(sb.resolveModel('lib:nope', lib), 'builtin:cube');
});

test('normalize repairs bad input', () => {
  const s = sb.normalizeStoryboard({ scenes: [{ narration: 5, setting: 'Moon Base', camera: 'Dolly In', actors: [{ model: 'car', action: 'zoom', scale: -3, color: 'red' }] }] });
  const sc = s.scenes[0];
  assert.strictEqual(sc.setting, 'studio');
  assert.strictEqual(sc.camera, 'dolly_in');
  assert.strictEqual(sc.actors[0].model, 'builtin:car');
  assert.strictEqual(sc.actors[0].action, 'idle');
  assert.strictEqual(sc.actors[0].scale, 0.01);
  assert.strictEqual(sc.actors[0].color, '');
  assert.strictEqual(sb.normalizeStoryboard(null).scenes.length, 1);
});

test('wav round trip, speech bounds, resample', () => {
  const sr = 22050;
  const x = new Float32Array(sr);
  for (let i = Math.floor(sr * 0.25); i < Math.floor(sr * 0.75); i++) x[i] = Math.sin(i / 5) * 0.5;
  const buf = audio.writeWav(x, x, sr);
  const back = audio.readWav(buf);
  assert.strictEqual(back.sampleRate, sr);
  assert.strictEqual(back.samples.length, sr);
  const b = audio.speechBounds(back.samples, sr);
  assert.ok(Math.abs(b.start - 0.25) < 0.03 && Math.abs(b.end - 0.75) < 0.03, JSON.stringify(b));
  assert.strictEqual(audio.resample(x, sr, 44100).length, 44100);
});

test('mix produces a bounded stereo track with music, sfx and voice', () => {
  const voice = new Float32Array(44100).map((_, i) => Math.sin(i / 10));
  const m = audio.mix({ duration: 4, clips: [{ start: 0.5, samples: voice }], sfx: Object.keys(audio.SFX).map((name, i) => ({ start: i * 0.3, name })), mood: 'tense' });
  assert.strictEqual(m.L.length, 4 * 44100);
  let peak = 0;
  for (const v of m.L) peak = Math.max(peak, Math.abs(v));
  assert.ok(peak > 0.3 && peak <= 1.0001, 'peak ' + peak);
});

test('Claude storyboard schema accepts what the normalizer produces', () => {
  const { storyboardSchema, systemPrompt } = require('../src/main/ai');
  const s = sb.planFromPrompt('What happens if you never sleep?', {});
  const req = storyboardSchema.properties.scenes.items.required;
  for (const sc of s.scenes) for (const k of req) assert.ok(k in sc, k);
  assert.ok(systemPrompt([{ name: 'Robo', tags: ['robot'], height: 1.7, animations: ['Walk'] }]).includes('"Robo"'));
});

console.log(`\n${n} tests passed`);
