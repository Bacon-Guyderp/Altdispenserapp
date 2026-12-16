// The 3D world: builds one THREE.Scene per storyboard scene and renders any moment in time.
import * as THREE from 'three';
import { EffectComposer } from 'three/addons/postprocessing/EffectComposer.js';
import { RenderPass } from 'three/addons/postprocessing/RenderPass.js';
import { BokehPass } from 'three/addons/postprocessing/BokehPass.js';
import { OutputPass } from 'three/addons/postprocessing/OutputPass.js';
import { buildEnvironment } from './environments.js';
import { applyAction, pickClip } from './actions.js';
import { computeShot } from './camera.js';
import { hashString } from './util.js';
import { RoomEnvironment } from 'three/addons/environments/RoomEnvironment.js';

const xrayMaterial = new THREE.ShaderMaterial({
  transparent: true,
  depthWrite: false,
  blending: THREE.AdditiveBlending,
  side: THREE.DoubleSide,
  uniforms: { color: { value: new THREE.Color('#6fd6ff') } },
  vertexShader: `varying vec3 vN; varying vec3 vV;
    #include <common>
    #include <skinning_pars_vertex>
    void main(){
      #include <skinbase_vertex>
      #include <beginnormal_vertex>
      #include <skinnormal_vertex>
      #include <begin_vertex>
      #include <skinning_vertex>
      vec4 mv = modelViewMatrix * vec4(transformed,1.0);
      vN = normalize(normalMatrix * objectNormal); vV = normalize(-mv.xyz);
      gl_Position = projectionMatrix * mv; }`,
  fragmentShader: `uniform vec3 color; varying vec3 vN; varying vec3 vV;
    void main(){ float f = pow(1.0 - abs(dot(normalize(vN), normalize(vV))), 2.2); gl_FragColor = vec4(color * (0.06 + f * 1.1), 1.0); }`,
});

function timeFactor(effect) {
  return effect === 'slowmo' ? 0.4 : effect === 'timelapse' ? 2.5 : 1;
}

function sceneKey(spec) {
  const { narration, audioFile, sfx, ...rest } = spec;
  return JSON.stringify(rest);
}

export class World {
  constructor(canvas, assets) {
    this.canvas = canvas;
    this.assets = assets;
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, preserveDrawingBuffer: true, powerPreference: 'high-performance' });
    this.renderer.setPixelRatio(1);
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFShadowMap;
    this.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = 1.05;
    this.renderer.outputColorSpace = THREE.SRGBColorSpace;
    this.camera = new THREE.PerspectiveCamera(38, 9 / 16, 0.05, 1500);
    this.built = [];
    this.cache = new Map();
    this.timeline = [];
    this.storyboard = null;
    this.dof = true;
    this.width = 0;
    this.height = 0;
    canvas.addEventListener('webglcontextlost', (e) => { e.preventDefault(); this.contextLost = true; console.warn('WebGL context lost'); });
    canvas.addEventListener('webglcontextrestored', () => {
      this.contextLost = false;
      this.envMap = null;
      if (this.composer) { this.composer.dispose(); this.composer = null; }
      console.warn('WebGL context restored');
      for (const fn of this.restoreWaiters.splice(0)) fn();
    });
    this.restoreWaiters = [];
    this.empty = new THREE.Scene();
    this.empty.background = new THREE.Color('#0d0f14');
  }

  setSize(w, h) {
    w = Math.max(2, Math.round(w)); h = Math.max(2, Math.round(h));
    if (w === this.width && h === this.height) return;
    this.width = w; this.height = h;
    this.renderer.setSize(w, h, false);
    this.camera.aspect = w / h;
    this.camera.updateProjectionMatrix();
    if (this.composer) { this.composer.dispose(); this.composer = null; }
  }

  ensureComposer() {
    if (this.composer) return this.composer;
    const rt = new THREE.WebGLRenderTarget(this.width, this.height, { type: THREE.HalfFloatType, samples: 4 });
    const c = new EffectComposer(this.renderer, rt);
    c.setPixelRatio(1);
    c.setSize(this.width, this.height);
    this.renderPass = new RenderPass(this.empty, this.camera);
    this.bokeh = new BokehPass(this.empty, this.camera, { focus: 5, aperture: 0.0005, maxblur: 0.006 });
    c.addPass(this.renderPass);
    c.addPass(this.bokeh);
    c.addPass(new OutputPass());
    this.composer = c;
    return c;
  }

  // Resolves once the GPU context is usable (it can be lost briefly when the GPU process
  // restarts, e.g. after a driver reset or a fallback to software rendering).
  async ready(timeoutMs = 20000) {
    const gl = this.renderer.getContext();
    if (gl.isContextLost && gl.isContextLost()) this.contextLost = true;
    if (!this.contextLost) return true;
    return new Promise((resolve) => {
      const t = setTimeout(() => resolve(false), timeoutMs);
      this.restoreWaiters.push(() => { clearTimeout(t); resolve(true); });
    });
  }

  environmentMap() {
    if (!this.envMap) {
      const pm = new THREE.PMREMGenerator(this.renderer);
      this.envMap = pm.fromScene(new RoomEnvironment(), 0.04).texture;
      pm.dispose();
    }
    return this.envMap;
  }

  get duration() {
    const last = this.timeline[this.timeline.length - 1];
    return last ? last.start + last.duration + 0.3 : 0;
  }

  // Builds (or reuses) a 3D scene for every storyboard scene.
  async build(storyboard, timeline, onProgress) {
    this.storyboard = storyboard;
    this.timeline = timeline;
    const next = [];
    const used = new Set();
    for (let i = 0; i < storyboard.scenes.length; i++) {
      const spec = storyboard.scenes[i];
      const key = sceneKey(spec);
      let b = this.cache.get(key);
      if (!b || used.has(b)) {
        onProgress && onProgress(`Building scene ${i + 1} of ${storyboard.scenes.length}...`);
        b = await this.buildScene(spec, i);
        b.key = key;
      }
      used.add(b);
      b.spec = spec;
      next.push(b);
    }
    // forget scenes no longer used
    for (const b of this.cache.values()) if (!used.has(b)) this.disposeScene(b);
    this.cache = new Map(next.map((b) => [b.key, b]));
    this.built = next;
  }

  disposeScene(b) {
    b.scene.traverse((o) => { if (o.geometry && !o.geometry.userData.shared) o.geometry.dispose(); });
  }

  async buildScene(spec, index) {
    const scene = new THREE.Scene();
    const env = buildEnvironment(spec.setting, spec.time);
    // soft image-based light so metal / glossy (imported) materials don't render black
    scene.environment = this.environmentMap();
    scene.environmentIntensity = spec.setting === 'space' ? 0.15 : spec.time === 'night' ? 0.08 : 0.45;
    scene.add(env.group);
    scene.fog = env.fog;
    const actors = [];
    for (let i = 0; i < spec.actors.length; i++) {
      const a = spec.actors[i];
      const seed = (hashString(a.model) + index * 31 + i * 7) % 997;
      const inst = await this.assets.instance(a.model, { color: a.color, seed });
      const root = new THREE.Group();
      const pivot = new THREE.Group();
      pivot.add(inst.root);
      root.add(pivot);
      scene.add(root);
      const actor = { spec: a, inst, root, pivot, seed, height: inst.height * a.scale };
      if (inst.clips && inst.clips.length && inst.inner) {
        actor.clip = pickClip(inst.clips, a.action);
        actor.mixer = new THREE.AnimationMixer(inst.inner);
        actor.mixer.clipAction(actor.clip).play();
      }
      actors.push(actor);
    }
    // objects inside a body: shrink to fit and remember the host
    const host = actors.find((x) => !x.spec.inside && x.inst.isHuman) || actors.find((x) => !x.spec.inside);
    for (const a of actors) {
      if (!a.spec.inside || !host || a === host) { a.spec = { ...a.spec, inside: false }; continue; }
      a.host = host;
      const maxH = 0.14 * host.spec.scale;
      if (a.inst.height * a.spec.scale > maxH) a.spec = { ...a.spec, scale: maxH / a.inst.height };
      a.height = a.inst.height * a.spec.scale;
    }
    if (spec.effect === 'xray') {
      for (const a of actors) {
        if (a.spec.inside) continue;
        a.inst.root.traverse((o) => {
          if (o.userData.organ) { o.visible = true; return; }
          if (o.isMesh && !isOrgan(o)) { o.material = xrayMaterial; o.castShadow = false; }
        });
      }
    }
    // directional lights follow the action so shadows stay sharp
    const suns = [];
    env.group.traverse((o) => { if (o.isDirectionalLight && o.castShadow) suns.push({ light: o, offset: o.position.clone().sub(o.target.position) }); });
    return { scene, env, actors, suns, lastFocus: null };
  }

  sceneIndexAt(t) {
    const tl = this.timeline;
    if (!tl.length) return -1;
    for (let i = tl.length - 1; i >= 0; i--) if (t >= tl[i].start) return i;
    return 0;
  }

  // Renders time t (seconds). Returns what the overlay needs.
  renderAt(t, frameNo = 0) {
    const idx = this.sceneIndexAt(t);
    const b = this.built[idx];
    if (!b) {
      this.renderer.render(this.empty, this.camera);
      return null;
    }
    const timing = this.timeline[idx];
    const spec = b.spec;
    const dur = timing.duration;
    let local = Math.max(0, Math.min(dur, t - timing.start));
    const camLocal = spec.effect === 'freeze' ? Math.min(local, dur * 0.5) + Math.max(0, local - dur * 0.5) * 0.05 : local;
    const f = timeFactor(spec.effect);
    let actT = local * f;
    if (spec.effect === 'freeze') actT = Math.min(local, dur * 0.5);
    const actDur = dur * f;

    if (b.scene.environment !== this.environmentMap()) b.scene.environment = this.environmentMap();
    b.env.update(actT);
    this.renderer.toneMappingExposure = b.env.exposure;
    const ctx = { scene: b.scene, floating: b.env.floating };
    for (const a of b.actors) if (!a.host) applyAction(a, actT, actDur, ctx);
    b.scene.updateMatrixWorld(true);
    for (const a of b.actors) {
      if (!a.host) continue;
      applyAction(a, actT, actDur, { ...ctx, floating: false });
      const spine = a.host.inst.rig?.spine;
      const p = spine ? spine.localToWorld(new THREE.Vector3(0.04, 0.06, 0.03)) : a.host.root.localToWorld(new THREE.Vector3(0, a.host.inst.height * 0.5, 0));
      a.root.position.add(p).sub(new THREE.Vector3(a.spec.x, 0, a.spec.z)).sub(new THREE.Vector3(0, a.height * 0.5, 0));
    }
    b.scene.updateMatrixWorld(true);

    // focus
    const focusActor = b.actors[Math.min(spec.focus, b.actors.length - 1)];
    const focus = this.focusInfo(focusActor, b);
    const shake = spec.effect === 'shake' ? 1 : spec.camera === 'crash_zoom' && camLocal < 0.4 ? 0.4 : 0;
    const punch = spec.effect === 'flash' ? Math.max(0, 1 - camLocal / 0.3) : 0;
    const shot = computeShot(spec.camera, Math.min(1, camLocal / dur), camLocal, focus, this.camera, { shake, punch, floating: b.env.floating });

    for (const s of b.suns) {
      s.light.target.position.set(focus.center.x, 0, focus.center.z);
      s.light.position.copy(s.light.target.position).add(s.offset);
      const sz = Math.max(6, focus.height * 3, focus.width * 2);
      const c = s.light.shadow.camera;
      if (Math.abs(c.right - sz) > 0.5) { c.left = -sz; c.right = sz; c.top = sz; c.bottom = -sz; c.updateProjectionMatrix(); }
    }

    if (this.dof) {
      const comp = this.ensureComposer();
      this.renderPass.scene = b.scene;
      this.bokeh.scene = b.scene;
      const d = shot.distance;
      this.bokeh.uniforms.focus.value = d;
      this.bokeh.uniforms.aperture.value = 0.0009 / Math.pow(Math.max(0.15, d), 1.15);
      this.bokeh.uniforms.maxblur.value = 0.007;
      comp.render();
    } else {
      this.renderer.render(b.scene, this.camera);
    }

    // labels
    const labels = [];
    for (const a of b.actors) {
      if (!a.spec.label || !a.inst.root.visible) continue;
      const box = new THREE.Box3().setFromObject(a.inst.root);
      if (box.isEmpty()) continue;
      const p = new THREE.Vector3((box.min.x + box.max.x) / 2, box.max.y, (box.min.z + box.max.z) / 2).project(this.camera);
      if (p.z > 1) continue;
      labels.push({ text: a.spec.label, x: ((p.x + 1) / 2) * this.width, y: ((1 - p.y) / 2) * this.height });
    }
    return { index: idx, scene: spec, local, duration: dur, timing, labels, frame: frameNo, freeze: spec.effect === 'freeze' && local > dur * 0.5 };
  }

  focusInfo(a, b) {
    if (!a) return { center: new THREE.Vector3(0, 0.9, 0), bottom: 0, top: 1.8, height: 1.8, width: 0.6, facing: 0, isHuman: true };
    const box = new THREE.Box3();
    if (a.inst.root.visible) box.setFromObject(a.inst.root);
    if (box.isEmpty()) {
      if (b.lastFocus && b.lastFocus.actor === a) return b.lastFocus.info;
      box.setFromCenterAndSize(new THREE.Vector3(a.spec.x, a.height / 2, a.spec.z), new THREE.Vector3(a.height, a.height, a.height));
    }
    const size = box.getSize(new THREE.Vector3());
    const info = {
      center: box.getCenter(new THREE.Vector3()),
      bottom: box.min.y,
      top: box.max.y,
      height: Math.max(a.height, 0.05),
      width: Math.max(size.x, size.z),
      facing: (a.spec.facing * Math.PI) / 180,
      isHuman: a.inst.isHuman,
    };
    b.lastFocus = { actor: a, info };
    return info;
  }
}

function isOrgan(o) {
  let p = o;
  while (p) { if (p.userData && p.userData.organ) return true; p = p.parent; }
  return false;
}
