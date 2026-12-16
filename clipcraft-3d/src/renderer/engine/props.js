// Built-in props. Each builder returns { root, tintMaterials, height } with the object
// standing on y=0, centred on x/z, facing +Z, at real-world size in metres.
import * as THREE from 'three';
import { mat, canvasTexture, speckle, bumpify, shadow, rng } from './util.js';

function result(root, tint, height, extra = {}) {
  shadow(root);
  return { root, tintMaterials: tint, height, ...extra };
}

function lathe(points, material, seg = 40) {
  return new THREE.Mesh(new THREE.LatheGeometry(points.map(([x, y]) => new THREE.Vector2(x, y)), seg), material);
}

const builders = {
  cube() {
    const m = mat('#9aa4b2', { unique: true, roughness: 0.5 });
    const geo = new THREE.BoxGeometry(1, 1, 1, 1, 1, 1);
    const mesh = new THREE.Mesh(geo, m);
    mesh.position.y = 0.5;
    const g = new THREE.Group();
    g.add(mesh);
    return result(g, [m], 1);
  },

  ball() {
    const tex = canvasTexture('ball', 512, 256, (c, w, h) => {
      c.fillStyle = '#f5f5f5'; c.fillRect(0, 0, w, h);
      c.fillStyle = '#e8402a';
      for (let i = 0; i < 4; i++) c.fillRect((i * w) / 4, 0, w / 10, h);
      c.fillStyle = '#2a6fe8'; c.fillRect(0, h * 0.45, w, h * 0.1);
    });
    const m = new THREE.MeshStandardMaterial({ map: tex, roughness: 0.35 });
    const mesh = new THREE.Mesh(new THREE.SphereGeometry(0.15, 40, 28), m);
    mesh.position.y = 0.15;
    const g = new THREE.Group(); g.add(mesh);
    return result(g, [m], 0.3);
  },

  crate() {
    const tex = canvasTexture('crate', 256, 256, (c, w, h) => {
      speckle(c, w, h, '#a8763e', 0.18, 3000, 2, 4);
      c.strokeStyle = '#6b4520'; c.lineWidth = 6;
      for (let i = 1; i < 4; i++) { c.beginPath(); c.moveTo(0, (i * h) / 4); c.lineTo(w, (i * h) / 4); c.stroke(); }
      c.lineWidth = 22; c.strokeRect(11, 11, w - 22, h - 22);
      c.beginPath(); c.moveTo(11, 11); c.lineTo(w - 11, h - 11); c.stroke();
    });
    const m = new THREE.MeshStandardMaterial({ map: tex, roughness: 0.85 });
    const mesh = new THREE.Mesh(new THREE.BoxGeometry(0.8, 0.8, 0.8), m);
    mesh.position.y = 0.4;
    const g = new THREE.Group(); g.add(mesh);
    return result(g, [m], 0.8);
  },

  rock() {
    const m = mat('#7d7770', { unique: true, roughness: 0.95, flatShading: true });
    const geo = bumpify(new THREE.IcosahedronGeometry(0.4, 3), 0.09, 4, 3);
    const mesh = new THREE.Mesh(geo, m);
    mesh.scale.set(1.2, 0.85, 1);
    mesh.position.y = 0.33;
    const g = new THREE.Group(); g.add(mesh);
    return result(g, [m], 0.7);
  },

  tree() {
    const g = new THREE.Group();
    const bark = mat('#6b4a2f', { roughness: 0.95 });
    const leaf = mat('#3f8a3a', { unique: true, roughness: 0.85 });
    const trunk = new THREE.Mesh(new THREE.CylinderGeometry(0.14, 0.22, 2.4, 10), bark);
    trunk.position.y = 1.2;
    g.add(trunk);
    const r = rng(5);
    for (let i = 0; i < 5; i++) {
      const b = new THREE.Mesh(bumpify(new THREE.IcosahedronGeometry(0.9 + r() * 0.4, 2), 0.12, 3, i), leaf);
      b.position.set((r() - 0.5) * 1.2, 2.8 + r() * 1.3, (r() - 0.5) * 1.2);
      g.add(b);
    }
    return result(g, [leaf], 5);
  },

  building() {
    const g = new THREE.Group();
    const tex = canvasTexture('facade', 256, 512, (c, w, h) => {
      speckle(c, w, h, '#8b8f99', 0.1, 2000, 2, 9);
      const r = rng(3);
      for (let y = 16; y < h - 16; y += 36) for (let x = 14; x < w - 14; x += 40) {
        c.fillStyle = r() > 0.6 ? '#ffd98a' : '#2a3442';
        c.fillRect(x, y, 26, 24);
      }
    });
    const emiss = canvasTexture('facade-e', 256, 512, (c, w, h) => {
      c.fillStyle = '#000'; c.fillRect(0, 0, w, h);
      const r = rng(3);
      for (let y = 16; y < h - 16; y += 36) for (let x = 14; x < w - 14; x += 40) {
        c.fillStyle = r() > 0.6 ? '#ffcf70' : '#000';
        c.fillRect(x, y, 26, 24);
      }
    });
    const m = new THREE.MeshStandardMaterial({ map: tex, emissiveMap: emiss, emissive: '#ffffff', emissiveIntensity: 0.0, roughness: 0.7 });
    const body = new THREE.Mesh(new THREE.BoxGeometry(8, 14, 8), m);
    body.position.y = 7;
    const roof = new THREE.Mesh(new THREE.BoxGeometry(8.3, 0.4, 8.3), mat('#55585f'));
    roof.position.y = 14.2;
    g.add(body, roof);
    return result(g, [m], 14, { nightGlow: [m] });
  },

  car() {
    const g = new THREE.Group();
    const paint = new THREE.MeshPhysicalMaterial({ color: '#c8102e', roughness: 0.25, metalness: 0.5, clearcoat: 1, clearcoatRoughness: 0.08 });
    const glass = new THREE.MeshPhysicalMaterial({ color: '#1a2633', roughness: 0.05, metalness: 0.2, transparent: true, opacity: 0.85 });
    const shape = new THREE.Shape();
    // side profile, x = length (-2.1..2.1), y = height
    shape.moveTo(-2.1, 0.32);
    shape.lineTo(-2.1, 0.75);
    shape.quadraticCurveTo(-2.05, 0.9, -1.75, 0.92);
    shape.lineTo(-1.0, 0.98);
    shape.quadraticCurveTo(-0.6, 1.42, 0.1, 1.42);
    shape.quadraticCurveTo(0.75, 1.42, 1.1, 1.0);
    shape.lineTo(1.9, 0.9);
    shape.quadraticCurveTo(2.12, 0.85, 2.12, 0.62);
    shape.lineTo(2.1, 0.32);
    shape.lineTo(-2.1, 0.32);
    const body = new THREE.Mesh(new THREE.ExtrudeGeometry(shape, { depth: 1.7, bevelEnabled: true, bevelThickness: 0.08, bevelSize: 0.08, bevelSegments: 4, curveSegments: 16 }), paint);
    body.rotation.y = -Math.PI / 2;
    body.position.x = 0.85;
    g.add(body);
    // windows
    const win = new THREE.Shape();
    win.moveTo(-0.92, 1.0);
    win.quadraticCurveTo(-0.55, 1.36, 0.1, 1.36);
    win.quadraticCurveTo(0.7, 1.36, 1.0, 1.02);
    win.lineTo(-0.92, 1.0);
    const wg = new THREE.Mesh(new THREE.ExtrudeGeometry(win, { depth: 1.76, bevelEnabled: false }), glass);
    wg.rotation.y = -Math.PI / 2;
    wg.position.x = 0.88;
    g.add(wg);
    const tire = mat('#1b1b1b', { roughness: 0.9 });
    const rim = new THREE.MeshStandardMaterial({ color: '#cfd3d8', metalness: 0.9, roughness: 0.25 });
    for (const x of [-0.82, 0.82]) for (const z of [-1.35, 1.35]) {
      const w = new THREE.Group();
      const t = new THREE.Mesh(new THREE.CylinderGeometry(0.34, 0.34, 0.26, 28), tire);
      const r = new THREE.Mesh(new THREE.CylinderGeometry(0.2, 0.2, 0.27, 16), rim);
      t.rotation.z = r.rotation.z = Math.PI / 2;
      w.add(t, r);
      w.position.set(x, 0.34, z);
      w.name = 'wheel';
      g.add(w);
    }
    const lightM = new THREE.MeshStandardMaterial({ color: '#ffffff', emissive: '#fff3c4', emissiveIntensity: 2 });
    const tailM = new THREE.MeshStandardMaterial({ color: '#ff2020', emissive: '#ff0000', emissiveIntensity: 1.5 });
    for (const x of [-0.6, 0.6]) {
      const hl = new THREE.Mesh(new THREE.SphereGeometry(0.11, 12, 8), lightM);
      hl.scale.set(1.4, 0.7, 0.4);
      hl.position.set(x, 0.75, 2.17);
      const tl = new THREE.Mesh(new THREE.BoxGeometry(0.3, 0.1, 0.05), tailM);
      tl.position.set(x, 0.8, -2.16);
      g.add(hl, tl);
    }
    return result(g, [paint], 1.45);
  },

  rocket() {
    const g = new THREE.Group();
    const white = mat('#f2f2f2', { unique: true, roughness: 0.4, metalness: 0.2 });
    const red = mat('#d32f2f', { roughness: 0.4 });
    const body = lathe([[0, 0.5], [0.42, 0.5], [0.45, 1], [0.45, 2.6], [0.38, 3.0], [0, 3.0]], white);
    const nose = lathe([[0.38, 3.0], [0.3, 3.4], [0.12, 3.8], [0, 3.95]], red);
    const nozzle = lathe([[0.2, 0.5], [0.3, 0.25], [0.34, 0.15]], mat('#444', { metalness: 0.8, roughness: 0.3, side: THREE.DoubleSide }));
    g.add(body, nose, nozzle);
    const fin = new THREE.Shape();
    fin.moveTo(0, 0); fin.lineTo(0.5, -0.2); fin.lineTo(0.5, 0.2); fin.lineTo(0, 0.9); fin.lineTo(0, 0);
    for (let i = 0; i < 4; i++) {
      const f = new THREE.Mesh(new THREE.ExtrudeGeometry(fin, { depth: 0.05, bevelEnabled: false }), red);
      f.position.y = 0.55;
      const holder = new THREE.Group();
      f.position.x = 0.4;
      f.position.z = -0.025;
      holder.add(f);
      holder.rotation.y = (i * Math.PI) / 2;
      g.add(holder);
    }
    const winM = new THREE.MeshStandardMaterial({ color: '#7fc8ff', emissive: '#1a4a70', metalness: 0.5, roughness: 0.1 });
    const w = new THREE.Mesh(new THREE.CylinderGeometry(0.14, 0.14, 0.05, 20), winM);
    w.rotation.x = Math.PI / 2;
    w.position.set(0, 2.3, 0.44);
    g.add(w);
    const flame = new THREE.Mesh(new THREE.ConeGeometry(0.28, 1.4, 20, 1, true), new THREE.MeshBasicMaterial({ color: '#ffb347', transparent: true, opacity: 0.85, blending: THREE.AdditiveBlending, depthWrite: false }));
    flame.rotation.x = Math.PI;
    flame.position.y = -0.55;
    flame.name = 'flame';
    flame.visible = false;
    g.add(flame);
    g.traverse((o) => { if (o.isMesh) o.position.y -= 0; });
    // stand the rocket on its fins
    const wrap = new THREE.Group();
    g.position.y = -0.0;
    wrap.add(g);
    const res = result(wrap, [white], 4.0, { flame });
    flame.castShadow = false;
    return res;
  },

  apple() {
    const m = new THREE.MeshPhysicalMaterial({ color: '#c81d25', roughness: 0.3, clearcoat: 0.6 });
    const pts = [];
    for (let i = 0; i <= 24; i++) {
      const a = (i / 24) * Math.PI;
      const r = Math.sin(a) * (0.06 + 0.012 * Math.sin(a * 2));
      const y = 0.06 - Math.cos(a) * 0.058 + (i < 3 ? 0.012 * (3 - i) / 3 : 0) - (i > 21 ? 0.008 * (i - 21) / 3 : 0);
      pts.push([Math.max(0.001, r), y]);
    }
    pts[0][0] = 0; pts[pts.length - 1][0] = 0;
    const body = lathe(pts, m);
    const stem = new THREE.Mesh(new THREE.CylinderGeometry(0.004, 0.005, 0.035, 6), mat('#5b3a1a'));
    stem.position.y = 0.125;
    stem.rotation.z = 0.2;
    const leaf = new THREE.Mesh(new THREE.SphereGeometry(0.02, 10, 6), mat('#3f9a3a'));
    leaf.scale.set(1.4, 0.2, 0.7);
    leaf.position.set(0.018, 0.128, 0);
    leaf.rotation.z = 0.5;
    const g = new THREE.Group(); g.add(body, stem, leaf);
    return result(g, [m], 0.13);
  },

  coin() {
    const gold = new THREE.MeshStandardMaterial({ color: '#f5c542', metalness: 1, roughness: 0.25 });
    const face = canvasTexture('coin', 256, 256, (c, w, h) => {
      c.fillStyle = '#f5c542'; c.fillRect(0, 0, w, h);
      c.fillStyle = '#c99a1c'; c.font = 'bold 150px Arial'; c.textAlign = 'center'; c.textBaseline = 'middle';
      c.fillText('$', w / 2, h / 2 + 6);
      c.strokeStyle = '#d9a82a'; c.lineWidth = 10; c.beginPath(); c.arc(w / 2, h / 2, w / 2 - 18, 0, Math.PI * 2); c.stroke();
    });
    const faceM = new THREE.MeshStandardMaterial({ map: face, metalness: 1, roughness: 0.3 });
    const coin = new THREE.Mesh(new THREE.CylinderGeometry(0.15, 0.15, 0.025, 48), [gold, faceM, faceM]);
    coin.rotation.x = Math.PI / 2;
    coin.position.y = 0.15;
    const g = new THREE.Group(); g.add(coin);
    return result(g, [gold], 0.3);
  },

  bomb() {
    const m = new THREE.MeshPhysicalMaterial({ color: '#1e1e22', roughness: 0.35, metalness: 0.3, clearcoat: 0.5 });
    const ball = new THREE.Mesh(new THREE.SphereGeometry(0.2, 32, 24), m);
    ball.position.y = 0.2;
    const cap = new THREE.Mesh(new THREE.CylinderGeometry(0.06, 0.06, 0.06, 16), mat('#555', { metalness: 0.8, roughness: 0.3 }));
    cap.position.y = 0.41;
    const fuse = new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3([new THREE.Vector3(0, 0.43, 0), new THREE.Vector3(0.03, 0.48, 0), new THREE.Vector3(0.07, 0.5, 0.02)]), 8, 0.008, 6), mat('#c9a66b'));
    const spark = new THREE.Mesh(new THREE.SphereGeometry(0.02, 8, 6), new THREE.MeshBasicMaterial({ color: '#ffdd55' }));
    spark.position.set(0.07, 0.5, 0.02);
    spark.name = 'spark';
    const g = new THREE.Group(); g.add(ball, cap, fuse, spark);
    return result(g, [m], 0.5);
  },

  heart() {
    const m = new THREE.MeshPhysicalMaterial({ color: '#b5162b', roughness: 0.35, clearcoat: 0.7, emissive: '#2a0006' });
    const g = new THREE.Group();
    const main = new THREE.Mesh(bumpify(new THREE.SphereGeometry(0.12, 32, 24), 0.006, 20, 2), m);
    main.scale.set(1, 1.15, 0.9);
    main.position.y = 0.15;
    main.rotation.z = 0.35;
    const lobe = new THREE.Mesh(new THREE.SphereGeometry(0.08, 24, 16), m);
    lobe.position.set(-0.06, 0.23, 0.01);
    const vessel = mat('#c94a5a', { roughness: 0.4 });
    const aorta = new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3([new THREE.Vector3(0.0, 0.24, 0), new THREE.Vector3(0.02, 0.33, 0), new THREE.Vector3(0.08, 0.35, 0), new THREE.Vector3(0.1, 0.28, 0)]), 16, 0.025, 10), vessel);
    const vein = new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3([new THREE.Vector3(-0.05, 0.26, -0.02), new THREE.Vector3(-0.07, 0.34, -0.02)]), 8, 0.02, 8), mat('#5866c9', { roughness: 0.4 }));
    g.add(main, lobe, aorta, vein);
    return result(g, [m], 0.35, { pulse: true });
  },

  stomach() {
    const m = new THREE.MeshPhysicalMaterial({ color: '#e58f7a', roughness: 0.45, clearcoat: 0.4, emissive: '#2a0a05' });
    const g = new THREE.Group();
    const curve = new THREE.CatmullRomCurve3([
      new THREE.Vector3(-0.05, 0.34, 0), new THREE.Vector3(-0.04, 0.25, 0), new THREE.Vector3(0.02, 0.16, 0),
      new THREE.Vector3(0.1, 0.08, 0), new THREE.Vector3(0.18, 0.06, 0), new THREE.Vector3(0.22, 0.12, 0),
    ]);
    g.add(new THREE.Mesh(new THREE.TubeGeometry(curve, 30, 0.025, 12), m));
    const sac = new THREE.Mesh(new THREE.SphereGeometry(0.1, 28, 20), m);
    sac.scale.set(1.25, 0.9, 0.8);
    sac.position.set(0.05, 0.13, 0);
    g.add(sac);
    return result(g, [m], 0.35);
  },

  brain() {
    const m = new THREE.MeshPhysicalMaterial({ color: '#e8a3ad', roughness: 0.5, clearcoat: 0.3, emissive: '#200508' });
    const g = new THREE.Group();
    for (const s of [-1, 1]) {
      const h = new THREE.Mesh(bumpify(new THREE.SphereGeometry(0.1, 48, 32), 0.008, 45, s + 3), m);
      h.scale.set(0.75, 0.85, 1.25);
      h.position.set(s * 0.055, 0.15, 0);
      g.add(h);
    }
    const stem = new THREE.Mesh(new THREE.CylinderGeometry(0.02, 0.03, 0.1, 10), m);
    stem.position.set(0, 0.06, -0.03);
    g.add(stem);
    return result(g, [m], 0.3);
  },

  planet() {
    const tex = canvasTexture('planet', 512, 256, (c, w, h) => {
      const r = rng(12);
      for (let y = 0; y < h; y++) {
        const v = Math.sin(y * 0.09) * 0.5 + Math.sin(y * 0.031 + 2) * 0.5;
        const l = 45 + v * 12 + r() * 4;
        c.fillStyle = `hsl(${25 + v * 10}, 55%, ${l}%)`;
        c.fillRect(0, y, w, 1);
      }
      for (let i = 0; i < 60; i++) { c.fillStyle = `rgba(255,255,255,${r() * 0.15})`; c.beginPath(); c.ellipse(r() * w, r() * h, 20 + r() * 60, 3 + r() * 6, 0, 0, Math.PI * 2); c.fill(); }
    });
    const m = new THREE.MeshStandardMaterial({ map: tex, roughness: 0.9 });
    const p = new THREE.Mesh(new THREE.SphereGeometry(1.5, 64, 40), m);
    p.position.y = 1.5;
    const g = new THREE.Group(); g.add(p);
    return result(g, [m], 3);
  },

  fish() {
    const m = new THREE.MeshPhysicalMaterial({ color: '#6c8aa6', roughness: 0.35, clearcoat: 0.5 });
    const belly = mat('#dfe6ee', { roughness: 0.4 });
    const g = new THREE.Group();
    const body = new THREE.Mesh(new THREE.SphereGeometry(0.12, 32, 20), m);
    body.scale.set(0.7, 1, 2.4);
    body.position.y = 0.2;
    const under = new THREE.Mesh(new THREE.SphereGeometry(0.115, 32, 20), belly);
    under.scale.set(0.68, 0.8, 2.3);
    under.position.y = 0.18;
    const tail = new THREE.Shape();
    tail.moveTo(0, 0); tail.lineTo(-0.12, 0.16); tail.lineTo(-0.05, 0); tail.lineTo(-0.12, -0.16); tail.lineTo(0, 0);
    const t = new THREE.Mesh(new THREE.ExtrudeGeometry(tail, { depth: 0.02, bevelEnabled: false }), m);
    t.rotation.y = Math.PI / 2;
    t.position.set(-0.01, 0.2, -0.27);
    t.name = 'tail';
    const fin = new THREE.Mesh(new THREE.ConeGeometry(0.05, 0.14, 4), m);
    fin.position.set(0, 0.33, -0.02);
    fin.rotation.x = -0.4;
    g.add(body, under, t, fin);
    for (const s of [-1, 1]) {
      const e = new THREE.Mesh(new THREE.SphereGeometry(0.018, 10, 8), mat('#111'));
      e.position.set(s * 0.07, 0.23, 0.17);
      g.add(e);
    }
    return result(g, [m], 0.4);
  },

  phone() {
    const screen = canvasTexture('phone', 128, 256, (c, w, h) => {
      const gr = c.createLinearGradient(0, 0, w, h);
      gr.addColorStop(0, '#5b2bd6'); gr.addColorStop(1, '#ff4f8b');
      c.fillStyle = gr; c.fillRect(0, 0, w, h);
      c.fillStyle = 'rgba(255,255,255,0.85)';
      for (let i = 0; i < 4; i++) for (let j = 0; j < 5; j++) c.fillRect(14 + i * 28, 40 + j * 36, 18, 18);
    });
    const frame = new THREE.MeshPhysicalMaterial({ color: '#1c1c1e', metalness: 0.6, roughness: 0.25, clearcoat: 1 });
    const body = new THREE.Mesh(new THREE.BoxGeometry(0.075, 0.155, 0.008), frame);
    body.position.y = 0.08;
    const sc = new THREE.Mesh(new THREE.PlaneGeometry(0.068, 0.145), new THREE.MeshStandardMaterial({ map: screen, emissiveMap: screen, emissive: '#ffffff', emissiveIntensity: 0.9 }));
    sc.position.set(0, 0.08, 0.0042);
    const g = new THREE.Group(); g.add(body, sc);
    return result(g, [frame], 0.16);
  },

  gum() {
    const m = new THREE.MeshPhysicalMaterial({ color: '#ff7eb6', roughness: 0.45, clearcoat: 0.3, sheen: 0.5 });
    const mesh = new THREE.Mesh(bumpify(new THREE.SphereGeometry(0.025, 32, 20), 0.003, 160, 4), m);
    mesh.scale.set(1.2, 0.85, 1);
    mesh.position.y = 0.022;
    const g = new THREE.Group(); g.add(mesh);
    return result(g, [m], 0.05);
  },

  bed() {
    const g = new THREE.Group();
    const wood = mat('#7a5233', { roughness: 0.7 });
    const sheet = mat('#e9eef5', { unique: true, roughness: 0.9 });
    const blanket = mat('#3d6bb3', { unique: true, roughness: 0.95 });
    const frame = new THREE.Mesh(new THREE.BoxGeometry(1.5, 0.3, 2.1), wood); frame.position.y = 0.2;
    const head = new THREE.Mesh(new THREE.BoxGeometry(1.5, 0.9, 0.08), wood); head.position.set(0, 0.55, -1.05);
    const matt = new THREE.Mesh(new THREE.BoxGeometry(1.42, 0.2, 2.0), sheet); matt.position.y = 0.45;
    const pillow = new THREE.Mesh(new THREE.CapsuleGeometry(0.12, 0.7, 4, 12), sheet); pillow.rotation.z = Math.PI / 2; pillow.position.set(0, 0.6, -0.75); pillow.scale.set(1, 1, 0.6);
    const bl = new THREE.Mesh(new THREE.BoxGeometry(1.46, 0.06, 1.3), blanket); bl.position.set(0, 0.57, 0.35);
    g.add(frame, head, matt, pillow, bl);
    return result(g, [blanket], 0.6);
  },

  bottle() {
    const label = canvasTexture('can', 256, 128, (c, w, h) => {
      c.fillStyle = '#d0202a'; c.fillRect(0, 0, w, h);
      c.fillStyle = '#fff'; c.font = 'italic bold 44px Arial'; c.textAlign = 'center'; c.textBaseline = 'middle';
      c.fillText('FIZZ', w / 2, h / 2);
      c.strokeStyle = '#fff'; c.lineWidth = 4; c.beginPath(); c.moveTo(0, h * 0.8); c.bezierCurveTo(w * 0.3, h * 0.6, w * 0.6, h, w, h * 0.75); c.stroke();
    });
    const m = new THREE.MeshStandardMaterial({ map: label, metalness: 0.6, roughness: 0.3 });
    const alu = new THREE.MeshStandardMaterial({ color: '#d9dde2', metalness: 1, roughness: 0.25 });
    const can = new THREE.Mesh(new THREE.CylinderGeometry(0.033, 0.033, 0.11, 32, 1, true), m);
    can.position.y = 0.067;
    const top = lathe([[0.033, 0.122], [0.026, 0.13], [0.026, 0.132], [0, 0.132]], alu);
    const bot = lathe([[0, 0.002], [0.026, 0.002], [0.033, 0.012]], alu);
    const g = new THREE.Group(); g.add(can, top, bot);
    g.scale.setScalar(2.2);
    const w = new THREE.Group(); w.add(g);
    return result(w, [m], 0.3);
  },
};

export const BUILTIN_NAMES = Object.keys(builders).concat(['human']);

export function makeProp(name) {
  const b = builders[name] || builders.cube;
  return b();
}
