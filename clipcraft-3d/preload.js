'use strict';
// The only bridge between the window and Node. Every call returns the value or throws.
const { contextBridge, ipcRenderer, webUtils } = require('electron');

async function call(name, ...args) {
  const r = await ipcRenderer.invoke(name, ...args);
  if (!r.ok) throw new Error(r.error);
  return r.value;
}

contextBridge.exposeInMainWorld('cc', {
  launch: () => call('launch'),
  settings: { get: () => call('settings:get'), set: (patch) => call('settings:set', patch) },
  library: {
    list: () => call('library:list'),
    importDialog: () => call('library:importDialog'),
    importPaths: (paths) => call('library:import', paths),
    importBytes: (name, bytes) => call('library:importBytes', name, bytes),
    update: (id, patch) => call('library:update', id, patch),
    remove: (id) => call('library:remove', id),
    saveThumb: (id, dataUrl) => call('library:thumb', id, dataUrl),
  },
  pathForFile: (file) => webUtils.getPathForFile(file),
  story: {
    generate: (opts) => call('story:generate', opts),
    normalize: (sb) => call('story:normalize', sb),
  },
  voices: () => call('voice:list'),
  buildAudio: (sb, opts) => call('audio:build', sb, opts),
  pickAudio: () => call('audio:pick'),
  render: {
    chooseOutput: (title) => call('render:chooseOutput', title),
    begin: (o) => call('render:begin', o),
    frame: async (u8) => {
      const r = await ipcRenderer.invoke('render:frame', u8);
      if (!r.ok) throw new Error(r.error);
    },
    end: () => call('render:end'),
    cancel: () => call('render:cancel'),
    probe: (file) => call('render:probe', file),
  },
  project: { save: (sb) => call('project:save', sb), open: () => call('project:open') },
  shell: { show: (p) => call('shell:show', p), open: (p) => call('shell:open', p), link: (u) => call('shell:link', u) },
  selftest: { writeFile: (n, d) => call('selftest:writeFile', n, d), done: (r) => call('selftest:done', r) },
  onStatus: (fn) => ipcRenderer.on('status', (_e, msg) => fn(msg)),
});
