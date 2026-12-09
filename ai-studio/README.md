# AI Studio: photo and video generator

A web app for making AI images and videos from a text prompt. Type what you want,
pick a model, and press **Generate**. Results land in a gallery on your computer
where you can view, download, reuse prompts, or turn a photo into a video.

![Gallery](../docs/ai-studio-gallery.png)

## Run it

Needs [Node.js](https://nodejs.org) 20 or newer. There is nothing to install: no `npm install` step.

```
cd ai-studio
npm start
```

Open **http://localhost:8787**.

With no API key you can still try everything using the **Demo** models. They draw
placeholder art seeded by your prompt, so they are not real AI, but the queue,
gallery and downloads all work. For real results, add a key under **⚙ Settings**.

## Models

| Provider | Photos | Videos | Key |
|---|---|---|---|
| [Replicate](https://replicate.com) | FLUX.1 schnell, FLUX.1 dev (image-to-image), FLUX 1.1 pro, Stable Diffusion 3.5 Large, **any other Replicate model** | Kling 1.6, MiniMax Video-01, Google Veo 3, **any other Replicate model** | [API token](https://replicate.com/account/api-tokens) |
| [OpenAI](https://platform.openai.com) | GPT Image | Sora 2, Sora 2 Pro | [API key](https://platform.openai.com/api-keys) |
| Demo (offline) | Placeholder art | Animated placeholder | none |

Both providers charge per generation. Video costs much more than photos.

Keys can be entered in Settings (saved to `data/config.json`) or set as environment
variables before starting: `REPLICATE_API_TOKEN`, `OPENAI_API_KEY`.

To use a Replicate model that isn't in the list, choose **Custom Replicate model…**
and enter its `owner/name`. Model-specific settings go in **Advanced → Extra inputs**
as JSON, for example `{"guidance": 3.5}`. To add a model to the list permanently,
add an entry to `server/models.js`.

## Content filters

AI Studio adds **no content filter of its own**, with one exception: it refuses
sexual content involving minors, which is illegal everywhere. Everything else,
including adult content, violence and horror, is passed to the model as written.

Where a provider lets the app relax its filter, the app uses the least strict
setting that provider allows:

| Model | Setting sent |
|---|---|
| FLUX.1 schnell, FLUX.1 dev | `disable_safety_checker: true` (filter off) |
| FLUX 1.1 pro | `safety_tolerance: 6`, the most permissive (2 when a reference image is used, the provider's limit) |
| OpenAI GPT Image | `moderation: "low"` |

Some filters run on the provider's own servers and no app can turn them off:
Sora, Veo, Kling and MiniMax, and the usage policies of OpenAI and Replicate in
general. If one of those blocks a prompt, the app says so. For the most freedom,
use **Custom Replicate model…** with an open-weight model whose safety checker
you can disable (often `{"disable_safety_checker": true}` in Extra inputs).

## Features

* Photo and video modes, with aspect ratio, number of images, video length, seed and negative prompt (where the model supports them).
* Reference images: drop, paste or upload one to restyle a photo (FLUX dev / pro) or as the first frame of a video (Kling, MiniMax, Veo, Sora).
* **Animate this**: one click turns any photo in the gallery into the starting frame of a video.
* Several jobs can run at once, each with live progress and a Cancel button.
* Gallery with Photos/Videos filter and prompt search. Videos play on hover.
* Everything is saved locally in `data/` (`gallery.json` and `outputs/`). Provider links expire, so results are always downloaded.

## Settings

| Variable | Default | |
|---|---|---|
| `PORT` | `8787` | |
| `HOST` | `127.0.0.1` | Only this computer can reach the app. Set `0.0.0.0` to share it on your network, but note anyone who can reach it can spend your API credit. |
| `DATA_DIR` | `ai-studio/data` | Where the gallery, files and saved keys live. |

## Tests

```
npm test
```

The tests run the real server against a fake Replicate and OpenAI, so they need no keys and no network.

## Files

```
server/index.js        starts the server
server/app.js          HTTP API, job queue, gallery, settings
server/models.js       the model list and how each model's inputs are built
server/providers/      replicate.js, openai.js, demo.js
public/                the web app (plain HTML, CSS and JavaScript)
test/                  server tests
```
