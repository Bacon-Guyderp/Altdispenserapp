# ClipCraft 3D

A Windows program that turns one sentence into a short, vertical, 3D-animated explainer video,
the "What happens if you swallow gum?" kind you see on TikTok, YouTube Shorts and Reels. You can
import your own 3D models and they'll star in the videos.

![Scenes from a generated video](docs/video-stills.jpg)

## What it does

1. **You type an idea**, for example *"What if you fell into a volcano?"*
2. **It writes a storyboard**: a hook, an escalation, a look inside, a dramatic climax and a payoff,
   one punchy line of narration per shot. Each shot has a setting, characters, actions, a camera
   move, an effect and a sound effect.
   * **AI script**: Claude writes the narration and plans every shot. It knows which of your own models
     you've imported and uses them when they fit. You'll need an Anthropic API key, entered in *Settings*.
   * **Quick script**: works offline from templates. Then edit the lines yourself.
3. **It records the narration** with the voices built into Windows, adds generated background music
   and sound effects, and times every shot to the voice. You can also use your own recording for any scene.
4. **It animates it in 3D**: cinematic camera moves (close-ups, push-ins, crash zooms, orbits,
   tracking shots), depth of field, an x-ray view that shows organs and swallowed objects,
   slow motion, explosions, shakes and flashes, plus bold word-by-word captions.
5. **Export MP4**: 1080×1920 at 30 fps by default (H.264 + AAC), ready to upload.

Everything in the storyboard can be edited: the narration, setting, time of day, camera,
effect, sound, and each actor's model, action, colour, position, size and label. The preview
updates as you type.

### Your own 3D models

Click **+ Import** or drag files onto the window: **.glb, .gltf, .fbx, .obj (+.mtl), .stl, .ply, .dae**.
Textures next to the file are copied too. Each model gets a thumbnail, and you can set:

* **Name and tags**: used by Claude and the Quick script to pick your model (name a model "shark" and
  a video about sharks will use it).
* **Real height** in metres. It's measured automatically, and everything is scaled to real-world size.
* **Facing** and **up axis** (Z-up for CAD / 3D-printing files).
* **Use as main character**: replaces the built-in person in every generated video.

Models with animations (for example Mixamo characters) play them: an action like *walk*, *run*, *jump*,
*dance* or *wave* picks the clip with a matching name. Models without animations are moved as a whole.

### Built in

* **Settings:** studio, street, room, park, desert, beach, ocean (underwater), space, inside the human
  body, volcano, lab, snow, each at day, sunset or night
* **Models:** a jointed person, car, ball, crate, rock, tree, building, rocket, apple, coin, bomb, heart,
  stomach, brain, planet, fish, phone, gum, bed, can, cube
* **Actions:** idle, walk, run, jump, fall, spin, shake, float, sink, shrink, grow, explode, launch,
  drop, approach, flee, slide, orbit, eat, wave, panic, sleep, dance
* **Cameras:** close-up, medium, wide, dolly in/out, orbit, low angle, top down, tracking, pan, crash zoom
* **Effects:** slow motion, x-ray, flash, shake, red alert, freeze frame, time-lapse
* **Music moods:** mystery, tense, upbeat, epic (generated, so royalty-free)

## Getting it

**Download `ClipCraft3D.exe`** from this repository's
[Releases](https://github.com/Bacon-Guyderp/Altdispenserapp/releases) page (releases named *ClipCraft 3D*).
It's a portable program for 64-bit Windows 10/11, so there's no installer and nothing else to install.
SmartScreen may warn about an unsigned download: choose *More info > Run anyway*.

Every push that changes `clipcraft-3d/` is built, tested and self-tested on Windows by
`.github/workflows/clipcraft-3d.yml`, which publishes the exe.

### AI scripts (optional)

Get an API key at [console.anthropic.com](https://console.anthropic.com/settings/keys) and paste it into
**Settings**. It is stored encrypted with Windows' own data protection. The model defaults to
`claude-opus-5-5` and can be changed in Settings. Without a key, use *Quick script*.

## Building it yourself

Needs [Node.js](https://nodejs.org) 20 or newer.

```
cd clipcraft-3d
npm install
npm start          # run it
npm test           # unit tests
npm run dist       # builds dist\ClipCraft3D.exe (run on Windows)
```

`ClipCraft3D.exe --selftest <folder>` imports a generated model, renders every setting, model, action,
camera and effect to contact sheets in that folder, then makes and exports a complete video and checks
the MP4. It exits with 0 when everything passed.

## How it works

```
main.js                 Electron main process: files, IPC, ffmpeg encoding, narration timing
preload.js              the bridge the window is allowed to use
src/main/tts.js         Windows voices (System.Speech via PowerShell); espeak elsewhere
src/main/audio.js       WAV I/O, synthesized SFX and music, ducking mix
src/main/ai.js          Claude storyboard writer (structured JSON output)
src/main/library.js     the model library (%APPDATA%\ClipCraft 3D\library)
src/shared/             storyboard format, validation and the offline Quick script writer
src/renderer/engine/    Three.js: people, props, settings, actions, cameras, captions, model loading
src/renderer/app.js     the UI
```

Frames are rendered one at a time (so exports are smooth even on slow PCs), composited with captions,
and piped to the bundled ffmpeg with the mixed soundtrack.
