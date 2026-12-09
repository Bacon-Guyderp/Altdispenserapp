// OpenAI: GPT Image for pictures, Sora for video.

const API = 'https://api.openai.com/v1';

const IMAGE_SIZES = { '1:1': '1024x1024', '3:2': '1536x1024', '2:3': '1024x1536' };
const VIDEO_SIZES = { '16:9': '1280x720', '9:16': '720x1280' };

export async function generate(model, req, ctx) {
  return model.type === 'image' ? image(model, req, ctx) : video(model, req, ctx);
}

async function image(model, req, ctx) {
  ctx.onStatus('Generating with OpenAI', null);
  const data = await call(ctx, `${API}/images/generations`, {
    method: 'POST',
    headers: { ...auth(ctx), 'Content-Type': 'application/json' },
    body: JSON.stringify({
      model: model.apiModel, prompt: req.prompt, n: req.count,
      size: IMAGE_SIZES[req.aspect] || 'auto',
      moderation: 'low', // the least strict level OpenAI offers
      ...(req.extraInput || {}),
    }),
  });
  const out = (data.data || []).map((d) => d.b64_json
    ? { buffer: Buffer.from(d.b64_json, 'base64'), mime: 'image/png', ext: 'png' }
    : { url: d.url });
  if (!out.length) throw new Error('OpenAI returned no images.');
  return out;
}

async function video(model, req, ctx) {
  const form = new FormData();
  form.append('model', model.apiModel);
  form.append('prompt', req.prompt);
  form.append('seconds', String(req.duration || 4));
  form.append('size', VIDEO_SIZES[req.aspect] || '1280x720');
  for (const [k, v] of Object.entries(req.extraInput || {})) form.append(k, String(v));
  if (req.image) {
    const { mime, buffer } = parseDataUrl(req.image);
    form.append('input_reference', new Blob([buffer], { type: mime }), `reference.${mime.split('/')[1] || 'png'}`);
  }
  ctx.onStatus('Submitting to Sora', 0.01);
  let job = await call(ctx, `${API}/videos`, { method: 'POST', headers: auth(ctx), body: form });
  const started = Date.now();
  while (!['completed', 'failed', 'cancelled'].includes(job.status)) {
    if (ctx.signal?.aborted) throw new Error('Cancelled');
    const secs = Math.round((Date.now() - started) / 1000);
    const pct = typeof job.progress === 'number' ? job.progress / 100 : null;
    ctx.onStatus(job.status === 'queued' ? `Queued at OpenAI (${secs}s)` : `Generating video (${secs}s)`, pct);
    await new Promise((r) => setTimeout(r, ctx.pollMs));
    job = await call(ctx, `${API}/videos/${job.id}`, { headers: auth(ctx) });
  }
  if (job.status !== 'completed') throw new Error(`Sora: ${job.error?.message || job.status}`);
  ctx.onStatus('Downloading video', 1);
  const res = await ctx.fetch(`${API}/videos/${job.id}/content`, { headers: auth(ctx) });
  if (!res.ok) throw new Error(`Could not download the Sora video (HTTP ${res.status}).`);
  return [{ buffer: Buffer.from(await res.arrayBuffer()), mime: 'video/mp4', ext: 'mp4' }];
}

const auth = (ctx) => ({ Authorization: `Bearer ${ctx.key}` });

async function call(ctx, url, init) {
  const res = await ctx.fetch(url, init);
  const text = await res.text();
  let data;
  try { data = JSON.parse(text); } catch { data = {}; }
  if (!res.ok) {
    if (res.status === 401) throw new Error('OpenAI rejected the API key. Check it in Settings.');
    throw new Error(`OpenAI error ${res.status}: ${data.error?.message || text.slice(0, 300)}`);
  }
  return data;
}

export function parseDataUrl(dataUrl) {
  const m = /^data:([^;,]+)(;base64)?,(.*)$/s.exec(dataUrl || '');
  if (!m) throw new Error('Reference image must be an uploaded image.');
  return { mime: m[1], buffer: m[2] ? Buffer.from(m[3], 'base64') : Buffer.from(decodeURIComponent(m[3])) };
}
