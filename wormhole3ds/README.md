# Wormhole3DS

A native Nintendo 3DS engine that plays **Portal (2007)** from **your own copy** of the game.

You copy the game folders from your PC installation onto the SD card. Wormhole3DS reads the
maps, textures and materials from those files, converts each map for the 3DS the first time
you play it, and runs it with its own engine code.

**No game content is included.** Wormhole3DS contains none of the game's maps, textures,
models, sounds or text, and it isn't affiliated with or endorsed by Valve. It reads only the
files you supply, so you need to own the game.

## Setting up

1. Install the Homebrew Launcher on your 3DS, if you haven't already.
2. Copy `wormhole3ds.3dsx` to `sdmc:/3ds/wormhole3ds/`.
3. Copy the game folders from your PC installation into `sdmc:/3ds/wormhole3ds/game/`:

   | From your PC (Steam: `steamapps/common/Portal/`) | To the SD card |
   |---|---|
   | `portal/` | `3ds/wormhole3ds/game/portal/` |
   | `hl2/`    | `3ds/wormhole3ds/game/hl2/` |

   Only the `*.vpk` files (`*_dir.vpk` and their numbered parts) plus any loose `maps/` and
   `materials/` folders are needed. You can leave out sounds, videos and binaries.
4. Start Wormhole3DS from the Homebrew Launcher and pick a map.

The first time you open a map it is converted on the 3DS. That can take from several
seconds to a minute. The result is saved in `sdmc:/3ds/wormhole3ds/cache/`, so later
loads are quick. Converted maps are marked with `*` in the map list.

### Converting on a PC instead (faster)

The converter also builds as a PC command-line tool:

```sh
make -C tools
tools/build/whmconv ".../Portal/portal" ".../Portal/hl2" --all --outdir out --tex 128
```

Copy the `.whm` files from `out/` into `sdmc:/3ds/wormhole3ds/cache/`. Use the same
`--tex` value as `texture_size` in `settings.txt`, or the 3DS will convert the maps again.

## Controls

| | |
|---|---|
| Circle pad | Move |
| C-stick (New 3DS), D-pad, or drag on the touch screen | Look |
| L / ZL | Primary portal |
| R / ZR | Secondary portal |
| B | Jump |
| A | Use, pick up or drop |
| Y (hold) | Crouch |
| START | Pause (restart the map, go back to the map list, or quit) |

The bottom screen shows the map name, the frame rate, the state of the portal device, and
any on-screen text from the map.

## Settings

The first run creates `sdmc:/3ds/wormhole3ds/settings.txt`:

| Key | Meaning |
|---|---|
| `texture_size` | Largest texture edge when converting: `64`, `128` (default, suits an original 3DS) or `256` (New 3DS). Changing it reconverts maps as you open them. |
| `look_speed`, `invert_y`, `fov` | Camera feel. |
| `portal_color_1`, `portal_color_2` | Rim colours of the two portals (hex `RRGGBB`). |
| `portal_clip_flip` | Troubleshooting. Set it to `1` if looking into a portal shows only the wall behind it. |

## What works

* **Files:** VPK archives (v1/v2), loose folders, and the ZIP pakfile inside each map (including per-map patched materials).
* **Maps:** BSP versions 19–21: brush geometry, displacements, lightmaps (packed into atlases and drawn with the texture at 2× overbright), translucent, alpha-tested and additive materials, and `%noportal` surfaces.
* **Textures:** VTF 7.0–7.5 in DXT1/3/5 and the common uncompressed formats. Only the needed mip level is read, and it is stored in the 3DS's tiled RGB565/RGBA4444 formats.
* **Movement:** Source-style player movement: acceleration, friction, air control, step-up, crouching and jumping, with collision against the map's brushes.
* **Portals:**
  * Placement checks the surface, nudges a portal to fit, keeps the two portals apart and respects `func_noportal_volume`.
  * You can see through portals, using stencil masking and a clip plane at the exit portal.
  * The player and carried boxes pass through, keeping their momentum. You can walk into a portal's opening even though the wall is behind it.
* **Map logic:**
  * The entity input/output system handles delays, firing limits, `!self`/`!activator`/`!player` and `AddOutput`.
  * `logic_auto`, `logic_relay`, `logic_timer`, `logic_branch`, `logic_compare`, `math_counter`
  * `trigger_once/multiple/hurt/push/teleport/changelevel`, `trigger_portal_cleanser`, `func_portal_detector`
  * `func_door`, `func_movelinear`, `func_brush`, `func_wall_toggle`, `func_button`
  * `point_template`, `env_entity_maker`, `point_teleport`, `point_servercommand`, `game_text`
  * `prop_portal` (the map's own portals), `weapon_portalgun` pickups
  * Floor buttons, pedestal buttons, and weighted cubes you can carry
* **Level changes:** `trigger_changelevel` and `changelevel` commands, carrying the player over relative to the landmark.

## Not done yet

* **Models.** MDL/VVD/VTX models aren't loaded yet. Cubes, buttons and the portal-device pickup are
  drawn as simple engine shapes. Other model props aren't drawn and have no collision, including
  doors built from models, elevators, turrets and decorations. Maps whose floors or doors are
  models can break.
* **Sound:** no sound, music or dialogue.
* **Missing gameplay:** energy balls, turrets, moving platforms on tracks, physics props other than cubes, and scripted scenes.
* **Saving:** no save games. Restarting a map from the pause menu or picking it from the list is the only way back.
* **3D effect:** the stereoscopic 3D slider has no effect (one eye is drawn).

## Status and testing

The engine core (filesystem, converter, collision, movement, portals and entity logic) is
plain C99 and is tested on a PC. `make -C tools test` builds a synthetic test map with
`tests/make_testgame.py`, converts it, and plays it headlessly: 48 checks under
AddressSanitizer. That map is an original test room, not game data.

**The 3DS build compiles, but hasn't been run on real hardware or an emulator yet.** If
something looks wrong on screen (textures upside down, the view through portals missing),
please report what you see.

## Building

* **3DS:** install [devkitPro](https://devkitpro.org/wiki/Getting_Started) with the `3ds-dev` group, then run `make` here. The output is `wormhole3ds.3dsx`.
* **PC tools and tests:** `make -C tools` and `make -C tools test` (needs gcc or clang, plus Python 3 for the test data).

CI (`.github/workflows/wormhole3ds.yml`) runs the tests and uploads the `.3dsx` as a build artifact.

## Layout

```
src/core/   portable engine: fs (VPK/ZIP/folders), kv (KeyValues), vtf, bspconv (BSP -> .whm),
            world (map loading + brush collision), game (movement, portals, entities)
src/3ds/    citro3d renderer and the 3DS front end (menus, input, settings)
shaders/    PICA200 vertex shader
tools/      PC converter (whmconv) and test build
tests/      synthetic test-game generator and headless gameplay tests
```
