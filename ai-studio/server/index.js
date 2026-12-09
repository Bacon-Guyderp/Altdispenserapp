import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { createApp } from './app.js';

const root = path.join(path.dirname(fileURLToPath(import.meta.url)), '..');
const port = Number(process.env.PORT) || 8787;
// Local only by default: API keys saved in Settings should not be open to the network.
const host = process.env.HOST || '127.0.0.1';
const dataDir = process.env.DATA_DIR || path.join(root, 'data');

const { server } = createApp({ dataDir });
server.listen(port, host, () => {
  console.log(`AI Studio running at http://${host === '0.0.0.0' ? 'localhost' : host}:${port}`);
  console.log(`Gallery and settings are stored in ${dataDir}`);
});
