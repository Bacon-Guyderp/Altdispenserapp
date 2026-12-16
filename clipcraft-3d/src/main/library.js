'use strict';
// The user's 3D model library: each imported model lives in its own folder under
// <userData>/library/<id>/ next to a meta.json describing it.

const fs = require('fs');
const path = require('path');
const crypto = require('crypto');

const FORMATS = ['glb', 'gltf', 'fbx', 'obj', 'stl', 'ply', 'dae'];
const IMAGE_EXT = /\.(png|jpe?g|tga|bmp|gif|webp|dds|ktx2?)$/i;

class Library {
  constructor(root) {
    this.root = root;
    fs.mkdirSync(root, { recursive: true });
  }

  dir(id) {
    if (!/^[a-z0-9-]+$/i.test(id)) throw new Error('bad model id');
    return path.join(this.root, id);
  }

  list() {
    const out = [];
    for (const id of fs.readdirSync(this.root)) {
      try {
        const meta = JSON.parse(fs.readFileSync(path.join(this.root, id, 'meta.json'), 'utf8'));
        meta.hasThumb = fs.existsSync(path.join(this.root, id, 'thumb.png'));
        out.push(meta);
      } catch { /* not a model folder */ }
    }
    return out.sort((a, b) => (a.added || 0) - (b.added || 0));
  }

  get(id) {
    return JSON.parse(fs.readFileSync(path.join(this.dir(id), 'meta.json'), 'utf8'));
  }

  importFile(src) {
    const ext = path.extname(src).slice(1).toLowerCase();
    if (!FORMATS.includes(ext)) throw new Error(`Unsupported file type .${ext}. Use ${FORMATS.map((f) => '.' + f).join(', ')}.`);
    const base = path.basename(src, path.extname(src));
    const slug = base.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '').slice(0, 30) || 'model';
    const id = `${slug}-${crypto.randomBytes(3).toString('hex')}`;
    const dest = this.dir(id);
    fs.mkdirSync(dest, { recursive: true });
    const srcDir = path.dirname(src);
    const fileName = path.basename(src);
    const copy = (rel) => {
      if (!rel || /^(data:|https?:)/i.test(rel)) return;
      const decoded = decodeURIComponent(rel).replace(/\\/g, '/');
      const from = path.resolve(srcDir, decoded);
      const to = path.resolve(dest, decoded);
      if (!to.startsWith(dest + path.sep)) return; // don't write outside the model folder
      if (!fs.existsSync(from) || !fs.statSync(from).isFile()) return;
      fs.mkdirSync(path.dirname(to), { recursive: true });
      fs.copyFileSync(from, to);
    };
    fs.copyFileSync(src, path.join(dest, fileName));

    if (ext === 'gltf') {
      try {
        const j = JSON.parse(fs.readFileSync(src, 'utf8'));
        for (const b of j.buffers || []) copy(b.uri);
        for (const im of j.images || []) copy(im.uri);
      } catch { /* load will report problems */ }
    } else if (ext === 'obj') {
      const text = fs.readFileSync(src, 'utf8');
      for (const m of text.matchAll(/^mtllib\s+(.+)$/gm)) {
        const mtl = m[1].trim();
        copy(mtl);
        try {
          const mt = fs.readFileSync(path.resolve(srcDir, mtl), 'utf8');
          for (const t of mt.matchAll(/^\s*(?:map_\w+|bump|disp|decal|norm)\s+(?:-\S+\s+\S+\s+)*(.+)$/gim)) copy(t[1].trim());
        } catch { /* missing mtl */ }
      }
    }
    if (ext === 'fbx' || ext === 'obj' || ext === 'dae') {
      // Textures referenced by these formats are often loose next to the file (or in a textures folder).
      const imgs = [];
      for (const d of [srcDir, path.join(srcDir, 'textures'), path.join(srcDir, 'Textures')]) {
        try { for (const f of fs.readdirSync(d)) if (IMAGE_EXT.test(f)) imgs.push(path.relative(srcDir, path.join(d, f))); } catch { /* no folder */ }
      }
      imgs.slice(0, 64).forEach(copy);
      // also make them findable by bare file name, which is how many FBX files refer to them
      for (const rel of imgs.slice(0, 64)) {
        const flat = path.join(dest, path.basename(rel));
        if (!fs.existsSync(flat)) try { fs.copyFileSync(path.join(srcDir, rel), flat); } catch { /* ignore */ }
      }
    }

    const meta = {
      id,
      name: base.replace(/[_-]+/g, ' ').trim() || 'Model',
      file: fileName,
      format: ext,
      tags: [],
      description: '',
      height: null, // metres; filled in from the model's own size when first loaded
      yaw: 0, // extra rotation so the model faces the camera, degrees
      upAxis: 'y', // 'y' or 'z' (many CAD/STL files are Z-up)
      animations: [],
      added: Date.now(),
    };
    fs.writeFileSync(path.join(dest, 'meta.json'), JSON.stringify(meta, null, 2));
    return meta;
  }

  update(id, patch) {
    const meta = this.get(id);
    const allowed = ['name', 'tags', 'description', 'height', 'yaw', 'upAxis', 'animations', 'nativeHeight'];
    for (const k of allowed) if (k in patch) meta[k] = patch[k];
    if (typeof meta.name !== 'string' || !meta.name.trim()) meta.name = 'Model';
    if (!Array.isArray(meta.tags)) meta.tags = String(meta.tags || '').split(',').map((t) => t.trim()).filter(Boolean);
    fs.writeFileSync(path.join(this.dir(id), 'meta.json'), JSON.stringify(meta, null, 2));
    return meta;
  }

  saveThumb(id, pngBuffer) {
    fs.writeFileSync(path.join(this.dir(id), 'thumb.png'), pngBuffer);
  }

  remove(id) {
    fs.rmSync(this.dir(id), { recursive: true, force: true });
  }
}

module.exports = { Library, FORMATS };
