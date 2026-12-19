const { chromium } = require('playwright');
const http = require('http'), fs = require('fs'), path = require('path');
const root = __dirname, outDir = process.argv[2];
const types = { '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json', '.bin': 'application/octet-stream' };
const server = http.createServer((req, res) => { const f = path.join(root, decodeURIComponent(req.url.split('?')[0])); fs.readFile(f, (e, d) => { if (e) { res.writeHead(404); res.end(); } else { res.writeHead(200, { 'Content-Type': types[path.extname(f)] || 'application/octet-stream' }); res.end(d); } }); }).listen(8765);
const views = JSON.parse(fs.readFileSync(path.join(root, 'views.json')));
(async () => {
  const b = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
  const p = await b.newPage({ viewport: { width: 1600, height: 900 } });
  p.on('console', m => { if (m.type() === 'error') console.log('page:', m.text()); });
  p.on('pageerror', e => console.log('pageerror:', e.message));
  await p.goto('http://localhost:8765/index.html');
  await p.waitForFunction(() => window.ready === true, null, { timeout: 120000 });
  for (const v of views) {
    if (process.argv[3] && !v.file.includes(process.argv[3])) continue;
    const n = await p.evaluate(v => window.renderView(v), v);
    await p.waitForTimeout(200);
    await p.locator('canvas').screenshot({ path: path.join(outDir, v.file + '.png') });
    console.log(v.file, 'texts', n);
  }
  await b.close(); server.close();
})();
