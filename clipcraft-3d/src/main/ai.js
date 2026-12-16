'use strict';
// Writes a storyboard with Claude. Used when the user has entered an Anthropic API key in
// Settings (or has ANTHROPIC_API_KEY set). Without a key the app uses the offline writer.

const Anthropic = require('@anthropic-ai/sdk');
const { vocab, normalizeStoryboard } = require('../shared/storyboard');

const DEFAULT_MODEL = 'claude-opus-5-5';

const actorSchema = {
  type: 'object',
  additionalProperties: false,
  required: ['model', 'action', 'x', 'z', 'facing', 'scale', 'color', 'label', 'inside'],
  properties: {
    model: { type: 'string', description: 'A built-in model name, or the exact name of one of the user\'s models.' },
    action: { type: 'string', enum: Object.keys(vocab.actions) },
    x: { type: 'number', description: 'Metres left(-)/right(+) of centre.' },
    z: { type: 'number', description: 'Metres toward the camera (+) or away (-).' },
    facing: { type: 'number', description: 'Degrees. 0 faces the camera, 180 faces away, 90 faces right.' },
    scale: { type: 'number', description: 'Size multiplier on the model\'s real-world size. 1 is normal.' },
    color: { type: 'string', description: 'Optional tint as #rrggbb, or empty.' },
    label: { type: 'string', description: 'Optional short floating label (1-3 words), or empty.' },
    inside: { type: 'boolean', description: 'True if this object is inside another actor\'s body (shown during the xray effect).' },
  },
};

const storyboardSchema = {
  type: 'object',
  additionalProperties: false,
  required: ['title', 'mood', 'scenes'],
  properties: {
    title: { type: 'string' },
    mood: { type: 'string', enum: vocab.moods },
    scenes: {
      type: 'array',
      items: {
        type: 'object',
        additionalProperties: false,
        required: ['narration', 'setting', 'time', 'camera', 'focus', 'effect', 'sfx', 'actors'],
        properties: {
          narration: { type: 'string' },
          setting: { type: 'string', enum: Object.keys(vocab.settings) },
          time: { type: 'string', enum: vocab.times },
          camera: { type: 'string', enum: Object.keys(vocab.cameras) },
          focus: { type: 'integer', description: 'Index of the actor the camera frames.' },
          effect: { type: 'string', enum: Object.keys(vocab.effects) },
          sfx: { type: 'string', enum: vocab.sfx },
          actors: { type: 'array', items: actorSchema },
        },
      },
    },
  },
};

function describe(obj) {
  return Object.entries(obj).map(([k, v]) => `- ${k}: ${typeof v === 'string' ? v : v.desc}`).join('\n');
}

function systemPrompt(library) {
  const userModels = library.length
    ? library.map((m) => `- "${m.name}"${m.tags && m.tags.length ? ` (tags: ${m.tags.join(', ')})` : ''}${m.description ? `: ${m.description}` : ''}, ${m.height} m tall${m.animations && m.animations.length ? `, has animations: ${m.animations.slice(0, 8).join(', ')}` : ''}`).join('\n')
    : '(none yet)';
  return `You write storyboards for short vertical 3D-animated explainer videos, the kind that go viral on TikTok, YouTube Shorts and Reels: "What happens if you swallow gum?", "What if you fell into a volcano?", "How do your eyes see colour?".

The style:
- Narration is spoken by a calm, curious narrator in the second person ("you"). Short, punchy sentences, 6-18 words each. One sentence per scene.
- The first scene is the hook: it asks the question or states the premise in a way that makes people keep watching.
- Then escalate: what happens first, then what happens next, a surprising detail, a look inside (the xray effect and the "body" setting are great for anything to do with the human body), the dramatic climax (slow motion, crash zoom, explosion), and a satisfying payoff or twist at the end.
- Be factually accurate. Do not invent statistics. If something is a myth, say so.
- Hard cuts every 3-6 seconds. Vary the camera from scene to scene: close-ups on faces for reactions, wide shots to establish, low angles for drama, tracking shots for movement.
- Keep it simple to animate: 1-3 actors per scene, placed within about 3 metres of the centre. The camera frames the "focus" actor.
- When the user's own models fit the topic, use them (refer to them by their exact name). Otherwise use the built-in models. Use scale to make something giant or tiny.

Settings:
${describe(vocab.settings)}

Built-in models (real-world height shown in metres):
${Object.entries(vocab.builtinModels).map(([k, v]) => `- ${k} (${v.height} m): ${v.desc}`).join('\n')}

The user's own models:
${userModels}

Actions:
${describe(vocab.actions)}

Cameras:
${describe(vocab.cameras)}

Effects:
${describe(vocab.effects)}

Sound effects (played at the start of the scene): ${vocab.sfx.join(', ')}.
Background music moods: ${vocab.moods.join(', ')}.`;
}

async function writeStoryboard({ prompt, length, starModel, library, apiKey, model }) {
  const client = new Anthropic({ apiKey: apiKey || undefined });
  const sceneCount = { short: '4-5', standard: '7-8', long: '10-12' }[length] || '7-8';
  const star = starModel && starModel !== 'auto'
    ? (starModel.startsWith('lib:') ? (library.find((m) => 'lib:' + m.id === starModel) || {}).name : starModel.replace('builtin:', ''))
    : '';
  const user = `Write a storyboard with ${sceneCount} scenes for this video:\n\n${prompt}` +
    (star ? `\n\nThe main character in every scene where a character appears should be the model "${star}".` : '');

  const params = {
    model: model || DEFAULT_MODEL,
    max_tokens: 64000,
    thinking: { type: 'adaptive' },
    output_config: { effort: 'medium', format: { type: 'json_schema', schema: storyboardSchema } },
    system: systemPrompt(library),
    messages: [{ role: 'user', content: user }],
  };

  let message;
  try {
    // Server-side fallback: if the request is declined by a safety classifier it is
    // retried on a suitable fallback model inside the same call.
    message = await client.beta.messages.stream({ ...params, betas: ['server-side-fallback-2026-07-01'], fallbacks: 'default' }).finalMessage();
  } catch (e) {
    if (e instanceof Anthropic.BadRequestError && /fallback/i.test(String(e.message))) {
      message = await client.messages.stream(params).finalMessage();
    } else throw friendlyError(e);
  }

  if (message.stop_reason === 'refusal') throw new Error('Claude declined to write this video. Try rewording the prompt.');
  if (message.stop_reason === 'max_tokens') throw new Error('The storyboard was cut off. Try a shorter length.');
  const text = message.content.filter((b) => b.type === 'text').map((b) => b.text).join('');
  let json;
  try {
    json = JSON.parse(text);
  } catch {
    const m = text.match(/\{[\s\S]*\}/);
    if (!m) throw new Error('Claude did not return a storyboard.');
    json = JSON.parse(m[0]);
  }
  return normalizeStoryboard(json, library);
}

function friendlyError(e) {
  if (e instanceof Anthropic.AuthenticationError) return new Error('The Anthropic API key was rejected. Check it in Settings.');
  if (e instanceof Anthropic.PermissionDeniedError) return new Error('This API key does not have access to that model.');
  if (e instanceof Anthropic.NotFoundError) return new Error('Model not found. Check the model name in Settings.');
  if (e instanceof Anthropic.RateLimitError) return new Error('Rate limited by the Anthropic API. Wait a moment and try again.');
  if (e instanceof Anthropic.APIConnectionError) return new Error('Could not reach the Anthropic API. Check your internet connection.');
  if (e instanceof Anthropic.APIError) return new Error(`Anthropic API error: ${e.message}`);
  return e;
}

module.exports = { writeStoryboard, systemPrompt, storyboardSchema, DEFAULT_MODEL };
