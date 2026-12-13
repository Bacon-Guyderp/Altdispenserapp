# The Cabin: a rebuilt model and VRChat world from a LiDAR scan

**"The cabin"** is an iPhone LiDAR scan taken with 3D Scanner App (about 20,000 frames). This folder rebuilds it
as a clean 3D model at real-world scale, then turns that model into a VRChat world for PC and Quest. The cabin has three levels,
about 15.3 × 10.6 m and 9 m tall.

![Outside](exterior.png)
![The bedroom you arrive in](spawn-view.png)

## Downloads

From the [`cabin-world` release](https://github.com/Bacon-Guyderp/Altdispenserapp/releases/tag/cabin-world), rebuilt by
`.github/workflows/cabin-world.yml` whenever anything in `vrchat-cabin/` changes:

* **[Cabin.glb](https://github.com/Bacon-Guyderp/Altdispenserapp/releases/download/cabin-world/Cabin.glb)**: the model
  on its own (259k triangles, textures embedded, about 30 MB). It opens in Blender, Windows 3D Viewer and most 3D tools.
* **[TheCabin.unitypackage](https://github.com/Bacon-Guyderp/Altdispenserapp/releases/download/cabin-world/TheCabin.unitypackage)**:
  the VRChat world.

## What "rebuilt" means

| | Raw scan | Rebuilt model |
|---|---|---|
| Scale | metres, but turned 4.8° off the building's walls | **1 unit = 1 m**, squared up to the X/Z axes, ground floor at **y = 0** |
| Floors, walls, ceilings | lumpy, holed scan surface | **flat polygons exactly on each plane** (145 planes found), holes closed, corners meeting |
| Texture on them | the scan's photo atlas | **the same photos, re-projected** onto the flat surfaces: four 4096² atlases (floors, ceilings, X walls, Z walls) baked from the scan's original 8192² texture |
| Furniture and objects | part of one big mesh | kept as scanned (220k triangles; 70k for Quest), on the scan's **original texture, unchanged** |
| Triangles | 1.47 million | 259k |

**How the fixes work** (`tools/rebuild_geometry.py`):

* **Square up.** The walls' main direction, found from the scan's vertical triangles, is turned onto the X and Z
  axes. Height comes from the phone's gravity sensor, so up is already true.
* **Find planes.** In each of the six axis directions, triangles are grouped by how far along that axis they sit.
  Every group with at least 0.8 m² of scanned surface becomes a floor, ceiling or wall plane.
* **Rebuild each plane.** The plane's triangles are drawn into a 2 cm grid. Cracks are closed and specks dropped.
  Holes are filled when they're small or when a scanned object stands in front of them (the wall behind a shelf,
  the floor under a bed). A surface also continues up to 60 cm behind objects pressed against it. Openings with
  nothing in front of them stay open: windows, doorways, stairwells.
* **Close the corners.** Each edge that ends within 30 cm of a perpendicular plane is moved onto it, so walls reach
  the floor and ceiling and meet each other.

**How the texture is put back** (`tools/bake_model.py`, using Blender's Cycles): each flat piece gets its own UV
island, and for every texel a short ray finds the scan surface beside it and copies the scan's colour from its
original texture. About 30% of the rebuilt surface was never seen by the scan: corners that were closed up, floors
under beds, walls behind shelves. **`tools/inpaint_textures.py` repaints those spots with LaMa**, an open-source AI
inpainting model (Suvorov et al. 2022, Apache-2.0) that runs locally on the CPU. It continues wood grain, boards and
block walls into the gaps. The model only sees real scan pixels, and everything the scan did see stays exactly as baked.

**Known rough spots:** curved surfaces like round logs and pipes don't count as planes, so they stay as scanned.
Furniture keeps the scan's ragged edges. A few small floor gaps remain where nothing in the scan hints at the floor.

## Getting it into VRChat

1. **Create a world project** in the VRChat Creator Companion (any current Worlds SDK).
2. **Import `TheCabin.unitypackage`** with **Assets > Import Package > Custom Package**. If it won't import, unzip
   **TheCabin-folder.zip** from the release into the project folder (next to `Assets`).
3. **Build the scene.** Click **Build it** when Unity asks, or run **Cabin > Build World**. This creates
   `Assets/Cabin/The Cabin.unity` and adds it to Build Settings.
4. **Upload.** Open **VRChat SDK > Show Control Panel** and use **Build & Test** or **Build & Upload** on PC. For Quest,
   switch the build target to **Android** and upload again. The scene swaps in the Quest objects by itself.

| In the scene | What it is |
|---|---|
| `Architecture` | Floors, Ceilings, WallsX, WallsZ: the clean planes, each with its baked texture (4096 on PC, 2048 on Quest) |
| `Objects (PC)` / `Objects (Quest)` | Scanned furniture and objects at 220k / 70k triangles, on the scan's texture (4096 on both). The one not matching the build target is hidden and tagged EditorOnly, so it isn't uploaded |
| `Collider` | Invisible MeshColliders: the architecture (flat floors to walk on) plus the 70k objects |
| `Safety Floor` | An invisible box just under the ground floor |
| `Spawn` | A spot inside a ground-floor room, found automatically. To move it, edit `spawn` and `spawnYaw` in `Assets/Cabin/Models/world.json` and run **Cabin > Build World** again |

Everything uses one unlit, two-sided shader (`Assets/Cabin/Shaders/CabinUnlit.shader`) because the lighting is already
in the photos. There are no lights, lightmaps or post-processing, and the cabin takes five draw calls.
`Assets/Cabin/Editor/CabinImportSettings.cs` applies the import settings, so nothing needs setting by hand.

## Rebuilding from a scan

You get a scan's `.glb` from its share link (`https://m.3dscannerapp.com/m?id=...`): that page loads
`https://us-central1-dscanner-293216.cloudfunctions.net/api/models/<id>`, whose `glb` field is the download link. Then:

```
pip install bpy numpy pillow trimesh rtree opencv-python-headless shapely mapbox_earcut   # bpy is Blender as a module
python tools/rebuild_geometry.py the_cabin.glb work/          # about 30 s: planes, objects, spawn point
python tools/bake_model.py work/ Assets/Cabin                 # about 4 min: UVs, texture bake, export
pip install torch opencv-python-headless                        # then fetch big-lama.pt (link in the script)
python tools/inpaint_textures.py work/ Assets/Cabin --model big-lama.pt   # about 7 min: AI repaints unseen spots
python tools/make_glb.py                                      # Cabin.glb
python tools/make_unitypackage.py                             # TheCabin.unitypackage and TheCabin-folder.zip
```

The bake needs about 8 GB of memory at the default `--atlas 4096`.
