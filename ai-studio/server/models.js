// The models the app offers. Each entry says what the UI should show for it
// (aspect ratios, counts, durations, whether it takes a reference image) and,
// for Replicate models, how to turn the app's common request into that model's
// input fields.
//
// Content filters: the app adds none of its own beyond one hard legal floor
// (see blockedReason in app.js). Where a provider lets the caller relax its
// filter, the input below sets it to the least strict value the provider
// accepts. Filters a provider runs on its own servers can't be turned off.
//
// Hosted model names and inputs change over time. To add or update one, edit
// this list: no other file needs to change. For a one-off, the UI also offers
// "Custom Replicate model", which takes any owner/name or owner/name:version.

const IMAGE_ASPECTS = ['1:1', '16:9', '9:16', '4:3', '3:4', '3:2', '2:3'];
const VIDEO_ASPECTS = ['16:9', '9:16', '1:1'];

/** @typedef {{prompt:string, negativePrompt?:string, aspect:string, count:number,
 *   duration?:number, seed?:number|null, image?:string|null, strength?:number}} GenRequest */

export const MODELS = [
  // ---------- Offline demo (no key needed) ----------
  {
    id: 'demo:image', provider: 'demo', type: 'image',
    name: 'Demo: offline placeholder art',
    description: 'Runs with no API key. Draws abstract art seeded by your prompt, so you can try the app. Not real AI.',
    aspects: IMAGE_ASPECTS, maxCount: 4, image: false, negative: false, seed: true,
  },
  {
    id: 'demo:video', provider: 'demo', type: 'video',
    name: 'Demo: offline animated placeholder',
    description: 'Runs with no API key. Makes a looping animated picture seeded by your prompt. Not real AI.',
    aspects: VIDEO_ASPECTS, durations: [4, 8], maxCount: 1, image: false, negative: false, seed: true,
  },

  // ---------- Replicate: images ----------
  {
    id: 'replicate:black-forest-labs/flux-schnell', provider: 'replicate', type: 'image',
    name: 'FLUX.1 [schnell]', description: 'Fast and cheap. Good for quick drafts.',
    aspects: IMAGE_ASPECTS, maxCount: 4, image: false, negative: false, seed: true,
    input: (r) => ({
      prompt: r.prompt, aspect_ratio: r.aspect, num_outputs: r.count,
      output_format: 'png', disable_safety_checker: true, ...(r.seed != null && { seed: r.seed }),
    }),
  },
  {
    id: 'replicate:black-forest-labs/flux-dev', provider: 'replicate', type: 'image',
    name: 'FLUX.1 [dev]', description: 'Higher quality. Accepts a reference image to restyle (image-to-image).',
    aspects: IMAGE_ASPECTS, maxCount: 4, image: true, strength: true, negative: false, seed: true,
    input: (r) => ({
      prompt: r.prompt, aspect_ratio: r.aspect, num_outputs: r.count, output_format: 'png',
      disable_safety_checker: true, ...(r.seed != null && { seed: r.seed }),
      ...(r.image && { image: r.image, prompt_strength: r.strength ?? 0.8 }),
    }),
  },
  {
    id: 'replicate:black-forest-labs/flux-1.1-pro', provider: 'replicate', type: 'image',
    name: 'FLUX 1.1 [pro]', description: 'Top-quality photos and illustrations. A reference image guides the composition.',
    aspects: IMAGE_ASPECTS, maxCount: 1, image: true, negative: false, seed: true,
    input: (r) => ({
      prompt: r.prompt, aspect_ratio: r.aspect, output_format: 'png',
      // 6 is the most permissive level BFL allows; with an input image they cap it at 2.
      safety_tolerance: r.image ? 2 : 6,
      ...(r.seed != null && { seed: r.seed }), ...(r.image && { image_prompt: r.image }),
    }),
  },
  {
    id: 'replicate:stability-ai/stable-diffusion-3.5-large', provider: 'replicate', type: 'image',
    name: 'Stable Diffusion 3.5 Large', description: 'Supports a negative prompt (things to leave out).',
    aspects: IMAGE_ASPECTS, maxCount: 1, image: false, negative: true, seed: true,
    input: (r) => ({
      prompt: r.prompt, aspect_ratio: r.aspect, output_format: 'png',
      ...(r.negativePrompt && { negative_prompt: r.negativePrompt }),
      ...(r.seed != null && { seed: r.seed }),
    }),
  },

  // ---------- Replicate: video ----------
  {
    id: 'replicate:kwaivgi/kling-v1.6-standard', provider: 'replicate', type: 'video',
    name: 'Kling 1.6', description: 'Text-to-video or animate a starting image. 5 or 10 seconds.',
    aspects: VIDEO_ASPECTS, durations: [5, 10], maxCount: 1, image: true, negative: true, seed: false,
    input: (r) => ({
      prompt: r.prompt, aspect_ratio: r.aspect, duration: r.duration ?? 5,
      ...(r.negativePrompt && { negative_prompt: r.negativePrompt }),
      ...(r.image && { start_image: r.image }),
    }),
  },
  {
    id: 'replicate:minimax/video-01', provider: 'replicate', type: 'video',
    name: 'MiniMax Video-01 (Hailuo)', description: '6-second 720p clips. Can start from an image.',
    aspects: ['16:9'], durations: [6], maxCount: 1, image: true, negative: false, seed: false,
    input: (r) => ({
      prompt: r.prompt, prompt_optimizer: true, ...(r.image && { first_frame_image: r.image }),
    }),
  },
  {
    id: 'replicate:google/veo-3', provider: 'replicate', type: 'video',
    name: 'Google Veo 3', description: 'High-end video with generated sound. Expensive.',
    aspects: ['16:9', '9:16'], durations: [8], maxCount: 1, image: true, negative: true, seed: true,
    input: (r) => ({
      prompt: r.prompt, aspect_ratio: r.aspect,
      ...(r.negativePrompt && { negative_prompt: r.negativePrompt }),
      ...(r.seed != null && { seed: r.seed }), ...(r.image && { image: r.image }),
    }),
  },

  // ---------- Replicate: anything ----------
  {
    id: 'replicate:custom-image', provider: 'replicate', type: 'image', custom: true,
    name: 'Custom Replicate model…', description: 'Any Replicate image model: enter owner/name (or owner/name:version). Use "Extra inputs" for model-specific fields.',
    aspects: IMAGE_ASPECTS, maxCount: 4, image: true, negative: true, seed: true,
    input: genericInput,
  },
  {
    id: 'replicate:custom-video', provider: 'replicate', type: 'video', custom: true,
    name: 'Custom Replicate model…', description: 'Any Replicate video model: enter owner/name (or owner/name:version). Use "Extra inputs" for model-specific fields.',
    aspects: VIDEO_ASPECTS, durations: [5, 10], maxCount: 1, image: true, negative: true, seed: true,
    input: genericInput,
  },

  // ---------- OpenAI ----------
  {
    id: 'openai:gpt-image-1', provider: 'openai', type: 'image',
    name: 'OpenAI GPT Image', description: 'Strong at following detailed prompts and rendering text in images.',
    aspects: ['1:1', '3:2', '2:3'], maxCount: 4, image: false, negative: false, seed: false,
    apiModel: 'gpt-image-1',
  },
  {
    id: 'openai:sora-2', provider: 'openai', type: 'video',
    name: 'OpenAI Sora 2', description: 'Video with sound. A starting image must match the video size (1280×720 or 720×1280).',
    aspects: ['16:9', '9:16'], durations: [4, 8, 12], maxCount: 1, image: true, negative: false, seed: false,
    apiModel: 'sora-2',
  },
  {
    id: 'openai:sora-2-pro', provider: 'openai', type: 'video',
    name: 'OpenAI Sora 2 Pro', description: 'Higher quality Sora. Slower and more expensive.',
    aspects: ['16:9', '9:16'], durations: [4, 8, 12], maxCount: 1, image: true, negative: false, seed: false,
    apiModel: 'sora-2-pro',
  },
];

function genericInput(r) {
  return {
    prompt: r.prompt,
    aspect_ratio: r.aspect,
    ...(r.type === 'image' && r.count > 1 && { num_outputs: r.count }),
    ...(r.type === 'video' && r.duration && { duration: r.duration }),
    ...(r.negativePrompt && { negative_prompt: r.negativePrompt }),
    ...(r.seed != null && { seed: r.seed }),
    ...(r.image && { image: r.image }),
  };
}

export function findModel(id) {
  return MODELS.find((m) => m.id === id) || null;
}

/** The model list as the browser sees it: data only, no functions. */
export function publicModels() {
  return MODELS.map(({ input, apiModel, ...m }) => m);
}
