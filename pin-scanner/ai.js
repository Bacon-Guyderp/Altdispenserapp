// Optional second opinion from Claude's vision model, capped at 10 seconds.
// The API key is entered by the user and kept only in this browser's localStorage;
// requests go straight from the browser to the Anthropic API.
import Anthropic from 'https://cdn.jsdelivr.net/npm/@anthropic-ai/sdk@1.8.0/+esm';

const MODEL = 'claude-opus-5-5';
const TIME_LIMIT_MS = 10_000;

const SYSTEM = `You are an expert Disney trading pin authenticator. You will be shown a photo of the FRONT of one enamel pin.
Judge whether it is a "scrapper" (a factory reject, unauthorized overrun or counterfeit sold in bulk lots) or an authentic Disney pin, using only what the front shows.

Front-side scrapper tells to check:
- Enamel: dips, under/overfilled cells, ripples, bubbles, specks, dust or hair trapped in the enamel, blotchy fill.
- Color: colors bleeding over metal lines or into neighboring cells, wrong or off-tone colors, washed-out or muddy colors, glitter that is clumpy or uneven.
- Metal lines: thick, soft, wavy, pitted or uneven lines; rough or jagged edges; poor plating, discoloration or scratches straight from the factory.
- Detail: blurry or simplified artwork, misshapen faces or eyes, off-model characters, misspelled or poorly printed text, missing or wrong © Disney marks where the design normally carries them.
- Pin shape: uneven or bumpy outer edge, wrong proportions.

Be decisive but honest: phone photo quality (blur, glare) is not itself a defect. If the photo is not a pin, say so with verdict "unclear".`;

const SCHEMA = {
  type: 'object',
  properties: {
    verdict: { type: 'string', enum: ['likely-authentic', 'suspicious', 'likely-scrapper', 'unclear'] },
    scrapper_probability: { type: 'integer', description: '0-100' },
    pin_description: { type: 'string', description: 'Short description of the pin (character / design)' },
    findings: {
      type: 'array',
      items: {
        type: 'object',
        properties: {
          issue: { type: 'string' },
          severity: { type: 'string', enum: ['minor', 'moderate', 'major', 'good-sign'] },
        },
        required: ['issue', 'severity'],
        additionalProperties: false,
      },
    },
    summary: { type: 'string', description: 'One or two sentences' },
  },
  required: ['verdict', 'scrapper_probability', 'pin_description', 'findings', 'summary'],
  additionalProperties: false,
};

export function getKey() {
  try { return localStorage.getItem('pinscan.apiKey') || ''; } catch { return ''; }
}

export async function aiCheck(imageEl) {
  const apiKey = getKey();
  if (!apiKey) throw new Error('No API key set');

  const client = new Anthropic({
    apiKey,
    dangerouslyAllowBrowser: true, // the key belongs to the person using the page
    timeout: TIME_LIMIT_MS,
    maxRetries: 0, // a retry would blow the 10 s budget
  });

  const t0 = performance.now();
  const response = await client.beta.messages.create({
    model: MODEL,
    max_tokens: 2000,
    betas: ['server-side-fallback-2026-07-01'],
    fallbacks: 'default',
    output_config: {
      effort: 'low', // fastest setting - keeps the round trip well inside 10 s
      format: { type: 'json_schema', schema: SCHEMA },
    },
    system: SYSTEM,
    messages: [{
      role: 'user',
      content: [
        { type: 'image', source: { type: 'base64', media_type: 'image/jpeg', data: toJpegBase64(imageEl) } },
        { type: 'text', text: 'Is this pin a scrapper? Inspect the front closely.' },
      ],
    }],
  });

  if (response.stop_reason === 'refusal') throw new Error('The model declined to analyze this image.');
  const text = response.content.filter(b => b.type === 'text').map(b => b.text).join('');
  const result = JSON.parse(text);
  result.ms = Math.round(performance.now() - t0);
  return result;
}

// Downscale to 1024 px JPEG: plenty of detail for defects, and a small fast upload.
function toJpegBase64(img) {
  const sw = img.naturalWidth || img.videoWidth || img.width;
  const sh = img.naturalHeight || img.videoHeight || img.height;
  const s = Math.min(1, 1024 / Math.max(sw, sh));
  const c = document.createElement('canvas');
  c.width = Math.round(sw * s); c.height = Math.round(sh * s);
  c.getContext('2d').drawImage(img, 0, 0, c.width, c.height);
  return c.toDataURL('image/jpeg', 0.9).split(',')[1];
}
