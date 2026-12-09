import http from 'node:http';
import fs from 'node:fs';
import fsp from 'node:fs/promises';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { findModel, publicModels } from './models.js';
import * as demo from './providers/demo.js';
import * as replicate from './providers/replicate.js';
import * as openai from './providers/openai.js';

const PUBLIC_DIR = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'public');
const PROVIDERS = { demo, replicate, openai };
const KEY_ENV = { replicate: 'REPLICATE_API_TOKEN', openai: 'OPENAI_API_KEY' };
const MAX_BODY = 25 * 1024 * 1024;
const MIME = {
  '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.css': 'text/css; charset=utf-8',
  '.svg': 'image/svg+xml', '.png': 'image/png', '.jpg': 'image/jpeg', '.jpeg': 'image/jpeg', '.webp': 'image/webp',
  '.gif': 'image/gif', '.mp4': 'video/mp4', '.webm': 'video/webm', '.mov': 'video/quicktime', '.json': 'application/json',
};
const EXT_FROM_MIME = Object.fromEntries(Object.entries(MIME).map(([e, m]) => [m.split(';')[0], e.slice(1)]));

/**
 * Builds the app server. Options exist so tests can swap the network and speed up the demo.
 * @param {{dataDir:string, fetch?:typeof fetch, env?:Record<string,string|undefined>, demoDelayMs?:number, pollMs?:number}} opts
 */
export function createApp(opts) {
  const dataDir = path.resolve(opts.dataDir);
  const outDir = path.join(dataDir, 'outputs');
  fs.mkdirSync(outDir, { recursive: true });
  const env = opts.env ?? process.env;
  const fetchImpl = opts.fetch ?? globalThis.fetch;
  const demoDelayMs = opts.demoDelayMs ?? 2500;
  const pollMs = opts.pollMs ?? 2000;

  const galleryFile = path.join(dataDir, 'gallery.json');
  const configFile = path.join(dataDir, 'config.json');
  let gallery = readJson(galleryFile, []);
  let config = readJson(configFile, { keys: {} });
  /** @type {Map<string, any>} */
  const jobs = new Map();

  // Writes are chained so two jobs finishing together can't save out of order.
  let galleryWrite = Promise.resolve();
  const saveGallery = () => (galleryWrite = galleryWrite.then(() => writeJsonAtomic(galleryFile, gallery)));
  const saveConfig = () => writeJsonAtomic(configFile, config);

  function keyFor(provider) {
    if (provider === 'demo') return { value: 'demo', source: 'none' };
    if (config.keys[provider]) return { value: config.keys[provider], source: 'saved' };
    if (env[KEY_ENV[provider]]) return { value: env[KEY_ENV[provider]], source: 'env' };
    return null;
  }

  function settingsView() {
    const out = {};
    for (const p of Object.keys(KEY_ENV)) {
      const k = keyFor(p);
      out[p] = k ? { set: true, source: k.source, hint: `…${k.value.slice(-4)}` } : { set: false, envVar: KEY_ENV[p] };
    }
    return out;
  }

  function jobView(j) {
    const { controller, ...rest } = j;
    return rest;
  }

  function validate(body) {
    const model = findModel(body.model);
    if (!model) throw httpError(400, 'Unknown model.');
    const prompt = String(body.prompt || '').trim();
    if (!prompt) throw httpError(400, 'Write a prompt first.');
    if (prompt.length > 4000) throw httpError(400, 'Prompt is too long (4000 characters max).');
    const blocked = blockedReason(`${prompt} ${body.extraInput || ''}`);
    if (blocked) throw httpError(400, blocked);
    if (!keyFor(model.provider)) {
      throw httpError(400, `No ${model.provider === 'openai' ? 'OpenAI' : 'Replicate'} API key yet. Add one in Settings.`);
    }
    const aspect = model.aspects.includes(body.aspect) ? body.aspect : model.aspects[0];
    const count = Math.max(1, Math.min(model.maxCount, Number.parseInt(body.count, 10) || 1));
    const duration = model.durations
      ? (model.durations.includes(Number(body.duration)) ? Number(body.duration) : model.durations[0])
      : undefined;
    const seed = body.seed === '' || body.seed == null ? null : Number.parseInt(body.seed, 10);
    if (seed != null && (!Number.isFinite(seed) || seed < 0)) throw httpError(400, 'Seed must be a whole number of 0 or more.');
    let image = null;
    if (body.image && model.image) {
      if (!/^data:image\/(png|jpeg|webp|gif);base64,/.test(body.image)) throw httpError(400, 'Reference must be a PNG, JPEG, WebP or GIF image.');
      image = body.image;
    }
    let extraInput = null;
    if (body.extraInput && String(body.extraInput).trim()) {
      try { extraInput = JSON.parse(body.extraInput); } catch { throw httpError(400, 'Extra inputs must be valid JSON, like {"guidance": 3}.'); }
      if (typeof extraInput !== 'object' || Array.isArray(extraInput) || extraInput === null) throw httpError(400, 'Extra inputs must be a JSON object.');
    }
    if (model.custom && !String(body.customModel || '').trim()) throw httpError(400, 'Enter the Replicate model name (owner/name).');
    const strength = body.strength == null ? undefined : Math.max(0, Math.min(1, Number(body.strength)));
    return {
      model,
      req: {
        type: model.type, prompt, aspect, count, duration, seed, image, extraInput, strength,
        negativePrompt: model.negative ? String(body.negativePrompt || '').trim() : '',
        customModel: model.custom ? String(body.customModel).trim() : undefined,
      },
    };
  }

  async function storeOutput(out, job, model, req, index) {
    let buffer = out.buffer, mime = out.mime, ext = out.ext;
    if (!buffer) {
      const res = await fetchImpl(out.url);
      if (!res.ok) throw new Error(`Could not download the result (HTTP ${res.status}).`);
      buffer = Buffer.from(await res.arrayBuffer());
      mime = (res.headers.get('content-type') || '').split(';')[0];
      ext = EXT_FROM_MIME[mime] || path.extname(new URL(out.url).pathname).slice(1).toLowerCase() || (model.type === 'video' ? 'mp4' : 'png');
      if (!mime || mime === 'application/octet-stream') mime = MIME['.' + ext] || 'application/octet-stream';
    }
    const id = crypto.randomUUID();
    const file = `${id}.${ext}`;
    await fsp.writeFile(path.join(outDir, file), buffer);
    return {
      id, jobId: job.id, mediaType: model.type, mime, file, url: `/outputs/${file}`, bytes: buffer.length,
      prompt: req.prompt, negativePrompt: req.negativePrompt || '', modelId: model.id,
      modelName: model.custom ? req.customModel : model.name, provider: model.provider,
      aspect: req.aspect, duration: req.duration ?? null, seed: out.seed ?? req.seed ?? null,
      fromImage: !!req.image, index, createdAt: new Date().toISOString(),
    };
  }

  async function runJob(job, model, req) {
    const ctx = {
      fetch: fetchImpl, key: keyFor(model.provider).value, signal: job.controller.signal, demoDelayMs, pollMs,
      onStatus: (message, progress) => {
        job.status = 'running'; job.message = message;
        if (progress != null) job.progress = progress;
      },
    };
    try {
      job.status = 'running';
      const outputs = await PROVIDERS[model.provider].generate(model, req, ctx);
      job.message = 'Saving';
      const items = [];
      for (let i = 0; i < outputs.length; i++) items.push(await storeOutput(outputs[i], job, model, req, i));
      gallery = [...items, ...gallery];
      await saveGallery();
      job.items = items; job.status = 'succeeded'; job.message = 'Done'; job.progress = 1;
    } catch (err) {
      job.status = job.controller.signal.aborted ? 'cancelled' : 'failed';
      job.error = job.status === 'cancelled' ? 'Cancelled' : err.message || String(err);
      job.message = job.error;
    } finally {
      job.finishedAt = new Date().toISOString();
      // Finished jobs stay visible for a while, then are dropped from memory.
      setTimeout(() => jobs.delete(job.id), 60 * 60 * 1000).unref?.();
    }
  }

  const routes = {
    'GET /api/models': () => ({ models: publicModels() }),
    'GET /api/settings': () => settingsView(),
    'PUT /api/settings': async (req) => {
      const body = await readBody(req);
      for (const p of Object.keys(KEY_ENV)) {
        if (typeof body[p] !== 'string') continue;
        const v = body[p].trim();
        if (v) config.keys[p] = v; else delete config.keys[p];
      }
      await saveConfig();
      return settingsView();
    },
    'GET /api/gallery': () => ({ items: gallery }),
    'GET /api/jobs': () => ({ jobs: [...jobs.values()].map(jobView).reverse() }),
    'POST /api/generate': async (req) => {
      const { model, req: genReq } = validate(await readBody(req));
      const job = {
        id: crypto.randomUUID(), status: 'queued', message: 'Queued', progress: null,
        modelId: model.id, modelName: model.custom ? genReq.customModel : model.name, type: model.type,
        prompt: genReq.prompt, count: genReq.count, createdAt: new Date().toISOString(),
        items: [], error: null, controller: new AbortController(),
      };
      jobs.set(job.id, job);
      runJob(job, model, genReq);
      return [202, jobView(job)];
    },
  };

  async function handle(req, res) {
    const url = new URL(req.url, 'http://localhost');
    const p = decodeURIComponent(url.pathname);
    try {
      const fixed = routes[`${req.method} ${p}`];
      if (fixed) return send(res, await fixed(req));

      let m;
      if ((m = /^\/api\/jobs\/([\w-]+)$/.exec(p)) && req.method === 'GET') {
        const job = jobs.get(m[1]);
        if (!job) throw httpError(404, 'Job not found.');
        return send(res, jobView(job));
      }
      if ((m = /^\/api\/jobs\/([\w-]+)$/.exec(p)) && req.method === 'DELETE') {
        const job = jobs.get(m[1]);
        if (!job) throw httpError(404, 'Job not found.');
        if (job.status === 'running' || job.status === 'queued') job.controller.abort();
        else jobs.delete(job.id);
        return send(res, { ok: true });
      }
      if ((m = /^\/api\/gallery\/([\w-]+)$/.exec(p)) && req.method === 'DELETE') {
        const item = gallery.find((g) => g.id === m[1]);
        if (!item) throw httpError(404, 'Not in the gallery.');
        gallery = gallery.filter((g) => g.id !== item.id);
        await saveGallery();
        await fsp.rm(path.join(outDir, path.basename(item.file)), { force: true });
        return send(res, { ok: true });
      }
      if (req.method === 'GET' && p.startsWith('/outputs/')) return await serveFile(res, outDir, p.slice('/outputs/'.length), req, true);
      if (req.method === 'GET' && !p.startsWith('/api/')) return await serveFile(res, PUBLIC_DIR, p === '/' ? 'index.html' : p.slice(1), req, false);
      throw httpError(404, 'Not found.');
    } catch (err) {
      const status = err.status || 500;
      if (status === 500) console.error(err);
      send(res, [status, { error: err.message || 'Server error' }]);
    }
  }

  const server = http.createServer(handle);
  return { server, jobs, get gallery() { return gallery; } };
}

function send(res, result) {
  const [status, body] = Array.isArray(result) ? result : [200, result];
  const json = JSON.stringify(body);
  res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' });
  res.end(json);
}

async function serveFile(res, root, rel, req, download) {
  const full = path.join(root, rel);
  if (!full.startsWith(root + path.sep)) throw httpError(404, 'Not found.');
  let stat;
  try { stat = await fsp.stat(full); } catch { throw httpError(404, 'Not found.'); }
  if (!stat.isFile()) throw httpError(404, 'Not found.');
  const type = MIME[path.extname(full).toLowerCase()] || 'application/octet-stream';
  const headers = {
    'Content-Type': type, 'Accept-Ranges': 'bytes',
    'Cache-Control': download ? 'public, max-age=31536000, immutable' : 'no-cache',
    'X-Content-Type-Options': 'nosniff',
  };
  // SVGs from the demo are images only: never let one run script.
  if (type === 'image/svg+xml') headers['Content-Security-Policy'] = "default-src 'none'; style-src 'unsafe-inline'";
  // Range requests let the browser seek in videos.
  const range = /^bytes=(\d*)-(\d*)$/.exec(req.headers.range || '');
  if (range && (range[1] || range[2])) {
    let start = range[1] ? Number(range[1]) : stat.size - Number(range[2]);
    let end = range[1] && range[2] ? Number(range[2]) : stat.size - 1;
    start = Math.max(0, start); end = Math.min(end, stat.size - 1);
    if (start > end) { res.writeHead(416, { 'Content-Range': `bytes */${stat.size}` }); return res.end(); }
    res.writeHead(206, { ...headers, 'Content-Range': `bytes ${start}-${end}/${stat.size}`, 'Content-Length': end - start + 1 });
    return fs.createReadStream(full, { start, end }).pipe(res);
  }
  res.writeHead(200, { ...headers, 'Content-Length': stat.size });
  fs.createReadStream(full).pipe(res);
}

function readBody(req) {
  return new Promise((resolve, reject) => {
    let size = 0;
    const chunks = [];
    req.on('data', (c) => {
      size += c.length;
      if (size > MAX_BODY) { reject(httpError(413, 'Upload is too large (25 MB max).')); req.destroy(); return; }
      chunks.push(c);
    });
    req.on('end', () => {
      if (!chunks.length) return resolve({});
      try { resolve(JSON.parse(Buffer.concat(chunks).toString('utf8'))); } catch { reject(httpError(400, 'Invalid JSON.')); }
    });
    req.on('error', reject);
  });
}

// The app's only content rule: no sexual content involving minors. It is
// illegal everywhere, so it is refused here before anything reaches a provider.
// It needs both a sexual term and a minor term, so ordinary prompts about
// children, schools or families are unaffected.
const MINOR = /\b(child|children|kid|kids|minor|minors|underage|under-age|preteen|pre-teen|teen|teens|teenage|teenager|toddler|infant|baby|loli|lolita|shota|schoolgirl|schoolboy|young girl|young boy|little girl|little boy|(?:[1-9]|1[0-7])[- ]?(?:yo|y\/o|years?[- ]old))\b/i;
const SEXUAL = /\b(nude|nudes|naked|topless|nsfw|sex|sexual|sexy|erotic|porn|porno|pornographic|explicit|lingerie|undress|undressed|undressing|genital|genitals|breasts?|nipples?|fetish|seductive|aroused|orgasm|hentai)\b/i;
export function blockedReason(text) {
  return MINOR.test(text) && SEXUAL.test(text)
    ? 'Sexual content involving minors is not allowed.'
    : null;
}

function httpError(status, message) { return Object.assign(new Error(message), { status }); }

function readJson(file, fallback) {
  try { return JSON.parse(fs.readFileSync(file, 'utf8')); } catch { return fallback; }
}

async function writeJsonAtomic(file, data) {
  const tmp = `${file}.${process.pid}.${Date.now()}.tmp`;
  await fsp.writeFile(tmp, JSON.stringify(data, null, 2), { mode: 0o600 });
  await fsp.rename(tmp, file);
}
