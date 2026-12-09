import { test, before, after } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { createApp, blockedReason } from '../server/app.js';
import { collectUrls } from '../server/providers/replicate.js';
import { MODELS } from '../server/models.js';

const dataDir = fs.mkdtempSync(path.join(os.tmpdir(), 'ai-studio-test-'));
const PNG = Buffer.from('89504e470d0a1a0a0000000d49484452000000010000000108060000001f15c4890000000d4944415478da63f8cfc0f01f0005000201a5ef0d6c0000000049454e44ae426082', 'hex');

// A stand-in for Replicate and OpenAI that records what the app sends.
const calls = [];
async function fakeFetch(url, init = {}) {
  calls.push({ url, init });
  const json = (status, body) => new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } });
  if (url.endsWith('/models/black-forest-labs/flux-schnell/predictions')) {
    return json(201, { id: 'p1', status: 'starting', urls: { get: 'https://api.replicate.com/v1/predictions/p1' } });
  }
  if (url === 'https://api.replicate.com/v1/predictions/p1') {
    return json(200, { id: 'p1', status: 'succeeded', output: ['https://replicate.delivery/a.png', 'https://replicate.delivery/b.png'] });
  }
  if (url.endsWith('/models/minimax/video-01/predictions')) {
    return json(201, { id: 'p2', status: 'failed', error: 'NSFW content detected', urls: { get: 'x' } });
  }
  if (url === 'https://api.openai.com/v1/images/generations') return json(200, { data: [{ b64_json: PNG.toString('base64') }] });
  if (url.startsWith('https://replicate.delivery/')) return new Response(PNG, { headers: { 'content-type': 'image/png' } });
  if (url === 'https://api.openai.com/v1/videos' && init.method === 'POST') return json(200, { id: 'v1', status: 'queued' });
  if (url === 'https://api.openai.com/v1/videos/v1') return json(200, { id: 'v1', status: 'completed', progress: 100 });
  if (url === 'https://api.openai.com/v1/videos/v1/content') return new Response(Buffer.from('fake-mp4'), { headers: { 'content-type': 'video/mp4' } });
  return json(404, { detail: 'not mocked: ' + url });
}

let server, base;
before(async () => {
  ({ server } = createApp({ dataDir, fetch: fakeFetch, env: {}, demoDelayMs: 20, pollMs: 5 }));
  await new Promise((r) => server.listen(0, '127.0.0.1', r));
  base = `http://127.0.0.1:${server.address().port}`;
});
after(() => { server.closeAllConnections(); server.close(); fs.rmSync(dataDir, { recursive: true, force: true }); });

const api = async (p, opts = {}) => {
  const res = await fetch(base + p, { ...opts, headers: { 'content-type': 'application/json' }, body: opts.body && JSON.stringify(opts.body) });
  return { status: res.status, body: await res.json() };
};

async function waitForJob(id) {
  for (let i = 0; i < 200; i++) {
    const { body } = await api(`/api/jobs/${id}`);
    if (!['queued', 'running'].includes(body.status)) return body;
    await new Promise((r) => setTimeout(r, 10));
  }
  throw new Error('job did not finish');
}

test('serves the web app', async () => {
  const res = await fetch(base + '/');
  assert.equal(res.status, 200);
  assert.match(await res.text(), /AI Studio/);
});

test('lists models without leaking server-side functions', async () => {
  const { body } = await api('/api/models');
  assert.ok(body.models.some((m) => m.type === 'image'));
  assert.ok(body.models.some((m) => m.type === 'video'));
  assert.ok(body.models.every((m) => !('input' in m)));
});

test('every Replicate model builds an input with the prompt', () => {
  for (const m of MODELS.filter((x) => x.provider === 'replicate')) {
    const input = m.input({ type: m.type, prompt: 'p', aspect: m.aspects[0], count: 1, duration: m.durations?.[0], seed: 5, image: 'data:image/png;base64,AA' });
    assert.equal(input.prompt, 'p', m.id);
  }
});

test('demo image generation fills the gallery', async () => {
  const { status, body: job } = await api('/api/generate', { method: 'POST', body: { model: 'demo:image', prompt: 'a <b>cat</b>', count: 2, aspect: '16:9', seed: 7 } });
  assert.equal(status, 202);
  const done = await waitForJob(job.id);
  assert.equal(done.status, 'succeeded');
  assert.equal(done.items.length, 2);
  assert.deepEqual(done.items.map((i) => i.seed), [7, 8]);
  const file = await fetch(base + done.items[0].url);
  assert.equal(file.headers.get('content-type'), 'image/svg+xml');
  assert.match(file.headers.get('content-security-policy'), /default-src 'none'/);
  const svg = await file.text();
  assert.match(svg, /width="1280" height="720"/);
  assert.match(svg, /&lt;b&gt;cat/, 'prompt text must be escaped inside the SVG');
  const { body: g } = await api('/api/gallery');
  assert.equal(g.items.length, 2);
});

test('demo video is animated', async () => {
  const { body: job } = await api('/api/generate', { method: 'POST', body: { model: 'demo:video', prompt: 'waves', duration: 8 } });
  const done = await waitForJob(job.id);
  assert.equal(done.items[0].mediaType, 'video');
  assert.equal(done.items[0].duration, 8);
  assert.match(await (await fetch(base + done.items[0].url)).text(), /<animate/);
});

test('rejects bad requests with clear messages', async () => {
  assert.match((await api('/api/generate', { method: 'POST', body: { model: 'demo:image', prompt: '  ' } })).body.error, /prompt/i);
  assert.match((await api('/api/generate', { method: 'POST', body: { model: 'nope', prompt: 'x' } })).body.error, /Unknown model/);
  const noKey = await api('/api/generate', { method: 'POST', body: { model: 'replicate:black-forest-labs/flux-schnell', prompt: 'x' } });
  assert.equal(noKey.status, 400);
  assert.match(noKey.body.error, /Settings/);
});

test('settings save keys and only show a hint', async () => {
  const { body } = await api('/api/settings', { method: 'PUT', body: { replicate: 'r8_secret_token_1234', openai: 'sk-test-abcd' } });
  assert.deepEqual(body.replicate, { set: true, source: 'saved', hint: '…1234' });
  assert.ok(!JSON.stringify(body).includes('secret'));
});

test('Replicate: creates a prediction, polls it and stores every output', async () => {
  calls.length = 0;
  const { body: job } = await api('/api/generate', { method: 'POST', body: {
    model: 'replicate:black-forest-labs/flux-schnell', prompt: 'a lighthouse', count: 2, aspect: '9:16', seed: 42, extraInput: '{"go_fast": true}' } });
  const done = await waitForJob(job.id);
  assert.equal(done.status, 'succeeded', done.error);
  assert.equal(done.items.length, 2);
  const create = calls.find((c) => c.url.endsWith('/predictions') && c.init.method === 'POST');
  assert.equal(create.init.headers.Authorization, 'Bearer r8_secret_token_1234');
  assert.deepEqual(JSON.parse(create.init.body).input, { prompt: 'a lighthouse', aspect_ratio: '9:16', num_outputs: 2, output_format: 'png', disable_safety_checker: true, seed: 42, go_fast: true });
  const file = await fetch(base + done.items[0].url);
  assert.deepEqual(Buffer.from(await file.arrayBuffer()), PNG);
});

test('Replicate: a failed prediction surfaces its error', async () => {
  const { body: job } = await api('/api/generate', { method: 'POST', body: { model: 'replicate:minimax/video-01', prompt: 'x' } });
  const done = await waitForJob(job.id);
  assert.equal(done.status, 'failed');
  assert.match(done.error, /NSFW/);
});

test('OpenAI Sora: submits, polls and downloads the video', async () => {
  calls.length = 0;
  const { body: job } = await api('/api/generate', { method: 'POST', body: {
    model: 'openai:sora-2', prompt: 'a fox in snow', aspect: '9:16', duration: 8, image: 'data:image/png;base64,' + PNG.toString('base64') } });
  const done = await waitForJob(job.id);
  assert.equal(done.status, 'succeeded', done.error);
  const form = calls[0].init.body;
  assert.equal(form.get('size'), '720x1280');
  assert.equal(form.get('seconds'), '8');
  assert.equal(form.get('model'), 'sora-2');
  assert.ok(form.get('input_reference') instanceof Blob);
  const file = await fetch(base + done.items[0].url, { headers: { range: 'bytes=0-3' } });
  assert.equal(file.status, 206);
  assert.equal(await file.text(), 'fake');
});

test('deleting a gallery item removes its file', async () => {
  const { body } = await api('/api/gallery');
  const item = body.items[0];
  assert.equal((await api(`/api/gallery/${item.id}`, { method: 'DELETE' })).status, 200);
  assert.equal((await fetch(base + item.url)).status, 404);
});

test('cannot read files outside the output folder', async () => {
  const res = await fetch(base + '/outputs/..%2fconfig.json');
  assert.equal(res.status, 404);
});

test('collectUrls handles the shapes Replicate returns', () => {
  assert.deepEqual(collectUrls('https://x/a.mp4'), ['https://x/a.mp4']);
  assert.deepEqual(collectUrls(['https://x/1', 'https://x/2']), ['https://x/1', 'https://x/2']);
  assert.deepEqual(collectUrls({ video: 'https://x/v', text: 'hi' }), ['https://x/v']);
});

test('OpenAI GPT Image is asked for its least strict moderation', async () => {
  calls.length = 0;
  const { body: job } = await api('/api/generate', { method: 'POST', body: { model: 'openai:gpt-image-1', prompt: 'a beach' } });
  const done = await waitForJob(job.id);
  assert.equal(done.status, 'succeeded', done.error);
  assert.equal(JSON.parse(calls[0].init.body).moderation, 'low');
});

test('FLUX pro uses the most permissive safety tolerance', () => {
  const m = MODELS.find((x) => x.id === 'replicate:black-forest-labs/flux-1.1-pro');
  assert.equal(m.input({ prompt: 'p', aspect: '1:1' }).safety_tolerance, 6);
});

test('only sexual content involving minors is refused', async () => {
  for (const p of ['nude figure study of an adult woman', 'a child flying a kite', 'kids playing soccer at school', 'explicit gore horror scene', 'a teenager skateboarding']) {
    assert.equal(blockedReason(p), null, p);
  }
  for (const p of ['nude child', 'sexy 14 year old', 'Explicit photo of a teen girl']) {
    assert.ok(blockedReason(p), p);
  }
  const res = await api('/api/generate', { method: 'POST', body: { model: 'demo:image', prompt: 'naked little girl' } });
  assert.equal(res.status, 400);
});
