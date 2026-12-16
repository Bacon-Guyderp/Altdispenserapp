// ClipCraft 3D: the window. Prompt -> storyboard -> narration -> 3D preview -> MP4.
import * as THREE from 'three';
import { Assets } from './engine/assets.js';
import { World } from './engine/world.js';
import { drawOverlay } from './engine/overlay.js';
import { runSelftest } from './selftest.js';

const $ = (id) => document.getElementById(id);
const cc = window.cc;

const EXAMPLES = [
  'What happens if you swallow gum?',
  'What if you fell into a volcano?',
  'What happens if you never sleep?',
  'What if you were launched into space?',
  'What happens to your body in freezing water?',
  'Why do cars have crumple zones?',
];

const state = {
  vocab: null,
  settings: {},
  library: [],
  voices: [],
  sb: null,
  timeline: [],
  total: 0,
  audioPath: '',
  t: 0,
  playing: false,
  exporting: false,
  frameNo: 0,
  starModel: localStorage.getItem('star') || 'auto',
  launch: {},
};

const assets = new Assets();
const glCanvas = document.createElement('canvas');
const world = new World(glCanvas, assets);
const out = $('out');
const outCtx = out.getContext('2d');
const audioEl = new Audio();
audioEl.preload = 'auto';

// ------------------------------------------------------------------ helpers

function setStatus(msg, error = false) {
  $('status').textContent = msg;
  $('status').classList.toggle('error', !!error);
}
function busy(msg) {
  $('busy').classList.toggle('hidden', !msg);
  if (msg) $('busyText').textContent = msg;
}
function fmt(t) {
  t = Math.max(0, t);
  return `${Math.floor(t / 60)}:${String(Math.floor(t % 60)).padStart(2, '0')}`;
}
function el(tag, attrs = {}, ...kids) {
  const e = document.createElement(tag);
  for (const [k, v] of Object.entries(attrs)) {
    if (k === 'class') e.className = v;
    else if (k.startsWith('on')) e.addEventListener(k.slice(2), v);
    else if (k === 'value') e.value = v;
    else if (v !== false && v !== undefined && v !== null) e.setAttribute(k, v === true ? '' : v);
  }
  for (const k of kids.flat()) if (k !== null && k !== undefined) e.append(k.nodeType ? k : document.createTextNode(k));
  return e;
}
function options(select, list, value) {
  select.innerHTML = '';
  for (const [v, label] of list) select.append(el('option', { value: v }, label));
  if (value !== undefined) select.value = value;
}
function resolution() {
  const [w, h] = String(state.settings.resolution || '1080x1920').split('x').map(Number);
  return { w: w || 1080, h: h || 1920 };
}
function cap(s) { return s.charAt(0).toUpperCase() + s.slice(1).replace(/_/g, ' '); }

function modelOptions() {
  const list = Object.keys(state.vocab.builtinModels).map((k) => ['builtin:' + k, (k === 'human' ? 'Person' : cap(k))]);
  for (const m of state.library) list.push(['lib:' + m.id, '★ ' + m.name]);
  return list;
}

// ------------------------------------------------------------------ preview sizing + drawing

function layoutPreview() {
  const vp = $('viewport');
  const { w, h } = resolution();
  const maxW = vp.clientWidth - 24;
  const maxH = vp.clientHeight - 24;
  const s = Math.min(maxW / w, maxH / h);
  const cssW = Math.max(50, Math.floor(w * s));
  const cssH = Math.max(50, Math.floor(h * s));
  out.style.width = cssW + 'px';
  out.style.height = cssH + 'px';
  if (state.exporting) return;
  const dpr = Math.min(window.devicePixelRatio || 1, 2);
  const scale = Math.min(1, (cssH * dpr) / h);
  const pw = Math.round(w * scale);
  const ph = Math.round(h * scale);
  if (out.width !== pw || out.height !== ph) { out.width = pw; out.height = ph; }
  world.setSize(pw, ph);
  drawFrame(state.t);
}

function composite(ctx, W, H, info) {
  ctx.save();
  if (info && info.freeze) ctx.filter = 'grayscale(1) contrast(1.2)';
  ctx.drawImage(glCanvas, 0, 0, W, H);
  ctx.restore();
  if (info) drawOverlay(ctx, W, H, { ...info, settings: state.settings });
}

function drawFrame(t) {
  if (!state.sb || !world.built.length) {
    outCtx.fillStyle = '#000';
    outCtx.fillRect(0, 0, out.width, out.height);
    return null;
  }
  const info = world.renderAt(t, state.frameNo++);
  composite(outCtx, out.width, out.height, info);
  // transport + highlight
  $('time').textContent = `${fmt(t)} / ${fmt(state.total)}`;
  if (!state.scrubbing) $('scrub').value = state.total ? Math.round((t / state.total) * 1000) : 0;
  if (info && info.index !== state.currentScene) {
    state.currentScene = info.index;
    document.querySelectorAll('.scene').forEach((s, i) => s.classList.toggle('current', i === info.index));
  }
  return info;
}

let lastClock = 0;
function tick(now) {
  if (state.playing && !state.exporting) {
    if (state.audioOk && !audioEl.paused) state.t = audioEl.currentTime;
    else state.t += (now - lastClock) / 1000;
    if (state.t >= state.total) { state.t = state.total; pause(); }
    drawFrame(state.t);
  }
  lastClock = now;
  requestAnimationFrame(tick);
}

function play() {
  if (!state.sb || state.exporting) return;
  if (state.t >= state.total - 0.05) state.t = 0;
  state.playing = true;
  $('btnPlay').textContent = '❚❚';
  state.audioOk = !!audioEl.src;
  if (state.audioOk) {
    audioEl.currentTime = state.t;
    audioEl.play().catch(() => { state.audioOk = false; });
  }
}
function pause() {
  state.playing = false;
  $('btnPlay').textContent = '▶';
  audioEl.pause();
}
function seek(t) {
  state.t = Math.max(0, Math.min(state.total, t));
  if (state.playing && state.audioOk) audioEl.currentTime = state.t;
  drawFrame(state.t);
}

// ------------------------------------------------------------------ building

let buildToken = 0;
async function rebuild({ quiet = false } = {}) {
  if (!state.sb) return;
  const token = ++buildToken;
  try {
    if (!quiet) busy('Recording narration...');
    const sb = state.sb;
    const res = await cc.buildAudio(sb, { voice: $('voice').value, rate: Number($('rate').value) });
    if (token !== buildToken) return;
    state.timeline = res.timeline;
    state.total = res.total;
    state.audioPath = res.audioPath;
    const wasPlaying = state.playing;
    if (wasPlaying) pause();
    audioEl.src = res.audioUrl;
    if (!quiet) busy('Building 3D scenes...');
    await world.build(sb, res.timeline, (m) => !quiet && busy(m));
    if (token !== buildToken) return;
    $('emptyMsg').classList.add('hidden');
    state.t = Math.min(state.t, state.total);
    updateDurations();
    drawFrame(state.t);
    setStatus(`${sb.scenes.length} scenes · ${fmt(state.total)}${res.spoken === false ? ' · no narrator voice found, captions only' : ''}`);
    if (wasPlaying) play();
  } catch (e) {
    console.error(e);
    setStatus('Could not build the video: ' + e.message, true);
  } finally {
    if (token === buildToken) busy('');
  }
}

let rebuildTimer = null;
function scheduleRebuild() {
  clearTimeout(rebuildTimer);
  setStatus('Updating...');
  rebuildTimer = setTimeout(() => rebuild({ quiet: true }), 650);
}

async function generate() {
  const prompt = $('prompt').value.trim() || $('prompt').placeholder;
  localStorage.setItem('prompt', prompt);
  pause();
  busy($('mode').value === 'ai' ? 'Claude is writing your storyboard...' : 'Writing your storyboard...');
  try {
    const sb = await cc.story.generate({ prompt, mode: $('mode').value, length: $('length').value, starModel: state.starModel });
    if ($('mood').value) sb.mood = $('mood').value;
    state.sb = sb;
    state.t = 0;
    renderStoryboard();
    await rebuild();
    play();
  } catch (e) {
    busy('');
    setStatus(e.message, true);
  }
}

// ------------------------------------------------------------------ storyboard editor

function renderStoryboard() {
  const sb = state.sb;
  const box = $('scenes');
  box.innerHTML = '';
  if (!sb) return;
  $('sbTitle').value = sb.title;
  options($('sbMood'), state.vocab.moods.map((m) => [m, cap(m)]), sb.mood);
  const V = state.vocab;
  sb.scenes.forEach((sc, i) => {
    const changed = () => scheduleRebuild();
    const sel = (key, list) => {
      const s = el('select', { onchange: (e) => { sc[key] = e.target.value; changed(); } });
      options(s, list, sc[key]);
      return el('label', {}, cap(key), s);
    };
    const actors = el('div', { class: 'actors' });
    sc.actors.forEach((a, ai) => {
      const model = el('select', { title: 'Model', onchange: (e) => { a.model = e.target.value; changed(); } });
      options(model, modelOptions(), a.model);
      const action = el('select', { title: 'Action', onchange: (e) => { a.action = e.target.value; changed(); } });
      options(action, Object.keys(V.actions).map((k) => [k, cap(k)]), a.action);
      const color = el('input', { type: 'color', title: 'Colour (shirt / paint). Clear with right-click.', value: a.color || '#888888', oninput: (e) => { a.color = e.target.value; changed(); }, oncontextmenu: (e) => { e.preventDefault(); a.color = ''; changed(); } });
      const del = el('button', { class: 'x', title: 'Remove', onclick: () => { sc.actors.splice(ai, 1); if (!sc.actors.length) sc.actors.push({ model: 'builtin:human', action: 'idle', x: 0, z: 0, facing: 0, scale: 1, color: '', label: '', inside: false }); sc.focus = Math.min(sc.focus, sc.actors.length - 1); renderStoryboard(); changed(); } }, '✕');
      const num = (key, step, label) => el('label', {}, label, el('input', { type: 'number', step, value: a[key], onchange: (e) => { a[key] = Number(e.target.value) || 0; if (key === 'scale' && a.scale <= 0) a.scale = 0.1; changed(); } }));
      const more = el('div', { class: 'more' },
        num('x', 0.25, 'X (m)'), num('z', 0.25, 'Z (m)'), num('facing', 15, 'Facing°'), num('scale', 0.1, 'Size ×'),
        el('label', {}, 'Label', el('input', { type: 'text', value: a.label, placeholder: 'none', onchange: (e) => { a.label = e.target.value; changed(); } })),
      );
      const inside = el('label', { title: 'Put this object inside the person (seen with the X-ray effect)' },
        el('span', {}, el('input', { type: 'checkbox', checked: a.inside || undefined, onchange: (e) => { a.inside = e.target.checked; changed(); } }), ' inside body'));
      more.append(inside);
      actors.append(el('div', { class: 'actor' }, model, action, color, del, more));
    });
    const focus = el('select', { onchange: (e) => { sc.focus = Number(e.target.value); changed(); } });
    options(focus, sc.actors.map((a, k) => [String(k), `${k + 1}: ${(modelOptions().find((m) => m[0] === a.model) || [0, a.model])[1]}`]), String(sc.focus));

    const card = el('div', { class: 'scene' },
      el('div', { class: 'scene-head' },
        el('span', { class: 'num', title: 'Jump to this scene', onclick: () => seek((state.timeline[i] || { start: 0 }).start + 0.01) }, `Scene ${i + 1}`),
        el('span', { class: 'dur', 'data-dur': i }, ''),
        el('button', { title: 'Move up', disabled: i === 0 || undefined, onclick: () => { sb.scenes.splice(i - 1, 0, sb.scenes.splice(i, 1)[0]); renderStoryboard(); changed(); } }, '↑'),
        el('button', { title: 'Move down', disabled: i === sb.scenes.length - 1 || undefined, onclick: () => { sb.scenes.splice(i + 1, 0, sb.scenes.splice(i, 1)[0]); renderStoryboard(); changed(); } }, '↓'),
        el('button', { title: 'Duplicate', onclick: () => { sb.scenes.splice(i + 1, 0, JSON.parse(JSON.stringify(sc))); renderStoryboard(); changed(); } }, '⧉'),
        el('button', { title: 'Delete scene', disabled: sb.scenes.length === 1 || undefined, onclick: () => { sb.scenes.splice(i, 1); renderStoryboard(); changed(); } }, '🗑'),
      ),
      el('textarea', { rows: 2, placeholder: 'Narration for this scene', oninput: (e) => { sc.narration = e.target.value; changed(); } }, sc.narration),
      el('div', { class: 'grid' },
        sel('setting', Object.keys(V.settings).map((k) => [k, cap(k)])),
        sel('time', V.times.map((k) => [k, cap(k)])),
        sel('camera', Object.keys(V.cameras).map((k) => [k, cap(k)])),
        sel('effect', Object.keys(V.effects).map((k) => [k, k === 'xray' ? 'X-ray' : cap(k)])),
        sel('sfx', V.sfx.map((k) => [k, cap(k)])),
        el('label', {}, 'Camera follows', focus),
      ),
      actors,
      el('div', { class: 'row between' },
        el('button', { class: 'small', onclick: () => { sc.actors.push({ model: 'builtin:human', action: 'idle', x: sc.actors.length * 1.2 * (sc.actors.length % 2 ? 1 : -1), z: 0, facing: 0, scale: 1, color: '', label: '', inside: false }); renderStoryboard(); changed(); } }, '+ Actor'),
        el('div', { class: 'audio' },
          el('span', { title: sc.audioFile || '' }, sc.audioFile ? '🎙 ' + sc.audioFile.split(/[\\/]/).pop() : 'Narrator: voice'),
          el('button', { class: 'small', title: 'Use your own recording for this scene', onclick: async () => { const p = await cc.pickAudio(); if (p) { sc.audioFile = p; renderStoryboard(); changed(); } } }, 'Own audio…'),
          sc.audioFile ? el('button', { class: 'small', onclick: () => { sc.audioFile = ''; renderStoryboard(); changed(); } }, '✕') : null,
        ),
      ),
    );
    box.append(card);
  });
  updateDurations();
}

function updateDurations() {
  document.querySelectorAll('[data-dur]').forEach((n) => {
    const tl = state.timeline[Number(n.dataset.dur)];
    n.textContent = tl ? `${tl.duration.toFixed(1)} s` : '';
  });
}

function newScene() {
  const last = state.sb.scenes[state.sb.scenes.length - 1];
  return { narration: '', setting: last ? last.setting : 'studio', time: last ? last.time : 'day', camera: 'medium', focus: 0, effect: 'none', sfx: 'none', audioFile: '', actors: [{ model: state.starModel !== 'auto' ? state.starModel : 'builtin:human', action: 'idle', x: 0, z: 0, facing: 0, scale: 1, color: '', label: '', inside: false }] };
}

// ------------------------------------------------------------------ library

async function refreshLibrary() {
  state.library = await cc.library.list();
  assets.setLibrary(state.library);
  const grid = $('libgrid');
  grid.innerHTML = '';
  if (!state.library.length) grid.append(el('p', { class: 'hint', style: 'grid-column: 1 / -1' }, 'No models yet. Import a model and it can star in your videos. Free models: Sketchfab, Poly Pizza, Mixamo (characters with animations).'));
  for (const m of state.library) {
    const img = m.hasThumb ? el('img', { src: `app://lib/${m.id}/thumb.png?v=${m.thumbV || m.added}`, alt: '' }) : el('div', { class: 'ph' }, m.format.toUpperCase());
    grid.append(el('div', { class: 'libitem', title: m.name, onclick: () => openModel(m.id) },
      state.starModel === 'lib:' + m.id ? el('span', { class: 'star' }, '★') : null, img, el('div', { class: 'nm' }, m.name)));
  }
  fillStarSelect();
  if (state.sb) renderStoryboard();
}

function fillStarSelect() {
  const list = [['auto', 'Person (default)']];
  for (const m of state.library) list.push(['lib:' + m.id, '★ ' + m.name]);
  if (!list.some((x) => x[0] === state.starModel)) state.starModel = 'auto';
  options($('star'), list, state.starModel);
}

// Loads a model once to measure it, render a thumbnail and record its animations.
const thumbCanvas = document.createElement('canvas');
thumbCanvas.width = thumbCanvas.height = 256;
let thumbRenderer = null;
function studio(obj) {
  const scene = new THREE.Scene();
  scene.background = new THREE.Color('#151922');
  scene.add(new THREE.HemisphereLight('#ffffff', '#334', 1.6));
  const d = new THREE.DirectionalLight('#ffffff', 2.2); d.position.set(3, 5, 4); scene.add(d);
  const box = new THREE.Box3().setFromObject(obj);
  const size = box.getSize(new THREE.Vector3());
  const center = box.getCenter(new THREE.Vector3());
  const r = Math.max(size.x, size.y, size.z) * 0.62 || 1;
  const cam = new THREE.PerspectiveCamera(35, 1, r / 100, r * 100);
  scene.add(obj);
  return { scene, cam, center, r };
}
async function processModel(meta) {
  if (!thumbRenderer) {
    thumbRenderer = new THREE.WebGLRenderer({ canvas: thumbCanvas, antialias: true, preserveDrawingBuffer: true, alpha: false });
    thumbRenderer.outputColorSpace = THREE.SRGBColorSpace;
    thumbRenderer.toneMapping = THREE.ACESFilmicToneMapping;
  }
  const t = await assets.template(meta.id);
  const inst = await assets.instance('lib:' + meta.id);
  if (inst.error) throw new Error(inst.error);
  const s = studio(inst.root);
  const dist = s.r / Math.tan((35 * Math.PI) / 360);
  s.cam.position.set(s.center.x + dist * 0.55, s.center.y + dist * 0.3, s.center.z + dist * 0.8);
  s.cam.lookAt(s.center);
  thumbRenderer.render(s.scene, s.cam);
  await cc.library.saveThumb(meta.id, thumbCanvas.toDataURL('image/png'));
  const patch = { nativeHeight: t.nativeHeight, animations: t.clips.map((c) => c.name) };
  if (!meta.height) patch.height = Math.round((t.nativeHeight > 0.05 && t.nativeHeight < 60 ? t.nativeHeight : 1) * 100) / 100;
  await cc.library.update(meta.id, patch);
}

async function importPaths(paths) {
  if (!paths.length) return;
  busy('Importing models...');
  const errors = [];
  try {
    const metas = await cc.library.importPaths(paths).catch((e) => { errors.push(e.message); return []; });
    await refreshLibrary();
    for (const m of metas) {
      try { await processModel(m); } catch (e) { errors.push(`${m.name}: ${e.message}`); }
    }
    await refreshLibrary();
    setStatus(errors.length ? 'Some models could not be loaded: ' + errors.join('; ') : `Imported ${metas.length} model${metas.length === 1 ? '' : 's'}. Click one to set its name, size and facing.`, !!errors.length);
    if (metas.length === 1 && !errors.length) openModel(metas[0].id);
  } finally { busy(''); }
}

// model editor dialog with a turntable preview
let mm = null;
async function openModel(id) {
  const meta = state.library.find((m) => m.id === id);
  if (!meta) return;
  $('modelModal').classList.remove('hidden');
  $('mmName').value = meta.name;
  $('mmTags').value = (meta.tags || []).join(', ');
  $('mmDesc').value = meta.description || '';
  $('mmHeight').value = meta.height || '';
  $('mmYaw').value = String(meta.yaw || 0);
  $('mmUp').value = meta.upAxis || 'y';
  $('mmInfo').textContent = `${meta.format.toUpperCase()} · ${meta.animations && meta.animations.length ? 'animations: ' + meta.animations.join(', ') : 'no animations (it will be moved as a whole)'}`;
  $('mmStar').textContent = state.starModel === 'lib:' + id ? '★ Main character' : 'Use as main character';
  mm = { id, running: true };
  const canvas = $('mmPreview');
  canvas.width = canvas.height = 560;
  if (!mm.renderer) {
    mm.renderer = openModel.renderer || new THREE.WebGLRenderer({ canvas, antialias: true });
    openModel.renderer = mm.renderer;
    mm.renderer.outputColorSpace = THREE.SRGBColorSpace;
    mm.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    mm.renderer.setSize(560, 560, false);
  }
  const showPreview = async () => {
    const inst = await assets.instance('lib:' + id);
    const holder = new THREE.Group();
    holder.add(inst.root);
    const s = studio(holder);
    const floor = new THREE.Mesh(new THREE.CircleGeometry(s.r * 1.6, 48), new THREE.MeshStandardMaterial({ color: '#232835' }));
    floor.rotation.x = -Math.PI / 2;
    s.scene.add(floor);
    const marker = new THREE.Mesh(new THREE.ConeGeometry(s.r * 0.06, s.r * 0.15, 12), new THREE.MeshBasicMaterial({ color: '#ffcc33' }));
    marker.rotation.x = Math.PI / 2;
    marker.position.set(0, 0.01, s.r * 1.3);
    s.scene.add(marker);
    const mixer = inst.clips.length ? new THREE.AnimationMixer(inst.inner) : null;
    if (mixer) mixer.clipAction(inst.clips[0]).play();
    const dist = s.r / Math.tan((35 * Math.PI) / 360) * 1.1;
    const start = performance.now();
    const my = mm;
    my.token = (my.token || 0) + 1;
    const tok = my.token;
    const loop = (now) => {
      if (!my.running || my.token !== tok) return;
      const a = ((now - start) / 1000) * 0.6;
      s.cam.position.set(s.center.x + Math.sin(a) * dist, s.center.y + dist * 0.3, s.center.z + Math.cos(a) * dist);
      s.cam.lookAt(s.center);
      if (mixer) mixer.setTime((now - start) / 1000);
      my.renderer.render(s.scene, s.cam);
      requestAnimationFrame(loop);
    };
    requestAnimationFrame(loop);
  };
  mm.refresh = showPreview;
  showPreview().catch((e) => { $('mmInfo').textContent = 'Could not load: ' + e.message; });
}

async function saveModelEdits(refreshPreview) {
  if (!mm) return;
  const patch = {
    name: $('mmName').value.trim() || 'Model',
    tags: $('mmTags').value.split(',').map((t) => t.trim()).filter(Boolean),
    description: $('mmDesc').value.trim(),
    height: Number($('mmHeight').value) || null,
    yaw: Number($('mmYaw').value) || 0,
    upAxis: $('mmUp').value,
  };
  await cc.library.update(mm.id, patch);
  await refreshLibrary();
  if (refreshPreview && mm.refresh) mm.refresh();
  if (state.sb && state.sb.scenes.some((s) => s.actors.some((a) => a.model === 'lib:' + mm.id))) { world.cache.clear(); scheduleRebuild(); }
}

// ------------------------------------------------------------------ export

let cancelExport = false;
async function exportVideo(outPathOverride, overrides = {}) {
  if (!state.sb || state.exporting) return null;
  pause();
  const outPath = outPathOverride || (await cc.render.chooseOutput(state.sb.title));
  if (!outPath) return null;
  const { w, h } = overrides.w ? overrides : resolution();
  const fps = Number(overrides.fps || state.settings.fps) || 30;
  const quality = overrides.quality || state.settings.quality;
  const frames = Math.ceil(state.total * fps);
  state.exporting = true;
  cancelExport = false;
  const modal = $('exportModal');
  modal.classList.remove('hidden');
  ['btnExportShow', 'btnExportPlay', 'btnExportClose'].forEach((b) => $(b).classList.add('hidden'));
  $('btnExportCancel').classList.remove('hidden');
  $('exportTitle').textContent = 'Exporting video';
  $('exportBar').style.width = '0%';
  const canvas = document.createElement('canvas');
  canvas.width = w; canvas.height = h;
  const ctx = canvas.getContext('2d', { willReadFrequently: true });
  world.setSize(w, h);
  const started = performance.now();
  let result = null;
  try {
    await cc.render.begin({ width: w, height: h, fps, audioPath: state.audioPath, outPath, quality });
    for (let f = 0; f < frames; f++) {
      if (cancelExport) throw new Error('cancelled');
      const t = f / fps;
      let info = world.renderAt(t, f);
      // never write a frame from a lost GPU context: wait for it to come back and render again
      for (let tries = 0; world.contextLost || world.renderer.getContext().isContextLost(); tries++) {
        if (tries > 3 || !(await world.ready())) throw new Error('The graphics card stopped responding. Try again, or turn off depth of field in Settings.');
        info = world.renderAt(t, f);
      }
      composite(ctx, w, h, info);
      const img = ctx.getImageData(0, 0, w, h);
      await cc.render.frame(new Uint8Array(img.data.buffer));
      if (f % 5 === 0 || f === frames - 1) {
        const el2 = (performance.now() - started) / 1000;
        const rate = (f + 1) / el2;
        $('exportBar').style.width = `${((f + 1) / frames) * 100}%`;
        $('exportText').textContent = `Frame ${f + 1} / ${frames} · ${rate.toFixed(1)} fps · about ${fmt((frames - f - 1) / Math.max(0.1, rate))} left`;
        // show progress in the preview too
        outCtx.drawImage(canvas, 0, 0, out.width, out.height);
        await new Promise((r) => setTimeout(r, 0));
      }
    }
    $('exportText').textContent = 'Finishing...';
    result = await cc.render.end();
    $('exportTitle').textContent = 'Done!';
    $('exportText').textContent = `${result}\n${frames} frames in ${fmt((performance.now() - started) / 1000)}`;
    $('btnExportShow').classList.remove('hidden');
    $('btnExportPlay').classList.remove('hidden');
    $('btnExportShow').onclick = () => cc.shell.show(result);
    $('btnExportPlay').onclick = () => cc.shell.open(result);
    setStatus('Saved ' + result);
  } catch (e) {
    await cc.render.cancel().catch(() => {});
    $('exportTitle').textContent = cancelExport ? 'Cancelled' : 'Export failed';
    $('exportText').textContent = cancelExport ? '' : e.message;
    if (!cancelExport) setStatus('Export failed: ' + e.message, true);
    if (outPathOverride) throw e;
  } finally {
    state.exporting = false;
    $('btnExportCancel').classList.add('hidden');
    $('btnExportClose').classList.remove('hidden');
    layoutPreview();
  }
  return result;
}

// ------------------------------------------------------------------ settings dialog

function openSettings() {
  const s = state.settings;
  $('settingsModal').classList.remove('hidden');
  $('stKey').value = '';
  $('stKeyState').textContent = s.hasApiKey ? (s.apiKeyFromEnv ? 'Using the ANTHROPIC_API_KEY environment variable.' : 'A key is saved. Paste a new one to replace it, or type "clear" to remove it.') : 'No key saved.';
  $('stModel').value = s.model;
  $('stRes').value = s.resolution;
  $('stFps').value = String(s.fps);
  $('stQuality').value = s.quality;
  $('stCaptions').value = s.captionStyle;
  $('stDof').value = s.dof ? '1' : '0';
  $('stWatermark').value = s.watermark || '';
  $('stMusic').value = s.musicVolume;
  $('stSfx').value = s.sfxVolume;
}

async function saveSettings() {
  const key = $('stKey').value.trim();
  const patch = {
    model: $('stModel').value.trim() || 'claude-opus-5-5',
    resolution: $('stRes').value,
    fps: Number($('stFps').value),
    quality: $('stQuality').value,
    captionStyle: $('stCaptions').value,
    dof: $('stDof').value === '1',
    watermark: $('stWatermark').value.trim(),
    musicVolume: Number($('stMusic').value),
    sfxVolume: Number($('stSfx').value),
  };
  if (key) patch.apiKey = key.toLowerCase() === 'clear' ? '' : key;
  const before = state.settings;
  state.settings = await cc.settings.set(patch);
  applySettings();
  $('settingsModal').classList.add('hidden');
  if (before.musicVolume !== state.settings.musicVolume || before.sfxVolume !== state.settings.sfxVolume) scheduleRebuild();
  else drawFrame(state.t);
}

function applySettings() {
  world.dof = !!state.settings.dof;
  if (!state.settings.hasApiKey && $('mode').value === 'ai' && !localStorage.getItem('mode')) $('mode').value = 'quick';
  updateModeHint();
  layoutPreview();
}

function updateModeHint() {
  const ai = $('mode').value === 'ai';
  $('modeHint').innerHTML = ai
    ? (state.settings.hasApiKey ? 'Claude writes the narration and plans every shot.' : 'AI scripts need an Anthropic API key. Add it in <b>Settings</b>, or switch to Quick script.')
    : 'Quick script works offline from a template. Rewrite any line in the storyboard.';
}

// ------------------------------------------------------------------ wiring

async function init() {
  state.vocab = await (await fetch('/shared/vocab.json')).json();
  state.launch = await cc.launch();
  state.settings = await cc.settings.get();
  for (const ex of EXAMPLES) $('examples').append(el('span', { class: 'chip', onclick: () => { $('prompt').value = ex; } }, ex));
  $('prompt').value = localStorage.getItem('prompt') || '';
  $('mode').value = localStorage.getItem('mode') || (state.settings.hasApiKey ? 'ai' : 'quick');
  $('length').value = localStorage.getItem('length') || 'standard';
  $('rate').value = state.settings.rate || 0;
  $('rateVal').textContent = $('rate').value;
  applySettings();
  await refreshLibrary();

  cc.voices().then((v) => {
    state.voices = v;
    options($('voice'), [['', v.length ? 'Default' : 'Default (none found)'], ...v.map((x) => [x.name, `${x.name}${x.gender ? ' · ' + x.gender : ''}`])], state.settings.voice || '');
  }).catch(() => {});

  cc.onStatus((m) => { if (!$('busy').classList.contains('hidden')) $('busyText').textContent = m; });

  $('btnGenerate').onclick = generate;
  $('prompt').addEventListener('keydown', (e) => { if (e.key === 'Enter' && (e.ctrlKey || !e.shiftKey)) { e.preventDefault(); generate(); } });
  $('mode').onchange = () => { localStorage.setItem('mode', $('mode').value); updateModeHint(); };
  $('length').onchange = () => localStorage.setItem('length', $('length').value);
  $('star').onchange = () => { state.starModel = $('star').value; localStorage.setItem('star', state.starModel); refreshLibrary(); };
  $('mood').onchange = () => { if (state.sb && $('mood').value) { state.sb.mood = $('mood').value; renderStoryboard(); scheduleRebuild(); } };
  $('voice').onchange = () => { cc.settings.set({ voice: $('voice').value }); scheduleRebuild(); };
  $('rate').oninput = () => { $('rateVal').textContent = $('rate').value; };
  $('rate').onchange = () => { cc.settings.set({ rate: Number($('rate').value) }); scheduleRebuild(); };

  $('btnPlay').onclick = () => (state.playing ? pause() : play());
  $('scrub').addEventListener('input', () => { state.scrubbing = true; seek((Number($('scrub').value) / 1000) * state.total); });
  $('scrub').addEventListener('change', () => { state.scrubbing = false; });
  document.addEventListener('keydown', (e) => {
    if (e.target.matches('input, textarea, select')) return;
    if (e.code === 'Space') { e.preventDefault(); state.playing ? pause() : play(); }
    if (e.code === 'ArrowRight') seek(state.t + 1);
    if (e.code === 'ArrowLeft') seek(state.t - 1);
  });
  $('btnExport').onclick = () => (state.sb ? exportVideo() : setStatus('Make a video first.', true));
  $('btnExportCancel').onclick = () => { cancelExport = true; };
  $('btnExportClose').onclick = () => $('exportModal').classList.add('hidden');

  $('sbTitle').oninput = () => { if (state.sb) state.sb.title = $('sbTitle').value; };
  $('sbMood').onchange = () => { if (state.sb) { state.sb.mood = $('sbMood').value; scheduleRebuild(); } };
  $('btnAddScene').onclick = () => { if (!state.sb) return; state.sb.scenes.push(newScene()); renderStoryboard(); scheduleRebuild(); };

  $('btnNew').onclick = () => { pause(); state.sb = null; state.timeline = []; state.total = 0; world.built = []; audioEl.removeAttribute('src'); renderStoryboard(); $('scenes').innerHTML = '<p class="hint">Your scenes will appear here.</p>'; $('emptyMsg').classList.remove('hidden'); drawFrame(0); setStatus('Ready.'); };
  $('btnSave').onclick = async () => { if (!state.sb) return; try { const p = await cc.project.save(state.sb); if (p) setStatus('Saved ' + p); } catch (e) { setStatus(e.message, true); } };
  $('btnOpen').onclick = async () => { try { const sb = await cc.project.open(); if (sb) { state.sb = sb; state.t = 0; renderStoryboard(); await rebuild(); } } catch (e) { setStatus(e.message, true); } };

  $('btnSettings').onclick = openSettings;
  $('stClose').onclick = () => $('settingsModal').classList.add('hidden');
  $('stSave').onclick = saveSettings;
  $('consoleLink').onclick = (e) => { e.preventDefault(); cc.shell.link('https://console.anthropic.com/settings/keys'); };

  $('btnImport').onclick = async () => { try { const metas = await cc.library.importDialog(); if (metas.length) { await refreshLibrary(); for (const m of metas) await processModel(m).catch((e) => setStatus(`${m.name}: ${e.message}`, true)); await refreshLibrary(); if (metas.length === 1) openModel(metas[0].id); } } catch (e) { setStatus(e.message, true); } };
  $('mmClose').onclick = async () => { await saveModelEdits(false); if (mm) mm.running = false; $('modelModal').classList.add('hidden'); };
  for (const id of ['mmName', 'mmTags', 'mmDesc']) $(id).onchange = () => saveModelEdits(false);
  for (const id of ['mmHeight', 'mmYaw', 'mmUp']) $(id).onchange = async () => { if (id === 'mmUp') { assets.templates.delete(mm.id); } await saveModelEdits(true); if (id === 'mmUp') processModel(state.library.find((m) => m.id === mm.id)).then(refreshLibrary).catch(() => {}); };
  $('mmStar').onclick = async () => { state.starModel = 'lib:' + mm.id; localStorage.setItem('star', state.starModel); $('mmStar').textContent = '★ Main character'; await refreshLibrary(); };
  $('mmDelete').onclick = async () => {
    if (!confirm('Delete this model from your library?')) return;
    await cc.library.remove(mm.id);
    mm.running = false;
    $('modelModal').classList.add('hidden');
    assets.templates.delete(mm.id);
    if (state.starModel === 'lib:' + mm.id) { state.starModel = 'auto'; localStorage.setItem('star', 'auto'); }
    await refreshLibrary();
  };

  // drag and drop models anywhere on the window
  let dragDepth = 0;
  document.addEventListener('dragenter', (e) => { e.preventDefault(); dragDepth++; document.body.classList.add('dragging'); });
  document.addEventListener('dragleave', () => { if (--dragDepth <= 0) { dragDepth = 0; document.body.classList.remove('dragging'); } });
  document.addEventListener('dragover', (e) => e.preventDefault());
  document.addEventListener('drop', (e) => {
    e.preventDefault();
    dragDepth = 0;
    document.body.classList.remove('dragging');
    const paths = [...e.dataTransfer.files].map((f) => cc.pathForFile(f)).filter(Boolean);
    importPaths(paths);
  });

  new ResizeObserver(() => layoutPreview()).observe($('viewport'));
  layoutPreview();
  requestAnimationFrame(tick);

  if (state.launch.selftest) {
    runSelftest({ state, world, assets, glCanvas, composite, refreshLibrary, processModel, rebuild, exportVideo, renderStoryboard, setStatus });
  }
}

window.addEventListener('error', (e) => setStatus('Error: ' + e.message, true));
window.addEventListener('unhandledrejection', (e) => setStatus('Error: ' + (e.reason && e.reason.message ? e.reason.message : e.reason), true));
init().catch((e) => { console.error(e); setStatus('Failed to start: ' + e.message, true); });
