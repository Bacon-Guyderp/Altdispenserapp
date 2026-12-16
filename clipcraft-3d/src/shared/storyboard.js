'use strict';
// Storyboard format, validation and the offline ("Quick") script writer.
// A storyboard is plain JSON so it can be saved, edited by hand and written by Claude.
//
// {
//   title, mood, scenes: [{
//     narration, setting, time, camera, focus (actor index), effect, sfx, audioFile?,
//     actors: [{ model, action, x, z, facing (deg), scale, color, label, inside }]
//   }]
// }

const vocab = require('./vocab.json');

const SETTINGS = Object.keys(vocab.settings);
const ACTIONS = Object.keys(vocab.actions);
const CAMERAS = Object.keys(vocab.cameras);
const EFFECTS = Object.keys(vocab.effects);

function pick(value, allowed, fallback) {
  if (typeof value !== 'string') return fallback;
  const v = value.trim().toLowerCase().replace(/[\s-]+/g, '_');
  return allowed.includes(v) ? v : fallback;
}

function num(value, fallback, min, max) {
  const n = Number(value);
  if (!Number.isFinite(n)) return fallback;
  return Math.min(max, Math.max(min, n));
}

// Resolves a model reference to "builtin:<name>" or "lib:<id>".
// Accepts those forms, a bare built-in name, or a library model's name/tag.
function resolveModel(ref, library) {
  if (typeof ref !== 'string' || !ref.trim()) return 'builtin:cube';
  const r = ref.trim();
  if (r.startsWith('lib:')) {
    const id = r.slice(4);
    if (library.some((m) => m.id === id)) return r;
    const byName = findLibraryModel(id, library);
    return byName ? 'lib:' + byName.id : 'builtin:cube';
  }
  const bare = r.startsWith('builtin:') ? r.slice(8) : r;
  const lower = bare.toLowerCase();
  const lib = findLibraryModel(bare, library);
  if (lib && !r.startsWith('builtin:')) return 'lib:' + lib.id;
  if (vocab.builtinModels[lower]) return 'builtin:' + lower;
  if (['person', 'man', 'woman', 'you', 'boy', 'girl', 'people', 'kid', 'character'].includes(lower)) return 'builtin:human';
  if (lib) return 'lib:' + lib.id;
  const kw = keywordModel(lower);
  return 'builtin:' + (kw || 'cube');
}

function findLibraryModel(name, library) {
  const n = String(name).toLowerCase().trim();
  if (!n) return null;
  return (
    library.find((m) => m.name.toLowerCase() === n) ||
    library.find((m) => (m.tags || []).some((t) => t.toLowerCase() === n)) ||
    library.find((m) => m.name.toLowerCase().includes(n) || n.includes(m.name.toLowerCase())) ||
    null
  );
}

function normalizeActor(a, library) {
  a = a && typeof a === 'object' ? a : {};
  return {
    model: resolveModel(a.model, library),
    action: pick(a.action, ACTIONS, 'idle'),
    x: num(a.x, 0, -50, 50),
    z: num(a.z, 0, -50, 50),
    facing: num(a.facing, 0, -360, 360),
    scale: num(a.scale, 1, 0.01, 100),
    color: /^#[0-9a-f]{6}$/i.test(a.color || '') ? a.color : '',
    label: typeof a.label === 'string' ? a.label.slice(0, 40) : '',
    inside: !!a.inside,
  };
}

function normalizeScene(s, library) {
  s = s && typeof s === 'object' ? s : {};
  let actors = Array.isArray(s.actors) ? s.actors.slice(0, 8).map((a) => normalizeActor(a, library)) : [];
  if (!actors.length) actors = [normalizeActor({ model: 'human' }, library)];
  return {
    narration: String(s.narration || '').trim().slice(0, 400),
    setting: pick(s.setting, SETTINGS, 'studio'),
    time: pick(s.time, vocab.times, 'day'),
    camera: pick(s.camera, CAMERAS, 'medium'),
    focus: Math.round(num(s.focus, 0, 0, actors.length - 1)),
    effect: pick(s.effect, EFFECTS, 'none'),
    sfx: pick(s.sfx, vocab.sfx, 'none'),
    audioFile: typeof s.audioFile === 'string' ? s.audioFile : '',
    actors,
  };
}

function normalizeStoryboard(sb, library = []) {
  sb = sb && typeof sb === 'object' ? sb : {};
  let scenes = Array.isArray(sb.scenes) ? sb.scenes.slice(0, 30).map((s) => normalizeScene(s, library)) : [];
  if (!scenes.length) scenes = [normalizeScene({ narration: 'Add some narration here.' }, library)];
  return {
    title: String(sb.title || 'Untitled').slice(0, 120),
    mood: pick(sb.mood, vocab.moods, 'mystery'),
    scenes,
  };
}

// ---------------------------------------------------------------- offline writer

const KEYWORD_SETTINGS = [
  [/\b(stomach|swallow|blood|heart|brain|lungs?|body|vein|bones?|organs?|digest|cells?|virus|bacteria|immune)\b/, 'body'],
  [/\b(space|moon|mars|planet|astronaut|orbit|galaxy|black hole|sun|star|asteroid|iss)\b/, 'space'],
  [/\b(ocean|sea|shark|underwater|swim|submarine|whale|fish|deep|scuba|drown)\b/, 'ocean'],
  [/\b(beach|sand castle|wave|surf)\b/, 'beach'],
  [/\b(volcano|lava|magma|eruption)\b/, 'volcano'],
  [/\b(desert|sahara|cactus|camel|dehydrat|heat ?wave)\b/, 'desert'],
  [/\b(snow|ice|freez|arctic|antarctic|cold|frost|winter|avalanche)\b/, 'snow'],
  [/\b(lab|science|experiment|chemical|scientist|atom|laboratory)\b/, 'lab'],
  [/\b(sleep|bed|room|house|home|couch|tv|kitchen|shower|toilet|phone|screen)\b/, 'room'],
  [/\b(car|street|city|road|traffic|drive|bus|building|skyscraper|highway)\b/, 'street'],
  [/\b(park|tree|forest|grass|garden|walk|dog|bird|nature|jungle)\b/, 'park'],
];

const KEYWORD_MODELS = [
  [/\b(gum|pill|slime|seed|cell|tablet|candy)\b/, 'gum'],
  [/\b(apple|fruit|food|banana|orange|burger|pizza|eat\w*|snack|meal)\b/, 'apple'],
  [/\b(car|truck|vehicle|drive|driving|taxi)\b/, 'car'],
  [/\b(ball|football|soccer|basketball|baseball)\b/, 'ball'],
  [/\b(rocket|spaceship|launch)\b/, 'rocket'],
  [/\b(coin|money|cash|dollar|gold|rich|bitcoin)\b/, 'coin'],
  [/\b(bomb|explosive|nuke|nuclear|dynamite)\b/, 'bomb'],
  [/\b(heart|heartbeat)\b/, 'heart'],
  [/\b(stomach|digest\w*|swallow\w*)\b/, 'stomach'],
  [/\b(brain|think|memory|dream)\b/, 'brain'],
  [/\b(planet|moon|mars|earth|sun|jupiter)\b/, 'planet'],
  [/\b(fish|shark|whale)\b/, 'fish'],
  [/\b(phone|smartphone|screen|tiktok|social media)\b/, 'phone'],
  [/\b(asteroid|meteor|rock|stone)\b/, 'rock'],
  [/\b(bed|sleep\w*|nap)\b/, 'bed'],
  [/\b(water|drink\w*|soda|coffee|energy drink|bottle)\b/, 'bottle'],
  [/\b(box|crate|package)\b/, 'crate'],
  [/\b(tree|forest)\b/, 'tree'],
  [/\b(building|skyscraper|tower)\b/, 'building'],
];

const VERB_ACTIONS = [
  [/\b(swallow|eat|drink|chew|bite|taste|lick)\w*/, 'eat'],
  [/\b(run|sprint|chase)\w*/, 'run'],
  [/\b(walk|hike|step)\w*/, 'walk'],
  [/\b(jump|leap|hop)\w*/, 'jump'],
  [/\b(fall|faint|collapse|trip|pass out|die)\w*/, 'fall'],
  [/\b(explode|blow up|burst|nuke)\w*/, 'explode'],
  [/\b(launch|fly|blast off)\w*/, 'launch'],
  [/\b(sleep|nap|dream)\w*/, 'sleep'],
  [/\b(freez|shiver|cold)\w*/, 'shake'],
  [/\b(float|levitate|zero gravity)\w*/, 'float'],
  [/\b(sink|drown)\w*/, 'sink'],
  [/\b(shrink|tiny)\w*/, 'shrink'],
  [/\b(grow|giant|huge)\w*/, 'grow'],
  [/\b(dance|party)\w*/, 'dance'],
  [/\b(spin|rotate|twirl)\w*/, 'spin'],
];

function keywordModel(text) {
  for (const [re, m] of KEYWORD_MODELS) if (re.test(text)) return m;
  return null;
}

function firstMatch(table, text, fallback) {
  for (const [re, v] of table) if (re.test(text)) return v;
  return fallback;
}

function cap(s) {
  return s.charAt(0).toUpperCase() + s.slice(1);
}

function cleanTopic(prompt) {
  return prompt.trim().replace(/\s+/g, ' ').replace(/[?.!]+$/, '');
}

// "you swallow gum" -> "you swallowed gum"-style phrasing isn't needed; we keep the user's words.
function parsePrompt(prompt) {
  const p = cleanTopic(prompt);
  const lower = p.toLowerCase();
  let m;
  if ((m = lower.match(/^(?:what|wat)\s+(?:would\s+)?happens?\s+(?:to\s+\w+\s+)?(?:if|when)\s+(.+)$/))) return { kind: 'whatif', topic: p.slice(p.length - m[1].length) };
  if ((m = lower.match(/^what\s+if\s+(.+)$/))) return { kind: 'whatif', topic: p.slice(p.length - m[1].length) };
  if ((m = lower.match(/^how\s+(?:do|does|did|can|is|are)\s+(.+)$/))) return { kind: 'how', topic: p.slice(p.length - m[1].length) };
  if ((m = lower.match(/^why\s+(?:do|does|did|is|are|can't|cant|can)\s+(.+)$/))) return { kind: 'why', topic: p.slice(p.length - m[1].length) };
  return { kind: 'story', topic: p };
}

function libraryMatch(text, library) {
  const lower = text.toLowerCase();
  for (const m of library) {
    const words = [m.name, ...(m.tags || [])].map((w) => w.toLowerCase().trim()).filter((w) => w.length > 1);
    if (words.some((w) => new RegExp('\\b' + w.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + 's?\\b').test(lower))) return m;
  }
  return null;
}

// Writes a storyboard from a prompt without any AI service. The narration follows the
// usual short-form explainer beats (hook, setup, turn, inside look, climax, payoff);
// the user can rewrite any line in the storyboard editor.
function planFromPrompt(prompt, opts = {}) {
  const library = opts.library || [];
  const length = opts.length || 'standard';
  const { kind, topic } = parsePrompt(prompt || 'What happens if you never sleep');
  const lower = topic.toLowerCase();

  const setting = firstMatch(KEYWORD_SETTINGS, lower, 'street');
  const action = firstMatch(VERB_ACTIONS, lower, 'idle');
  const libModel = libraryMatch(lower, library);
  const star = opts.starModel && opts.starModel !== 'auto' ? opts.starModel : 'builtin:human';
  const propRef = libModel ? 'lib:' + libModel.id : keywordModel(lower) ? 'builtin:' + keywordModel(lower) : null;
  const isBody = setting === 'body' || /swallow|eat|drink|breath|heart|blood|sleep|brain/.test(lower);
  const outdoor = setting === 'body' ? 'room' : setting;
  const timeOfDay = /night|dark|sleep|dream/.test(lower) ? 'night' : 'day';

  const hero = (extra = {}) => ({ model: star, action: 'idle', x: 0, z: 0, ...extra });
  const prop = (extra = {}) => (propRef ? [{ model: propRef, action: 'idle', x: 0.7, z: 0.4, ...extra }] : []);

  const t = topic.replace(/^(you|i|we)\s+/i, (w) => w.toLowerCase());
  const lines = {
    whatif: [
      `What happens if ${t}?`,
      `Let's say ${t}.`,
      `For the first few seconds, everything seems completely normal.`,
      isBody ? `But deep inside your body, something is already reacting.` : `But then, things start to change, fast.`,
      `Your body sends out a warning signal that's impossible to ignore.`,
      `This is the moment most people never see coming.`,
      `And if it keeps going, the effects get bigger and bigger.`,
      `Luckily, in most cases, your body is a lot tougher than you think.`,
      `So now you know exactly what happens if ${t}.`,
    ],
    how: [
      `How ${t}?`,
      `It looks simple from the outside.`,
      `But up close, there is a lot more going on.`,
      `First, everything has to line up perfectly.`,
      `Then, in a split second, the real work begins.`,
      `Each part does its job, one after the other.`,
      `If even one step goes wrong, the whole thing fails.`,
      `And that's how ${t}.`,
    ],
    why: [
      `Why ${t}?`,
      `It's something almost everyone has noticed.`,
      `But very few people know the real reason.`,
      `It all starts with something you can't see.`,
      `Over time, it adds up.`,
      `Until finally, the result is impossible to miss.`,
      `And that's why ${t}.`,
    ],
    story: [
      `${cap(t)}.`,
      `It starts out like any other day.`,
      `But something is about to change.`,
      `At first, nobody notices.`,
      `Then, suddenly, everything happens at once.`,
      `In the end, nothing would ever be the same.`,
    ],
  }[kind];

  // Shots that go with each beat (cycled if the script is longer).
  const shots = [
    { camera: 'dolly_in', effect: 'none', sfx: 'whoosh', setting: outdoor, actors: [hero({ action: 'idle' }), ...prop()] },
    { camera: 'medium', effect: 'none', sfx: 'pop', setting: outdoor, actors: [hero({ action }), ...prop({ action: action === 'eat' ? 'shrink' : 'idle' })] },
    { camera: 'wide', effect: 'none', sfx: 'none', setting: outdoor, actors: [hero({ action: action === 'idle' ? 'walk' : 'idle' })] },
    isBody
      ? { camera: 'medium', effect: 'xray', sfx: 'heartbeat', setting: outdoor, actors: [hero({ action: 'idle' }), ...(propRef ? [{ model: propRef, action: 'sink', x: 0, z: 0, inside: true, label: cap(propRef.replace(/^\w+:/, '').replace(/-[0-9a-f]{6}$/, '').replace(/-/g, ' ')) }] : [])] }
      : { camera: 'low_angle', effect: 'shake', sfx: 'thud', setting: outdoor, actors: [hero({ action: 'shake' }), ...prop({ action: 'grow' })] },
    isBody
      ? { camera: 'tracking', effect: 'red_alert', sfx: 'riser', setting: 'body', actors: [{ model: propRef && !propRef.startsWith('lib:') ? propRef : 'builtin:heart', action: 'idle', x: 0, z: 0, scale: propRef && !propRef.startsWith('lib:') ? 6 : 4, label: '' }] }
      : { camera: 'closeup', effect: 'red_alert', sfx: 'riser', setting: outdoor, actors: [hero({ action: 'panic' })] },
    { camera: 'crash_zoom', effect: 'slowmo', sfx: 'boom', setting: outdoor, actors: [hero({ action: 'fall' }), ...prop({ action: 'explode' })] },
    { camera: 'orbit', effect: 'none', sfx: 'whoosh', setting: outdoor, actors: [hero({ action: 'shake' })] },
    { camera: 'tracking', effect: 'none', sfx: 'ding', setting: outdoor, actors: [hero({ action: 'walk' })] },
    { camera: 'dolly_out', effect: 'none', sfx: 'whoosh', setting: outdoor, actors: [hero({ action: 'wave' }), ...prop()] },
  ];

  const target = { short: 4, standard: 7, long: 9 }[length] || 7;
  let chosen = lines;
  if (lines.length > target) {
    // keep the hook and the payoff, thin out the middle
    const middle = lines.slice(1, -1);
    const keep = target - 2;
    const picked = [];
    for (let i = 0; i < keep; i++) picked.push(middle[Math.round((i * (middle.length - 1)) / Math.max(1, keep - 1))]);
    chosen = [lines[0], ...picked, lines[lines.length - 1]];
  }

  const scenes = chosen.map((narration, i) => {
    const isLast = i === chosen.length - 1;
    const shot = isLast ? shots[shots.length - 1] : shots[Math.min(i, shots.length - 2)];
    return { narration, time: timeOfDay, focus: 0, ...JSON.parse(JSON.stringify(shot)) };
  });

  return normalizeStoryboard({ title: cap(cleanTopic(prompt || topic)), mood: kind === 'how' ? 'upbeat' : 'mystery', scenes }, library);
}

// Rough speaking time used before real narration audio exists.
function estimateSpeechSeconds(text, rate = 0) {
  const words = String(text || '').split(/\s+/).filter(Boolean).length;
  const wps = 2.6 * Math.pow(1.1, rate);
  return Math.max(1.2, words / wps + 0.4);
}

module.exports = { vocab, normalizeStoryboard, normalizeScene, normalizeActor, resolveModel, planFromPrompt, parsePrompt, estimateSpeechSeconds };
