// Settings (backdrops): ground, sky, fog, lights, scenery and time-driven particles.
// buildEnvironment(setting, time) -> { group, update(t), floating, groundY }
import * as THREE from 'three';
import { mat, canvasTexture, speckle, bumpify, rng, shadow } from './util.js';
import { makeProp } from './props.js';

const SKIES = {
  day: { top: '#3d7fd9', bottom: '#cfe6ff', sun: '#fff4e0', sunI: 2.6, hemiSky: '#bcd8ff', hemiGround: '#6b5a45', hemiI: 0.9, sunPos: [8, 14, 10], fog: '#cfe0f2' },
  sunset: { top: '#2b2d6e', bottom: '#ff9a5a', sun: '#ffb070', sunI: 2.2, hemiSky: '#ffb999', hemiGround: '#3a2a35', hemiI: 0.7, sunPos: [-12, 4, -6], fog: '#e8a07a' },
  night: { top: '#03050d', bottom: '#16223e', sun: '#9fb6ff', sunI: 0.55, hemiSky: '#3a4a7a', hemiGround: '#0b0b12', hemiI: 0.35, sunPos: [-6, 12, 4], fog: '#0d1424' },
};

function skyDome(top, bottom, radius = 400) {
  const m = new THREE.ShaderMaterial({
    side: THREE.BackSide,
    depthWrite: false,
    fog: false,
    uniforms: { top: { value: new THREE.Color(top) }, bottom: { value: new THREE.Color(bottom) } },
    vertexShader: 'varying vec3 vP; void main(){ vP = normalize(position); gl_Position = projectionMatrix * modelViewMatrix * vec4(position,1.0); }',
    fragmentShader: 'uniform vec3 top; uniform vec3 bottom; varying vec3 vP; void main(){ float h = clamp(vP.y*1.4+0.15,0.0,1.0); gl_FragColor = vec4(mix(bottom, top, pow(h,0.8)),1.0); }',
  });
  const s = new THREE.Mesh(new THREE.SphereGeometry(radius, 32, 16), m);
  s.renderOrder = -10;
  s.frustumCulled = false;
  return s;
}

function lights(group, sky, { shadowSize = 14, sunScale = 1 } = {}) {
  const hemi = new THREE.HemisphereLight(sky.hemiSky, sky.hemiGround, sky.hemiI);
  group.add(hemi);
  const sun = new THREE.DirectionalLight(sky.sun, sky.sunI * sunScale);
  sun.position.set(...sky.sunPos);
  sun.castShadow = true;
  sun.shadow.mapSize.set(2048, 2048);
  const c = sun.shadow.camera;
  c.left = -shadowSize; c.right = shadowSize; c.top = shadowSize; c.bottom = -shadowSize; c.near = 0.5; c.far = 80;
  sun.shadow.bias = -0.0004;
  sun.shadow.normalBias = 0.02;
  group.add(sun, sun.target);
  return { hemi, sun };
}

function ground(texture, size = 200, color = '#ffffff', roughness = 0.95) {
  const m = new THREE.MeshStandardMaterial({ map: texture, color, roughness });
  const g = new THREE.Mesh(new THREE.PlaneGeometry(size, size), m);
  g.rotation.x = -Math.PI / 2;
  g.receiveShadow = true;
  return g;
}

// Points that drift through a box over time (snow, embers, bubbles, dust, stars).
function particles({ count, box, color, size, velocity, seed = 1, opacity = 1, additive = false, wobble = 0 }) {
  const r = rng(seed);
  const base = new Float32Array(count * 3);
  for (let i = 0; i < count; i++) {
    base[i * 3] = box[0] + r() * (box[3] - box[0]);
    base[i * 3 + 1] = box[1] + r() * (box[4] - box[1]);
    base[i * 3 + 2] = box[2] + r() * (box[5] - box[2]);
  }
  const pos = new Float32Array(base);
  const geo = new THREE.BufferGeometry();
  geo.setAttribute('position', new THREE.BufferAttribute(pos, 3));
  const dot = canvasTexture('dot', 64, 64, (c, w, h) => {
    const g = c.createRadialGradient(w / 2, h / 2, 0, w / 2, h / 2, w / 2);
    g.addColorStop(0, 'rgba(255,255,255,1)'); g.addColorStop(0.4, 'rgba(255,255,255,0.6)'); g.addColorStop(1, 'rgba(255,255,255,0)');
    c.fillStyle = g; c.fillRect(0, 0, w, h);
  });
  const m = new THREE.PointsMaterial({ color, size, map: dot, transparent: true, opacity, depthWrite: false, blending: additive ? THREE.AdditiveBlending : THREE.NormalBlending, sizeAttenuation: true });
  const pts = new THREE.Points(geo, m);
  pts.frustumCulled = false;
  const span = [box[3] - box[0], box[4] - box[1], box[5] - box[2]];
  const wrap = (v, lo, s) => lo + ((((v - lo) % s) + s) % s);
  pts.userData.update = (t) => {
    for (let i = 0; i < count; i++) {
      const ph = i * 1.7;
      pos[i * 3] = wrap(base[i * 3] + velocity[0] * t + Math.sin(t * 0.8 + ph) * wobble, box[0], span[0]);
      pos[i * 3 + 1] = wrap(base[i * 3 + 1] + velocity[1] * t, box[1], span[1]);
      pos[i * 3 + 2] = wrap(base[i * 3 + 2] + velocity[2] * t + Math.cos(t * 0.6 + ph) * wobble, box[2], span[2]);
    }
    geo.attributes.position.needsUpdate = true;
  };
  return pts;
}

function scatter(group, n, seed, minR, maxR, make) {
  const r = rng(seed);
  for (let i = 0; i < n; i++) {
    let a = r() * Math.PI * 2;
    const d = minR + r() * (maxR - minR);
    // keep the area in front of the action (where cameras usually stand) clear
    const deg = ((a * 180) / Math.PI) % 360;
    if (d < 28 && deg > 25 && deg < 155) a += Math.PI;
    const o = make(r, i);
    o.position.x = Math.cos(a) * d;
    o.position.z = Math.sin(a) * d;
    o.rotation.y = r() * Math.PI * 2;
    group.add(o);
  }
}

function instancedProp(name, scale = 1) {
  const p = makeProp(name).root;
  p.scale.setScalar(scale);
  return p;
}

const TEX = {
  asphalt: () => canvasTexture('asphalt', 512, 512, (c, w, h) => speckle(c, w, h, '#3a3c40', 0.22, 40000, 2, 2), { repeat: [1, 30] }),
  sidewalk: () => canvasTexture('sidewalk', 256, 256, (c, w, h) => {
    speckle(c, w, h, '#a9a49c', 0.12, 6000, 2, 3);
    c.strokeStyle = 'rgba(0,0,0,0.25)'; c.lineWidth = 3;
    for (let i = 0; i <= 4; i++) { c.beginPath(); c.moveTo(0, (i * h) / 4); c.lineTo(w, (i * h) / 4); c.stroke(); c.beginPath(); c.moveTo((i * w) / 4, 0); c.lineTo((i * w) / 4, h); c.stroke(); }
  }, { repeat: [2, 60] }),
  grass: () => canvasTexture('grass', 512, 512, (c, w, h) => {
    speckle(c, w, h, '#4f8a3a', 0.25, 60000, 2, 5);
    const r = rng(8);
    for (let i = 0; i < 80; i++) { c.fillStyle = `rgba(${90 + r() * 40},${130 + r() * 40},50,0.18)`; c.beginPath(); c.arc(r() * w, r() * h, 10 + r() * 40, 0, 7); c.fill(); }
  }, { repeat: [40, 40] }),
  sand: () => canvasTexture('sand', 512, 512, (c, w, h) => speckle(c, w, h, '#d9b77e', 0.16, 50000, 1.5, 6), { repeat: [40, 40] }),
  wood: () => canvasTexture('woodfloor', 512, 512, (c, w, h) => {
    const r = rng(4);
    for (let i = 0; i < 8; i++) {
      c.fillStyle = `hsl(28, ${40 + r() * 10}%, ${36 + r() * 10}%)`;
      c.fillRect(0, (i * h) / 8, w, h / 8);
      c.fillStyle = 'rgba(0,0,0,0.3)'; c.fillRect(0, (i * h) / 8, w, 2);
      c.fillRect(r() * w, (i * h) / 8, 2, h / 8);
      for (let k = 0; k < 40; k++) { c.fillStyle = `rgba(0,0,0,${r() * 0.08})`; c.fillRect(r() * w, (i * h) / 8 + r() * (h / 8), 40 + r() * 120, 1); }
    }
  }, { repeat: [3, 3] }),
  tiles: () => canvasTexture('tiles', 256, 256, (c, w, h) => {
    c.fillStyle = '#f2f4f7'; c.fillRect(0, 0, w, h);
    c.strokeStyle = '#c9ced6'; c.lineWidth = 3;
    for (let i = 0; i <= 4; i++) { c.beginPath(); c.moveTo(0, (i * h) / 4); c.lineTo(w, (i * h) / 4); c.stroke(); c.beginPath(); c.moveTo((i * w) / 4, 0); c.lineTo((i * w) / 4, h); c.stroke(); }
  }, { repeat: [12, 12] }),
  rock: () => canvasTexture('volrock', 512, 512, (c, w, h) => {
    speckle(c, w, h, '#2b2522', 0.3, 50000, 3, 7);
    const r = rng(9);
    c.strokeStyle = 'rgba(255,110,20,0.55)'; c.lineWidth = 2;
    for (let i = 0; i < 30; i++) { c.beginPath(); let x = r() * w, y = r() * h; c.moveTo(x, y); for (let k = 0; k < 6; k++) { x += (r() - 0.5) * 60; y += (r() - 0.5) * 60; c.lineTo(x, y); } c.stroke(); }
  }, { repeat: [20, 20] }),
  snow: () => canvasTexture('snow', 512, 512, (c, w, h) => speckle(c, w, h, '#eef3fa', 0.08, 30000, 2, 10), { repeat: [30, 30] }),
  seabed: () => canvasTexture('seabed', 512, 512, (c, w, h) => speckle(c, w, h, '#b9a77a', 0.2, 40000, 2, 11), { repeat: [30, 30] }),
  flesh: () => canvasTexture('flesh', 512, 512, (c, w, h) => {
    speckle(c, w, h, '#b33a3f', 0.18, 30000, 3, 12);
    const r = rng(13);
    c.strokeStyle = 'rgba(90,10,30,0.6)';
    for (let i = 0; i < 40; i++) { c.lineWidth = 1 + r() * 4; c.beginPath(); let x = r() * w, y = r() * h; c.moveTo(x, y); for (let k = 0; k < 8; k++) { x += (r() - 0.5) * 50; y += r() * 40; c.lineTo(x, y); } c.stroke(); }
    for (let i = 0; i < 200; i++) { c.fillStyle = `rgba(255,170,170,${r() * 0.2})`; c.beginPath(); c.arc(r() * w, r() * h, 2 + r() * 8, 0, 7); c.fill(); }
  }, { repeat: [4, 2] }),
};

const SETTINGS = {
  studio(g, time) {
    const back = time === 'day' ? ['#2c3340', '#0b0d12'] : time === 'sunset' ? ['#4a2a3a', '#120a10'] : ['#0e1220', '#020306'];
    g.add(skyDome(back[1], back[0]));
    const floor = new THREE.Mesh(new THREE.CircleGeometry(40, 64), new THREE.MeshStandardMaterial({ color: '#2a2f38', roughness: 0.45, metalness: 0.1 }));
    floor.rotation.x = -Math.PI / 2;
    floor.receiveShadow = true;
    g.add(floor);
    const hemi = new THREE.HemisphereLight('#aab8d0', '#1a1a1a', 0.6);
    const key = new THREE.SpotLight('#fff1dc', 120, 30, 0.6, 0.5, 1.6);
    key.position.set(4, 8, 6);
    key.castShadow = true;
    key.shadow.mapSize.set(2048, 2048);
    const rim = new THREE.DirectionalLight('#8fb4ff', 2.0);
    rim.position.set(-5, 4, -6);
    g.add(hemi, key, key.target, rim, rim.target);
    return { fog: new THREE.Fog(back[1], 18, 60) };
  },

  street(g, time) {
    const sky = SKIES[time];
    g.add(skyDome(sky.top, sky.bottom));
    lights(g, sky);
    const road = ground(TEX.asphalt(), 1);
    road.scale.set(8, 300, 1);
    g.add(road);
    const lines = new THREE.Mesh(new THREE.PlaneGeometry(0.15, 300), new THREE.MeshStandardMaterial({ color: '#f2d24b', roughness: 0.6 }));
    lines.rotation.x = -Math.PI / 2; lines.position.set(0, 0.005, 0);
    g.add(lines);
    for (const s of [-1, 1]) {
      const walk = new THREE.Mesh(new THREE.BoxGeometry(5, 0.15, 300), new THREE.MeshStandardMaterial({ map: TEX.sidewalk(), roughness: 0.9 }));
      walk.position.set(s * 6.5, 0.075, 0);
      walk.receiveShadow = true;
      g.add(walk);
      const r = rng(s + 5);
      for (let z = -120; z < 60; z += 10 + r() * 3) {
        const b = makeProp('building');
        const h = 0.6 + r() * 1.4;
        b.root.scale.set(1, h, 1);
        b.root.position.set(s * (13 + r() * 2), 0, z);
        if (time === 'night') b.nightGlow?.forEach((m) => (m.emissiveIntensity = 0.9));
        const tint = new THREE.Color().setHSL(r() * 0.1 + 0.05, 0.15, 0.45 + r() * 0.3);
        b.tintMaterials[0].color = tint;
        g.add(b.root);
      }
      for (let z = -60; z < 40; z += 14) {
        const pole = new THREE.Group();
        const p = new THREE.Mesh(new THREE.CylinderGeometry(0.06, 0.08, 5, 8), mat('#3c4148', { metalness: 0.6, roughness: 0.4 }));
        p.position.y = 2.5;
        const arm = new THREE.Mesh(new THREE.BoxGeometry(1.2, 0.08, 0.08), p.material);
        arm.position.set(-s * 0.55, 4.95, 0);
        const lamp = new THREE.Mesh(new THREE.BoxGeometry(0.4, 0.1, 0.25), new THREE.MeshStandardMaterial({ color: '#fff', emissive: '#ffd9a0', emissiveIntensity: time === 'night' ? 3 : 0.2 }));
        lamp.position.set(-s * 1.05, 4.88, 0);
        pole.add(p, arm, lamp);
        pole.position.set(s * 4.4, 0, z);
        g.add(shadow(pole));
      }
    }
    if (time === 'night') {
      const l1 = new THREE.PointLight('#ffd9a0', 30, 18, 1.6); l1.position.set(3.3, 4.8, 2); g.add(l1);
      const l2 = new THREE.PointLight('#ffd9a0', 30, 18, 1.6); l2.position.set(-3.3, 4.8, -12); g.add(l2);
    }
    return { fog: new THREE.Fog(sky.fog, 30, 160) };
  },

  room(g, time) {
    const sky = SKIES[time];
    g.add(skyDome(sky.top, sky.bottom));
    const floor = ground(TEX.wood(), 12);
    g.add(floor);
    const wallM = new THREE.MeshStandardMaterial({ color: time === 'night' ? '#9aa3b5' : '#e9e3d8', roughness: 0.95 });
    const back = new THREE.Mesh(new THREE.PlaneGeometry(12, 6), wallM); back.position.set(0, 3, -5); back.receiveShadow = true;
    const left = new THREE.Mesh(new THREE.PlaneGeometry(12, 6), wallM); left.rotation.y = Math.PI / 2; left.position.set(-6, 3, 0); left.receiveShadow = true;
    const right = new THREE.Mesh(new THREE.PlaneGeometry(12, 6), wallM); right.rotation.y = -Math.PI / 2; right.position.set(6, 3, 0); right.receiveShadow = true;
    g.add(back, left, right);
    // window with light through it
    const win = new THREE.Mesh(new THREE.PlaneGeometry(2.4, 1.6), new THREE.MeshBasicMaterial({ color: time === 'night' ? '#1b2850' : time === 'sunset' ? '#ffb27a' : '#cfe8ff' }));
    win.position.set(-1.8, 2.3, -4.98);
    const frameM = mat('#f6f6f6');
    const f1 = new THREE.Mesh(new THREE.BoxGeometry(2.5, 0.08, 0.06), frameM); f1.position.set(-1.8, 2.3, -4.95);
    const f2 = new THREE.Mesh(new THREE.BoxGeometry(0.08, 1.7, 0.06), frameM); f2.position.set(-1.8, 2.3, -4.95);
    g.add(win, f1, f2);
    const bed = makeProp('bed'); bed.root.position.set(3.6, 0, -3.2); bed.root.rotation.y = -Math.PI / 2; g.add(bed.root);
    const shelf = new THREE.Mesh(new THREE.BoxGeometry(1.6, 2, 0.4), mat('#8a6644')); shelf.position.set(-4.6, 1, -4.7); g.add(shadow(shelf));
    const rug = new THREE.Mesh(new THREE.CircleGeometry(1.8, 48), mat('#b0423f', { roughness: 1 })); rug.rotation.x = -Math.PI / 2; rug.position.y = 0.01; rug.receiveShadow = true; g.add(rug);
    const plant = new THREE.Group();
    const pot = new THREE.Mesh(new THREE.CylinderGeometry(0.2, 0.15, 0.35, 16), mat('#c96f42')); pot.position.y = 0.17;
    const leaves = new THREE.Mesh(bumpify(new THREE.IcosahedronGeometry(0.35, 2), 0.08, 5, 2), mat('#3f8a3a')); leaves.position.y = 0.65;
    plant.add(pot, leaves); plant.position.set(-5.2, 0, -1); g.add(shadow(plant));
    const hemi = new THREE.HemisphereLight(time === 'night' ? '#6b7aa8' : '#fff6e8', '#5a4636', time === 'night' ? 0.5 : 1.0);
    g.add(hemi);
    const sun = new THREE.DirectionalLight(sky.sun, time === 'night' ? 0.4 : 2.0);
    sun.position.set(-4, 6, -10); sun.castShadow = true; sun.shadow.mapSize.set(2048, 2048);
    Object.assign(sun.shadow.camera, { left: -8, right: 8, top: 8, bottom: -8, near: 0.5, far: 40 });
    sun.shadow.bias = -0.0004;
    g.add(sun, sun.target);
    const lamp = new THREE.PointLight(time === 'night' ? '#ffc98a' : '#fff1de', time === 'night' ? 25 : 10, 14, 1.5);
    lamp.position.set(1.5, 4.5, 2.5);
    g.add(lamp);
    const ceiling = new THREE.Mesh(new THREE.PlaneGeometry(12, 12), wallM); ceiling.rotation.x = Math.PI / 2; ceiling.position.y = 6; g.add(ceiling);
    return { fog: null };
  },

  park(g, time) {
    const sky = SKIES[time];
    g.add(skyDome(sky.top, sky.bottom));
    lights(g, sky);
    g.add(ground(TEX.grass(), 300));
    const path = new THREE.Mesh(new THREE.PlaneGeometry(2.2, 300), new THREE.MeshStandardMaterial({ map: TEX.sand(), color: '#c9b392', roughness: 1 }));
    path.rotation.x = -Math.PI / 2; path.position.set(0, 0.004, 0); path.receiveShadow = true;
    g.add(path);
    scatter(g, 40, 21, 8, 60, (r) => { const t = instancedProp('tree', 0.7 + r() * 0.8); t.traverse((o) => { if (o.isMesh && o.material.color && o.material.color.g > 0.4) { o.material = o.material.clone(); o.material.color.offsetHSL((r() - 0.5) * 0.06, 0, (r() - 0.5) * 0.1); } }); return t; });
    scatter(g, 30, 22, 4, 30, (r) => { const b = new THREE.Mesh(bumpify(new THREE.IcosahedronGeometry(0.5 + r() * 0.4, 2), 0.08, 4, r() * 9), mat('#3d7a33')); b.position.y = 0.3; b.castShadow = true; const w = new THREE.Group(); w.add(b); return w; });
    for (let i = 0; i < 5; i++) {
      const hill = new THREE.Mesh(new THREE.SphereGeometry(40, 24, 12), mat('#5d8f4a', { roughness: 1 }));
      hill.scale.set(1.5, 0.35, 1); hill.position.set(-120 + i * 60, -6, -140 - (i % 2) * 30);
      g.add(hill);
    }
    return { fog: new THREE.Fog(sky.fog, 40, 220) };
  },

  desert(g, time) {
    const sky = { ...SKIES[time], ...(time === 'day' ? { bottom: '#f6dcae', top: '#4a8fdc', fog: '#f0d9b5', sunI: 3.2 } : {}) };
    g.add(skyDome(sky.top, sky.bottom));
    lights(g, sky);
    const geo = new THREE.PlaneGeometry(400, 400, 160, 160);
    const p = geo.attributes.position;
    for (let i = 0; i < p.count; i++) {
      const x = p.getX(i), y = p.getY(i);
      const d = Math.hypot(x, y);
      const h = (Math.sin(x * 0.05) * Math.cos(y * 0.04) * 3 + Math.sin(x * 0.11 + y * 0.07) * 1.2) * Math.min(1, Math.max(0, (d - 10) / 30));
      p.setZ(i, h);
    }
    geo.computeVertexNormals();
    const sand = new THREE.Mesh(geo, new THREE.MeshStandardMaterial({ map: TEX.sand(), roughness: 1 }));
    sand.rotation.x = -Math.PI / 2; sand.receiveShadow = true;
    g.add(sand);
    scatter(g, 14, 31, 7, 40, (r) => {
      const c = new THREE.Group();
      const m = mat('#3e7d45', { roughness: 0.8 });
      const h = 1.5 + r() * 2;
      const trunk = new THREE.Mesh(new THREE.CapsuleGeometry(0.22, h, 4, 12), m); trunk.position.y = h / 2;
      c.add(trunk);
      for (const s of [-1, 1]) {
        const arm = new THREE.Mesh(new THREE.CapsuleGeometry(0.14, 0.7, 4, 10), m);
        arm.position.set(s * 0.42, h * 0.55 + r() * 0.3, 0);
        const elbow = new THREE.Mesh(new THREE.CapsuleGeometry(0.14, 0.3, 4, 10), m);
        elbow.rotation.z = Math.PI / 2; elbow.position.set(s * 0.25, h * 0.4, 0);
        c.add(arm, elbow);
      }
      return shadow(c);
    });
    const heat = particles({ count: 200, box: [-20, 0.2, -30, 20, 4, 10], color: '#fff1d0', size: 0.06, velocity: [0.6, 0.1, 0], seed: 2, opacity: 0.35, wobble: 0.3 });
    g.add(heat);
    return { fog: new THREE.Fog(sky.fog, 40, 250), updates: [heat] };
  },

  beach(g, time) {
    const sky = SKIES[time];
    g.add(skyDome(sky.top, sky.bottom));
    lights(g, sky);
    const sand = ground(TEX.sand(), 300);
    g.add(sand);
    const waterM = new THREE.MeshPhysicalMaterial({ color: '#2a7fb8', roughness: 0.08, metalness: 0.1, transmission: 0, transparent: true, opacity: 0.92, clearcoat: 1 });
    const wgeo = new THREE.PlaneGeometry(400, 200, 100, 50);
    const water = new THREE.Mesh(wgeo, waterM);
    water.rotation.x = -Math.PI / 2; water.position.set(0, 0.05, -108);
    g.add(water);
    const wp = wgeo.attributes.position;
    const base = Float32Array.from(wp.array);
    water.userData.update = (t) => {
      for (let i = 0; i < wp.count; i++) {
        const x = base[i * 3], y = base[i * 3 + 1];
        wp.setZ(i, Math.sin(x * 0.15 + t * 1.2) * 0.12 + Math.sin(y * 0.3 + t * 1.7) * 0.1);
      }
      wp.needsUpdate = true;
      wgeo.computeVertexNormals();
    };
    const foam = new THREE.Mesh(new THREE.PlaneGeometry(400, 1.2), new THREE.MeshStandardMaterial({ color: '#ffffff', transparent: true, opacity: 0.7, roughness: 0.8 }));
    foam.rotation.x = -Math.PI / 2; foam.position.set(0, 0.06, -8);
    foam.userData.update = (t) => { foam.position.z = -8 + Math.sin(t * 0.8) * 0.8; foam.material.opacity = 0.5 + 0.3 * Math.sin(t * 0.8); };
    g.add(foam);
    scatter(g, 6, 41, 8, 25, (r) => {
      const palm = new THREE.Group();
      const trunkM = mat('#8b6a45');
      const pts = [];
      for (let i = 0; i < 8; i++) pts.push(new THREE.Vector3(Math.sin(i * 0.25) * 0.6, i * 0.75, 0));
      palm.add(new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(pts), 20, 0.16, 8), trunkM));
      for (let k = 0; k < 7; k++) {
        const leaf = new THREE.Mesh(new THREE.SphereGeometry(1, 12, 6), mat('#3e8f3a'));
        leaf.scale.set(1.4, 0.06, 0.35);
        leaf.position.set(pts[7].x + Math.cos((k / 7) * Math.PI * 2) * 1.2, pts[7].y - 0.2, Math.sin((k / 7) * Math.PI * 2) * 1.2);
        leaf.rotation.y = -(k / 7) * Math.PI * 2;
        leaf.rotation.z = -0.35;
        palm.add(leaf);
      }
      palm.position.z = 6;
      void r;
      return shadow(palm);
    });
    return { fog: new THREE.Fog(sky.fog, 50, 260), updates: [water, foam] };
  },

  ocean(g, time) {
    const deep = time === 'night' ? '#02101e' : '#04345a';
    const shallow = time === 'night' ? '#06324e' : '#1c8fc0';
    g.add(skyDome(shallow, deep));
    g.add(new THREE.HemisphereLight('#7fd4ff', '#0a2a3a', time === 'night' ? 0.4 : 1.1));
    const sun = new THREE.DirectionalLight('#b8ecff', time === 'night' ? 0.4 : 2.0);
    sun.position.set(2, 20, 4); sun.castShadow = true; sun.shadow.mapSize.set(2048, 2048);
    Object.assign(sun.shadow.camera, { left: -14, right: 14, top: 14, bottom: -14, near: 1, far: 60 });
    g.add(sun, sun.target);
    const bed = new THREE.PlaneGeometry(200, 200, 80, 80);
    const bp = bed.attributes.position;
    for (let i = 0; i < bp.count; i++) bp.setZ(i, Math.sin(bp.getX(i) * 0.2) * Math.cos(bp.getY(i) * 0.17) * 0.5 - 1.2 + Math.min(0, 0));
    bed.computeVertexNormals();
    const seabed = new THREE.Mesh(bed, new THREE.MeshStandardMaterial({ map: TEX.seabed(), roughness: 1 }));
    seabed.rotation.x = -Math.PI / 2; seabed.receiveShadow = true;
    g.add(seabed);
    // caustic-like light shafts
    const rayM = new THREE.MeshBasicMaterial({ color: '#bff3ff', transparent: true, opacity: 0.06, blending: THREE.AdditiveBlending, depthWrite: false, side: THREE.DoubleSide });
    const shafts = new THREE.Group();
    const r = rng(51);
    for (let i = 0; i < 14; i++) {
      const s = new THREE.Mesh(new THREE.ConeGeometry(1.5 + r() * 2, 30, 12, 1, true), rayM);
      s.position.set((r() - 0.5) * 30, 12, -5 - r() * 25);
      s.rotation.z = 0.25;
      shafts.add(s);
    }
    shafts.userData.update = (t) => { shafts.children.forEach((s, i) => { s.material.opacity = 0.05; s.rotation.y = t * 0.05 + i; }); };
    g.add(shafts);
    scatter(g, 18, 52, 5, 30, (rr) => {
      const coral = new THREE.Group();
      const m = mat(['#ff6f61', '#ffb347', '#c86dd7', '#ff8fb1'][Math.floor(rr() * 4)], { roughness: 0.8 });
      for (let k = 0; k < 6; k++) {
        const c = new THREE.Mesh(new THREE.CapsuleGeometry(0.07, 0.4 + rr() * 0.6, 4, 8), m);
        c.position.set((rr() - 0.5) * 0.5, 0.3 - 1.0, (rr() - 0.5) * 0.5);
        c.rotation.set((rr() - 0.5) * 0.8, 0, (rr() - 0.5) * 0.8);
        coral.add(c);
      }
      return shadow(coral);
    });
    const bubbles = particles({ count: 260, box: [-12, -1, -20, 12, 12, 8], color: '#e6fbff', size: 0.07, velocity: [0, 0.6, 0], seed: 3, opacity: 0.6, wobble: 0.15 });
    const dust = particles({ count: 500, box: [-15, -1, -25, 15, 10, 10], color: '#bfe8ff', size: 0.03, velocity: [0.05, 0.02, 0.03], seed: 4, opacity: 0.35, wobble: 0.3 });
    g.add(bubbles, dust);
    return { fog: new THREE.FogExp2(deep, 0.045), floating: true, groundY: -1.2, updates: [shafts, bubbles, dust] };
  },

  space(g) {
    g.add(skyDome('#000004', '#05030f'));
    const stars = particles({ count: 3000, box: [-300, -300, -300, 300, 300, 300], color: '#ffffff', size: 1.2, velocity: [0, 0, 0], seed: 9, opacity: 0.9 });
    // keep stars outside the scene area
    const sp = stars.geometry.attributes.position;
    for (let i = 0; i < sp.count; i++) { const v = new THREE.Vector3().fromBufferAttribute(sp, i).normalize().multiplyScalar(250 + (i % 50)); sp.setXYZ(i, v.x, v.y, v.z); }
    stars.userData.update = null;
    stars.material.fog = false;
    g.add(stars);
    const planet = makeProp('planet');
    planet.root.scale.setScalar(18);
    planet.root.position.set(-40, -40, -90);
    planet.root.traverse((o) => { if (o.isMesh) { o.castShadow = false; o.material = o.material.clone(); o.material.color = new THREE.Color('#9ec5ff'); } });
    g.add(planet.root);
    const atmo = new THREE.Mesh(new THREE.SphereGeometry(28.5, 48, 32), new THREE.MeshBasicMaterial({ color: '#5ab0ff', transparent: true, opacity: 0.12, blending: THREE.AdditiveBlending, side: THREE.BackSide, depthWrite: false }));
    atmo.position.set(-40, -13, -90);
    g.add(atmo);
    g.add(new THREE.AmbientLight('#26304a', 0.6));
    const sun = new THREE.DirectionalLight('#ffffff', 3.2);
    sun.position.set(10, 6, 8); sun.castShadow = true; sun.shadow.mapSize.set(2048, 2048);
    Object.assign(sun.shadow.camera, { left: -12, right: 12, top: 12, bottom: -12, near: 0.5, far: 60 });
    const rim = new THREE.DirectionalLight('#6aa0ff', 1.0); rim.position.set(-8, 2, -10);
    g.add(sun, sun.target, rim);
    return { fog: null, floating: true, updates: [] };
  },

  body(g) {
    g.add(skyDome('#3a0408', '#120002'));
    const path = new THREE.CatmullRomCurve3([
      new THREE.Vector3(0, 1.5, 30), new THREE.Vector3(1, 1.6, 15), new THREE.Vector3(-1, 1.4, 0), new THREE.Vector3(1.5, 1.8, -15), new THREE.Vector3(0, 1.5, -40),
    ]);
    const tube = new THREE.Mesh(new THREE.TubeGeometry(path, 120, 4.2, 40, false), new THREE.MeshStandardMaterial({ map: TEX.flesh(), color: '#ff9a9a', roughness: 0.35, metalness: 0.0, side: THREE.BackSide, emissive: '#3a0005' }));
    const tp = tube.geometry.attributes.position;
    const base = Float32Array.from(tp.array);
    tube.userData.update = (t) => {
      const pulse = 1 + Math.sin(t * 2 * Math.PI * 1.1) * 0.025;
      for (let i = 0; i < tp.count; i++) {
        const x = base[i * 3], y = base[i * 3 + 1], z = base[i * 3 + 2];
        const k = pulse + Math.sin(z * 0.6 + t * 2) * 0.015;
        tp.setXYZ(i, x * k, 1.5 + (y - 1.5) * k, z);
      }
      tp.needsUpdate = true;
    };
    g.add(tube);
    const cellM = new THREE.MeshStandardMaterial({ color: '#d01a2a', roughness: 0.35, emissive: '#300005' });
    const cellG = new THREE.TorusGeometry(0.16, 0.1, 12, 24);
    const cells = new THREE.Group();
    const r = rng(61);
    const data = [];
    for (let i = 0; i < 90; i++) {
      const c = new THREE.Mesh(cellG, cellM);
      c.scale.set(1, 1, 0.6);
      cells.add(c);
      data.push({ x: (r() - 0.5) * 5.5, y: 1.5 + (r() - 0.5) * 5, z: (r() - 0.5) * 60, rx: r() * 6, ry: r() * 6, s: 1.5 + r() * 2 });
    }
    cells.userData.update = (t) => {
      cells.children.forEach((c, i) => {
        const d = data[i];
        const z = ((((d.z + t * d.s) + 30) % 60) + 60) % 60 - 30;
        c.position.set(d.x + Math.sin(t + i) * 0.2, d.y + Math.cos(t * 0.8 + i) * 0.2, z);
        c.rotation.set(d.rx + t * 0.7, d.ry + t * 0.5, 0);
      });
    };
    g.add(cells);
    g.add(new THREE.HemisphereLight('#ff9a9a', '#400008', 1.2));
    const l = new THREE.PointLight('#ffd0c0', 40, 25, 1.5); l.position.set(0, 3, 6); g.add(l);
    const sun = new THREE.DirectionalLight('#ffc4b8', 1.0); sun.position.set(0, 8, 8); sun.castShadow = true; g.add(sun, sun.target);
    return { fog: new THREE.FogExp2('#2a0206', 0.05), floating: true, updates: [tube, cells] };
  },

  volcano(g, time) {
    const sky = time === 'day' ? { top: '#4a3a3a', bottom: '#d9734a' } : { top: '#0a0505', bottom: '#5a1a0a' };
    g.add(skyDome(sky.top, sky.bottom));
    g.add(ground(TEX.rock(), 300, '#ffffff', 0.9));
    const lavaTex = canvasTexture('lava', 256, 256, (c, w, h) => {
      speckle(c, w, h, '#ff5a00', 0.4, 8000, 4, 14);
      const r = rng(5);
      for (let i = 0; i < 40; i++) { c.fillStyle = `rgba(255,${200 + r() * 55},80,${0.3 + r() * 0.4})`; c.beginPath(); c.arc(r() * w, r() * h, 4 + r() * 20, 0, 7); c.fill(); }
    }, { repeat: [3, 3] });
    const lavaM = new THREE.MeshStandardMaterial({ map: lavaTex, emissiveMap: lavaTex, emissive: '#ffffff', emissiveIntensity: 1.6, roughness: 0.6 });
    for (const [x, z, s] of [[-6, -4, 3], [7, -8, 4], [3, 6, 2], [-10, 8, 3.5]]) {
      const pool = new THREE.Mesh(new THREE.CircleGeometry(s, 32), lavaM);
      pool.rotation.x = -Math.PI / 2; pool.position.set(x, 0.02, z);
      g.add(pool);
    }
    lavaTex.userData = lavaTex.userData || {};
    const lavaUpdater = new THREE.Object3D();
    lavaUpdater.userData.update = (t) => { lavaTex.offset.set(t * 0.02, t * 0.013); lavaM.emissiveIntensity = 1.4 + Math.sin(t * 2) * 0.3; };
    g.add(lavaUpdater);
    const cone = new THREE.Mesh(bumpify(new THREE.ConeGeometry(40, 30, 48, 12, true), 1.2, 0.3, 2), new THREE.MeshStandardMaterial({ map: TEX.rock(), roughness: 1 }));
    cone.position.set(10, 14, -90);
    g.add(cone);
    const glow = new THREE.Mesh(new THREE.SphereGeometry(8, 24, 12), new THREE.MeshBasicMaterial({ color: '#ff6a1a', transparent: true, opacity: 0.6, blending: THREE.AdditiveBlending, depthWrite: false }));
    glow.position.set(10, 30, -90);
    g.add(glow);
    scatter(g, 25, 71, 6, 40, (r) => { const rk = instancedProp('rock', 1 + r() * 4); rk.traverse((o) => { if (o.isMesh) { o.material = o.material.clone(); o.material.color.set('#2e2826'); } }); return rk; });
    g.add(new THREE.HemisphereLight('#ff9a6a', '#2a0a00', 0.7));
    const sun = new THREE.DirectionalLight('#ffb080', 1.6); sun.position.set(-6, 10, 6); sun.castShadow = true; sun.shadow.mapSize.set(2048, 2048);
    Object.assign(sun.shadow.camera, { left: -14, right: 14, top: 14, bottom: -14, near: 0.5, far: 60 });
    g.add(sun, sun.target);
    const lavaLight = new THREE.PointLight('#ff5a10', 60, 25, 1.4); lavaLight.position.set(-6, 1.5, -4); g.add(lavaLight);
    const embers = particles({ count: 400, box: [-20, 0, -25, 20, 14, 10], color: '#ffae42', size: 0.09, velocity: [0.3, 1.2, 0], seed: 6, opacity: 0.9, additive: true, wobble: 0.4 });
    g.add(embers);
    return { fog: new THREE.Fog(time === 'day' ? '#a0503a' : '#3a0e05', 20, 140), updates: [embers, lavaUpdater] };
  },

  lab(g) {
    g.add(skyDome('#f4f7fb', '#dfe6ee'));
    g.add(ground(TEX.tiles(), 40));
    const wallM = new THREE.MeshStandardMaterial({ color: '#f7f9fc', roughness: 0.6 });
    const back = new THREE.Mesh(new THREE.PlaneGeometry(40, 10), wallM); back.position.set(0, 5, -8); back.receiveShadow = true; g.add(back);
    const bench = new THREE.Group();
    const top = new THREE.Mesh(new THREE.BoxGeometry(5, 0.1, 1.2), mat('#2b2f36', { roughness: 0.3 })); top.position.y = 0.95;
    const base = new THREE.Mesh(new THREE.BoxGeometry(4.9, 0.9, 1.1), mat('#e8ecf1')); base.position.y = 0.45;
    bench.add(top, base);
    const glassM = new THREE.MeshPhysicalMaterial({ color: '#ffffff', transmission: 0.9, roughness: 0.05, thickness: 0.02, transparent: true, opacity: 0.4 });
    const liquids = ['#3ad17a', '#3a8bd1', '#d13a8b', '#f2c94c'];
    for (let i = 0; i < 4; i++) {
      const flask = new THREE.Mesh(new THREE.LatheGeometry([[0.01, 0], [0.12, 0], [0.12, 0.02], [0.04, 0.2], [0.04, 0.32]].map(([x, y]) => new THREE.Vector2(x, y)), 24), glassM);
      const liq = new THREE.Mesh(new THREE.ConeGeometry(0.11, 0.14, 24), new THREE.MeshStandardMaterial({ color: liquids[i], emissive: liquids[i], emissiveIntensity: 0.4, transparent: true, opacity: 0.85 }));
      liq.position.y = 0.07;
      const f = new THREE.Group(); f.add(flask, liq); f.position.set(-1.5 + i * 0.9, 1.0, 0);
      bench.add(f);
    }
    bench.position.set(0, 0, -6);
    g.add(shadow(bench));
    g.add(new THREE.HemisphereLight('#ffffff', '#b8c2cc', 1.4));
    const key = new THREE.DirectionalLight('#ffffff', 1.6); key.position.set(3, 10, 6); key.castShadow = true; key.shadow.mapSize.set(2048, 2048);
    Object.assign(key.shadow.camera, { left: -10, right: 10, top: 10, bottom: -10, near: 0.5, far: 40 });
    g.add(key, key.target);
    return { fog: new THREE.Fog('#e8edf3', 15, 60) };
  },

  snow(g, time) {
    const sky = { ...SKIES[time], ...(time === 'day' ? { top: '#8fb3d9', bottom: '#eef3f8', fog: '#e4ebf3' } : {}) };
    g.add(skyDome(sky.top, sky.bottom));
    lights(g, sky);
    const geo = new THREE.PlaneGeometry(300, 300, 100, 100);
    const p = geo.attributes.position;
    for (let i = 0; i < p.count; i++) { const x = p.getX(i), y = p.getY(i); const d = Math.hypot(x, y); p.setZ(i, (Math.sin(x * 0.07) * Math.cos(y * 0.05) * 1.5) * Math.min(1, Math.max(0, (d - 8) / 20))); }
    geo.computeVertexNormals();
    const snow = new THREE.Mesh(geo, new THREE.MeshStandardMaterial({ map: TEX.snow(), roughness: 0.9 }));
    snow.rotation.x = -Math.PI / 2; snow.receiveShadow = true;
    g.add(snow);
    scatter(g, 40, 81, 8, 70, (r) => {
      const t = new THREE.Group();
      const trunk = new THREE.Mesh(new THREE.CylinderGeometry(0.12, 0.18, 1, 8), mat('#5a3d2a')); trunk.position.y = 0.5;
      t.add(trunk);
      const green = mat('#24573a', { roughness: 0.9 });
      const white = mat('#f2f6fb', { roughness: 0.9 });
      for (let k = 0; k < 4; k++) {
        const c = new THREE.Mesh(new THREE.ConeGeometry(1.4 - k * 0.3, 1.6, 10), green); c.position.y = 1.4 + k * 0.9; t.add(c);
        const cap = new THREE.Mesh(new THREE.ConeGeometry(0.9 - k * 0.2, 0.6, 10), white); cap.position.y = 1.9 + k * 0.9; t.add(cap);
      }
      t.scale.setScalar(0.8 + r() * 0.9);
      return shadow(t);
    });
    const flakes = particles({ count: 1500, box: [-25, 0, -35, 25, 16, 12], color: '#ffffff', size: 0.08, velocity: [0.3, -1.0, 0], seed: 8, opacity: 0.9, wobble: 0.5 });
    g.add(flakes);
    return { fog: new THREE.Fog(sky.fog, 25, 160), updates: [flakes] };
  },
};

export function buildEnvironment(setting, time = 'day') {
  const group = new THREE.Group();
  const builder = SETTINGS[setting] || SETTINGS.studio;
  const info = builder(group, SKIES[time] ? time : 'day') || {};
  const updates = info.updates || [];
  group.traverse((o) => { if (o.userData.update && !updates.includes(o)) updates.push(o); });
  return {
    group,
    exposure: info.exposure || (time === 'night' ? 0.72 : time === 'sunset' ? 0.95 : 1.05),
    fog: info.fog || null,
    floating: !!info.floating,
    groundY: info.groundY || 0,
    update(t) { for (const u of updates) u.userData.update && u.userData.update(t); },
  };
}

export const SETTING_NAMES = Object.keys(SETTINGS);
