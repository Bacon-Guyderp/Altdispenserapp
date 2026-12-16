// The built-in person: a jointed, stylised human about 1.8 m tall, facing +Z.
// Every joint is a Group so actions can pose it procedurally.
import * as THREE from 'three';
import { mat, rng, DEG } from './util.js';

const SKIN = ['#f1c7a5', '#e0ac85', '#c68863', '#9a6541', '#6f4630'];
const SHIRT = ['#2f6fd6', '#d64545', '#2b9c6a', '#f2b33d', '#7b4bd1', '#eeeeee', '#222831'];
const PANTS = ['#2d3a55', '#3b3b3b', '#5a4632', '#1f2933', '#6d7f99'];
const HAIR = ['#2b1a10', '#4a2e1b', '#141414', '#8a5a2b', '#d8b56a'];

function capsule(r, len, material, seg = 16) {
  const m = new THREE.Mesh(new THREE.CapsuleGeometry(r, len, 6, seg), material);
  m.position.y = -len / 2 - r * 0.3;
  return m;
}

function joint(parent, x, y, z) {
  const g = new THREE.Group();
  g.position.set(x, y, z);
  parent.add(g);
  return g;
}

export function makeHuman(opts = {}) {
  const r = rng(opts.seed || 7);
  const pickc = (arr) => arr[Math.floor(r() * arr.length)];
  const skinM = mat(opts.skin || SKIN[1], { roughness: 0.55, unique: true });
  const shirtM = mat(opts.color || opts.shirt || SHIRT[0], { roughness: 0.8, unique: true });
  const pantsM = mat(opts.pants || PANTS[0], { roughness: 0.85, unique: true });
  const hairM = mat(opts.hair || HAIR[0], { roughness: 0.9, unique: true });
  const shoeM = mat('#f4f4f4', { roughness: 0.5 });
  const soleM = mat('#333333', { roughness: 0.9 });
  const eyeM = mat('#ffffff', { roughness: 0.2 });
  const pupilM = mat('#1b1410', { roughness: 0.1 });
  const mouthM = mat('#5a1e1e', { roughness: 0.6 });
  void pickc;

  const root = new THREE.Group();
  root.name = 'human';
  const rig = {};

  // hips
  rig.hips = joint(root, 0, 0.95, 0);
  const pelvis = new THREE.Mesh(new THREE.CapsuleGeometry(0.15, 0.12, 6, 16), pantsM);
  pelvis.rotation.z = Math.PI / 2;
  pelvis.scale.set(1, 1, 0.8);
  rig.hips.add(pelvis);

  // spine / chest
  rig.spine = joint(rig.hips, 0, 0.08, 0);
  const belly = new THREE.Mesh(new THREE.CapsuleGeometry(0.155, 0.12, 6, 16), shirtM);
  belly.position.y = 0.12;
  belly.scale.set(1.05, 1, 0.78);
  rig.spine.add(belly);
  rig.chest = joint(rig.spine, 0, 0.22, 0);
  const torso = new THREE.Mesh(new THREE.CapsuleGeometry(0.17, 0.16, 6, 18), shirtM);
  torso.position.y = 0.1;
  torso.scale.set(1.12, 1, 0.75);
  rig.chest.add(torso);
  const shoulders = new THREE.Mesh(new THREE.CapsuleGeometry(0.09, 0.3, 6, 12), shirtM);
  shoulders.rotation.z = Math.PI / 2;
  shoulders.position.y = 0.2;
  shoulders.scale.set(1, 1, 0.9);
  rig.chest.add(shoulders);

  // neck + head
  rig.neck = joint(rig.chest, 0, 0.27, 0);
  const neck = new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.058, 0.12, 14), skinM);
  neck.position.y = 0.04;
  rig.neck.add(neck);
  rig.head = joint(rig.neck, 0, 0.1, 0);
  const head = new THREE.Mesh(new THREE.SphereGeometry(0.115, 32, 24), skinM);
  head.scale.set(0.95, 1.12, 1.02);
  head.position.y = 0.11;
  rig.head.add(head);
  const jaw = new THREE.Mesh(new THREE.SphereGeometry(0.08, 24, 16), skinM);
  jaw.scale.set(0.98, 0.85, 1.0);
  jaw.position.set(0, 0.06, 0.012);
  rig.head.add(jaw);
  // hair cap
  const hair = new THREE.Mesh(new THREE.SphereGeometry(0.122, 32, 16, 0, Math.PI * 2, 0, Math.PI * 0.55), hairM);
  hair.scale.set(0.98, 1.12, 1.06);
  hair.position.set(0, 0.125, -0.008);
  hair.rotation.x = -0.25;
  rig.head.add(hair);
  // ears
  for (const s of [-1, 1]) {
    const ear = new THREE.Mesh(new THREE.SphereGeometry(0.025, 12, 10), skinM);
    ear.scale.set(0.6, 1.2, 1);
    ear.position.set(s * 0.108, 0.1, 0);
    rig.head.add(ear);
  }
  // eyes
  rig.eyes = [];
  for (const s of [-1, 1]) {
    const eye = new THREE.Group();
    eye.position.set(s * 0.042, 0.125, 0.095);
    const white = new THREE.Mesh(new THREE.SphereGeometry(0.02, 16, 12), eyeM);
    white.scale.set(1.1, 0.9, 0.6);
    const pupil = new THREE.Mesh(new THREE.SphereGeometry(0.011, 12, 10), pupilM);
    pupil.position.z = 0.012;
    eye.add(white, pupil);
    rig.head.add(eye);
    rig.eyes.push(eye);
    const brow = new THREE.Mesh(new THREE.BoxGeometry(0.04, 0.008, 0.01), hairM);
    brow.position.set(s * 0.042, 0.155, 0.103);
    brow.rotation.z = s * -0.12;
    rig.head.add(brow);
    (rig.brows ||= []).push(brow);
  }
  const nose = new THREE.Mesh(new THREE.SphereGeometry(0.018, 12, 10), skinM);
  nose.scale.set(0.9, 1.2, 1.2);
  nose.position.set(0, 0.09, 0.115);
  rig.head.add(nose);
  rig.mouth = new THREE.Mesh(new THREE.SphereGeometry(0.022, 16, 8), mouthM);
  rig.mouth.scale.set(1.3, 0.25, 0.5);
  rig.mouth.position.set(0, 0.045, 0.1);
  rig.head.add(rig.mouth);

  // arms
  for (const [side, s] of [['L', 1], ['R', -1]]) {
    const shoulder = joint(rig.chest, s * 0.215, 0.2, 0);
    const upper = capsule(0.052, 0.22, shirtM);
    shoulder.add(upper);
    const elbow = joint(shoulder, 0, -0.3, 0);
    elbow.add(capsule(0.042, 0.2, skinM));
    const wrist = joint(elbow, 0, -0.27, 0);
    const hand = new THREE.Mesh(new THREE.SphereGeometry(0.048, 14, 12), skinM);
    hand.scale.set(0.75, 1.2, 0.5);
    hand.position.y = -0.04;
    wrist.add(hand);
    shoulder.rotation.z = s * 0.08;
    rig['shoulder' + side] = shoulder;
    rig['elbow' + side] = elbow;
    rig['wrist' + side] = wrist;
  }

  // legs
  for (const [side, s] of [['L', 1], ['R', -1]]) {
    const hip = joint(rig.hips, s * 0.095, -0.03, 0);
    hip.add(capsule(0.075, 0.33, pantsM));
    const knee = joint(hip, 0, -0.44, 0);
    knee.add(capsule(0.06, 0.32, pantsM));
    const ankle = joint(knee, 0, -0.43, 0);
    const shoe = new THREE.Mesh(new THREE.CapsuleGeometry(0.05, 0.13, 4, 12), shoeM);
    shoe.rotation.x = Math.PI / 2;
    shoe.scale.set(1.05, 1, 0.75);
    shoe.position.set(0, -0.025, 0.045);
    const sole = new THREE.Mesh(new THREE.BoxGeometry(0.1, 0.02, 0.24), soleM);
    sole.position.set(0, -0.055, 0.045);
    ankle.add(shoe, sole);
    rig['hip' + side] = hip;
    rig['knee' + side] = knee;
    rig['ankle' + side] = ankle;
  }

  // organs, only shown in the x-ray effect
  const organs = new THREE.Group();
  organs.name = 'organs';
  const heart = new THREE.Mesh(new THREE.SphereGeometry(0.055, 20, 16), mat('#d0233a', { emissive: '#5a0010', roughness: 0.35 }));
  heart.scale.set(1, 1.2, 0.9);
  heart.position.set(0.03, 0.12, 0.03);
  heart.name = 'heart';
  const lungM = mat('#f08a9a', { emissive: '#40121a', roughness: 0.5 });
  for (const s of [-1, 1]) {
    const lung = new THREE.Mesh(new THREE.SphereGeometry(0.075, 20, 16), lungM);
    lung.scale.set(0.85, 1.5, 0.8);
    lung.position.set(s * 0.085, 0.13, 0);
    organs.userData.lungs = organs.userData.lungs || [];
    organs.userData.lungs.push(lung);
    rig.chest.add(lung);
    lung.userData.organ = true;
  }
  rig.chest.add(heart);
  heart.userData.organ = true;
  organs.userData.heart = heart;
  const stomach = new THREE.Mesh(new THREE.SphereGeometry(0.07, 20, 16), mat('#e9a07a', { emissive: '#3a1a0a', roughness: 0.5 }));
  stomach.scale.set(1.2, 0.85, 0.8);
  stomach.position.set(0.04, 0.1, 0.02);
  stomach.userData.organ = true;
  rig.spine.add(stomach);
  const brain = new THREE.Mesh(new THREE.SphereGeometry(0.085, 24, 18), mat('#f2a7b5', { emissive: '#3a1420', roughness: 0.6 }));
  brain.scale.set(0.95, 0.85, 1.1);
  brain.position.set(0, 0.15, -0.005);
  brain.userData.organ = true;
  rig.head.add(brain);
  const organList = [];
  root.traverse((o) => { if (o.userData.organ) { o.visible = false; organList.push(o); } });

  root.traverse((o) => { if (o.isMesh) { o.castShadow = true; o.receiveShadow = true; } });

  // remember the rest pose so actions can start from it each frame
  const rest = {};
  for (const [k, g] of Object.entries(rig)) if (g && g.isObject3D) rest[k] = { p: g.position.clone(), r: g.rotation.clone(), s: g.scale.clone() };

  return {
    root,
    rig,
    rest,
    organs: organList,
    heart,
    stomachPos: new THREE.Vector3(0.04, 1.14, 0.04),
    tintMaterials: [shirtM],
    height: 1.8,
    isHuman: true,
  };
}

export function resetPose(h) {
  for (const [k, v] of Object.entries(h.rest)) {
    const g = h.rig[k];
    g.position.copy(v.p);
    g.rotation.copy(v.r);
    g.scale.copy(v.s);
  }
}

// --- poses. Facing +Z: negative X rotation swings a limb forward.

export function poseWalk(h, phase, amount = 1, run = false) {
  const R = h.rig;
  const sw = Math.sin(phase);
  const a = (run ? 0.85 : 0.5) * amount;
  R.hipL.rotation.x = -sw * a;
  R.hipR.rotation.x = sw * a;
  R.kneeL.rotation.x = Math.max(0, Math.sin(phase - 1.2)) * (run ? 1.4 : 0.75) * amount + 0.05;
  R.kneeR.rotation.x = Math.max(0, Math.sin(phase + Math.PI - 1.2)) * (run ? 1.4 : 0.75) * amount + 0.05;
  R.shoulderL.rotation.x = sw * a * 0.9;
  R.shoulderR.rotation.x = -sw * a * 0.9;
  R.elbowL.rotation.x = -(run ? 1.4 : 0.35) * amount;
  R.elbowR.rotation.x = -(run ? 1.4 : 0.35) * amount;
  R.hips.position.y = 0.95 - (run ? 0.06 : 0.02) * amount + Math.abs(Math.cos(phase)) * (run ? 0.06 : 0.025) * amount;
  R.spine.rotation.x = (run ? 0.25 : 0.04) * amount;
  R.spine.rotation.y = sw * 0.08 * amount;
  R.head.rotation.y = -sw * 0.04;
}

export function poseIdle(h, t) {
  const R = h.rig;
  const b = Math.sin(t * 1.6);
  R.chest.scale.set(1 + b * 0.012, 1 + b * 0.008, 1 + b * 0.02);
  R.chest.rotation.x = b * 0.01;
  R.head.rotation.y = Math.sin(t * 0.35) * 0.12;
  R.head.rotation.x = Math.sin(t * 0.5) * 0.04;
  R.shoulderL.rotation.z = 0.08 + b * 0.015;
  R.shoulderR.rotation.z = -0.08 - b * 0.015;
  R.elbowL.rotation.x = -0.12;
  R.elbowR.rotation.x = -0.12;
  R.hips.rotation.z = Math.sin(t * 0.4) * 0.015;
}

export function blink(h, t) {
  const c = t % 3.7;
  const s = c < 0.12 ? 0.15 : 1;
  for (const e of h.rig.eyes) e.scale.y = s;
}

export function talk(h, t, amount) {
  const open = amount * (0.5 + 0.5 * Math.abs(Math.sin(t * 13) * Math.sin(t * 7.3)));
  h.rig.mouth.scale.y = 0.25 + open * 0.9;
}

export function poseEat(h, t) {
  const R = h.rig;
  const cycle = (t % 1.6) / 1.6;
  const up = Math.sin(Math.min(1, cycle * 1.6) * Math.PI);
  R.shoulderR.rotation.x = -1.2 * up - 0.1;
  R.shoulderR.rotation.z = -0.25 * up;
  R.elbowR.rotation.x = -2.0 * up - 0.1;
  R.wristR.rotation.x = -0.4 * up;
  R.head.rotation.x = -0.15 * up;
  R.mouth.scale.y = 0.25 + up * 0.8;
}

export function poseWave(h, t) {
  const R = h.rig;
  R.shoulderL.rotation.z = 2.5;
  R.shoulderL.rotation.x = -0.2;
  R.elbowL.rotation.z = 0.5 + Math.sin(t * 9) * 0.45;
  R.head.rotation.z = Math.sin(t * 2) * 0.06;
}

export function posePanic(h, t) {
  const R = h.rig;
  const j = Math.sin(t * 22);
  R.shoulderL.rotation.z = 2.6 + j * 0.2;
  R.shoulderR.rotation.z = -2.6 - j * 0.2;
  R.elbowL.rotation.z = 0.6 + Math.sin(t * 17) * 0.4;
  R.elbowR.rotation.z = -0.6 - Math.sin(t * 19) * 0.4;
  R.head.rotation.y = Math.sin(t * 6) * 0.4;
  R.mouth.scale.y = 1.1;
  for (const e of R.eyes) e.scale.set(1.3, 1.3, 1);
  for (const b of R.brows) b.position.y = 0.168;
  R.hips.position.y = 0.95 + Math.abs(Math.sin(t * 11)) * 0.03;
}

export function poseDance(h, t) {
  const R = h.rig;
  const b = t * 2 * Math.PI * 1.1;
  R.hips.position.y = 0.92 + Math.abs(Math.sin(b)) * 0.05;
  R.hips.rotation.y = Math.sin(b / 2) * 0.35;
  R.shoulderL.rotation.z = 1.2 + Math.sin(b) * 0.9;
  R.shoulderR.rotation.z = -1.2 + Math.sin(b + 1) * 0.9;
  R.elbowL.rotation.x = -1 + Math.sin(b) * 0.5;
  R.elbowR.rotation.x = -1 - Math.sin(b) * 0.5;
  R.kneeL.rotation.x = 0.3 + Math.max(0, Math.sin(b)) * 0.5;
  R.kneeR.rotation.x = 0.3 + Math.max(0, -Math.sin(b)) * 0.5;
  R.hipL.rotation.x = -0.15 - Math.max(0, Math.sin(b)) * 0.35;
  R.hipR.rotation.x = -0.15 - Math.max(0, -Math.sin(b)) * 0.35;
  R.head.rotation.z = Math.sin(b) * 0.15;
}

export function poseJumpCrouch(h, c) {
  const R = h.rig;
  R.hips.position.y = 0.95 - c * 0.25;
  R.hipL.rotation.x = R.hipR.rotation.x = -c * 0.9;
  R.kneeL.rotation.x = R.kneeR.rotation.x = c * 1.6;
  R.ankleL.rotation.x = R.ankleR.rotation.x = -c * 0.7;
  R.spine.rotation.x = c * 0.4;
  R.shoulderL.rotation.x = R.shoulderR.rotation.x = c * 0.8;
}

export function poseAirborne(h, k) {
  const R = h.rig;
  R.shoulderL.rotation.z = 0.3 + k * 2.4;
  R.shoulderR.rotation.z = -0.3 - k * 2.4;
  R.kneeL.rotation.x = R.kneeR.rotation.x = 0.4;
  R.hipL.rotation.x = R.hipR.rotation.x = -0.3;
}

export function poseFlail(h, t, k = 1) {
  const R = h.rig;
  R.shoulderL.rotation.z = (1.5 + Math.sin(t * 14) * 0.8) * k;
  R.shoulderR.rotation.z = -(1.5 + Math.sin(t * 15 + 1) * 0.8) * k;
  R.hipL.rotation.x = Math.sin(t * 12) * 0.5 * k;
  R.hipR.rotation.x = -Math.sin(t * 12) * 0.5 * k;
  R.kneeL.rotation.x = R.kneeR.rotation.x = 0.5 * k;
  R.mouth.scale.y = 0.25 + 0.9 * k;
}

export function poseLying(h, t) {
  const R = h.rig;
  R.shoulderL.rotation.z = 0.15;
  R.shoulderR.rotation.z = -0.15;
  R.head.rotation.y = 0.3;
  const b = Math.sin(t * 1.1);
  R.chest.scale.set(1, 1, 1 + b * 0.03);
  for (const e of R.eyes) e.scale.y = 0.1;
}

export const HUMAN_TINT_DEFAULTS = { SKIN, SHIRT, PANTS, HAIR, DEG };
