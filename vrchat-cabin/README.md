# The Cabin: a VRChat world from a LiDAR scan

A walk-around VRChat world made from **"the cabin"**, an iPhone LiDAR scan taken with
3D Scanner App (about 20,000 frames). It's a two-storey cabin, roughly 15 × 12 m with a loft,
and you arrive in a ground-floor room. It works on PC and Quest.

![Cabin cutaway](cutaway.png)
![View from the spawn point](spawn-view.png)

## Getting it into VRChat

1. **Create a world project** in the VRChat Creator Companion (any current Worlds SDK).
2. **Import the package.** Download **[TheCabin.unitypackage](https://github.com/Bacon-Guyderp/Altdispenserapp/releases/download/cabin-world/TheCabin.unitypackage)**
   and import it with **Assets > Import Package > Custom Package**.
   It's rebuilt by `.github/workflows/cabin-world.yml` whenever anything in `vrchat-cabin/` changes. If the package
   won't import, unzip **TheCabin-folder.zip** from the same release into the project folder (next to `Assets`).
3. **Build the scene.** Unity asks **"Build the cabin world now?"**. Click **Build it**, or run **Cabin > Build World**
   later. This creates `Assets/Cabin/The Cabin.unity` and adds it to Build Settings.
4. **Upload.** Open **VRChat SDK > Show Control Panel**, then **Build & Test** or **Build & Upload** on PC.
   For Quest, switch the build target to **Android** (File > Build Settings) and upload the same world again.
   The scene swaps to the Quest mesh on its own when you switch.

## What's in the scene

| Piece | What it is |
|---|---|
| `Cabin (PC)` | The scan cut down from 1.47M to **300k triangles**, with a 4096² texture |
| `Cabin (Quest)` | Cut down to **90k triangles**, with the texture at 4096² ASTC 6×6 (about 10 MB). The scan's texture is thousands of tiny islands, and at 2048² they blur into each other. On PC this copy is hidden and tagged EditorOnly, so it isn't uploaded (and the PC copy isn't uploaded on Quest) |
| `Cabin Collider` | An invisible copy of the 90k mesh as a MeshCollider, so you walk on the scanned floors and stairs and bump into the walls |
| `Safety Floor` | An invisible box just under the ground floor, in case the scan has a hole you'd fall through |
| `Spawn` | A spot in a ground-floor room, found automatically (see below) |
| `VRCWorld` | Scene descriptor. Respawn height is 10 m below the floor |

Everything uses one unlit, two-sided shader (`Assets/Cabin/Shaders/CabinUnlit.shader`). The scan's lighting is
already baked into its texture, so there are no lights, shadows, lightmaps or post-processing, which keeps
it light on Quest. The whole cabin is one draw call per platform. `Assets/Cabin/Editor/CabinImportSettings.cs`
applies the import settings (no materials, 32-bit indices, texture sizes and formats) so nothing needs setting by hand.

## Rebuilding from a scan

`tools/prepare_scan.py` turns any 3D Scanner App `.glb` export into these assets in about two minutes:

```
pip install bpy numpy pillow trimesh rtree      # bpy is Blender as a Python module
python tools/prepare_scan.py the_cabin.glb [--pc-tris 300000] [--quest-tris 90000] [--texture 4096]
python tools/make_unitypackage.py                # writes TheCabin.unitypackage and TheCabin-folder.zip
```

* **Decimation** uses Blender's collapse decimator, which keeps the UVs and copes with a scan's holes.
  MeshLab's quadric decimation was tried and threw long spikes across rooms on this scan.
* **The spawn point** is a point on the ground floor where rays cast in 12 directions all hit a wall within 8 m
  and a ray straight up hits a ceiling, so it's inside. Of those points it takes the one farthest from any wall,
  facing the longest open view. To move it, edit `spawn` (x, y, z in the scan's metres) and `spawnYaw` (degrees)
  in `Assets/Cabin/Models/world.json`, then run **Cabin > Build World** again.
* To get a scan's `.glb`, open its 3D Scanner App share link (`https://m.3dscannerapp.com/m?id=...`). The page
  loads `https://us-central1-dscanner-293216.cloudfunctions.net/api/models/<id>`, whose `glb` field is a
  download link.
