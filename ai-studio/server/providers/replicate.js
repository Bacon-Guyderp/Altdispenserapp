// Replicate (https://replicate.com): one API for hundreds of image and video
// models. We create a prediction, poll it until it finishes, and hand back the
// output URLs; the job runner downloads them (Replicate deletes outputs after
// about an hour, so they are always copied into the local gallery).

const API = 'https://api.replicate.com/v1';

export async function generate(model, req, ctx) {
  const target = model.custom ? (req.customModel || '').trim() : model.id.slice('replicate:'.length);
  if (!/^[\w.-]+\/[\w.-]+(:[0-9a-f]{64})?$/i.test(target)) {
    throw new Error('Enter the Replicate model as owner/name, for example black-forest-labs/flux-schnell.');
  }
  const input = { ...model.input(req), ...(req.extraInput || {}) };
  const headers = { Authorization: `Bearer ${ctx.key}`, 'Content-Type': 'application/json' };

  const [name, version] = target.split(':');
  const url = version ? `${API}/predictions` : `${API}/models/${name}/predictions`;
  const body = version ? { version, input } : { input };

  ctx.onStatus('Submitting to Replicate', 0.02);
  let pred = await call(ctx, url, { method: 'POST', headers, body: JSON.stringify(body) });

  const started = Date.now();
  while (!['succeeded', 'failed', 'canceled'].includes(pred.status)) {
    if (ctx.signal?.aborted) {
      await call(ctx, `${API}/predictions/${pred.id}/cancel`, { method: 'POST', headers }).catch(() => {});
      throw new Error('Cancelled');
    }
    const secs = Math.round((Date.now() - started) / 1000);
    ctx.onStatus(pred.status === 'starting' ? `Starting model (${secs}s)` : `Generating (${secs}s)`, progressFromLogs(pred.logs));
    await new Promise((r) => setTimeout(r, ctx.pollMs));
    pred = await call(ctx, pred.urls?.get || `${API}/predictions/${pred.id}`, { headers });
  }
  if (pred.status !== 'succeeded') {
    const err = String(pred.error || '');
    if (/nsfw|safety|sensitive|flagged|moderat/i.test(err)) {
      throw new Error(`The model's own content filter, which runs on the provider's servers, refused this. Try another model. (${err})`);
    }
    throw new Error(err ? `Replicate: ${err}` : `Replicate prediction ${pred.status}`);
  }
  const urls = collectUrls(pred.output);
  if (!urls.length) throw new Error('Replicate returned no output files.');
  return urls.map((u) => ({ url: u, seed: req.seed ?? null }));
}

async function call(ctx, url, init) {
  const res = await ctx.fetch(url, init);
  const text = await res.text();
  let data;
  try { data = JSON.parse(text); } catch { data = { detail: text }; }
  if (!res.ok) {
    const msg = data.detail || data.title || data.error || `HTTP ${res.status}`;
    if (res.status === 401) throw new Error('Replicate rejected the API token. Check it in Settings.');
    if (res.status === 402) throw new Error('Replicate: billing is needed for this account (402). ' + msg);
    if (res.status === 404) throw new Error(`Replicate model not found: ${url.replace(API, '')}`);
    throw new Error(`Replicate error ${res.status}: ${typeof msg === 'string' ? msg : JSON.stringify(msg)}`);
  }
  return data;
}

/** Output can be a URL, a list of URLs, or an object holding them. */
export function collectUrls(output) {
  if (!output) return [];
  if (typeof output === 'string') return /^https?:\/\//.test(output) ? [output] : [];
  if (Array.isArray(output)) return output.flatMap(collectUrls);
  if (typeof output === 'object') return Object.values(output).flatMap(collectUrls);
  return [];
}

/** Many models log a tqdm progress bar such as " 45%|####". Use the last one. */
function progressFromLogs(logs) {
  if (!logs) return null;
  const m = [...logs.matchAll(/(\d{1,3})%\|/g)].pop();
  return m ? Math.min(1, Number(m[1]) / 100) : null;
}
