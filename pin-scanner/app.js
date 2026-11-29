import { analyzePin } from './analyzer.js';

const $ = id => document.getElementById(id);
const stage = $('stage'), video = $('video'), preview = $('preview'), overlay = $('overlay');
const placeholder = $('placeholder'), scanline = $('scanline');
let stream = null;
let scanId = 0;

// The AI module loads the Anthropic SDK from a CDN; load it lazily so the instant scan
// works even offline.
let aiModule = null;
const loadAi = () => (aiModule ??= import('./ai.js'));
const storedKey = () => { try { return localStorage.getItem('pinscan.apiKey') || ''; } catch { return ''; } };
const autoAi = () => { try { return localStorage.getItem('pinscan.autoAi') !== '0'; } catch { return true; } };

// ---------- input: file, drop, paste, camera ----------
$('fileInput').addEventListener('change', e => {
  const f = e.target.files?.[0];
  if (f) loadFile(f);
  e.target.value = '';
});

['dragenter', 'dragover'].forEach(t => stage.addEventListener(t, e => { e.preventDefault(); stage.classList.add('drag'); }));
['dragleave', 'drop'].forEach(t => stage.addEventListener(t, e => { e.preventDefault(); stage.classList.remove('drag'); }));
stage.addEventListener('drop', e => {
  const f = [...(e.dataTransfer?.files || [])].find(f => f.type.startsWith('image/'));
  if (f) loadFile(f);
});
window.addEventListener('paste', e => {
  const item = [...(e.clipboardData?.items || [])].find(i => i.type.startsWith('image/'));
  if (item) loadFile(item.getAsFile());
});

$('cameraBtn').addEventListener('click', async () => {
  if (stream) { stopCamera(); return; }
  try {
    stream = await navigator.mediaDevices.getUserMedia({
      video: { facingMode: 'environment', width: { ideal: 1920 }, height: { ideal: 1920 } },
      audio: false,
    });
    video.srcObject = stream;
    await video.play();
    video.hidden = false; preview.hidden = true; overlay.hidden = true; placeholder.hidden = true;
    $('snapBtn').hidden = false;
    $('cameraBtn').textContent = 'Close camera';
  } catch (err) {
    alert('Could not open the camera. You can still upload or take a photo instead.\n\n' + err.message);
  }
});

$('snapBtn').addEventListener('click', () => {
  if (!stream) return;
  const c = document.createElement('canvas');
  c.width = video.videoWidth; c.height = video.videoHeight;
  c.getContext('2d').drawImage(video, 0, 0);
  stopCamera();
  preview.src = c.toDataURL('image/jpeg', 0.95);
  preview.onload = () => runScan();
});

function stopCamera() {
  stream?.getTracks().forEach(t => t.stop());
  stream = null;
  video.hidden = true;
  $('snapBtn').hidden = true;
  $('cameraBtn').textContent = 'Live camera';
  if (!preview.src) placeholder.hidden = false;
}

function loadFile(file) {
  stopCamera();
  const url = URL.createObjectURL(file);
  preview.onload = () => { runScan(); };
  preview.onerror = () => alert("That file couldn't be opened as an image.");
  preview.src = url;
}

// ---------- scan ----------
async function runScan() {
  const id = ++scanId;
  const t0 = performance.now();
  preview.hidden = false; placeholder.hidden = true; overlay.hidden = true;
  scanline.hidden = false;
  await new Promise(requestAnimationFrame); // let the scan line paint

  const res = analyzePin(preview);
  scanline.hidden = true;
  if (id !== scanId) return;

  renderLocal(res);
  drawOverlay(res);
  $('results').hidden = false;
  $('timing').textContent = `Instant scan: ${Math.max(1, Math.round(performance.now() - t0))} ms`;
  $('results').scrollIntoView({ behavior: 'smooth', block: 'start' });

  if (storedKey() && autoAi()) runAi(id, res, t0);
  else renderAiIdle();
}

const VERDICTS = {
  'likely-authentic': { label: 'Likely authentic', cls: 'v-ok', sub: 'No strong scrapper signs on the front.' },
  'suspicious': { label: 'Suspicious', cls: 'v-warn', sub: 'Some scrapper signs. Worth a closer look.' },
  'likely-scrapper': { label: 'Likely scrapper', cls: 'v-bad', sub: 'Several classic scrapper defects.' },
  'unclear': { label: 'Unclear', cls: 'v-warn', sub: "Couldn't judge this photo." },
};

function riskColor(r) { return r >= 60 ? 'var(--bad)' : r >= 35 ? 'var(--warn)' : 'var(--ok)'; }

function setVerdict(score, verdict, sub) {
  const v = VERDICTS[verdict];
  const card = $('verdictCard');
  card.classList.remove('v-ok', 'v-warn', 'v-bad');
  card.classList.add(v.cls);
  $('verdictLabel').textContent = v.label;
  $('verdictSub').textContent = sub || v.sub;
  $('scoreNum').textContent = score;
  const arc = $('gaugeArc');
  arc.setAttribute('stroke-dasharray', `${score} 100`);
  arc.setAttribute('stroke', riskColor(score));
}

function renderLocal(res) {
  setVerdict(res.score, res.verdict, `${VERDICTS[res.verdict].sub} Confidence ${res.confidence}%.`);

  const ul = $('signals');
  ul.replaceChildren(...res.signals.map(s => {
    const li = document.createElement('li');
    li.innerHTML = `<div class="signal-top"><b></b><span>${s.risk}</span></div>
      <div class="bar"><i style="width:${Math.max(3, s.risk)}%;background:${riskColor(s.risk)}"></i></div>
      <div class="signal-detail"></div>`;
    li.querySelector('b').textContent = s.label;
    li.querySelector('.signal-detail').textContent = s.detail;
    return li;
  }));

  $('palette').replaceChildren(...res.palette.map(c => {
    const i = document.createElement('i'); i.style.background = c; i.title = c; return i;
  }));

  const q = res.quality;
  $('quality').innerHTML = '';
  for (const [k, v] of [['Focus', q.focus], ['Glare', q.glare], ['Framing', q.framing], ['Resolution', q.resolution]]) {
    const dt = document.createElement('dt'); dt.textContent = k;
    const dd = document.createElement('dd'); dd.textContent = v;
    $('quality').append(dt, dd);
  }
}

// Circle each speck the scan found, drawn over the photo.
function drawOverlay(res) {
  const rect = stage.getBoundingClientRect();
  const dpr = window.devicePixelRatio || 1;
  overlay.width = rect.width * dpr; overlay.height = rect.height * dpr;
  const ctx = overlay.getContext('2d');
  ctx.scale(dpr, dpr);
  const iw = preview.naturalWidth, ih = preview.naturalHeight;
  const s = Math.min(rect.width / iw, rect.height / ih);
  const dw = iw * s, dh = ih * s, ox = (rect.width - dw) / 2, oy = (rect.height - dh) / 2;
  ctx.lineWidth = 2;
  ctx.strokeStyle = '#ff3b6b';
  ctx.shadowColor = 'rgba(0,0,0,.6)'; ctx.shadowBlur = 3;
  for (const sp of res.specks.slice(0, 60)) {
    ctx.beginPath();
    ctx.arc(ox + sp.x * dw, oy + sp.y * dh, 7 + Math.sqrt(sp.size) * 2, 0, Math.PI * 2);
    ctx.stroke();
  }
  overlay.hidden = res.specks.length === 0;
}

// ---------- AI ----------
function renderAiIdle() {
  const st = $('aiStatus');
  st.className = 'pill'; st.textContent = storedKey() ? 'ready' : 'off';
  $('aiBody').innerHTML = storedKey()
    ? '<button class="secondary" id="aiRun">Run AI inspection</button>'
    : `<p class="muted">Add an Anthropic API key in settings to get a second opinion from Claude's vision model (about 3–8 seconds, capped at 10).</p>`;
  $('aiRun')?.addEventListener('click', () => runAi(scanId, null, performance.now()));
}

async function runAi(id, localRes, t0) {
  const st = $('aiStatus');
  st.className = 'pill busy'; st.textContent = 'inspecting…';
  $('aiBody').innerHTML = '<p class="muted" id="aiTick">Looking closely at the enamel, lines and artwork… 0.0 s</p>';
  const start = performance.now();
  const tick = setInterval(() => {
    const el = $('aiTick');
    if (el) el.textContent = `Looking closely at the enamel, lines and artwork… ${((performance.now() - start) / 1000).toFixed(1)} s`;
  }, 100);

  try {
    const { aiCheck } = await loadAi();
    const r = await aiCheck(preview);
    if (id !== scanId) return;
    const cls = r.verdict === 'likely-authentic' ? 'ok' : r.verdict === 'likely-scrapper' ? 'bad' : 'warn';
    st.className = `pill ${cls}`; st.textContent = VERDICTS[r.verdict].label;

    const body = $('aiBody');
    body.innerHTML = '<p class="ai-summary"></p><ul class="findings"></ul><p class="muted small ai-meta"></p>';
    body.querySelector('.ai-summary').textContent = r.summary;
    body.querySelector('.findings').replaceChildren(...r.findings.map(f => {
      const li = document.createElement('li');
      li.innerHTML = '<span class="sev"></span><span></span>';
      li.firstChild.textContent = f.severity === 'good-sign' ? 'good' : f.severity;
      li.firstChild.classList.add(f.severity);
      li.lastChild.textContent = f.issue;
      return li;
    }));
    body.querySelector('.ai-meta').textContent =
      `${r.pin_description} · scrapper probability ${r.scrapper_probability}% · ${(r.ms / 1000).toFixed(1)} s`;

    // Combine: the AI's close visual read carries more weight than the pixel statistics.
    if (r.verdict !== 'unclear') {
      const local = localRes?.score ?? Number($('scoreNum').textContent);
      const combined = Math.round(0.65 * r.scrapper_probability + 0.35 * local);
      const verdict = combined >= 60 ? 'likely-scrapper' : combined >= 38 ? 'suspicious' : 'likely-authentic';
      setVerdict(combined, verdict, `${VERDICTS[verdict].sub} Combined instant scan + AI inspection.`);
    }
    $('timing').textContent = `Instant scan + AI: ${((performance.now() - t0) / 1000).toFixed(1)} s total`;
  } catch (err) {
    if (id !== scanId) return;
    st.className = 'pill warn';
    const timedOut = /timed? ?out|abort/i.test(err.message) || err.name === 'APIConnectionTimeoutError';
    st.textContent = timedOut ? 'timed out' : 'error';
    const p = document.createElement('p');
    p.className = 'muted';
    p.textContent = timedOut
      ? 'The AI inspection took longer than 10 seconds, so it was skipped. The instant scan above still stands.'
      : `AI inspection failed: ${err.status === 401 ? 'the API key was rejected' : err.message.replace(/\.$/, '')}. The instant scan above still stands.`;
    $('aiBody').replaceChildren(p);
  } finally {
    clearInterval(tick);
  }
}

// ---------- settings ----------
const dlg = $('settings');
$('settingsBtn').addEventListener('click', () => {
  $('apiKey').value = storedKey();
  $('autoAi').checked = autoAi();
  dlg.showModal();
});
dlg.addEventListener('close', () => {
  try {
    if (dlg.returnValue === 'save') {
      const k = $('apiKey').value.trim();
      k ? localStorage.setItem('pinscan.apiKey', k) : localStorage.removeItem('pinscan.apiKey');
      localStorage.setItem('pinscan.autoAi', $('autoAi').checked ? '1' : '0');
    } else if (dlg.returnValue === 'clear') {
      localStorage.removeItem('pinscan.apiKey');
    }
  } catch {}
  if (!$('results').hidden && !$('aiStatus').classList.contains('busy')) renderAiIdle();
});
