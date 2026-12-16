'use strict';
// ClipCraft 3D: main (Node) process. Owns files, narration, audio mixing, Claude and ffmpeg.
// The 3D scene is built and rendered in the window (src/renderer).

const { app, BrowserWindow, ipcMain, dialog, protocol, net, shell, safeStorage, Menu } = require('electron');
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const { spawn, execFile } = require('child_process');
const { pathToFileURL } = require('url');

const { Library } = require('./src/main/library');
const audio = require('./src/main/audio');
const tts = require('./src/main/tts');
const { planFromPrompt, normalizeStoryboard, estimateSpeechSeconds } = require('./src/shared/storyboard');

// ------------------------------------------------------------------ launch options

const argv = process.argv.slice(app.isPackaged ? 1 : 2);
const selftestIdx = argv.indexOf('--selftest');
const SELFTEST = selftestIdx >= 0 ? path.resolve(argv[selftestIdx + 1] || 'selftest') : null;
if (SELFTEST) {
  fs.mkdirSync(SELFTEST, { recursive: true });
  app.setPath('userData', path.join(SELFTEST, 'userdata'));
}
// Lets WebGL fall back to software rendering on PCs/VMs without a usable GPU.
app.commandLine.appendSwitch('enable-unsafe-swiftshader');

const APP_DIR = __dirname;
const RENDERER_DIR = path.join(APP_DIR, 'src', 'renderer');
const SHARED_DIR = path.join(APP_DIR, 'src', 'shared');
// Three.js is served to the window as ES modules: from resources/three when packaged
// (copied by electron-builder's extraResources), otherwise from node_modules.
const THREE_DIR = app.isPackaged ? path.join(process.resourcesPath, 'three') : path.join(APP_DIR, 'node_modules', 'three');

let library;
let TMP;
let CACHE;
let win;

protocol.registerSchemesAsPrivileged([
  { scheme: 'app', privileges: { standard: true, secure: true, supportFetchAPI: true, corsEnabled: true, stream: true } },
]);

// ------------------------------------------------------------------ settings

function settingsPath() { return path.join(app.getPath('userData'), 'settings.json'); }
function loadSettings() {
  let s = {};
  try { s = JSON.parse(fs.readFileSync(settingsPath(), 'utf8')); } catch { /* first run */ }
  return {
    model: 'claude-opus-5-5',
    outputDir: path.join(app.getPath('videos'), 'ClipCraft 3D'),
    voice: '',
    rate: 0,
    musicVolume: 0.22,
    sfxVolume: 0.55,
    quality: 'high',
    resolution: '1080x1920',
    fps: 30,
    dof: true,
    watermark: '',
    captionStyle: 'pop',
    ...s,
  };
}
function saveSettings(s) {
  fs.mkdirSync(path.dirname(settingsPath()), { recursive: true });
  fs.writeFileSync(settingsPath(), JSON.stringify(s, null, 2));
}
function getApiKey() {
  const s = loadSettings();
  if (s.apiKeyEnc) {
    try {
      const buf = Buffer.from(s.apiKeyEnc, 'base64');
      return safeStorage.isEncryptionAvailable() ? safeStorage.decryptString(buf) : buf.toString('utf8');
    } catch { /* fall through */ }
  }
  return process.env.ANTHROPIC_API_KEY || '';
}
function setApiKey(key) {
  const s = loadSettings();
  if (!key) delete s.apiKeyEnc;
  else s.apiKeyEnc = (safeStorage.isEncryptionAvailable() ? safeStorage.encryptString(key) : Buffer.from(key, 'utf8')).toString('base64');
  saveSettings(s);
}
function publicSettings() {
  const s = loadSettings();
  const { apiKeyEnc, ...rest } = s;
  return { ...rest, hasApiKey: !!getApiKey(), apiKeyFromEnv: !apiKeyEnc && !!process.env.ANTHROPIC_API_KEY };
}

// ------------------------------------------------------------------ ffmpeg

function ffmpegPath() {
  try {
    const p = require('ffmpeg-static');
    if (p) {
      const unpacked = p.replace('app.asar' + path.sep, 'app.asar.unpacked' + path.sep);
      if (fs.existsSync(unpacked)) return unpacked;
      if (fs.existsSync(p)) return p;
    }
  } catch { /* not bundled */ }
  return 'ffmpeg';
}

function runFfmpeg(args) {
  return new Promise((resolve, reject) => {
    execFile(ffmpegPath(), args, { windowsHide: true, maxBuffer: 16 * 1024 * 1024 }, (err, stdout, stderr) => {
      if (err) { err.message += '\n' + stderr; reject(err); } else resolve({ stdout, stderr });
    });
  });
}

// ------------------------------------------------------------------ files served to the window

function safeJoin(root, rel) {
  const p = path.resolve(root, decodeURIComponent(rel));
  if (p !== root && !p.startsWith(root + path.sep)) return null;
  return p;
}

function registerProtocol() {
  protocol.handle('app', (req) => {
    const u = new URL(req.url);
    const rel = u.pathname.replace(/^\/+/, '');
    let file = null;
    if (u.host === 'ui') {
      if (rel.startsWith('three/')) file = safeJoin(THREE_DIR, rel.slice(6));
      else if (rel.startsWith('shared/')) file = safeJoin(SHARED_DIR, rel.slice(7));
      else file = safeJoin(RENDERER_DIR, rel || 'index.html');
    } else if (u.host === 'lib') file = safeJoin(library.root, rel);
    else if (u.host === 'tmp') file = safeJoin(TMP, rel);
    if (!file || !fs.existsSync(file)) return new Response('not found', { status: 404 });
    return net.fetch(pathToFileURL(file).toString());
  });
}

// ------------------------------------------------------------------ narration + mix

function hash(...parts) {
  return crypto.createHash('sha1').update(parts.join('\u0000')).digest('hex').slice(0, 16);
}

async function decodeToWav(src, out) {
  await runFfmpeg(['-y', '-v', 'error', '-i', src, '-ac', '1', '-ar', String(audio.SR), '-c:a', 'pcm_s16le', out]);
}

let buildCounter = 0;
async function buildAudio(storyboard, opts, progress) {
  const s = loadSettings();
  const voice = opts.voice ?? s.voice;
  const rate = Number(opts.rate ?? s.rate) || 0;
  const scenes = storyboard.scenes;

  // 1. narration clips (cached by text + voice + rate)
  const jobs = [];
  const clipFiles = scenes.map((sc) => {
    if (sc.audioFile) {
      let st = null;
      try { st = fs.statSync(sc.audioFile); } catch { return null; }
      const out = path.join(CACHE, `custom-${hash(sc.audioFile, st.mtimeMs, st.size)}.wav`);
      return { out, custom: sc.audioFile };
    }
    if (!sc.narration.trim()) return null;
    const out = path.join(CACHE, `tts-${hash(sc.narration, voice, rate, process.platform)}.wav`);
    if (!fs.existsSync(out)) jobs.push({ text: sc.narration, out });
    return { out };
  });
  progress && progress('Recording narration...');
  let spoken = true;
  try {
    spoken = await tts.synthesize(jobs, { voice, rate });
  } catch (e) {
    console.error('TTS failed', e);
    spoken = false;
  }
  for (const c of clipFiles) if (c && c.custom && !fs.existsSync(c.out)) await decodeToWav(c.custom, c.out);

  // 2. timing
  const LEAD = 0.25;
  const TAIL = 0.45;
  const timeline = [];
  const clips = [];
  const sfx = [];
  let t = 0;
  scenes.forEach((sc, i) => {
    let speech = null;
    const c = clipFiles[i];
    if (c && fs.existsSync(c.out)) {
      try {
        const w = audio.readWav(fs.readFileSync(c.out));
        const samples = audio.resample(w.samples, w.sampleRate);
        const b = audio.speechBounds(samples, audio.SR);
        const trimmed = samples.subarray(Math.floor(b.start * audio.SR), Math.ceil(b.end * audio.SR));
        speech = { samples: trimmed, length: trimmed.length / audio.SR };
      } catch (e) { console.error('bad clip', e); }
    }
    const speechLen = speech ? speech.length : sc.narration.trim() ? estimateSpeechSeconds(sc.narration, rate) : 0;
    const duration = Math.max(sc.narration.trim() ? 1.8 : 2.5, LEAD + speechLen + TAIL);
    if (speech) clips.push({ start: t + LEAD, samples: speech.samples });
    if (sc.sfx && sc.sfx !== 'none') sfx.push({ start: Math.max(0, t + (sc.sfx === 'whoosh' || sc.sfx === 'riser' ? -0.25 : 0.02)), name: sc.sfx });
    timeline.push({ start: t, duration, speechStart: LEAD, speechEnd: LEAD + speechLen });
    t += duration;
  });
  const total = t + 0.3;

  // 3. mix
  progress && progress('Mixing audio...');
  const mixed = audio.mix({ duration: total, clips, sfx, mood: storyboard.mood, musicVolume: Number(s.musicVolume), sfxVolume: Number(s.sfxVolume) });
  const name = `mix-${++buildCounter}.wav`;
  // drop older mixes
  for (const f of fs.readdirSync(TMP)) if (/^mix-\d+\.wav$/.test(f) && f !== name) fs.rm(path.join(TMP, f), { force: true }, () => {});
  const audioPath = path.join(TMP, name);
  fs.writeFileSync(audioPath, audio.writeWav(mixed.L, mixed.R));
  return { timeline, total, audioPath, audioUrl: 'app://tmp/' + name, spoken: spoken && jobs.length >= 0 };
}

// ------------------------------------------------------------------ video encoding

let job = null;

function beginRender({ width, height, fps, audioPath, outPath, quality }) {
  if (job) throw new Error('A render is already running');
  fs.mkdirSync(path.dirname(outPath), { recursive: true });
  const crf = { draft: '28', standard: '21', high: '17' }[quality] || '19';
  const args = [
    '-y', '-v', 'error',
    '-f', 'rawvideo', '-pix_fmt', 'rgba', '-s', `${width}x${height}`, '-r', String(fps), '-i', 'pipe:0',
  ];
  if (audioPath && fs.existsSync(audioPath)) args.push('-i', audioPath);
  args.push('-c:v', 'libx264', '-preset', quality === 'draft' ? 'veryfast' : 'medium', '-crf', crf, '-pix_fmt', 'yuv420p', '-movflags', '+faststart');
  if (audioPath && fs.existsSync(audioPath)) args.push('-c:a', 'aac', '-b:a', '192k', '-shortest');
  args.push(outPath);
  const proc = spawn(ffmpegPath(), args, { windowsHide: true });
  let stderr = '';
  proc.stderr.on('data', (d) => { stderr += d; });
  const done = new Promise((resolve, reject) => {
    proc.on('error', reject);
    proc.on('close', (code) => (code === 0 ? resolve() : reject(new Error(`ffmpeg exited with ${code}: ${stderr.slice(-2000)}`))));
  });
  done.catch(() => {});
  job = { proc, done, outPath, frameBytes: width * height * 4 };
}

async function writeFrame(data) {
  if (!job) throw new Error('No render running');
  const buf = Buffer.from(data.buffer, data.byteOffset, data.byteLength);
  if (buf.length !== job.frameBytes) throw new Error(`frame is ${buf.length} bytes, expected ${job.frameBytes}`);
  if (!job.proc.stdin.write(buf)) {
    const { proc } = job;
    await new Promise((resolve, reject) => {
      const onClose = () => { proc.stdin.off('drain', onDrain); reject(new Error('ffmpeg stopped')); };
      const onDrain = () => { proc.off('close', onClose); resolve(); };
      proc.stdin.once('drain', onDrain);
      proc.once('close', onClose);
    });
  }
}

async function endRender() {
  if (!job) throw new Error('No render running');
  const j = job;
  j.proc.stdin.end();
  try { await j.done; } finally { job = null; }
  return j.outPath;
}

function cancelRender() {
  if (!job) return;
  try { job.proc.kill(); } catch { /* already gone */ }
  const out = job.outPath;
  job = null;
  setTimeout(() => fs.rm(out, { force: true }, () => {}), 500);
}

async function probeVideo(file) {
  // Decodes the whole file; fails if it is corrupt. Returns duration and stream info.
  let info = '';
  try { await runFfmpeg(['-hide_banner', '-i', file]); } catch (e) { info = e.message; }
  await runFfmpeg(['-v', 'error', '-i', file, '-f', 'null', '-']);
  const d = info.match(/Duration: (\d+):(\d+):([\d.]+)/);
  return {
    duration: d ? +d[1] * 3600 + +d[2] * 60 + +d[3] : 0,
    video: /Video: h264/.test(info),
    audio: /Audio: aac/.test(info),
    size: (info.match(/, (\d{2,5}x\d{2,5})/) || [])[1] || '',
  };
}

// ------------------------------------------------------------------ IPC

function handle(name, fn) {
  ipcMain.handle(name, async (_e, ...args) => {
    try { return { ok: true, value: await fn(...args) }; } catch (e) {
      console.error(name, e);
      return { ok: false, error: String(e && e.message ? e.message : e) };
    }
  });
}

function registerIpc() {
  handle('launch', () => ({ selftest: SELFTEST, quick: !!process.env.CLIPCRAFT_SELFTEST_QUICK, platform: process.platform, version: app.getVersion() }));

  handle('settings:get', () => publicSettings());
  handle('settings:set', (patch) => {
    const s = loadSettings();
    const { apiKey, ...rest } = patch || {};
    saveSettings({ ...s, ...rest });
    if (apiKey !== undefined) setApiKey(String(apiKey).trim());
    return publicSettings();
  });

  handle('library:list', () => library.list());
  handle('library:importDialog', async () => {
    const r = await dialog.showOpenDialog(win, {
      title: 'Import 3D models',
      properties: ['openFile', 'multiSelections'],
      filters: [{ name: '3D models', extensions: ['glb', 'gltf', 'fbx', 'obj', 'stl', 'ply', 'dae'] }],
    });
    if (r.canceled) return [];
    return r.filePaths.map((p) => library.importFile(p));
  });
  handle('library:import', (paths) => paths.map((p) => library.importFile(p)));
  handle('library:importBytes', (name, bytes) => {
    const tmp = path.join(TMP, 'import-' + Date.now() + '-' + path.basename(name));
    fs.writeFileSync(tmp, Buffer.from(bytes));
    try { return library.importFile(tmp); } finally { fs.rm(tmp, { force: true }, () => {}); }
  });
  handle('library:update', (id, patch) => library.update(id, patch));
  handle('library:remove', (id) => library.remove(id));
  handle('library:thumb', (id, dataUrl) => library.saveThumb(id, Buffer.from(String(dataUrl).split(',')[1], 'base64')));

  handle('story:generate', async ({ prompt, mode, length, starModel }) => {
    const lib = library.list();
    if (mode === 'ai') {
      const apiKey = getApiKey();
      if (!apiKey) throw new Error('Add your Anthropic API key in Settings to use AI scripts, or choose Quick script.');
      const { writeStoryboard } = require('./src/main/ai');
      return writeStoryboard({ prompt, length, starModel, library: lib, apiKey, model: loadSettings().model });
    }
    return planFromPrompt(prompt, { library: lib, length, starModel });
  });
  handle('story:normalize', (sb) => normalizeStoryboard(sb, library.list()));

  handle('voice:list', () => tts.listVoices());
  handle('audio:build', (sb, opts) => buildAudio(sb, opts || {}, (msg) => win && win.webContents.send('status', msg)));
  handle('audio:pick', async () => {
    const r = await dialog.showOpenDialog(win, { title: 'Choose narration audio for this scene', properties: ['openFile'], filters: [{ name: 'Audio', extensions: ['wav', 'mp3', 'm4a', 'ogg', 'flac', 'aac', 'wma'] }] });
    return r.canceled ? '' : r.filePaths[0];
  });

  handle('render:chooseOutput', async (title) => {
    const s = loadSettings();
    fs.mkdirSync(s.outputDir, { recursive: true });
    const safe = String(title || 'video').replace(/[<>:"/\\|?*\x00-\x1f]+/g, '').trim().slice(0, 80) || 'video';
    const r = await dialog.showSaveDialog(win, { title: 'Export video', defaultPath: path.join(s.outputDir, safe + '.mp4'), filters: [{ name: 'MP4 video', extensions: ['mp4'] }] });
    if (r.canceled) return '';
    saveSettings({ ...loadSettings(), outputDir: path.dirname(r.filePath) });
    return r.filePath;
  });
  handle('render:begin', (o) => beginRender(o));
  ipcMain.handle('render:frame', async (_e, data) => {
    try { await writeFrame(data); return { ok: true }; } catch (e) { return { ok: false, error: String(e.message || e) }; }
  });
  handle('render:end', () => endRender());
  handle('render:cancel', () => cancelRender());
  handle('render:probe', (file) => probeVideo(file));

  handle('project:save', async (sb) => {
    const r = await dialog.showSaveDialog(win, { title: 'Save project', defaultPath: path.join(loadSettings().outputDir, (sb.title || 'project').replace(/[<>:"/\\|?*]+/g, '') + '.clipcraft.json'), filters: [{ name: 'ClipCraft project', extensions: ['json'] }] });
    if (r.canceled) return '';
    fs.writeFileSync(r.filePath, JSON.stringify({ app: 'ClipCraft 3D', version: 1, storyboard: sb }, null, 2));
    return r.filePath;
  });
  handle('project:open', async () => {
    const r = await dialog.showOpenDialog(win, { title: 'Open project', properties: ['openFile'], filters: [{ name: 'ClipCraft project', extensions: ['json'] }] });
    if (r.canceled) return null;
    const j = JSON.parse(fs.readFileSync(r.filePaths[0], 'utf8'));
    return normalizeStoryboard(j.storyboard || j, library.list());
  });

  handle('shell:show', (p) => shell.showItemInFolder(p));
  handle('shell:open', (p) => shell.openPath(p));
  handle('shell:link', (u) => { if (/^https:\/\//.test(u)) shell.openExternal(u); });

  // self-test support
  handle('selftest:writeFile', (name, dataUrlOrText) => {
    const p = safeJoin(SELFTEST, name);
    if (!p) throw new Error('bad name');
    const s = String(dataUrlOrText);
    fs.writeFileSync(p, s.startsWith('data:') ? Buffer.from(s.split(',')[1], 'base64') : s);
    return p;
  });
  handle('selftest:done', (result) => {
    fs.writeFileSync(path.join(SELFTEST, 'selftest_result.txt'), result.log || '');
    setTimeout(() => app.exit(result.ok ? 0 : 1), 200);
  });
}

// ------------------------------------------------------------------ window

function createWindow() {
  win = new BrowserWindow({
    width: 1500,
    height: 920,
    minWidth: 1100,
    minHeight: 700,
    backgroundColor: '#101217',
    title: 'ClipCraft 3D',
    icon: path.join(APP_DIR, 'build', 'icon.png'),
    show: !SELFTEST || !!process.env.CLIPCRAFT_SHOW,
    webPreferences: {
      preload: path.join(APP_DIR, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      backgroundThrottling: false,
    },
  });
  win.webContents.on('console-message', (e) => {
    const level = e.level ?? 'info';
    if (SELFTEST || level === 'error' || level === 3) console.log(`[renderer ${level}] ${e.message ?? ''}`);
  });
  win.webContents.on('render-process-gone', (_e, d) => {
    console.error('renderer gone', d);
    if (SELFTEST) {
      fs.writeFileSync(path.join(SELFTEST, 'selftest_result.txt'), 'renderer crashed: ' + JSON.stringify(d));
      app.exit(1);
    }
  });
  win.webContents.setWindowOpenHandler(() => ({ action: 'deny' }));
  win.webContents.on('will-navigate', (e, url) => { if (!url.startsWith('app://ui/')) e.preventDefault(); });
  win.loadURL('app://ui/index.html');
}

if (!SELFTEST && !app.requestSingleInstanceLock()) {
  app.quit();
} else {
  app.on('second-instance', () => { if (win) { if (win.isMinimized()) win.restore(); win.focus(); } });
  app.whenReady().then(() => {
    library = new Library(path.join(app.getPath('userData'), 'library'));
    TMP = path.join(app.getPath('temp'), 'clipcraft3d-' + process.pid);
    CACHE = path.join(app.getPath('userData'), 'voice-cache');
    fs.mkdirSync(TMP, { recursive: true });
    fs.mkdirSync(CACHE, { recursive: true });
    Menu.setApplicationMenu(null);
    registerProtocol();
    registerIpc();
    createWindow();
    if (SELFTEST) {
      setTimeout(() => {
        fs.writeFileSync(path.join(SELFTEST, 'selftest_result.txt'), 'timed out');
        app.exit(1);
      }, 15 * 60 * 1000).unref();
    }
  });
  app.on('window-all-closed', () => app.quit());
  app.on('will-quit', () => {
    cancelRender();
    try { fs.rmSync(TMP, { recursive: true, force: true }); } catch { /* ignore */ }
  });
}
