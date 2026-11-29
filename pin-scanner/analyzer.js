// Instant, on-device scrapper analysis of a pin's front photo.
//
// Scrappers (factory rejects / unauthorized overruns) usually give themselves away on the
// front through manufacturing defects. This module measures the ones a photo can show:
//
//   1. Metal-line crispness   - authentic pins have sharp, even die-struck metal outlines;
//                               scrappers often have soft, wavy or rough lines.
//   2. Enamel smoothness      - authentic enamel is flat and even; scrappers show dips,
//                               ripples and blotchy fill.
//   3. Specks & debris        - dark/light specks, dust or bubbles trapped in the enamel.
//   4. Color bleed            - enamel colors running into each other or over metal lines,
//                               which shows up as muddy "in-between" colors.
//   5. Color fidelity         - washed-out or off-tone colors.
//
// It is a heuristic screen, not proof: photo quality (blur, glare, low light) affects it,
// which is why image quality is measured and reported separately.

const WORK_SIZE = 720; // analysis resolution (longest side): fine enough for specks, still a few hundred ms at most

export function analyzePin(source) {
  const t0 = performance.now();
  const { data, w, h } = toPixels(source);
  const n = w * h;

  // --- Channels -------------------------------------------------------------------------
  const lum = new Float32Array(n);
  const sat = new Float32Array(n);
  for (let i = 0, p = 0; i < n; i++, p += 4) {
    const r = data[p], g = data[p + 1], b = data[p + 2];
    lum[i] = 0.299 * r + 0.587 * g + 0.114 * b;
    const mx = Math.max(r, g, b), mn = Math.min(r, g, b);
    sat[i] = mx === 0 ? 0 : (mx - mn) / mx;
  }

  // --- Pin mask: separate the pin from a plain background ---------------------------------
  const mask = pinMask(data, lum, w, h);
  let maskCount = 0;
  for (let i = 0; i < n; i++) maskCount += mask[i];
  const coverage = maskCount / n;

  // --- Gradients (Sobel) --------------------------------------------------------------------
  const gmag = new Float32Array(n), gxA = new Float32Array(n), gyA = new Float32Array(n);
  for (let y = 1; y < h - 1; y++) {
    for (let x = 1; x < w - 1; x++) {
      const i = y * w + x;
      const gx = -lum[i - w - 1] - 2 * lum[i - 1] - lum[i + w - 1]
               + lum[i - w + 1] + 2 * lum[i + 1] + lum[i + w + 1];
      const gy = -lum[i - w - 1] - 2 * lum[i - w] - lum[i - w + 1]
               + lum[i + w - 1] + 2 * lum[i + w] + lum[i + w + 1];
      gxA[i] = gx; gyA[i] = gy;
      gmag[i] = Math.hypot(gx, gy);
    }
  }

  // --- Image quality: focus (Laplacian variance) and glare ---------------------------------
  let lapSum = 0, lapSq = 0, lapN = 0, glare = 0;
  for (let y = 1; y < h - 1; y++) {
    for (let x = 1; x < w - 1; x++) {
      const i = y * w + x;
      if (!mask[i]) continue;
      const l = 4 * lum[i] - lum[i - 1] - lum[i + 1] - lum[i - w] - lum[i + w];
      lapSum += l; lapSq += l * l; lapN++;
      const p = i * 4;
      if (data[p] > 250 && data[p + 1] > 250 && data[p + 2] > 250) glare++;
    }
  }
  const lapVar = lapN ? lapSq / lapN - (lapSum / lapN) ** 2 : 0;
  const glareFrac = maskCount ? glare / maskCount : 0;

  // --- Line zones vs. enamel ------------------------------------------------------------------
  // Strong edges that connect into long runs are the metal lines (and the pin outline).
  // Everything inside the pin that is not close to a line is enamel.
  const strongT = Math.max(60, percentile(gmag, mask, 0.85) * 0.7);
  const strong = new Uint8Array(n);
  for (let i = 0; i < n; i++) strong[i] = mask[i] && gmag[i] > strongT ? 1 : 0;
  const comp = new Int32Array(n).fill(-1);
  const compSize = [];
  for (let i = 0; i < n; i++) {
    if (!strong[i] || comp[i] >= 0) continue;
    const id = compSize.length, stack = [i];
    comp[i] = id;
    let cnt = 0;
    while (stack.length) {
      const j = stack.pop(); cnt++;
      for (const k of neighbors8(j, w, n)) if (strong[k] && comp[k] < 0) { comp[k] = id; stack.push(k); }
    }
    compSize.push(cnt);
  }
  const LINE_MIN = Math.round(w * 0.12); // a run this long is a line, not a speck
  const lineZone = new Uint8Array(n);
  for (let i = 0; i < n; i++) if (comp[i] >= 0 && compSize[comp[i]] >= LINE_MIN) lineZone[i] = 1;
  dilate(lineZone, w, h, 3);
  const enamel = new Uint8Array(n);
  let enamelCount = 0;
  for (let i = 0; i < n; i++) if (mask[i] && !lineZone[i]) { enamel[i] = 1; enamelCount++; }
  // shrink the mask edge so the pin outline/background never counts as enamel
  const inner = mask.slice(); erode(inner, w, h, 4);
  for (let i = 0; i < n; i++) if (!inner[i] && enamel[i]) { enamel[i] = 0; enamelCount--; }

  // --- 1. Line crispness: edge width across the metal lines -------------------------------------
  // Walk across each strong line edge along its gradient and measure the 10%-90% rise distance.
  // Die-struck authentic lines rise in ~1-2 px; soft or rough scrapper lines take longer.
  const widths = [];
  const stepEdges = Math.max(1, Math.round(Math.sqrt(n) / 300));
  for (let y = 7; y < h - 7; y += stepEdges) {
    for (let x = 7; x < w - 7; x += stepEdges) {
      const i = y * w + x;
      if (!(comp[i] >= 0 && compSize[comp[i]] >= LINE_MIN)) continue;
      const g = gmag[i];
      const ux = gxA[i] / g, uy = gyA[i] / g;
      // must be the gradient peak along its own direction
      if (g < sampleBilinear(gmag, w, x + ux, y + uy) || g < sampleBilinear(gmag, w, x - ux, y - uy)) continue;
      const prof = [];
      for (let t = -6; t <= 6; t++) prof.push(sampleBilinear(lum, w, x + ux * t, y + uy * t));
      const lo = (prof[0] + prof[1]) / 2, hi = (prof[11] + prof[12]) / 2;
      const span = hi - lo;
      if (span < 45) continue; // low-contrast edge, unreliable
      const t10 = crossing(prof, lo + 0.1 * span), t90 = crossing(prof, lo + 0.9 * span);
      if (t10 == null || t90 == null) continue;
      widths.push(Math.abs(t90 - t10));
    }
  }
  widths.sort((a, b) => a - b);
  const edgeWidth = widths.length ? widths[(widths.length / 2) | 0] : 2.5; // px at work size

  // --- 2 & 3. Enamel smoothness and specks ---------------------------------------------------
  // For every enamel pixel compare it with a ring around it: the ring spread measures ripples
  // and blotches; a pixel far from its ring is a speck, dust or bubble.
  const R = 6;
  const localSd = [];
  const speckMap = new Uint8Array(n);
  for (let y = R; y < h - R; y++) {
    for (let x = R; x < w - R; x++) {
      const i = y * w + x;
      if (!enamel[i]) continue;
      let s = 0, s2 = 0, c = 0;
      for (let dy = -R; dy <= R; dy++) {
        for (let dx = -R; dx <= R; dx++) {
          if (Math.abs(dx) <= 3 && Math.abs(dy) <= 3) continue;
          const k = i + dy * w + dx;
          if (!enamel[k]) continue;
          const v = lum[k];
          s += v; s2 += v * v; c++;
        }
      }
      if (c < 30) continue;
      const mean = s / c;
      const sd = Math.sqrt(Math.max(0, s2 / c - mean * mean));
      if ((x + y) % 2 === 0) localSd.push(sd);
      const dev = Math.abs(lum[i] - mean);
      if (dev > 35 && dev > 4 * (sd + 2)) speckMap[i] = 1;
    }
  }
  localSd.sort((a, b) => a - b);
  // 75th percentile: robust to a few lines leaking in, still sensitive to widespread blotchiness
  const enamelNoise = localSd.length ? localSd[(localSd.length * 0.75) | 0] : 0;

  // group speck pixels into blobs so one big speck isn't counted many times
  const specks = [];
  const seen = new Uint8Array(n);
  for (let i = 0; i < n; i++) {
    if (!speckMap[i] || seen[i]) continue;
    const stack = [i]; seen[i] = 1;
    let sx = 0, sy = 0, cnt = 0;
    while (stack.length) {
      const j = stack.pop();
      sx += j % w; sy += (j / w) | 0; cnt++;
      for (const k of neighbors8(j, w, n)) if (speckMap[k] && !seen[k]) { seen[k] = 1; stack.push(k); }
    }
    if (cnt <= 60) specks.push({ x: sx / cnt / w, y: sy / cnt / h, size: cnt });
  }
  const speckDensity = specks.length / Math.max(1, enamelCount / 10000); // specks per 10k enamel px

  // --- 4 & 5. Color bleed and fidelity ---------------------------------------------------------
  // Quantize the pin's colors with k-means. Clean enamel cells sit tightly on a few colors;
  // bleed and muddy fills leave enamel pixels sitting between two palette colors.
  const palette = kmeans(data, mask, w, h, 8);
  let farN = 0, muddy = 0;
  for (let i = 0; i < n; i += 2) {
    if (!enamel[i]) continue;
    const p = i * 4;
    let best = Infinity, second = Infinity;
    for (const c of palette) {
      const d = (data[p] - c[0]) ** 2 + (data[p + 1] - c[1]) ** 2 + (data[p + 2] - c[2]) ** 2;
      if (d < best) { second = best; best = d; } else if (d < second) second = d;
    }
    const db = Math.sqrt(best), ds = Math.sqrt(second);
    farN++;
    if (db > 22 && ds < db * 1.5) muddy++;
  }
  const colorBleed = farN ? muddy / farN : 0;

  let satSum = 0, satN = 0;
  for (let i = 0; i < n; i++) if (mask[i]) { satSum += sat[i]; satN++; }
  const meanSat = satN ? satSum / satN : 0;

  // --- Scoring ---------------------------------------------------------------------------------
  // Each signal is mapped to a 0-100 "risk" (higher = more scrapper-like). Ranges were set from
  // typical phone photos of authentic vs. scrapper pins under normal indoor light.
  const signals = [
    {
      id: 'lines', label: 'Metal line crispness',
      risk: clampRisk(1.8, 3.8, edgeWidth),
      detail: edgeWidth < 2.3 ? 'Lines look sharp and even' :
              edgeWidth < 3.1 ? 'Lines are a little soft' : 'Lines look soft, wavy or rough',
      weight: 1.2,
    },
    {
      id: 'enamel', label: 'Enamel smoothness',
      risk: clampRisk(3.5, 11, enamelNoise),
      detail: enamelNoise < 5 ? 'Enamel fill looks flat and even' :
              enamelNoise < 8.5 ? 'Some unevenness in the enamel' : 'Blotchy or rippled enamel fill',
      weight: 1.3,
    },
    {
      id: 'specks', label: 'Specks & debris',
      risk: clampRisk(1, 9, specks.length), // one speck can be dust on the lens; several is a pattern
      detail: specks.length === 0 ? 'No specks found' :
              `${specks.length} speck${specks.length === 1 ? '' : 's'} found in the enamel`,
      weight: 1.4,
    },
    {
      id: 'bleed', label: 'Color bleed',
      risk: clampRisk(0.05, 0.28, colorBleed),
      detail: colorBleed < 0.1 ? 'Colors stay inside their lines' :
              colorBleed < 0.2 ? 'A little color mixing at edges' : 'Colors look muddy / bleeding',
      weight: 1.1,
    },
    {
      id: 'color', label: 'Color vibrancy',
      risk: clampRisk(0.38, 0.14, meanSat),
      detail: meanSat > 0.32 ? 'Colors look vivid' :
              meanSat > 0.2 ? 'Colors are a bit muted' : 'Colors look washed out',
      weight: 0.6,
    },
  ];

  const focusOk = lapVar > 60;
  // Blur fakes "soft lines", so discount that signal when the photo itself is soft.
  if (!focusOk) {
    const lines = signals.find(s => s.id === 'lines');
    lines.risk = Math.round(lines.risk * 0.5);
    lines.detail += ' (photo is soft, so this counts less)';
  }

  let wsum = 0, rsum = 0;
  for (const s of signals) { rsum += s.risk * s.weight; wsum += s.weight; }
  // A scrapper often has one or two glaring defects rather than everything slightly off,
  // so blend the weighted average with the worst single signal.
  const worst = Math.max(...signals.map(s => s.risk));
  let score = 0.5 * (rsum / wsum) + 0.5 * worst;
  // Two or more strongly flagged signals is more telling than the average suggests.
  const flagged = signals.filter(s => s.risk >= 70).length;
  if (flagged >= 2) score = Math.min(100, score + 8 * (flagged - 1));

  // Image quality - poor photos reduce confidence instead of flagging the pin.
  const quality = {
    focus: focusOk ? 'good' : lapVar > 25 ? 'fair' : 'blurry',
    glare: glareFrac < 0.04 ? 'low' : glareFrac < 0.12 ? 'some' : 'high',
    framing: coverage > 0.12 && coverage < 0.97 ? 'good' : coverage <= 0.12 ? 'pin too small' : 'tight',
    resolution: `${source.naturalWidth || source.videoWidth || source.width}×${source.naturalHeight || source.videoHeight || source.height}`,
  };
  let confidence = 90;
  if (quality.focus === 'fair') confidence -= 20;
  if (quality.focus === 'blurry') confidence -= 40;
  if (quality.glare === 'some') confidence -= 10;
  if (quality.glare === 'high') confidence -= 25;
  if (quality.framing === 'pin too small') confidence -= 20;

  score = Math.round(score);
  const verdict = score >= 60 ? 'likely-scrapper' : score >= 38 ? 'suspicious' : 'likely-authentic';

  return {
    score,
    verdict,
    confidence: Math.max(15, confidence),
    signals,
    specks,
    quality,
    palette: palette.map(c => `rgb(${c.map(Math.round).join(',')})`),
    ms: Math.round(performance.now() - t0),
    raw: { edgeWidth, enamelNoise, speckDensity, colorBleed, meanSat, lapVar, glareFrac, coverage },
  };
}

// ----------------------------------------------------------------------------------------------

function toPixels(source) {
  const sw = source.naturalWidth || source.videoWidth || source.width;
  const sh = source.naturalHeight || source.videoHeight || source.height;
  const scale = Math.min(1, WORK_SIZE / Math.max(sw, sh));
  const w = Math.max(16, Math.round(sw * scale));
  const h = Math.max(16, Math.round(sh * scale));
  const canvas = document.createElement('canvas');
  canvas.width = w; canvas.height = h;
  const ctx = canvas.getContext('2d', { willReadFrequently: true });
  ctx.imageSmoothingQuality = 'high';
  ctx.drawImage(source, 0, 0, w, h);
  return { data: ctx.getImageData(0, 0, w, h).data, w, h };
}

// Background = color of the image border. Pin = everything that differs enough from it,
// cleaned up by filling from the border. Falls back to the central 80% if that fails.
function pinMask(data, lum, w, h) {
  const n = w * h;
  const border = [];
  for (let x = 0; x < w; x++) { border.push(x, (h - 1) * w + x); }
  for (let y = 0; y < h; y++) { border.push(y * w, y * w + w - 1); }
  let br = 0, bg = 0, bb = 0;
  for (const i of border) { br += data[i * 4]; bg += data[i * 4 + 1]; bb += data[i * 4 + 2]; }
  br /= border.length; bg /= border.length; bb /= border.length;
  let spread = 0;
  for (const i of border) {
    spread += Math.hypot(data[i * 4] - br, data[i * 4 + 1] - bg, data[i * 4 + 2] - bb);
  }
  spread /= border.length;

  const thresh = Math.max(28, spread * 2.2);
  const bgLike = new Uint8Array(n);
  for (let i = 0; i < n; i++) {
    const p = i * 4;
    bgLike[i] = Math.hypot(data[p] - br, data[p + 1] - bg, data[p + 2] - bb) < thresh ? 1 : 0;
  }
  // flood fill background from the border
  const bgMask = new Uint8Array(n);
  const stack = border.filter(i => bgLike[i]);
  for (const i of stack) bgMask[i] = 1;
  while (stack.length) {
    const j = stack.pop();
    const x = j % w;
    if (x > 0 && bgLike[j - 1] && !bgMask[j - 1]) { bgMask[j - 1] = 1; stack.push(j - 1); }
    if (x < w - 1 && bgLike[j + 1] && !bgMask[j + 1]) { bgMask[j + 1] = 1; stack.push(j + 1); }
    if (j >= w && bgLike[j - w] && !bgMask[j - w]) { bgMask[j - w] = 1; stack.push(j - w); }
    if (j < n - w && bgLike[j + w] && !bgMask[j + w]) { bgMask[j + w] = 1; stack.push(j + w); }
  }
  const mask = new Uint8Array(n);
  let cnt = 0;
  for (let i = 0; i < n; i++) { mask[i] = bgMask[i] ? 0 : 1; cnt += mask[i]; }

  if (cnt < n * 0.08 || spread > 45) {
    // busy background or the pin fills the frame: use the central region
    mask.fill(0);
    for (let y = Math.round(h * 0.1); y < h * 0.9; y++)
      for (let x = Math.round(w * 0.1); x < w * 0.9; x++) mask[y * w + x] = 1;
  }
  return mask;
}

function neighbors8(j, w, n) {
  const x = j % w, out = [];
  for (const k of [j - w, j + w]) if (k >= 0 && k < n) out.push(k);
  if (x > 0) for (const k of [j - 1, j - w - 1, j + w - 1]) if (k >= 0 && k < n) out.push(k);
  if (x < w - 1) for (const k of [j + 1, j - w + 1, j + w + 1]) if (k >= 0 && k < n) out.push(k);
  return out;
}

// Square dilation/erosion of a 0/1 mask, separable (rows then columns).
function morph(m, w, h, r, val) {
  const tmp = new Uint8Array(m.length);
  for (let y = 0; y < h; y++) {
    let last = -1e9;
    for (let x = 0; x < w; x++) { if (m[y * w + x] === val) last = x; tmp[y * w + x] = x - last <= r ? val : 1 - val; }
    last = 1e9;
    for (let x = w - 1; x >= 0; x--) { if (m[y * w + x] === val) last = x; if (last - x <= r) tmp[y * w + x] = val; }
  }
  for (let x = 0; x < w; x++) {
    let last = -1e9;
    for (let y = 0; y < h; y++) { if (tmp[y * w + x] === val) last = y; m[y * w + x] = y - last <= r ? val : 1 - val; }
    last = 1e9;
    for (let y = h - 1; y >= 0; y--) { if (tmp[y * w + x] === val) last = y; if (last - y <= r) m[y * w + x] = val; }
  }
}
const dilate = (m, w, h, r) => morph(m, w, h, r, 1);
const erode = (m, w, h, r) => morph(m, w, h, r, 0);

function sampleBilinear(a, w, x, y) {
  const x0 = Math.floor(x), y0 = Math.floor(y), fx = x - x0, fy = y - y0, i = y0 * w + x0;
  return a[i] * (1 - fx) * (1 - fy) + a[i + 1] * fx * (1 - fy) + a[i + w] * (1 - fx) * fy + a[i + w + 1] * fx * fy;
}

// First position along a monotone-ish profile where it crosses `level` (sub-pixel).
function crossing(prof, level) {
  const rising = prof[prof.length - 1] > prof[0];
  for (let t = 0; t < prof.length - 1; t++) {
    const a = prof[t], b = prof[t + 1];
    if (rising ? (a <= level && b >= level) : (a >= level && b <= level)) {
      return t + (b === a ? 0 : (level - a) / (b - a));
    }
  }
  return null;
}

function percentile(arr, mask, q) {
  const hist = new Uint32Array(1024);
  let total = 0;
  for (let i = 0; i < arr.length; i++) {
    if (!mask[i]) continue;
    hist[Math.min(1023, arr[i] | 0)]++; total++;
  }
  const target = total * q;
  let acc = 0;
  for (let b = 0; b < 1024; b++) { acc += hist[b]; if (acc >= target) return b; }
  return 1023;
}

function kmeans(data, mask, w, h, k) {
  const pts = [];
  for (let i = 0; i < w * h; i += 3) if (mask[i]) pts.push([data[i * 4], data[i * 4 + 1], data[i * 4 + 2]]);
  if (pts.length < k) return [[128, 128, 128]];
  // k-means++-style seeding (deterministic: farthest point)
  const centers = [pts[(pts.length / 2) | 0].slice()];
  while (centers.length < k) {
    let bestD = -1, bestP = null;
    for (let i = 0; i < pts.length; i += 7) {
      const p = pts[i];
      let d = Infinity;
      for (const c of centers) d = Math.min(d, (p[0] - c[0]) ** 2 + (p[1] - c[1]) ** 2 + (p[2] - c[2]) ** 2);
      if (d > bestD) { bestD = d; bestP = p; }
    }
    centers.push(bestP.slice());
  }
  for (let iter = 0; iter < 8; iter++) {
    const sums = centers.map(() => [0, 0, 0, 0]);
    for (const p of pts) {
      let bi = 0, bd = Infinity;
      for (let c = 0; c < k; c++) {
        const d = (p[0] - centers[c][0]) ** 2 + (p[1] - centers[c][1]) ** 2 + (p[2] - centers[c][2]) ** 2;
        if (d < bd) { bd = d; bi = c; }
      }
      const s = sums[bi]; s[0] += p[0]; s[1] += p[1]; s[2] += p[2]; s[3]++;
    }
    for (let c = 0; c < k; c++) if (sums[c][3]) centers[c] = [sums[c][0] / sums[c][3], sums[c][1] / sums[c][3], sums[c][2] / sums[c][3]];
  }
  return centers;
}

// Map a measurement onto 0-100 risk. `good` is the value at 0 risk, `bad` at 100 risk
// (works whether bigger is better or worse).
function clampRisk(good, bad, v) {
  const t = (v - good) / (bad - good);
  return Math.round(Math.max(0, Math.min(1, t)) * 100);
}
