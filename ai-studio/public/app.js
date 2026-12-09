const $ = (id) => document.getElementById(id);
const el = (tag, props = {}, ...kids) => {
  const n = Object.assign(document.createElement(tag), props);
  for (const k of kids) if (k != null) n.append(k);
  return n;
};

const PRESETS = {
  image: ['photorealistic', 'cinematic lighting', 'studio portrait', 'watercolor', 'anime', '3D render', 'oil painting', 'isometric', 'golden hour', 'neon cyberpunk'],
  video: ['slow dolly in', 'drone shot', 'handheld', 'slow motion', 'timelapse', 'cinematic', 'orbit around subject', 'anime style'],
};

const state = {
  models: [], settings: {}, mode: localStorage.getItem('mode') || 'image',
  chosen: JSON.parse(localStorage.getItem('chosenModels') || '{}'),
  aspect: null, image: null, filter: 'all', search: '', items: [], jobs: [], seenJobs: new Set(),
};

// ---------- API ----------
async function api(path, opts = {}) {
  const res = await fetch(path, {
    ...opts,
    headers: opts.body ? { 'Content-Type': 'application/json' } : undefined,
    body: opts.body ? JSON.stringify(opts.body) : undefined,
  });
  const data = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error(data.error || `Request failed (${res.status})`);
  return data;
}

function toast(msg) {
  const t = $('toast');
  t.textContent = msg;
  t.classList.add('show');
  clearTimeout(toast.timer);
  toast.timer = setTimeout(() => t.classList.remove('show'), 2400);
}

// ---------- Create form ----------
const currentModel = () => state.models.find((m) => m.id === $('model').value);
const providerReady = (m) => m.provider === 'demo' || state.settings[m.provider]?.set;

function setMode(mode) {
  state.mode = mode;
  localStorage.setItem('mode', mode);
  document.querySelectorAll('.seg').forEach((b) => b.classList.toggle('active', b.dataset.mode === mode));
  $('prompt').placeholder = mode === 'image'
    ? 'A lighthouse on a cliff at golden hour, waves crashing, cinematic, 35mm photo'
    : 'A red fox trotting through fresh snow in a quiet forest, morning light, slow tracking shot';
  $('presets').replaceChildren(...PRESETS[mode].map((p) => el('button', { type: 'button', textContent: '+ ' + p, onclick: () => addPreset(p) })));
  fillModels();
}

function addPreset(p) {
  const ta = $('prompt');
  const v = ta.value.trim();
  ta.value = v ? (v.endsWith(',') ? `${v} ${p}` : `${v}, ${p}`) : p;
  ta.focus();
}

function fillModels() {
  const sel = $('model');
  const groups = { demo: 'Offline demo', replicate: 'Replicate', openai: 'OpenAI' };
  sel.replaceChildren();
  for (const [prov, label] of Object.entries(groups)) {
    const ms = state.models.filter((m) => m.type === state.mode && m.provider === prov);
    if (!ms.length) continue;
    const g = el('optgroup', { label: prov === 'demo' ? label : `${label}${providerReady(ms[0]) ? '' : ' (needs API key)'}` });
    ms.forEach((m) => g.append(el('option', { value: m.id, textContent: m.name })));
    sel.append(g);
  }
  const remembered = state.chosen[state.mode];
  const firstReady = state.models.find((m) => m.type === state.mode && m.provider !== 'demo' && providerReady(m))
    || state.models.find((m) => m.type === state.mode);
  sel.value = state.models.some((m) => m.id === remembered && m.type === state.mode) ? remembered : firstReady.id;
  onModelChange();
}

function onModelChange() {
  const m = currentModel();
  state.chosen[state.mode] = m.id;
  localStorage.setItem('chosenModels', JSON.stringify(state.chosen));
  $('modelDesc').textContent = m.description;
  $('customField').classList.toggle('hidden', !m.custom);

  const warn = $('keyWarning');
  if (!providerReady(m)) {
    warn.replaceChildren(`This model needs a ${m.provider === 'openai' ? 'OpenAI' : 'Replicate'} key. `,
      el('a', { href: '#', textContent: 'Add it in Settings', onclick: (e) => { e.preventDefault(); openSettings(); } }), '.');
    warn.classList.remove('hidden');
  } else warn.classList.add('hidden');

  if (!m.aspects.includes(state.aspect)) state.aspect = m.aspects[0];
  $('aspects').replaceChildren(...m.aspects.map((a) => {
    const [w, h] = a.split(':').map(Number);
    const s = 20 / Math.max(w, h);
    const b = el('button', { type: 'button', className: 'aspect' + (a === state.aspect ? ' active' : ''), title: a },
      el('i', { style: `width:${Math.round(w * s)}px;height:${Math.round(h * s)}px` }), a);
    b.onclick = () => { state.aspect = a; document.querySelectorAll('.aspect').forEach((x) => x.classList.toggle('active', x === b)); };
    return b;
  }));

  const count = $('count'), prevCount = count.value;
  count.replaceChildren(...Array.from({ length: m.maxCount }, (_, i) => el('option', { value: i + 1, textContent: i + 1 })));
  count.value = Math.min(Number(prevCount) || 1, m.maxCount);
  $('countField').classList.toggle('hidden', m.maxCount <= 1);

  const dur = $('duration'), prevDur = dur.value;
  dur.replaceChildren(...(m.durations || []).map((d) => el('option', { value: d, textContent: `${d} seconds` })));
  if (m.durations?.includes(Number(prevDur))) dur.value = prevDur;
  $('durationField').classList.toggle('hidden', !m.durations);
  $('countField').parentElement.classList.toggle('hidden', m.maxCount <= 1 && !m.durations);

  $('imageField').classList.toggle('hidden', !m.image);
  $('imageLabel').firstChild.textContent = m.type === 'video' ? 'Starting image ' : 'Reference image ';
  $('strengthField').classList.toggle('hidden', !m.strength || !state.image);
  $('negativeField').classList.toggle('hidden', !m.negative);
  $('seedField').classList.toggle('hidden', !m.seed);
  $('extraField').classList.toggle('hidden', m.provider === 'demo');
}

async function setImage(file) {
  if (!file) return;
  if (!/^image\/(png|jpeg|webp|gif)$/.test(file.type)) return toast('Use a PNG, JPEG, WebP or GIF image.');
  let dataUrl = await new Promise((res, rej) => {
    const r = new FileReader();
    r.onload = () => res(r.result); r.onerror = rej; r.readAsDataURL(file);
  });
  if (file.size > 6 * 1024 * 1024) dataUrl = await shrink(dataUrl, 2048);
  showImage(dataUrl);
}

function showImage(dataUrl) {
  state.image = dataUrl;
  $('imagePreview').src = dataUrl || '';
  $('imagePreview').classList.toggle('hidden', !dataUrl);
  $('dropText').classList.toggle('hidden', !!dataUrl);
  $('clearImage').classList.toggle('hidden', !dataUrl);
  $('strengthField').classList.toggle('hidden', !dataUrl || !currentModel()?.strength);
}

function shrink(src, max) {
  return new Promise((resolve) => {
    const img = new Image();
    img.onload = () => {
      const s = Math.min(1, max / Math.max(img.width, img.height));
      const c = el('canvas', { width: Math.round(img.width * s), height: Math.round(img.height * s) });
      c.getContext('2d').drawImage(img, 0, 0, c.width, c.height);
      resolve(c.toDataURL('image/jpeg', 0.9));
    };
    img.src = src;
  });
}

/** Loads a gallery picture as a data URL, so it can be sent as a reference image. */
async function imageFromUrl(url) {
  const blob = await (await fetch(url)).blob();
  if (blob.type === 'image/svg+xml') {
    // Demo art is SVG; providers want a bitmap.
    const svgUrl = URL.createObjectURL(blob);
    try { return await shrink(svgUrl, 1280); } finally { URL.revokeObjectURL(svgUrl); }
  }
  const dataUrl = await new Promise((res) => { const r = new FileReader(); r.onload = () => res(r.result); r.readAsDataURL(blob); });
  return blob.size > 6 * 1024 * 1024 ? shrink(dataUrl, 2048) : dataUrl;
}

async function submit(e) {
  e.preventDefault();
  const m = currentModel();
  const err = $('formError');
  err.classList.add('hidden');
  if (!providerReady(m)) return openSettings();
  const body = {
    model: m.id, prompt: $('prompt').value, aspect: state.aspect,
    count: $('count').value, duration: $('duration').value,
    image: m.image ? state.image : null, strength: m.strength ? $('strength').value : undefined,
    negativePrompt: m.negative ? $('negativePrompt').value : '',
    seed: m.seed ? $('seed').value : '', customModel: $('customModel').value,
    extraInput: m.provider === 'demo' ? '' : $('extraInput').value,
  };
  const btn = $('generateBtn');
  btn.disabled = true;
  try {
    const job = await api('/api/generate', { method: 'POST', body });
    state.jobs.unshift(job);
    renderQueue();
    pollJobs();
  } catch (ex) {
    err.textContent = ex.message;
    err.classList.remove('hidden');
  } finally {
    btn.disabled = false;
  }
}

// ---------- Queue ----------
let pollTimer = null;
async function pollJobs() {
  clearTimeout(pollTimer);
  try {
    const { jobs } = await api('/api/jobs');
    let finished = false;
    for (const j of jobs) {
      if (j.status === 'succeeded' && !state.seenJobs.has(j.id)) {
        state.seenJobs.add(j.id);
        finished = true;
        toast(`${j.type === 'video' ? 'Video' : j.items.length > 1 ? 'Photos' : 'Photo'} ready`);
      }
    }
    state.jobs = jobs.filter((j) => j.status !== 'succeeded' && j.status !== 'cancelled');
    renderQueue();
    if (finished) await loadGallery();
    if (jobs.some((j) => j.status === 'running' || j.status === 'queued')) pollTimer = setTimeout(pollJobs, 1500);
  } catch {
    pollTimer = setTimeout(pollJobs, 4000);
  }
}

function renderQueue() {
  $('empty').classList.toggle('hidden', visibleItems().length > 0 || state.jobs.length > 0);
  $('queue').replaceChildren(...state.jobs.map((j) => {
    const failed = j.status === 'failed';
    const bar = el('div', { className: 'bar' + (j.progress == null && !failed ? ' indeterminate' : '') },
      el('div', { style: `width:${Math.round((j.progress ?? 0) * 100)}%` }));
    const action = el('button', {
      type: 'button', textContent: failed ? 'Dismiss' : 'Cancel',
      onclick: async () => { await api(`/api/jobs/${j.id}`, { method: 'DELETE' }).catch(() => {}); pollJobs(); },
    });
    return el('div', { className: 'job' + (failed ? ' failed' : '') },
      el('div', { className: 'job-top' },
        el('b', { textContent: `${j.type === 'video' ? '🎬' : '📷'} ${j.modelName}` }), action),
      el('div', { className: 'job-prompt', textContent: j.prompt }),
      failed ? null : bar,
      el('small', { className: 'job-status muted', textContent: j.message }));
  }));
}

// ---------- Gallery ----------
async function loadGallery() {
  const { items } = await api('/api/gallery');
  state.items = items;
  renderGallery();
}

function visibleItems() {
  const q = state.search.toLowerCase();
  return state.items.filter((i) => (state.filter === 'all' || i.mediaType === state.filter)
    && (!q || i.prompt.toLowerCase().includes(q) || i.modelName.toLowerCase().includes(q)));
}

function mediaEl(item, inGrid) {
  if (item.mime.startsWith('video/')) {
    const v = el('video', { src: item.url, loop: true, muted: inGrid, playsInline: true, preload: 'metadata', controls: !inGrid, autoplay: !inGrid });
    if (inGrid) {
      v.addEventListener('mouseenter', () => v.play().catch(() => {}));
      v.addEventListener('mouseleave', () => v.pause());
    }
    return v;
  }
  return el('img', { src: item.url, alt: item.prompt, loading: 'lazy' });
}

function renderGallery() {
  const items = visibleItems();
  $('empty').classList.toggle('hidden', items.length > 0 || state.jobs.length > 0);
  if (!state.items.length) $('empty').querySelector('h2').textContent = 'Nothing here yet';
  else if (!items.length) $('empty').querySelector('h2').textContent = 'No matches';
  $('gallery').replaceChildren(...items.map((item) => {
    const card = el('div', { className: 'card', tabIndex: 0 },
      mediaEl(item, true),
      el('span', { className: 'badge', textContent: item.mediaType === 'video' ? `🎬 ${item.duration ? item.duration + 's' : 'video'}` : '📷' }),
      el('div', { className: 'overlay' }, el('p', { textContent: item.prompt })));
    card.onclick = () => openViewer(item);
    card.onkeydown = (e) => { if (e.key === 'Enter') openViewer(item); };
    return card;
  }));
}

// ---------- Viewer ----------
let viewing = null;
function openViewer(item) {
  viewing = item;
  $('viewerMedia').replaceChildren(mediaEl(item, false));
  $('viewerPrompt').textContent = item.prompt;
  const rows = [
    ['Model', item.modelName], ['Type', item.mediaType === 'video' ? 'Video' : 'Photo'], ['Aspect', item.aspect],
    item.duration ? ['Length', `${item.duration}s`] : null, item.seed != null ? ['Seed', item.seed] : null,
    item.negativePrompt ? ['Negative', item.negativePrompt] : null, item.fromImage ? ['Input', 'From a reference image'] : null,
    ['Size', item.bytes < 1024 * 1024 ? `${Math.max(1, Math.round(item.bytes / 1024))} KB` : `${(item.bytes / 1024 / 1024).toFixed(1)} MB`], ['Created', new Date(item.createdAt).toLocaleString()],
  ].filter(Boolean);
  $('viewerMeta').replaceChildren(...rows.flatMap(([k, v]) => [el('dt', { textContent: k }), el('dd', { textContent: String(v) })]));
  $('viewerDownload').href = item.url;
  $('viewerDownload').download = `${slug(item.prompt)}-${item.id.slice(0, 6)}.${item.file.split('.').pop()}`;
  const isImg = item.mediaType === 'image';
  $('viewerAnimate').classList.toggle('hidden', !isImg);
  $('viewerVary').classList.toggle('hidden', !isImg);
  $('viewer').showModal();
}

const slug = (s) => s.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '').slice(0, 40) || 'ai-studio';

function closeViewer() {
  $('viewer').querySelector('video')?.pause();
  $('viewer').close();
}

function reuse(item) {
  setMode(item.mediaType);
  if (state.models.some((m) => m.id === item.modelId)) { $('model').value = item.modelId; onModelChange(); }
  $('prompt').value = item.prompt;
  if (item.negativePrompt) $('negativePrompt').value = item.negativePrompt;
  if (currentModel().aspects.includes(item.aspect)) { state.aspect = item.aspect; onModelChange(); }
  closeViewer();
  $('prompt').focus();
}

async function useAsReference(item, mode) {
  setMode(mode);
  if (!currentModel().image) {
    const m = state.models.find((x) => x.type === mode && x.image && providerReady(x)) || state.models.find((x) => x.type === mode && x.image);
    if (m) { $('model').value = m.id; onModelChange(); }
  }
  showImage(await imageFromUrl(item.url));
  if (mode === 'video') $('prompt').value = '';
  closeViewer();
  $('prompt').focus();
  toast(mode === 'video' ? 'Describe the motion, then Generate' : 'Describe the changes, then Generate');
}

// ---------- Settings ----------
async function loadSettings() {
  state.settings = await api('/api/settings');
}

function openSettings() {
  for (const p of ['replicate', 'openai']) {
    const s = state.settings[p];
    $(`${p}Status`).textContent = s?.set ? `✓ set (${s.source === 'env' ? 'environment' : 'saved'}, ${s.hint})` : 'not set';
    $(`${p}Key`).value = '';
  }
  $('clearReplicate').checked = false;
  $('clearOpenai').checked = false;
  $('settings').showModal();
}

async function saveSettings() {
  const body = {};
  if ($('replicateKey').value.trim()) body.replicate = $('replicateKey').value;
  if ($('openaiKey').value.trim()) body.openai = $('openaiKey').value;
  if ($('clearReplicate').checked) body.replicate = '';
  if ($('clearOpenai').checked) body.openai = '';
  if (!Object.keys(body).length) return;
  try {
    state.settings = await api('/api/settings', { method: 'PUT', body });
    toast('Settings saved');
    fillModels();
  } catch (e) { toast(e.message); }
}

// ---------- Wire up ----------
function wire() {
  document.querySelectorAll('.seg').forEach((b) => (b.onclick = () => setMode(b.dataset.mode)));
  $('model').onchange = onModelChange;
  $('createForm').onsubmit = submit;
  $('prompt').onkeydown = (e) => { if (e.key === 'Enter' && (e.metaKey || e.ctrlKey)) $('createForm').requestSubmit(); };
  $('strength').oninput = () => ($('strengthOut').textContent = Number($('strength').value).toFixed(2));

  const drop = $('drop');
  $('imageInput').onchange = (e) => setImage(e.target.files[0]);
  $('clearImage').onclick = (e) => { e.preventDefault(); e.stopPropagation(); showImage(null); $('imageInput').value = ''; };
  drop.ondragover = (e) => { e.preventDefault(); drop.classList.add('over'); };
  drop.ondragleave = () => drop.classList.remove('over');
  drop.ondrop = (e) => { e.preventDefault(); drop.classList.remove('over'); setImage(e.dataTransfer.files[0]); };
  document.addEventListener('paste', (e) => {
    const f = [...(e.clipboardData?.files || [])].find((x) => x.type.startsWith('image/'));
    if (f && currentModel()?.image) setImage(f);
  });

  document.querySelectorAll('[data-filter]').forEach((b) => (b.onclick = () => {
    state.filter = b.dataset.filter;
    document.querySelectorAll('[data-filter]').forEach((x) => x.classList.toggle('active', x === b));
    renderGallery();
  }));
  $('search').oninput = (e) => { state.search = e.target.value; renderGallery(); };

  $('viewer').addEventListener('click', (e) => { if (e.target === $('viewer') || e.target.closest('[data-close]')) closeViewer(); });
  $('viewer').addEventListener('close', () => $('viewer').querySelector('video')?.pause());
  $('viewerReuse').onclick = () => reuse(viewing);
  $('viewerAnimate').onclick = () => useAsReference(viewing, 'video');
  $('viewerVary').onclick = () => useAsReference(viewing, 'image');
  $('viewerCopy').onclick = async () => { await navigator.clipboard.writeText(viewing.prompt).catch(() => {}); toast('Prompt copied'); };
  $('viewerDelete').onclick = async () => {
    if (!confirm('Delete this from the gallery? The file is removed too.')) return;
    await api(`/api/gallery/${viewing.id}`, { method: 'DELETE' });
    closeViewer();
    await loadGallery();
    toast('Deleted');
  };

  $('settingsBtn').onclick = openSettings;
  $('settings').addEventListener('close', () => { if ($('settings').returnValue === 'save') saveSettings(); });
}

async function init() {
  wire();
  const [{ models }] = await Promise.all([api('/api/models'), loadSettings()]);
  state.models = models;
  setMode(state.mode === 'video' ? 'video' : 'image');
  await loadGallery();
  pollJobs();
}

init().catch((e) => { document.body.prepend(el('p', { className: 'error', textContent: 'Could not start: ' + e.message })); });
