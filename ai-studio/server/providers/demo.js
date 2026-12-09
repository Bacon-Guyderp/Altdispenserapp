// Offline demo provider. It is NOT an AI model: it draws abstract SVG art whose
// colours and shapes are seeded by the prompt, so the whole app can be tried
// (queue, gallery, downloads) without an API key.

const SIZES = { '1:1': [1024, 1024], '16:9': [1280, 720], '9:16': [720, 1280], '4:3': [1024, 768],
  '3:4': [768, 1024], '3:2': [1152, 768], '2:3': [768, 1152] };

function hashString(s) {
  let h = 2166136261;
  for (let i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 16777619); }
  return h >>> 0;
}

function rng(seed) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const esc = (s) => s.replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

export function drawSvg({ prompt, aspect, seed, animated, duration = 4 }) {
  const [w, h] = SIZES[aspect] || SIZES['1:1'];
  const rand = rng(hashString(prompt) ^ seed);
  const baseHue = Math.floor(rand() * 360);
  const hue = (o) => (baseHue + o + 360) % 360;
  const blobs = [];
  const n = 6 + Math.floor(rand() * 5);
  for (let i = 0; i < n; i++) {
    const cx = rand() * w, cy = rand() * h, r = (0.12 + rand() * 0.3) * Math.max(w, h);
    const color = `hsl(${hue(rand() * 140 - 70)} ${55 + rand() * 35}% ${45 + rand() * 25}%)`;
    const dx = (rand() - 0.5) * w * 0.35, dy = (rand() - 0.5) * h * 0.35;
    const anim = animated
      ? `<animateTransform attributeName="transform" type="translate" values="0 0;${dx.toFixed(0)} ${dy.toFixed(0)};0 0" dur="${duration}s" repeatCount="indefinite"/>`
      : '';
    blobs.push(`<g><circle cx="${cx.toFixed(0)}" cy="${cy.toFixed(0)}" r="${r.toFixed(0)}" fill="${color}" opacity="${(0.55 + rand() * 0.4).toFixed(2)}"/>${anim}</g>`);
  }
  const waves = [];
  for (let i = 0; i < 4; i++) {
    const y = h * (0.45 + i * 0.13), a = h * (0.03 + rand() * 0.05);
    const d = `M0 ${y} C ${w * 0.25} ${y - a * 2}, ${w * 0.5} ${y + a * 2}, ${w} ${y} L ${w} ${h} L 0 ${h} Z`;
    const anim = animated
      ? `<animate attributeName="d" dur="${duration}s" repeatCount="indefinite" values="${d};M0 ${y} C ${w * 0.25} ${y + a * 2}, ${w * 0.5} ${y - a * 2}, ${w} ${y} L ${w} ${h} L 0 ${h} Z;${d}"/>`
      : '';
    waves.push(`<path d="${d}" fill="hsl(${hue(180 + i * 12)} 60% ${18 + i * 6}%)" opacity="0.55">${anim}</path>`);
  }
  const caption = esc(prompt.length > 80 ? prompt.slice(0, 77) + '…' : prompt);
  const fs = Math.round(Math.min(w, h) * 0.028);
  return `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}">
<defs>
<linearGradient id="bg" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="hsl(${hue(0)} 45% 14%)"/><stop offset="1" stop-color="hsl(${hue(60)} 55% 30%)"/></linearGradient>
<filter id="blur"><feGaussianBlur stdDeviation="${Math.round(Math.min(w, h) * 0.05)}"/></filter>
</defs>
<rect width="${w}" height="${h}" fill="url(#bg)"/>
<g filter="url(#blur)">${blobs.join('')}</g>
${waves.join('\n')}
<rect x="0" y="${h - fs * 2.6}" width="${w}" height="${fs * 2.6}" fill="rgba(0,0,0,0.35)"/>
<text x="${fs}" y="${h - fs * 0.95}" font-family="system-ui, sans-serif" font-size="${fs}" fill="rgba(255,255,255,0.85)">DEMO · ${caption}</text>
</svg>`;
}

const sleep = (ms, signal) => new Promise((resolve, reject) => {
  const t = setTimeout(resolve, ms);
  signal?.addEventListener('abort', () => { clearTimeout(t); reject(new Error('Cancelled')); }, { once: true });
});

export async function generate(model, req, ctx) {
  const animated = model.type === 'video';
  const steps = 5;
  for (let i = 1; i <= steps; i++) {
    ctx.onStatus(`Rendering (${i}/${steps})`, i / steps);
    await sleep(ctx.demoDelayMs / steps, ctx.signal);
  }
  const outputs = [];
  for (let i = 0; i < req.count; i++) {
    const seed = (req.seed ?? Math.floor(Math.random() * 2 ** 31)) + i;
    const svg = drawSvg({ prompt: req.prompt, aspect: req.aspect, seed, animated, duration: req.duration || 4 });
    outputs.push({ buffer: Buffer.from(svg), mime: 'image/svg+xml', ext: 'svg', seed });
  }
  return outputs;
}
