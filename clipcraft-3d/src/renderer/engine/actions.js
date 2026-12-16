// Actor actions. Everything is a pure function of time so any frame can be rendered in any
// order (scrubbing, exporting) and always looks the same.
import * as THREE from 'three';
import { clamp, easeInOut, easeOut, smooth, rng, mat } from './util.js';
import * as H from './human.js';

const GRAV = 9.8;

const CLIP_WORDS = {
  idle: /idle|breath|stand|wait|pose/i,
  walk: /walk/i,
  run: /run|sprint|jog/i,
  jump: /jump|hop/i,
  fall: /fall|death|die|dying|faint|knock/i,
  dance: /danc/i,
  wave: /wave|greet|hello/i,
  panic: /scare|fear|panic|terrif|scream/i,
  sleep: /sleep|lay|lying|rest/i,
  eat: /eat|drink|chew/i,
  approach: /walk/i,
  flee: /run|sprint/i,
  orbit: /walk|run/i,
  shake: /shiver|cold|shake|scare/i,
};

export function pickClip(clips, action) {
  if (!clips || !clips.length) return null;
  const re = CLIP_WORDS[action];
  if (re) { const c = clips.find((cl) => re.test(cl.name)); if (c) return c; }
  const idle = clips.find((cl) => CLIP_WORDS.idle.test(cl.name));
  if (['idle', 'shrink', 'grow', 'float', 'sink', 'spin', 'slide', 'launch', 'drop'].includes(action) && idle) return idle;
  return clips[0];
}

// Lazily built effect objects for explode / launch.
function ensureFx(actor, scene) {
  if (actor.fx) return actor.fx;
  const r = rng(actor.seed || 3);
  const color = actor.inst.tintMaterials[0]?.color ? '#' + actor.inst.tintMaterials[0].color.getHexString() : '#8a8f99';
  const fragM = mat(color, { unique: true, roughness: 0.7, flatShading: true });
  const charM = mat('#2a2522', { roughness: 0.9, flatShading: true });
  const frags = [];
  const h = actor.height;
  const group = new THREE.Group();
  for (let i = 0; i < 30; i++) {
    const s = h * (0.04 + r() * 0.08);
    const m = new THREE.Mesh(new THREE.IcosahedronGeometry(s, 0), i % 4 === 0 ? charM : fragM);
    m.castShadow = true;
    const dir = new THREE.Vector3(r() - 0.5, 0.4 + r() * 0.9, r() - 0.5).normalize();
    frags.push({ m, dir, speed: (2.5 + r() * 5) * Math.sqrt(h), off: new THREE.Vector3((r() - 0.5) * h * 0.5, h * (0.2 + r() * 0.6), (r() - 0.5) * h * 0.5), spin: new THREE.Vector3(r() * 10, r() * 10, r() * 10), size: s });
    group.add(m);
  }
  const fire = new THREE.Mesh(new THREE.SphereGeometry(1, 32, 16), new THREE.MeshBasicMaterial({ color: '#ffb340', transparent: true, blending: THREE.AdditiveBlending, depthWrite: false }));
  const core = new THREE.Mesh(new THREE.SphereGeometry(1, 24, 12), new THREE.MeshBasicMaterial({ color: '#fff3c0', transparent: true, blending: THREE.AdditiveBlending, depthWrite: false }));
  const smokeM = new THREE.MeshStandardMaterial({ color: '#4a4746', transparent: true, roughness: 1, depthWrite: false });
  const smoke = [];
  for (let i = 0; i < 9; i++) {
    const s = new THREE.Mesh(new THREE.IcosahedronGeometry(1, 2), smokeM.clone());
    smoke.push({ m: s, off: new THREE.Vector3((r() - 0.5) * 1.2, r() * 0.6, (r() - 0.5) * 1.2), rise: 0.5 + r() * 0.8, delay: r() * 0.3 });
    group.add(s);
  }
  const light = new THREE.PointLight('#ffaa55', 0, 30 * Math.max(1, h), 1.5);
  group.add(fire, core, light);
  group.visible = false;
  scene.add(group);
  actor.fx = { group, frags, fire, core, smoke, light };
  return actor.fx;
}

function runExplosion(actor, scene, te) {
  const fx = ensureFx(actor, scene);
  const h = actor.height;
  fx.group.visible = te >= 0;
  if (te < 0) return;
  fx.group.position.copy(actor.root.position);
  for (const f of fx.frags) {
    const v = f.dir.clone().multiplyScalar(f.speed);
    let y = f.off.y + v.y * te - 0.5 * GRAV * Math.max(1, h * 0.5) * te * te;
    const landed = y < f.size * 0.5;
    if (landed) y = f.size * 0.5;
    const tt = landed ? Math.min(te, (v.y + Math.sqrt(v.y * v.y + 2 * GRAV * f.off.y)) / GRAV) : te;
    f.m.position.set(f.off.x + v.x * tt, y, f.off.z + v.z * tt);
    f.m.rotation.set(f.spin.x * tt, f.spin.y * tt, f.spin.z * tt);
  }
  const fireK = clamp(te / 0.35);
  const R = h * (0.6 + 1.6 * easeOut(fireK));
  fx.fire.scale.setScalar(R);
  fx.fire.position.y = h * 0.5 + te * 0.6;
  fx.fire.material.opacity = clamp(1.2 - te / 1.0);
  fx.core.scale.setScalar(R * 0.6);
  fx.core.position.copy(fx.fire.position);
  fx.core.material.opacity = clamp(1 - te / 0.5);
  fx.light.position.set(0, h * 0.6, 0);
  fx.light.intensity = 400 * Math.max(1, h) * Math.exp(-te * 3);
  for (const s of fx.smoke) {
    const k = Math.max(0, te - s.delay);
    s.m.position.set(s.off.x * h * (0.4 + k), h * (0.5 + s.off.y) + k * s.rise * h, s.off.z * h * (0.4 + k));
    s.m.scale.setScalar(h * (0.3 + k * 0.6));
    s.m.material.opacity = clamp(k * 3) * clamp(1.3 - k * 0.35) * 0.75;
  }
}

function runSmokeTrail(actor, scene, k, at) {
  const fx = ensureFx(actor, scene);
  fx.group.visible = k > 0;
  fx.fire.visible = fx.core.visible = false;
  fx.frags.forEach((f) => (f.m.visible = false));
  fx.group.position.copy(at);
  const h = actor.height;
  fx.light.position.set(0, 0.2, 0);
  fx.light.intensity = k > 0 ? 150 * h : 0;
  fx.smoke.forEach((s, i) => {
    const age = (k * 2 + i * 0.13) % 1.2;
    s.m.position.set(s.off.x * h * (0.3 + age), age * 0.4, s.off.z * h * (0.3 + age));
    s.m.scale.setScalar(h * (0.15 + age * 0.35));
    s.m.material.opacity = clamp(0.8 - age * 0.6) * clamp(k * 4);
  });
}

export function resetActor(a) {
  a.root.position.set(a.spec.x, 0, a.spec.z);
  a.root.rotation.set(0, (a.spec.facing * Math.PI) / 180, 0);
  a.root.scale.setScalar(a.spec.scale);
  a.pivot.position.set(0, 0, 0);
  a.pivot.rotation.set(0, 0, 0);
  a.pivot.scale.set(1, 1, 1);
  a.inst.root.visible = true;
  if (a.inst.human) H.resetPose(a.inst.human);
  if (a.fx) a.fx.group.visible = false;
  if (a.inst.extra?.flame) a.inst.extra.flame.visible = false;
}

function forward(a) {
  const f = a.root.rotation.y;
  return new THREE.Vector3(Math.sin(f), 0, Math.cos(f));
}

function spinWheels(a, dist) {
  if (!a.wheels) { a.wheels = []; a.inst.root.traverse((o) => { if (o.name === 'wheel') a.wheels.push(o); }); }
  for (const w of a.wheels) w.rotation.x = dist / 0.34;
}

// Applies one action at time t (seconds since the scene started, already slow-mo/time-lapse
// adjusted). dur is the scene length on the same clock.
export function applyAction(a, t, dur, ctx) {
  resetActor(a);
  const act = a.spec.action;
  const h = a.inst.human;
  const height = a.height;
  const car = a.spec.model === 'builtin:car';
  const fwd = forward(a);
  const s = a.spec.scale;

  if (ctx.floating && !a.spec.inside) {
    a.root.position.y = height * 0.25 + 0.5 + Math.sin(t * 1.1 + a.seed) * 0.08;
    a.pivot.rotation.z = Math.sin(t * 0.6 + a.seed) * 0.08;
    a.pivot.rotation.x = Math.sin(t * 0.5 + a.seed * 2) * 0.06;
    if (h) { H.poseAirborne(h, 0.25 + Math.sin(t * 1.3) * 0.05); h.rig.kneeL.rotation.x = 0.3 + Math.sin(t * 1.7) * 0.15; }
  }

  // clip animation for imported models
  if (a.mixer && a.clip) {
    a.mixer.setTime(t % Math.max(0.01, a.clip.duration));
  }

  const walkLegs = (speed, run) => {
    if (h) H.poseWalk(h, t * speed * (run ? 2.6 : 4.6) / Math.max(0.5, s), 1, run);
    else if (!a.clip && !car) a.pivot.position.y = Math.abs(Math.sin(t * speed * 4)) * height * 0.04;
  };

  if (h && !['sleep', 'fall'].includes(act)) H.blink(h, t + a.seed);

  switch (act) {
    case 'idle':
      if (h && !ctx.floating) H.poseIdle(h, t + a.seed);
      idleExtras(a, t);
      break;
    case 'walk':
    case 'run': {
      const speed = (act === 'run' ? 3.8 : 1.3) * (car ? 4 : 1) * Math.sqrt(s);
      const d = speed * t;
      a.root.position.addScaledVector(fwd, d);
      if (car) spinWheels(a, d / s);
      else walkLegs(speed, act === 'run');
      break;
    }
    case 'approach': {
      const speed = (car ? 4 : 0.9) * Math.sqrt(s);
      a.root.position.addScaledVector(fwd, speed * t);
      if (car) spinWheels(a, (speed * t) / s); else walkLegs(speed, false);
      break;
    }
    case 'flee': {
      a.root.rotation.y += Math.PI * smooth(t / 0.35);
      const speed = (car ? 8 : 3.8) * Math.sqrt(s);
      const k = Math.max(0, t - 0.3);
      a.root.position.addScaledVector(fwd, -speed * k);
      if (car) spinWheels(a, (speed * k) / s); else walkLegs(speed, true);
      if (h) {
        h.rig.shoulderL.rotation.z = 2.4 + Math.sin(t * 20) * 0.2;
        h.rig.shoulderR.rotation.z = -2.4 - Math.sin(t * 21) * 0.2;
        h.rig.mouth.scale.y = 1.1;
      }
      break;
    }
    case 'slide': {
      const side = new THREE.Vector3(fwd.z, 0, -fwd.x);
      const k = easeInOut(t / dur);
      a.root.position.addScaledVector(side, (k - 0.5) * 5 * Math.max(1, height * 0.5));
      if (car) spinWheels(a, (k * 5) / s);
      break;
    }
    case 'orbit': {
      const R = Math.max(1.5, height * 1.2);
      const w = (car ? 1.2 : 0.6) / Math.sqrt(R);
      const ang = t * w * 2;
      a.root.position.x += Math.cos(ang) * R - R;
      a.root.position.z += Math.sin(ang) * R;
      a.root.rotation.y = -ang;
      if (car) spinWheels(a, ang * R / s); else walkLegs(1.3, false);
      break;
    }
    case 'jump': {
      const period = 1.0;
      const c = (t % period) / period;
      const air = c > 0.2 && c < 0.8;
      if (air) {
        const k = (c - 0.2) / 0.6;
        a.root.position.y += 4 * k * (1 - k) * height * 0.35;
        if (h) H.poseAirborne(h, Math.sin(k * Math.PI));
      } else if (h) {
        const crouch = c <= 0.2 ? Math.sin((c / 0.2) * Math.PI * 0.5) : Math.sin(((1 - c) / 0.2) * Math.PI * 0.5);
        H.poseJumpCrouch(h, crouch * 0.6);
      } else {
        const sq = c <= 0.2 ? c / 0.2 : (1 - c) / 0.2;
        a.pivot.scale.set(1 + sq * 0.12, 1 - sq * 0.15, 1 + sq * 0.12);
      }
      break;
    }
    case 'fall': {
      const start = Math.min(0.5, dur * 0.2);
      const k = clamp((t - start) / 0.7);
      const tilt = k * k;
      const bounce = k >= 1 ? Math.exp(-(t - start - 0.7) * 8) * Math.sin((t - start - 0.7) * 25) * 0.06 : 0;
      if (h) {
        a.pivot.rotation.x = -(Math.PI / 2) * tilt + bounce;
        a.pivot.position.y = tilt * 0.12;
        if (k < 1) { H.poseFlail(h, t, clamp(k * 3)); h.rig.mouth.scale.y = 1; }
        else { H.poseLying(h, t); h.rig.shoulderL.rotation.z = 0.6; h.rig.shoulderR.rotation.z = -0.6; }
        if (t < start) H.poseIdle(h, t);
      } else {
        a.pivot.rotation.z = (Math.PI / 2) * tilt + bounce;
        a.pivot.position.y = Math.sin(tilt * Math.PI / 2) * height * 0.3;
      }
      break;
    }
    case 'sleep': {
      if (h) {
        a.pivot.rotation.x = -Math.PI / 2;
        a.pivot.position.y = 0.14;
        H.poseLying(h, t);
      } else {
        a.pivot.rotation.z = Math.PI / 2;
        a.pivot.scale.setScalar(1 + Math.sin(t * 1.2) * 0.02);
      }
      break;
    }
    case 'spin':
      a.root.rotation.y += t * Math.PI * (1 + t * 0.3);
      if (h) H.poseAirborne(h, 0.35);
      break;
    case 'shake': {
      const amp = height * 0.012 + 0.005;
      a.root.position.x += Math.sin(t * 63) * amp;
      a.root.position.z += Math.cos(t * 57) * amp;
      a.pivot.rotation.z = Math.sin(t * 41) * 0.03;
      if (h) {
        H.poseIdle(h, t);
        h.rig.shoulderL.rotation.z = 0.15 + Math.sin(t * 50) * 0.05;
        h.rig.shoulderR.rotation.z = -0.15 - Math.sin(t * 50) * 0.05;
        h.rig.elbowL.rotation.x = h.rig.elbowR.rotation.x = -1.9;
        h.rig.shoulderL.rotation.x = h.rig.shoulderR.rotation.x = -0.5;
        h.rig.mouth.scale.y = 0.25 + Math.abs(Math.sin(t * 40)) * 0.4;
      }
      break;
    }
    case 'float': {
      const k = easeInOut(t / dur);
      a.root.position.y += k * Math.max(1.2, height * 0.8) + Math.sin(t * 2) * 0.05;
      a.pivot.rotation.z = Math.sin(t * 0.9) * 0.15;
      if (h) H.poseAirborne(h, 0.3 + k * 0.4);
      break;
    }
    case 'sink': {
      const k = easeInOut(t / dur);
      a.root.position.y -= k * height * (a.spec.inside ? 0.3 : 1.05);
      if (h) H.posePanic(h, t);
      break;
    }
    case 'shrink':
    case 'grow': {
      const k = easeInOut(t / Math.max(0.6, dur * 0.7));
      const target = act === 'shrink' ? 0.12 : 2.8;
      a.root.scale.setScalar(s * (1 + (target - 1) * k));
      if (h) H.poseIdle(h, t);
      break;
    }
    case 'explode': {
      const te = t - Math.max(0.5, Math.min(1.2, dur * 0.3));
      if (te < 0) {
        const k = clamp((te + 0.6) / 0.6);
        a.pivot.scale.setScalar(1 + k * 0.08 * Math.abs(Math.sin(t * 30)));
        a.root.position.x += Math.sin(t * 70) * k * height * 0.01;
        if (h) H.posePanic(h, t);
      } else {
        a.inst.root.visible = false;
      }
      runExplosion(a, ctx.scene, te);
      break;
    }
    case 'launch': {
      const t0 = 0.5;
      const k = Math.max(0, t - t0);
      const acc = 5 * Math.max(1, height / 2);
      a.root.position.y += 0.5 * acc * k * k;
      a.root.position.x += Math.sin(t * 50) * (t < t0 + 0.4 ? 0.01 * height : 0);
      const flame = a.inst.extra?.flame;
      if (flame) { flame.visible = t > t0 * 0.6; flame.scale.set(1, 0.8 + Math.sin(t * 40) * 0.2 + k * 0.4, 1); }
      runSmokeTrail(a, ctx.scene, clamp((t - t0 * 0.6) / 2), new THREE.Vector3(a.spec.x, 0, a.spec.z));
      if (h) H.poseAirborne(h, 1);
      break;
    }
    case 'drop': {
      const H0 = Math.max(6, height * 4);
      const T = Math.sqrt((2 * H0) / GRAV);
      if (t < T) {
        a.root.position.y += H0 - 0.5 * GRAV * t * t;
        if (h) H.poseFlail(h, t, 1);
        a.pivot.rotation.x = t * 0.5;
      } else {
        const k = t - T;
        a.root.position.y += Math.abs(Math.sin(k * 7)) * Math.exp(-k * 4) * height * 0.35;
        const sq = Math.exp(-k * 10);
        a.pivot.scale.set(1 + sq * 0.25, 1 - sq * 0.3, 1 + sq * 0.25);
        if (h) { H.poseJumpCrouch(h, sq); }
      }
      break;
    }
    case 'eat':
      if (h) { H.poseIdle(h, t); H.poseEat(h, t); }
      else { a.pivot.scale.set(1 + Math.abs(Math.sin(t * 6)) * 0.08, 1 - Math.abs(Math.sin(t * 6)) * 0.08, 1); }
      break;
    case 'wave':
      if (h) { H.poseIdle(h, t); H.poseWave(h, t); }
      else a.pivot.rotation.z = Math.sin(t * 6) * 0.15;
      break;
    case 'panic':
      if (h) H.posePanic(h, t);
      else { a.root.position.y += Math.abs(Math.sin(t * 12)) * height * 0.08; a.pivot.rotation.z = Math.sin(t * 25) * 0.08; }
      break;
    case 'dance':
      if (h) H.poseDance(h, t);
      else { a.root.position.y += Math.abs(Math.sin(t * 7)) * height * 0.1; a.root.rotation.y += Math.sin(t * 3.5) * 0.6; }
      break;
    default:
      if (h) H.poseIdle(h, t);
  }
}

function idleExtras(a, t) {
  const name = a.spec.model.replace('builtin:', '');
  const root = a.inst.root;
  if (name === 'heart') { const b = Math.pow(Math.max(0, Math.sin(t * Math.PI * 2 * 1.2)), 8); a.pivot.scale.setScalar(1 + b * 0.08); }
  else if (name === 'coin') a.pivot.rotation.y = t * 1.5;
  else if (name === 'planet') a.pivot.rotation.y = t * 0.15;
  else if (name === 'bomb') { const sp = root.getObjectByName('spark'); if (sp) sp.scale.setScalar(0.7 + Math.abs(Math.sin(t * 31)) * 0.8); }
  else if (name === 'fish') { const tail = root.getObjectByName('tail'); if (tail) tail.rotation.y = Math.PI / 2 + Math.sin(t * 8) * 0.4; a.pivot.position.y = Math.sin(t * 1.5) * 0.02; }
  else if (name === 'ball' || name === 'gum') a.pivot.rotation.y = t * 0.3;
}
