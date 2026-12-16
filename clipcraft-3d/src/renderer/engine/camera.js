// Camera shots. Each shot frames the focus actor and moves over the scene.
import * as THREE from 'three';
import { clamp, easeInOut, easeOutExpo, lerp, wobble, DEG } from './util.js';

const tmp = new THREE.Vector3();

// focus: { center: Vector3 (bbox centre), bottom, top, height (nominal), facing (radians), isHuman, pos }
export function computeShot(type, k, secs, focus, cam, opts = {}) {
  const fov = opts.fov || 38;
  const tanHalf = Math.tan((fov * DEG) / 2);
  const aspect = cam.aspect;
  const h = Math.max(0.08, focus.height);
  const human = focus.isHuman;
  // distance so that a span of `frame` metres fills the frame (vertically or horizontally)
  const curH = Math.max(0.05, focus.top - focus.bottom);
  // wide things (cars, lying people) must also fit across the (narrow) frame
  const width = focus.width || curH;
  const distFor = (frame) => {
    const v = frame / 2 / tanHalf;
    const keep = type === 'closeup' || type === 'crash_zoom' ? 0.5 : 1.25;
    const hz = (width * keep) / 2 / (tanHalf * aspect);
    return Math.max(v, Math.min(hz, v * 2.5));
  };
  const yAt = (frac) => focus.bottom + curH * frac;
  let az = focus.facing + 20 * DEG;
  let elev = 0.15;
  let frame = 1.4 * h;
  let ty = yAt(0.55);
  let lateral = 0;
  let camFov = fov;
  let overrideY = null;

  switch (type) {
    case 'closeup':
      frame = human ? 0.42 * h : 1.2 * h;
      ty = human ? yAt(0.88) : yAt(0.5);
      frame *= 1 - 0.1 * k;
      az = focus.facing + 12 * DEG;
      elev = 0.05;
      break;
    case 'medium':
      frame = human ? 0.85 * h : 1.6 * h;
      ty = human ? yAt(0.68) : yAt(0.5);
      az = focus.facing + (18 + 8 * k) * DEG;
      break;
    case 'wide':
      frame = Math.max(3.4 * h, 7);
      ty = yAt(0.45);
      elev = 0.35;
      az = focus.facing + (30 - 6 * k) * DEG;
      break;
    case 'dolly_in': {
      const e = easeInOut(k);
      frame = lerp(2.6 * h, human ? 0.5 * h : 1.1 * h, e);
      ty = lerp(yAt(0.5), human ? yAt(0.86) : yAt(0.5), e);
      elev = lerp(0.25, 0.05, e);
      az = focus.facing + lerp(25, 10, e) * DEG;
      break;
    }
    case 'dolly_out': {
      const e = easeInOut(k);
      frame = lerp(human ? 0.55 * h : 1.1 * h, Math.max(3.6 * h, 6), e);
      ty = lerp(human ? yAt(0.85) : yAt(0.5), yAt(0.45), e);
      elev = lerp(0.05, 0.45, e);
      break;
    }
    case 'orbit':
      frame = 1.5 * h;
      ty = yAt(0.55);
      az = focus.facing + lerp(-70, 70, easeInOut(k)) * DEG;
      elev = 0.25;
      break;
    case 'low_angle':
      frame = 1.5 * h;
      ty = yAt(0.65);
      overrideY = Math.max(0.12, focus.bottom + 0.08);
      az = focus.facing + 28 * DEG;
      camFov = fov + 12;
      break;
    case 'top_down':
      frame = Math.max(2.4 * h, 1.2);
      ty = yAt(0.3);
      elev = 6;
      az = focus.facing + 5 * DEG + k * 25 * DEG;
      break;
    case 'tracking':
      frame = 1.6 * h;
      ty = yAt(0.55);
      az = focus.facing + 90 * DEG;
      elev = 0.12;
      break;
    case 'pan':
      frame = 1.8 * h;
      ty = yAt(0.55);
      az = focus.facing + 35 * DEG;
      lateral = lerp(-0.45, 0.45, easeInOut(k));
      break;
    case 'crash_zoom': {
      const z = easeOutExpo(clamp(secs / 0.35));
      frame = lerp(2.8 * h, human ? 0.45 * h : 1.0 * h, z) * (1 - 0.06 * k);
      ty = lerp(yAt(0.5), human ? yAt(0.87) : yAt(0.5), z);
      elev = 0.08;
      az = focus.facing + 14 * DEG;
      break;
    }
    default:
      break;
  }

  const d = distFor(frame);
  const target = new THREE.Vector3(focus.center.x, ty, focus.center.z);
  const pos = new THREE.Vector3(Math.sin(az) * d, 0, Math.cos(az) * d).add(target);
  pos.y = overrideY !== null ? overrideY : target.y + elev * d;
  if (type === 'top_down') { pos.set(target.x + Math.sin(az) * d * 0.15, target.y + d, target.z + Math.cos(az) * d * 0.15); }
  if (lateral) {
    const side = tmp.set(Math.cos(az), 0, -Math.sin(az)).multiplyScalar(lateral * d);
    pos.add(side);
    target.addScaledVector(side, 0.6);
  }
  // keep the camera above the ground
  if (!opts.floating) pos.y = Math.max(pos.y, 0.08);

  // handheld feel
  const hh = (opts.handheld ?? 1) * Math.min(0.03, d * 0.01);
  pos.x += wobble(secs * 0.9, 1) * hh;
  pos.y += wobble(secs * 0.8, 2) * hh;
  target.x += wobble(secs * 0.7, 3) * hh * 0.5;
  target.y += wobble(secs * 0.75, 4) * hh * 0.5;

  if (opts.shake) {
    const a = opts.shake * Math.min(0.15, d * 0.04);
    pos.x += (Math.sin(secs * 47) + Math.sin(secs * 71)) * a;
    pos.y += (Math.sin(secs * 53) + Math.cos(secs * 67)) * a;
  }
  if (opts.punch) camFov *= 1 - 0.12 * opts.punch;

  cam.position.copy(pos);
  cam.up.set(0, 1, 0);
  cam.lookAt(target);
  if (cam.fov !== camFov) { cam.fov = camFov; cam.updateProjectionMatrix(); }
  // near plane scales with what we are looking at so tiny objects still work
  const near = Math.max(0.005, Math.min(0.1, d * 0.05));
  if (Math.abs(cam.near - near) > 1e-4) { cam.near = near; cam.updateProjectionMatrix(); }
  return { target, distance: pos.distanceTo(target) };
}
