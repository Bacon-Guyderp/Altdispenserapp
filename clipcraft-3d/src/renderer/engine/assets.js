// Turns model references ("builtin:car", "lib:<id>") into ready-to-place actor objects.
// User models are loaded once, then cloned per scene, scaled to a real-world height and
// stood on the ground.
import * as THREE from 'three';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
import { DRACOLoader } from 'three/addons/loaders/DRACOLoader.js';
import { FBXLoader } from 'three/addons/loaders/FBXLoader.js';
import { OBJLoader } from 'three/addons/loaders/OBJLoader.js';
import { MTLLoader } from 'three/addons/loaders/MTLLoader.js';
import { STLLoader } from 'three/addons/loaders/STLLoader.js';
import { PLYLoader } from 'three/addons/loaders/PLYLoader.js';
import { ColladaLoader } from 'three/addons/loaders/ColladaLoader.js';
import { clone as skeletonClone } from 'three/addons/utils/SkeletonUtils.js';
import { makeHuman } from './human.js';
import { makeProp } from './props.js';

let draco = null;
function gltfLoader() {
  const l = new GLTFLoader();
  if (!draco) { draco = new DRACOLoader(); draco.setDecoderPath('/three/examples/jsm/libs/draco/gltf/'); }
  l.setDRACOLoader(draco);
  return l;
}

function plainMaterial(geo) {
  return new THREE.MeshStandardMaterial({ color: '#b8bec8', roughness: 0.55, metalness: 0.05, vertexColors: !!geo.attributes.color });
}

// Loads a library model file. Returns { object, clips }.
export async function loadModelFile(meta) {
  const base = `app://lib/${meta.id}/`;
  const url = base + encodeURIComponent(meta.file);
  const fmt = meta.format;
  if (fmt === 'glb' || fmt === 'gltf') {
    const g = await gltfLoader().loadAsync(url);
    return { object: g.scene, clips: g.animations || [] };
  }
  if (fmt === 'fbx') {
    const l = new FBXLoader();
    l.setResourcePath(base);
    const o = await l.loadAsync(url);
    return { object: o, clips: o.animations || [] };
  }
  if (fmt === 'obj') {
    const l = new OBJLoader();
    try {
      const text = await (await fetch(url)).text();
      const mtl = (text.match(/^mtllib\s+(.+)$/m) || [])[1];
      if (mtl) {
        const ml = new MTLLoader();
        ml.setResourcePath(base);
        const mats = await ml.loadAsync(base + mtl.trim().split('/').map(encodeURIComponent).join('/'));
        mats.preload();
        l.setMaterials(mats);
      }
      return { object: l.parse(text), clips: [] };
    } catch (e) {
      return { object: await l.loadAsync(url), clips: [] };
    }
  }
  if (fmt === 'stl' || fmt === 'ply') {
    const geo = await (fmt === 'stl' ? new STLLoader() : new PLYLoader()).loadAsync(url);
    if (!geo.attributes.normal) geo.computeVertexNormals();
    const g = new THREE.Group();
    g.add(new THREE.Mesh(geo, plainMaterial(geo)));
    return { object: g, clips: [] };
  }
  if (fmt === 'dae') {
    const c = await new ColladaLoader().loadAsync(url);
    return { object: c.scene, clips: c.scene.animations || c.animations || [] };
  }
  throw new Error('Unsupported model format ' + fmt);
}

function measure(obj) {
  obj.updateMatrixWorld(true);
  const box = new THREE.Box3();
  // skinned meshes: Box3.setFromObject uses the bind-pose geometry, which is what we want
  box.setFromObject(obj);
  if (box.isEmpty()) box.set(new THREE.Vector3(-0.5, 0, -0.5), new THREE.Vector3(0.5, 1, 0.5));
  return box;
}

export class Assets {
  constructor() {
    this.library = new Map(); // id -> meta
    this.templates = new Map(); // id -> Promise<{object, clips, nativeHeight}>
  }

  setLibrary(list) {
    const next = new Map(list.map((m) => [m.id, m]));
    // drop cached templates whose orientation settings changed
    for (const [id, m] of next) {
      const old = this.library.get(id);
      if (old && (old.upAxis !== m.upAxis || old.file !== m.file)) this.templates.delete(id);
    }
    this.library = next;
  }

  template(id) {
    if (!this.templates.has(id)) {
      const meta = this.library.get(id);
      if (!meta) return Promise.reject(new Error('Model not in library: ' + id));
      const p = loadModelFile(meta).then(({ object, clips }) => {
        const holder = new THREE.Group();
        if (meta.upAxis === 'z') object.rotation.x = -Math.PI / 2;
        holder.add(object);
        object.traverse((o) => {
          if (o.isMesh || o.isSkinnedMesh) {
            o.castShadow = true;
            o.receiveShadow = true;
            if (o.isSkinnedMesh) o.frustumCulled = false;
            if (o.geometry) o.geometry.userData.shared = true;
            const mats = Array.isArray(o.material) ? o.material : [o.material];
            for (const m of mats) if (m && m.map) m.map.anisotropy = 8;
          }
        });
        const box = measure(holder);
        return { object: holder, clips, nativeHeight: box.max.y - box.min.y, box };
      });
      this.templates.set(id, p);
      p.catch(() => this.templates.delete(id));
    }
    return this.templates.get(id);
  }

  // Returns { root, inner, rig?, rest?, isHuman, height, clips, tintMaterials, extra }
  async instance(ref, { color = '', seed = 1 } = {}) {
    if (ref.startsWith('lib:')) {
      const id = ref.slice(4);
      const meta = this.library.get(id);
      try {
        const t = await this.template(id);
        const inner = skeletonClone(t.object);
        let height = Number(meta.height) || 0;
        if (!height) height = t.nativeHeight > 0.05 && t.nativeHeight < 60 ? t.nativeHeight : 1.0;
        const s = height / (t.nativeHeight || 1);
        const yawWrap = new THREE.Group();
        yawWrap.rotation.y = ((Number(meta.yaw) || 0) * Math.PI) / 180;
        inner.scale.multiplyScalar(s);
        const box = t.box;
        const cx = (box.min.x + box.max.x) / 2;
        const cz = (box.min.z + box.max.z) / 2;
        inner.position.set(-cx * s, -box.min.y * s, -cz * s);
        yawWrap.add(inner);
        const root = new THREE.Group();
        root.add(yawWrap);
        const tint = [];
        if (color) {
          inner.traverse((o) => {
            if (o.isMesh) {
              o.material = Array.isArray(o.material) ? o.material.map((m) => m.clone()) : o.material.clone();
              for (const m of Array.isArray(o.material) ? o.material : [o.material]) if (m.color) { m.color.lerp(new THREE.Color(color), 0.6); }
            }
          });
        }
        return { root, inner, isHuman: false, height, clips: t.clips, tintMaterials: tint, extra: {}, name: meta.name };
      } catch (e) {
        console.error('could not load model', meta && meta.name, e);
        const p = makeProp('cube');
        return { root: p.root, isHuman: false, height: 1, clips: [], tintMaterials: p.tintMaterials, extra: {}, name: 'missing model', error: String(e.message || e) };
      }
    }
    const name = ref.replace('builtin:', '');
    if (name === 'human') {
      const h = makeHuman({ seed, color: color || undefined });
      return { root: h.root, rig: h.rig, rest: h.rest, human: h, isHuman: true, height: h.height, clips: [], tintMaterials: h.tintMaterials, extra: {} };
    }
    const p = makeProp(name);
    if (color) for (const m of p.tintMaterials) { m.color = new THREE.Color(color); if (m.map) m.map = null; m.needsUpdate = true; }
    return { root: p.root, isHuman: false, height: p.height, clips: [], tintMaterials: p.tintMaterials, extra: p, name };
  }
}
