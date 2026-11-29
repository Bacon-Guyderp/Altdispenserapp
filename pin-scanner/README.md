# Pin Scrapper Scanner

A web app that checks a Disney trading pin for scrapper signs from a single photo of its front.

* **Instant scan (on-device, about 0.2–0.4 s):** runs in the browser with no upload and no server.
* **AI inspection (optional, about 3–8 s, hard cap 10 s):** sends the photo to Claude's vision model for a
  close visual read, then combines its result with the instant scan.

## Use it

It's a static site with no build step. Serve the folder over HTTP. The camera needs `https://` or `localhost`.

```bash
cd pin-scanner
python3 -m http.server 8000
# open http://localhost:8000
```

It also works on GitHub Pages or any static host.

1. Tap **Live camera** and then **Scan now**, or **Upload / take photo**. You can also drag in or paste an image.
2. You get a risk score (0–100), a verdict (*Likely authentic*, *Suspicious* or *Likely scrapper*), a breakdown
   of each check, and specks circled on the photo.
3. For the AI inspection, open ⚙ settings and paste an Anthropic API key. The key stays in that browser's
   localStorage and is sent only to `api.anthropic.com`.

**Photo tips:** fill the frame with the pin, use a plain background and soft light, avoid glare, and hold steady.

## What the instant scan measures

| Check | Scrapper sign | How it's measured |
|---|---|---|
| Metal line crispness | soft, wavy or rough die lines | median 10–90% rise width across strong line edges |
| Enamel smoothness | dips, ripples, blotchy fill | local brightness spread inside enamel cells (lines excluded) |
| Specks & debris | dust, bubbles, specks in the enamel | pixels far from their surrounding ring, grouped into blobs |
| Color bleed | colors running across lines, muddy fills | enamel pixels that fall between two k-means palette colors |
| Color vibrancy | washed-out colors | mean saturation of the pin |

Photo quality (focus, glare, framing) is reported separately and lowers *confidence* rather than the score.
When the photo itself is blurry, the line-crispness check counts for half.

## Limits

This is a screening tool, not authentication. The thresholds are heuristics tuned on synthetic test images, not
a trained model calibrated on a labelled set of real pins. A front photo can't show backstamps, waffle pattern,
posts or weight. Use a high score as a reason to look closer, and don't treat a low score as a guarantee.

## Files

* `index.html`, `styles.css`, `app.js`: UI, camera and upload handling, rendering.
* `analyzer.js`: the on-device image analysis.
* `ai.js`: the optional Claude vision check (Claude Opus 5.5, low effort, structured JSON output, 10 s timeout).
  The [Anthropic SDK](https://www.npmjs.com/package/@anthropic-ai/sdk) is loaded from jsDelivr only when this
  check runs.
