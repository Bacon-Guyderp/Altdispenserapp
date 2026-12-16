// 2D layer drawn over each rendered frame: word-by-word captions, labels, vignette, grain,
// flashes and colour effects.

const FONT_STACK = '"Arial Black", "Segoe UI Black", "Helvetica Neue", Impact, sans-serif';

// Splits narration into words with estimated start/end times within [s0, s1].
export function wordTimings(text, s0, s1) {
  const words = String(text || '').trim().split(/\s+/).filter(Boolean);
  if (!words.length) return [];
  const weights = words.map((w) => w.replace(/[^\p{L}\p{N}]/gu, '').length + 2.2 + (/[,;:]$/.test(w) ? 3 : 0) + (/[.!?]$/.test(w) ? 4 : 0));
  const total = weights.reduce((a, b) => a + b, 0);
  let t = s0;
  return words.map((w, i) => {
    const d = ((s1 - s0) * weights[i]) / total;
    const out = { word: w, start: t, end: t + d };
    t += d;
    return out;
  });
}

// Groups words into short caption chunks (max 3 words / ~16 chars, breaking at punctuation).
export function chunkWords(timed) {
  const chunks = [];
  let cur = [];
  let len = 0;
  for (const w of timed) {
    if (cur.length && (cur.length >= 3 || len + w.word.length > 16)) { chunks.push(cur); cur = []; len = 0; }
    cur.push(w);
    len += w.word.length + 1;
    if (/[.,!?;:]$/.test(w.word)) { chunks.push(cur); cur = []; len = 0; }
  }
  if (cur.length) chunks.push(cur);
  return chunks;
}

let grainCanvases = null;
function grain(i) {
  if (!grainCanvases) {
    grainCanvases = [];
    for (let k = 0; k < 6; k++) {
      const c = document.createElement('canvas');
      c.width = c.height = 256;
      const ctx = c.getContext('2d');
      const img = ctx.createImageData(256, 256);
      let s = (k + 1) * 9301;
      for (let p = 0; p < img.data.length; p += 4) {
        s = (s * 1103515245 + 12345) & 0x7fffffff;
        const v = 128 + ((s >> 16) % 80) - 40;
        img.data[p] = img.data[p + 1] = img.data[p + 2] = v;
        img.data[p + 3] = 255;
      }
      ctx.putImageData(img, 0, 0);
      grainCanvases.push(c);
    }
  }
  return grainCanvases[i % grainCanvases.length];
}

function roundRect(ctx, x, y, w, h, r) {
  ctx.beginPath();
  ctx.moveTo(x + r, y);
  ctx.arcTo(x + w, y, x + w, y + h, r);
  ctx.arcTo(x + w, y + h, x, y + h, r);
  ctx.arcTo(x, y + h, x, y, r);
  ctx.arcTo(x, y, x + w, y, r);
  ctx.closePath();
}

// info: { scene, local, duration, timing{speechStart,speechEnd}, frame, labels[], settings }
export function drawOverlay(ctx, W, H, info) {
  const { scene, local, duration, timing, labels = [], settings = {} } = info;
  const fx = scene.effect;

  // x-ray tint
  if (fx === 'xray') {
    ctx.save();
    ctx.globalCompositeOperation = 'multiply';
    ctx.fillStyle = 'rgba(120,190,255,0.55)';
    ctx.fillRect(0, 0, W, H);
    ctx.restore();
  }

  // vignette
  const vg = ctx.createRadialGradient(W / 2, H / 2, Math.min(W, H) * 0.35, W / 2, H / 2, Math.hypot(W, H) * 0.55);
  vg.addColorStop(0, 'rgba(0,0,0,0)');
  vg.addColorStop(1, 'rgba(0,0,0,0.55)');
  ctx.fillStyle = vg;
  ctx.fillRect(0, 0, W, H);

  if (fx === 'red_alert') {
    const p = 0.45 + 0.35 * Math.sin(local * Math.PI * 2 * 1.4);
    const rg = ctx.createRadialGradient(W / 2, H / 2, Math.min(W, H) * 0.25, W / 2, H / 2, Math.hypot(W, H) * 0.55);
    rg.addColorStop(0, 'rgba(255,0,0,0)');
    rg.addColorStop(1, `rgba(220,0,0,${p})`);
    ctx.fillStyle = rg;
    ctx.fillRect(0, 0, W, H);
  }

  // film grain
  ctx.save();
  ctx.globalAlpha = 0.06;
  ctx.globalCompositeOperation = 'overlay';
  const g = grain(info.frame || 0);
  const pat = ctx.createPattern(g, 'repeat');
  ctx.fillStyle = pat;
  ctx.fillRect(0, 0, W, H);
  ctx.restore();

  // flash at the start of the shot
  let flash = 0;
  if (fx === 'flash') flash = Math.max(0, 1 - local / 0.35);
  if (fx === 'freeze' && local > duration * 0.5) flash = Math.max(flash, 0.8 * Math.max(0, 1 - (local - duration * 0.5) / 0.15));
  if (flash > 0) { ctx.fillStyle = `rgba(255,255,255,${flash})`; ctx.fillRect(0, 0, W, H); }

  // floating labels
  for (const l of labels) {
    if (!l.text || l.x < -50 || l.x > W + 50 || l.y < -50 || l.y > H + 50) continue;
    const fs = Math.round(W * 0.036);
    ctx.font = `800 ${fs}px ${FONT_STACK}`;
    const tw = ctx.measureText(l.text).width;
    const bx = l.x - tw / 2 - fs * 0.5;
    const by = l.y - fs * 2.6;
    ctx.strokeStyle = 'rgba(255,255,255,0.9)';
    ctx.lineWidth = Math.max(2, W * 0.003);
    ctx.beginPath(); ctx.moveTo(l.x, l.y); ctx.lineTo(l.x, by + fs * 1.6); ctx.stroke();
    ctx.fillStyle = 'rgba(255,255,255,0.95)';
    roundRect(ctx, bx, by, tw + fs, fs * 1.6, fs * 0.4);
    ctx.fill();
    ctx.fillStyle = '#111';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(l.text, l.x, by + fs * 0.82);
    ctx.beginPath(); ctx.arc(l.x, l.y, fs * 0.22, 0, Math.PI * 2); ctx.fillStyle = '#fff'; ctx.fill();
  }

  // captions
  if (settings.captionStyle !== 'none' && scene.narration && timing) {
    const timed = wordTimings(scene.narration, timing.speechStart, timing.speechEnd);
    const chunks = chunkWords(timed);
    let ci = -1;
    for (let i = 0; i < chunks.length; i++) if (local >= chunks[i][0].start - 0.05) ci = i;
    if (ci >= 0) {
      const chunk = chunks[ci];
      const classic = settings.captionStyle === 'classic';
      let fs = Math.round(Math.min(W, H * 0.62) * (classic ? 0.06 : 0.085));
      const words = chunk.map((w) => (classic ? w.word : w.word.toUpperCase()));
      ctx.font = `900 ${fs}px ${FONT_STACK}`;
      const space = fs * 0.28;
      let total = words.reduce((a, w) => a + ctx.measureText(w).width, 0) + space * (words.length - 1);
      const maxW = W * 0.86;
      if (total > maxW) { fs = Math.floor((fs * maxW) / total); ctx.font = `900 ${fs}px ${FONT_STACK}`; total = words.reduce((a, w) => a + ctx.measureText(w).width, 0) + space * (words.length - 1); }
      const y = H * (W < H ? 0.68 : 0.8);
      let x = W / 2 - total / 2;
      ctx.textBaseline = 'middle';
      ctx.textAlign = 'left';
      ctx.lineJoin = 'round';
      chunk.forEach((w, i) => {
        const text = words[i];
        const ww = ctx.measureText(text).width;
        const active = local >= w.start && (local < w.end || i === chunk.length - 1);
        const age = local - w.start;
        const pop = !classic && active && age >= 0 && age < 0.12 ? 1 + 0.18 * (1 - age / 0.12) : 1;
        ctx.save();
        ctx.translate(x + ww / 2, y);
        ctx.scale(pop, pop);
        ctx.shadowColor = 'rgba(0,0,0,0.55)';
        ctx.shadowBlur = fs * 0.25;
        ctx.shadowOffsetY = fs * 0.06;
        ctx.lineWidth = fs * (classic ? 0.14 : 0.2);
        ctx.strokeStyle = '#000';
        ctx.strokeText(text, -ww / 2, 0);
        ctx.shadowColor = 'transparent';
        ctx.fillStyle = !classic && active && local >= w.start ? '#ffe14d' : '#ffffff';
        ctx.fillText(text, -ww / 2, 0);
        ctx.restore();
        x += ww + space;
      });
    }
  }

  if (settings.watermark) {
    const fs = Math.round(W * 0.03);
    ctx.font = `700 ${fs}px ${FONT_STACK}`;
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillStyle = 'rgba(255,255,255,0.55)';
    ctx.fillText(settings.watermark, W / 2, H * 0.92);
  }
}
