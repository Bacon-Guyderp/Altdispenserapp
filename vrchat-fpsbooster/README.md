# FPS Booster for VRChat worlds

A Unity plugin with two halves:

1. **An editor scanner and fixer** (`Tools > FPS Booster > Open`). It finds the usual reasons a VRChat world
   runs slowly and fixes most of them in one click.
2. **Runtime UdonSharp scripts** that keep the frame rate up while people are in the world: distance
   culling, room culling, a per-player Low/Medium/High quality menu, an opt-in mirror and **adaptive
   quality**, which steps down automatically when someone's FPS drops.

It works with the VRChat Worlds SDK 3 and UdonSharp 1.x (Unity 2022.3). The editor part has no hard dependency on
the SDK: it spots mirrors, pickups and Udon scripts by type name.

## Install

Copy `Assets/FPSBooster` into your world project's `Assets` folder. You also need UdonSharp, which the VRChat
Creator Companion includes, and TextMeshPro for the menu's text.

## 1. Scan and fix (editor)

Open **Tools > FPS Booster > Open** and press **Scan**. The window shows a score, scene stats (triangles,
estimated draw calls, materials, texture memory, realtime lights, mirrors) and every issue grouped by category.
Each issue has **Select** and a fix button. **Apply safe fixes** does all the low-risk ones at once.
Toggle **Quest / Android budget** for stricter limits. It's on automatically when the build target is Android.

| Category | What it checks | Fix |
|---|---|---|
| Static flags | Renderers that never move but aren't static (no static batching, no occlusion culling) | Batching + Occludee + GI + Reflection Probe static; Occluder only for big, opaque objects |
| Lights & shadows | Realtime point/spot lights, point-light shadows (6 renders each), soft shadows on Quest, forced pixel lights, small props casting realtime shadows | Set Baked, shadows off or hard, Auto render mode |
| Lighting & occlusion | Lighting never baked, Realtime GI on, occlusion culling not baked | Bake lighting, GI off, bake occlusion with VR-scale settings |
| Mirrors & cameras | Mirrors on at join, mirrors reflecting the whole world, cameras rendering to textures, realtime reflection probes | Off by default, players-only layers, disable, baked probes |
| Meshes & LODs | High-poly meshes without a LOD Group, skinned meshes updating offscreen, Read/Write on models | Add a cull-only LOD Group, offscreen updates off, Read/Write off (skipped for meshes that colliders or particles need) |
| Colliders | Mesh colliders with thousands of triangles | Reported only. Replace them with primitive colliders. |
| Materials & shaders | Materials used by many non-static objects without GPU instancing, desktop shaders on Quest | Enable instancing, switch Standard to VRChat/Mobile/Standard Lite |
| Textures | Over the size budget, uncompressed, no mipmaps, Read/Write on, no Android ASTC override | Cap size, compress, mipmaps, Read/Write off, ASTC 6×6 (5×5 for normal maps) |
| Audio | Long clips not streamed, decompress-on-load, PCM, stereo clips used only as 3D sound | Streaming or compressed in memory, Vorbis, force mono |
| Animators | Animators that keep animating off screen | Cull Update Transforms (skipped when there's no renderer to see) |
| Particles | Huge max-particle counts, high-quality world collision | Cap, medium collision quality |

Fixes to scene objects can be undone with Ctrl+Z as one step. **Texture, model and audio import changes can't be undone**,
so commit your project to version control first. Fixes that might change how things look or behave (baking
lights, LOD culling, mirror changes, objects with a nearby Udon script) are never part of "Apply safe fixes".
Apply those one at a time.

**Best order:** apply safe fixes → review the static flag fixes → *Bake lighting* → *Bake occlusion* → scan again.

**Pre-upload check:** when you build or upload from the VRChat SDK panel, a quick scan runs. If it finds critical
issues, it asks whether to upload anyway. To turn it off, uncheck **Tools > FPS Booster > Check before upload**.

Other menu items: **Add LOD culling to selection** and **Bake occlusion culling**.

## 2. Runtime scripts (Udon)

All of these run separately for each player and sync nothing over the network, so they add no network traffic.

### Quality menu: `FPSBoosterQualityMenu`

**Tools > FPS Booster > Create Quality Menu** builds a wall panel in front of the scene view with
Low / Medium / High, Auto-adjust and Mirror buttons and a live readout. It's wired to every distance culler,
shadowed realtime light and mirror in the scene. Then fill in which objects each preset toggles:

| Field | Low | Medium | High |
|---|---|---|---|
| Distance cullers (`Culler Scales`) | 0.5× distance | 0.75× | 1× |
| Shadow lights | no shadows | hard shadows | as set in the scene |
| `Low Only` (cheap stand-ins, such as a skyline backdrop) | on | off | off |
| `Medium And High Only` (props, foliage, particles) | off | on | on |
| `High Only` (post-processing, fancy effects) | off | off | on |

**Mirror:** it's always off when someone joins. The button cycles *Off → Players only → Full*. Assign a
players-only copy of your mirror (Reflect Layers: Player + MirrorReflection) to **Mirror Low**, and the full one to **Mirror High**.

**Adaptive quality** (on by default): once a second it measures FPS. After 5 seconds below 85% of the target
(72 in VR, 60 on desktop, both adjustable), it first drops a full mirror to players-only, then lowers the preset one step.
After 30 seconds at the target, it tries one step back up, but never above the player's own choice. If a step up
drops the frame rate again within 20 seconds, it waits twice as long before trying again (up to 5 minutes), so it doesn't
keep switching back and forth.

The player's preset and auto-adjust choice are saved with VRChat persistence and restored on their next visit.

Button events, for your own `FPSBoosterButton`s or UI: `SetLow`, `SetMedium`, `SetHigh`, `NextPreset`,
`ToggleAdaptive`, `CycleMirror`, `MirrorOff`, `MirrorLow`, `MirrorHigh`.

### Distance culling: `FPSBoosterDistanceCuller`

Select objects such as props, decorations or distant buildings, then use **Tools > FPS Booster > Add Distance Culler for selection**.
Targets farther than **Cull Distance** from the player's head are hidden. Optionally, set a distance per target in **Custom Distances**.
It checks 16 targets per frame (adjustable), so hundreds of targets cost almost nothing. **Hysteresis** stops
objects at the edge from flickering.

* **Renderers Only** (default): only renderers turn off. Scripts, colliders and audio keep working.
* Untick it to deactivate whole GameObjects, which also stops their particles, lights, animators and Udon.
* Tick **Targets Move** if targets move at runtime.

Unlike a LOD Group, which culls by screen size, this culls by real distance. That's good for groups of small props
that each still cover a few pixels.

### Room culling: `FPSBoosterZone`

Select a room's objects and use **Tools > FPS Booster > Add Room Zone around selection**. This creates a trigger box
around them, and they're only drawn while the player is inside it. Use **Hide While Inside** for the reverse, for example hiding
the whole outdoor terrain while players are in a closed building. Leaving waits **Exit Delay** seconds, so walking
along a doorway doesn't flicker. For L-shaped rooms, add several trigger colliders to the same object.

Don't put the zone object itself, or any of its parents, in its own lists, because that would turn off its trigger.

## Files

| File | What it does |
|---|---|
| `Editor/FPSBoosterScanner.cs` | All the checks and fixes |
| `Editor/FPSBoosterWindow.cs` | The FPS Booster window and menu items |
| `Editor/FPSBoosterBuildCheck.cs` | Pre-upload check (compiles only with the VRChat SDK) |
| `Editor/FPSBoosterMenuBuilder.cs` | One-click quality menu, distance culler and room zone |
| `Scripts/FPSBoosterQualityMenu.cs` | Presets, mirror toggle, adaptive quality, saved settings |
| `Scripts/FPSBoosterDistanceCuller.cs` | Time-sliced distance culling |
| `Scripts/FPSBoosterZone.cs` | Trigger-based room culling |
| `Scripts/FPSBoosterButton.cs` | Interact button that sends an event |
