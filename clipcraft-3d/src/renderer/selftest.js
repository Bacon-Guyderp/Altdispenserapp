// `ClipCraft3D.exe --selftest <folder>` runs this: it imports a generated 3D model, renders
// every setting, built-in model and action to contact sheets, then makes a complete video
// (narration, music, captions, the imported model) and checks the MP4 decodes.
import * as THREE from 'three';
import { GLTFExporter } from 'three/addons/exporters/GLTFExporter.js';

const cc = window.cc;

// A small robot with two animations, exported to GLB in memory.
async function makeTestGlb() {
  const root = new THREE.Group();
  root.name = 'TestRobot';
  const metal = new THREE.MeshStandardMaterial({ color: '#4da3ff', metalness: 0.6, roughness: 0.3 });
  const dark = new THREE.MeshStandardMaterial({ color: '#223', roughness: 0.5 });
  const body = new THREE.Mesh(new THREE.BoxGeometry(0.6, 0.8, 0.4), metal); body.position.y = 0.9; body.name = 'body';
  const head = new THREE.Mesh(new THREE.SphereGeometry(0.22, 24, 16), metal); head.position.y = 1.5; head.name = 'head';
  const eye = new THREE.Mesh(new THREE.BoxGeometry(0.3, 0.06, 0.05), new THREE.MeshStandardMaterial({ color: '#ff3355', emissive: '#ff0033' })); eye.position.set(0, 1.52, 0.2);
  const armL = new THREE.Group(); armL.name = 'armL'; armL.position.set(0.38, 1.25, 0);
  const armMesh = new THREE.Mesh(new THREE.BoxGeometry(0.12, 0.6, 0.12), dark); armMesh.position.y = -0.3; armL.add(armMesh);
  const armR = armL.clone(); armR.name = 'armR'; armR.position.x = -0.38;
  const legs = new THREE.Mesh(new THREE.BoxGeometry(0.4, 0.5, 0.3), dark); legs.position.y = 0.25;
  root.add(body, head, eye, armL, armR, legs);
  const q = (x) => new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0, 0, 1), x).toArray();
  const wave = new THREE.AnimationClip('Wave', 1, [new THREE.QuaternionKeyframeTrack('armL.quaternion', [0, 0.5, 1], [...q(2.2), ...q(2.8), ...q(2.2)])]);
  const walk = new THREE.AnimationClip('Walk', 0.8, [
    new THREE.QuaternionKeyframeTrack('armL.quaternion', [0, 0.4, 0.8], [...new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(1, 0, 0), 0.5).toArray(), ...new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(1, 0, 0), -0.5).toArray(), ...new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(1, 0, 0), 0.5).toArray()]),
    new THREE.VectorKeyframeTrack('head.position', [0, 0.4, 0.8], [0, 1.5, 0, 0, 1.56, 0, 0, 1.5, 0]),
  ]);
  const glb = await new GLTFExporter().parseAsync(root, { binary: true, animations: [wave, walk] });
  return new Uint8Array(glb);
}

function sheet(cols, rows, cw, ch) {
  const c = document.createElement('canvas');
  c.width = cols * cw; c.height = rows * ch;
  const ctx = c.getContext('2d');
  ctx.fillStyle = '#000'; ctx.fillRect(0, 0, c.width, c.height);
  return { c, ctx, cw, ch, cols };
}

function variance(ctx, w, h) {
  const d = ctx.getImageData(0, 0, w, h).data;
  let s = 0, s2 = 0, n = 0;
  for (let i = 0; i < d.length; i += 4 * 97) { const v = d[i] + d[i + 1] + d[i + 2]; s += v; s2 += v * v; n++; }
  return s2 / n - (s / n) ** 2;
}

const human = (extra = {}) => ({ model: 'builtin:human', action: 'idle', x: 0, z: 0, facing: 0, scale: 1, color: '', label: '', inside: false, ...extra });

export async function runSelftest(app) {
  const { state, world, glCanvas, composite } = app;
  const gl3d = () => { const c = document.createElement('canvas'); c.width = glCanvas.width; c.height = glCanvas.height; const x = c.getContext('2d'); x.drawImage(glCanvas, 0, 0); return variance(x, c.width, c.height); };
  const log = [];
  const L = (m) => { log.push(m); console.log('[selftest] ' + m); };
  let ok = true;
  const check = (cond, msg) => { if (!cond) { ok = false; L('FAIL: ' + msg); } else L('ok: ' + msg); };
  const t0 = performance.now();
  try {
    // let the GPU settle (Chromium may restart the GPU process / fall back to software at start-up)
    await new Promise((r) => setTimeout(r, 1500));
    if (!(await world.ready())) throw new Error('WebGL context never became available');
    state.settings.dof = true;
    world.dof = true;

    // 1. import a model the way a user would
    const bytes = await makeTestGlb();
    const meta = await cc.library.importBytes('Test Robot.glb', bytes);
    check(meta && meta.id, 'imported generated GLB into the library');
    await app.refreshLibrary();
    await app.processModel(meta);
    await app.refreshLibrary();
    const robot = state.library.find((m) => m.id === meta.id);
    check(robot.hasThumb, 'thumbnail rendered');
    check(robot.animations.includes('Walk') && robot.animations.includes('Wave'), 'animations found: ' + robot.animations.join(', '));
    check(Math.abs(robot.height - 1.71) < 0.15, 'measured height ' + robot.height);

    // 2. every setting
    const cw = 270, ch = 480;
    world.setSize(cw, ch);
    const settings = Object.keys(state.vocab.settings);
    const times = ['day', 'sunset', 'night'];
    const sh = sheet(6, Math.ceil(settings.length / 6) * 1 + 1, cw, ch);
    const one = async (scene, t = 1.5, dur = 3) => {
      const sb = { title: 'test', mood: 'none', scenes: [scene] };
      await world.build(sb, [{ start: 0, duration: dur, speechStart: 0.2, speechEnd: dur - 0.3 }]);
      let info = world.renderAt(t, 1);
      if (world.contextLost) { L('context lost; waiting'); await world.ready(); info = world.renderAt(t, 1); }
      return info;
    };
    let i = 0;
    for (const setting of settings) {
      const info = await one({ narration: setting, setting, time: 'day', camera: 'medium', focus: 0, effect: 'none', sfx: 'none', actors: [human(), { ...human(), model: 'builtin:ball', x: 0.8, z: 0.5 }] });
      const x = (i % 6) * cw, y = Math.floor(i / 6) * ch;
      const tmp = document.createElement('canvas'); tmp.width = cw; tmp.height = ch;
      const tctx = tmp.getContext('2d');
      composite(tctx, cw, ch, { ...info, scene: { ...info.scene, narration: setting } });
      check(gl3d() > 50, `setting "${setting}" rendered a 3D picture`);
      sh.ctx.drawImage(tmp, x, y);
      i++;
    }
    for (const time of times) {
      const info = await one({ narration: time, setting: 'street', time, camera: 'wide', focus: 0, effect: 'none', sfx: 'none', actors: [human()] });
      const x = (i % 6) * cw, y = Math.floor(i / 6) * ch;
      const tmp = document.createElement('canvas'); tmp.width = cw; tmp.height = ch;
      composite(tmp.getContext('2d'), cw, ch, { ...info, scene: { ...info.scene, narration: 'street ' + time } });
      sh.ctx.drawImage(tmp, x, y);
      i++;
    }
    await cc.selftest.writeFile('settings.png', sh.c.toDataURL('image/png'));

    // 3. every built-in model + the imported one
    const models = [...Object.keys(state.vocab.builtinModels).map((m) => 'builtin:' + m), 'lib:' + meta.id];
    const ms = sheet(6, Math.ceil(models.length / 6), cw, ch);
    i = 0;
    for (const model of models) {
      const info = await one({ narration: model.replace(/^\w+:/, ''), setting: 'studio', time: 'day', camera: 'medium', focus: 0, effect: 'none', sfx: 'none', actors: [{ ...human(), model, label: model === 'builtin:heart' ? 'Heart' : '' }] });
      const tmp = document.createElement('canvas'); tmp.width = cw; tmp.height = ch;
      const tctx = tmp.getContext('2d');
      composite(tctx, cw, ch, { ...info, scene: { ...info.scene, narration: model.replace(/^\w+:/, '').replace(meta.id, 'robot') } });
      check(gl3d() > 50, `model ${model} rendered in 3D`);
      ms.ctx.drawImage(tmp, (i % 6) * cw, Math.floor(i / 6) * ch);
      i++;
    }
    await cc.selftest.writeFile('models.png', ms.c.toDataURL('image/png'));

    // 4. every action, camera and effect
    const actions = Object.keys(state.vocab.actions);
    const as = sheet(6, Math.ceil(actions.length / 6), cw, ch);
    i = 0;
    for (const action of actions) {
      const info = await one({ narration: action, setting: 'park', time: 'day', camera: 'wide', focus: 0, effect: 'none', sfx: 'none', actors: [human({ action })] }, 1.4, 3);
      const tmp = document.createElement('canvas'); tmp.width = cw; tmp.height = ch;
      composite(tmp.getContext('2d'), cw, ch, { ...info, scene: { ...info.scene, narration: action } });
      as.ctx.drawImage(tmp, (i % 6) * cw, Math.floor(i / 6) * ch);
      i++;
    }
    await cc.selftest.writeFile('actions.png', as.c.toDataURL('image/png'));
    L('actions sheet written');

    const cams = Object.keys(state.vocab.cameras);
    const effects = Object.keys(state.vocab.effects);
    const cs = sheet(6, Math.ceil((cams.length + effects.length) / 6), cw, ch);
    i = 0;
    for (const camera of cams) {
      const info = await one({ narration: camera, setting: 'street', time: 'sunset', camera, focus: 0, effect: 'none', sfx: 'none', actors: [human({ action: camera === 'tracking' ? 'run' : 'idle' }), { ...human(), model: 'builtin:car', x: 3, z: -3, facing: 90 }] }, 1.5, 3);
      const tmp = document.createElement('canvas'); tmp.width = cw; tmp.height = ch;
      composite(tmp.getContext('2d'), cw, ch, { ...info, scene: { ...info.scene, narration: camera } });
      cs.ctx.drawImage(tmp, (i % 6) * cw, Math.floor(i / 6) * ch);
      i++;
    }
    for (const effect of effects) {
      const info = await one({ narration: effect, setting: 'room', time: 'day', camera: 'medium', focus: 0, effect, sfx: 'none', actors: [human({ action: effect === 'none' ? 'idle' : 'eat' }), { ...human(), model: 'builtin:gum', inside: true, action: 'sink' }] }, 2.0, 3);
      const tmp = document.createElement('canvas'); tmp.width = cw; tmp.height = ch;
      composite(tmp.getContext('2d'), cw, ch, { ...info, scene: { ...info.scene, narration: effect } });
      cs.ctx.drawImage(tmp, (i % 6) * cw, Math.floor(i / 6) * ch);
      i++;
    }
    await cc.selftest.writeFile('cameras-effects.png', cs.c.toDataURL('image/png'));
    L('cameras/effects sheet written');

    // 5. a whole video from a prompt, starring the imported model in one scene
    const sb = await cc.story.generate({ prompt: 'What happens if you swallow gum?', mode: 'quick', length: 'short', starModel: 'auto' });
    check(sb.scenes.length >= 4, `quick script wrote ${sb.scenes.length} scenes`);
    sb.scenes.splice(2, 0, {
      narration: 'Meanwhile, your robot friend walks right past, completely unbothered.',
      setting: 'street', time: 'day', camera: 'tracking', focus: 0, effect: 'none', sfx: 'whoosh', audioFile: '',
      actors: [{ model: 'lib:' + meta.id, action: 'walk', x: 0, z: 0, facing: 90, scale: 1, color: '', label: 'Robot', inside: false }],
    });
    state.sb = await cc.story.normalize(sb);
    app.renderStoryboard();
    await app.rebuild();
    L(`timeline: ${state.timeline.map((x) => x.duration.toFixed(2)).join(', ')} total ${state.total.toFixed(2)}s`);
    check(state.total > 5, 'video has a sensible length');
    // a few full-size preview stills
    const { w, h } = { w: 540, h: 960 };
    world.setSize(w, h);
    const ps = sheet(state.sb.scenes.length, 1, w, h);
    for (let k = 0; k < state.sb.scenes.length; k++) {
      const tl = state.timeline[k];
      const info = world.renderAt(tl.start + tl.duration * 0.6, k);
      const tmp = document.createElement('canvas'); tmp.width = w; tmp.height = h;
      composite(tmp.getContext('2d'), w, h, info);
      ps.ctx.drawImage(tmp, k * w, 0);
    }
    await cc.selftest.writeFile('video-stills.png', ps.c.toDataURL('image/png'));

    if (state.launch.quick) throw new Error('QUICK');
    const outPath = await cc.selftest.writeFile('selftest.mp4', '');
    const t1 = performance.now();
    const result = await app.exportVideo(outPath, { w: 540, h: 960, fps: 30, quality: 'draft' });
    L(`export took ${((performance.now() - t1) / 1000).toFixed(1)}s`);
    check(result === outPath, 'export finished');
    const probe = await cc.render.probe(outPath);
    L('probe: ' + JSON.stringify(probe));
    check(probe.video, 'mp4 has H.264 video');
    check(probe.audio, 'mp4 has AAC audio');
    check(probe.size === '540x960', 'mp4 is 540x960');
    check(Math.abs(probe.duration - state.total) < 0.6, `duration ${probe.duration} matches ${state.total.toFixed(2)}`);
  } catch (e) {
    if (e && e.message === 'QUICK') { L('quick mode: skipped export'); } else {
    ok = false;
    L('FAIL: ' + (e && e.stack ? e.stack : e));
    }
  }
  if (world.contextLost) { ok = false; L('FAIL: WebGL context is lost at the end'); }
  L(`${ok ? 'PASSED' : 'FAILED'} in ${((performance.now() - t0) / 1000).toFixed(1)}s`);
  await cc.selftest.done({ ok, log: log.join('\n') });
}
