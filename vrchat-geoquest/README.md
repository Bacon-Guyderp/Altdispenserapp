# GeoQuest: North Carolina, a Quest-friendly GeoGuessr-style VRChat world

You're dropped inside a real 360° street-level photo from somewhere in **North Carolina**,
from the Blue Ridge to the Outer Banks. Look around, point at
the NC map, drop a pin and lock in your guess. Closer guesses score more (up to
5,000 points a round). It plays multiplayer with a live scoreboard and saves your best score.

**Places:** two kinds, both from Mapillary street-level imagery (CC BY-SA), and **every place is in
North Carolina**. Both lists are already harvested and committed in `Assets/GeoQuest/Data/locations.json`.
* **360° photos** (3,051): you stand inside the photo and can look all around. Mapillary only has
  360° imagery in 44 NC counties, mostly along I-40, I-77, I-95, US-17, the Outer Banks, Asheville and
  Raleigh/Cary. Each county is capped at 200 places so Wake doesn't take over.
* **Flat photos** (4,086 regular road photos, up to 60 per county, at least 1.5 km apart): shown on a big
  screen in front of the map. These cover all 100 counties, including Boone, Johnston and Duplin,
  which have no 360° imagery at all.

The **Photo type** button in the lobby cycles **Mixed**, **360° only** and **Flat only**.
`coverage.png` shows where the 360° places are. (For trick rounds from just over the border, harvest
with `--outside-fraction 0.25` and rebuild the map with `python make_nc_map.py --neighbor-towns`.)

**The map** is bare: North Carolina's 100 county outlines on a white background, with no names, towns or labels. The artwork is `tools/art/nc_county_outlines.png`, and `python tools/warp_outline_map.py` lines it up with real county borders and writes `NCMap.png`, so you have to know your state (`python make_nc_map.py --labels` brings the towns and labels back), and it zooms to 32×. Scoring is scaled to the state: `5000 × e^(−km / 90)`. That's
roughly 4,500 points at 10 km, 2,900 at 50 km and 500 at 200 km. The reveal tells you the
real town and the county, for example "Clayton, Johnston County, NC". Photos are
**streamed one at a time** with VRChat's Image Loading. The upload stays a few MB and
Quest memory stays flat however many places you add.

## How it's built

| Piece | File |
|---|---|
| Game loop, synced state, photo streaming, scoring, scoreboard | `Assets/GeoQuest/Scripts/GeoGameManager.cs` |
| Map: laser pointing (VR) or screen-centre aiming (desktop), zoom and pan, pins, reveal lines | `Assets/GeoQuest/Scripts/MapBoard.cs` |
| Per-player guess and score (VRChat Player Objects) | `Assets/GeoQuest/Scripts/PlayerGuess.cs` |
| Buttons | `Assets/GeoQuest/Scripts/GeoButton.cs` |
| One-click scene builder | `Assets/GeoQuest/Editor/GeoQuestWorldBuilder.cs` (menu **GeoQuest > Build World**) |
| 360° photo shader (sampled by view direction, no seam, unlit, works with single-pass stereo) | `Assets/GeoQuest/Shaders/` |
| World map (for a whole-world version) and lobby sky | `tools/make_world_map.py`, `tools/make_lobby_panorama.py` |
| Place harvesters and photo site builder | `tools/harvest_mapillary.py`, `tools/harvest_commons.py`, `tools/build_site.py` |
| NC county map (US Census + Natural Earth, public domain) | `tools/make_nc_map.py` |
| Hosting on GitHub Pages | `.github/workflows/geoquest-photos.yml` |

### Why Quest-friendly
* Everything is unlit, uses a few hundred triangles and has no realtime lights, shadows or post-processing.
* The map is a single 4096×2048 texture, compressed to ASTC 6×6 on Android.
* One 2048×1024 photo is in memory at a time. The previous one is disposed and mipmaps are skipped.
* TextMeshPro uses the mobile SDF shader.

## Setup

1. **Add your Mapillary token to GitHub.** The place list is already harvested and committed
   (`Assets/GeoQuest/Data/locations.json`). The workflow still needs the token to refresh photo
   download links, which expire after about 30 days, and to harvest more places later. In your
   GitHub repo, go to **Settings > Secrets and variables > Actions > New repository secret**.
   Name it `MAPILLARY_TOKEN` and paste the `MLY|...` client token from
   https://www.mapillary.com/dashboard/developers. Don't commit the token to the repo.
2. **Host the photos.** Under **Settings > Pages**, set the source to **GitHub Actions**.
   Then go to **Actions > GeoQuest photos > Run workflow**.
   A normal run downloads the committed places' photos (about 20–30 minutes), resizes each to
   2048×1024 and publishes them to `https://<you>.github.io/<repo>/`. Tick **harvest_more**
   to also search Mapillary and Wikimedia Commons for new places, which takes about an hour. GitHub Pages sites are capped at 1 GB,
   so the JPEG quality adapts to fit everything: about 110 KB per flat photo and about 170 KB per 360° photo at 7,137 places.
   Ask for fewer places for sharper photos, or more for more variety. Past roughly 8,000 the
   photos start looking rough. Later runs reuse the published
   list and the cached photos, and only add more.
   Photos are hosted on `github.io` because it's on VRChat's trusted image-host list, so
   players don't need *Allow Untrusted URLs*.
3. **Unity project.** Create a world project in the VRChat Creator Companion
   (Worlds SDK **3.7.0 or newer**, which is needed for Player Objects and persistence). Import
   **`GeoQuestNC.unitypackage`** with **Assets > Import Package > Custom Package**. Each workflow
   run publishes a fresh one at `https://<you>.github.io/<repo>/GeoQuestNC.unitypackage`, and you can
   build one locally with `python tools/make_unitypackage.py`.
   If the package won't import (no file list appears), use **`GeoQuestNC-folder.zip`** from the same
   place instead. Close Unity, unzip it into your project folder (the one containing `Assets`) so
   you get `Assets/GeoQuest`, then reopen the project.
4. **One-click setup.** After the import, Unity asks **"Set up GeoQuest now?"**. Click
   **Set it up**, or use **GeoQuest > One-Click Setup** later. It imports TextMeshPro's
   essentials, creates the scene **`Assets/GeoQuest/GeoQuest NC.unity`** with the whole world built
   in, saves it and adds it to Build Settings. The photo address is already filled in.
5. **Upload.** Build & Test on PC, then switch the build target to **Android** and upload the
   same world again for Quest.

You can re-run **Build World** whenever you harvest more places. It replaces the old `GeoQuest` object.

## The world
* **Hangout**: where you spawn. It's an enclosed room with couches, a wall map of NC and a **TV**.
  Paste a video link into the box under it and everyone watches together. Play/pause and stop are
  shared, and volume is per person. It uses AVPro, which works on PC and Quest. On Quest, direct
  video links are the most reliable. The green **Play GeoQuest** button takes you to the game.
* **Game area**: you stand inside the photo with the map table in front of you. A **6 m × 3 m NC
  map is on the floor behind you**, with a rack of 12 pins. Grab a pin and drop it on the floor
  map to set your guess. That works the same as pointing at the table map, and everyone sees the
  pins. On the reveal, a red beam marks the real spot on the floor map. **Reset pins** puts them
  back on the rack, and the **Hangout** button takes you back.
* Only people in the game area count as players, so friends chilling in the hangout don't hold up rounds.

## Towns and units
The reveal names the real town. `tools/annotate_towns.py` checks every place against official
US Census Bureau town boundaries (cities, towns, villages and census-designated places). A place
inside a town's limits shows that town, for example "Clayton". Anywhere else shows the nearest
town and the distance to its boundary, for example "2.1 mi from Kenly". The **Units** button
under the map switches every distance between km and miles. It's each player's own choice and is
remembered between visits.

## Categories
In the lobby, **Categories** opens a menu of four kinds of place. Switch any of them on or off,
and the choice combines with counties and Photo type:
* **Interstates & highways**: interstates, freeways, US highways and numbered NC routes.
* **Towns & cities**: town and city streets, neighbourhoods, shops and parking lots.
* **Country roads**: two-lane rural roads past fields, farms and a few houses.
* **Middle of nowhere**: deep woods, swamps and mountains with nothing around.

Every photo was looked at and sorted by what it shows (`tools/classify_photos.py`, using the
CLIP image model). A photo can be in more than one category, for example a country road that's
also in the middle of nowhere. `tools/annotate_categories.py` turns those photo scores into each
place's categories, and adds a category the map data (US Census roads and town limits) agrees
with (interstates, US highways and NC routes count as highways). Places harvested later without a photo score fall back to the map data alone; run
`classify_photos.py` on them to sort them by sight too.

## Hiding the boards
The **Boards** button under the map hides or shows the status, score and info boards so they
don't block the photo. It's each player's own setting and is remembered between visits.

## Round music
A song (`Assets/GeoQuest/Audio/RoundMusic.ogg`) plays in the game area while a round is on.
It pauses for each reveal and stops between games. It's silent in the hangout. The
**Music on/off** button under the map switches it off or on for you only, and VRChat
remembers your choice. To use another song, replace that file (keep the name) and run
GeoQuest > One-Click Setup again.

## If the VR laser is off
Controllers differ in which way they report "forward". Press **Fix laser aim** under the map,
point your controller at the red dot the way that feels natural, and pull the trigger. The laser
then follows your aim with both hands, and the setting is saved for your next visits.

## Picking counties
In the lobby, press **Counties** under the map to open the county menu. It lists all 100
counties in alphabetical order, 20 per page, with **Prev** and **Next** to turn pages. Press a
county to switch it on (green) or off (dark). The number beside each name is how many places
it has for the current Photo type. **All** and **Clear** set everything at once, so for a
single county press **Clear** and then that county. The choice is shared by everyone, and
counties that are off are greyed on the maps. The status board shows how many places your
choice leaves, and a game won't start with zero.

## How to play
* Press **START**. **Rounds** cycles 3/5/10, **Timer** cycles off, 30s, 60s, 120s, 180s and 300s, and
  **Photo type** cycles Mixed, 360° only and Flat only.
* VR: point a controller at the map and pull the trigger. Desktop: aim the screen centre at the map and click.
* Use **Zoom +** (it centres on your pin), **Zoom -** and the arrow buttons to place your pin precisely, then press **GUESS!**.
* The round ends when everyone has guessed or the timer runs out. The reveal shows the real spot,
  everyone's pins, distances and the photo credit. **Skip photo** rerolls a bad image.
* Score per round is `5000 × e^(−km / 90)`. Your all-time best total is saved with VRChat persistence.

## Credits and licences
The photos are by Mapillary contributors (CC BY-SA 4.0) and Wikimedia Commons contributors (CC BY / CC BY-SA / CC0 / GFDL). The
author and licence of each photo are shown in-world during the reveal and listed on the
Pages site (`index.html`). The map data is from the US Census Bureau and Natural Earth (public domain).

## Want the whole world instead?
Run `python harvest_commons.py --region world`, then pick `WorldMap.png` in the builder.
The builder reads the region from `locations.json` and switches the map bounds and scoring automatically.
