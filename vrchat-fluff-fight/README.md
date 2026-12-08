# Fluff Fight: a VRChat world for beating up a fluffy yellow ball

![Fluffy](fluffy_preview.png)

**Fluffy** is a big fuzzy yellow ball with heavy-lidded blue eyes, a toothy grin and a teal
crown. It floats in the middle of a boxing ring and you beat it up. It works with friends, on PC and Quest.

* **VR:** just punch it. Your fists count when they hit at 1.6 m/s or faster. Controllers buzz on impact.
* **Desktop:** click it to punch. Grab a weapon and click to swing.
* **Weapons table:** foam bat (×1.5), **frying pan** (×2.2, *BONK*), rubber chicken (×0.7, *squeak*)
  and a pair of boxing gloves (×1.3).
* **Ball bin:** 8 dodgeballs to throw at it.
* Every hit squashes and wobbles it, sprays yellow fluff, pops up **POW! / BAM! / WHAM!** with the
  damage, and plays a punch sound plus a little "ow". Its eyes squeeze shut and its mouth goes "O".
  Now and then it complains in a speech bubble ("Hey! Watch the crown!", "I'm calling my lawyer!").
* It has **250 health** (bar over its head). At 0 it's **K.O.**: X eyes, spinning stars, it drops onto
  the mat, then pops back up at full health 6 seconds later.
* The **score board** shows its health, total hits, knock-outs, the biggest hit (and who landed it),
  plus your own hits, damage and best hit. **Reset Fluffy** brings it home and puts the gear back.
* It floats on a spring, so a hard hit sends it flying around the ring (invisible walls keep it in)
  and it drifts back. It keeps turning to stare at whoever's closest.

## Setup

1. Make a **world project** in the VRChat Creator Companion (Worlds SDK 3.7 or newer).
2. Import **`FluffFight.unitypackage`** (**Assets > Import Package > Custom Package**).
   If that won't import, close Unity, unzip `FluffFight-folder.zip` into the project folder (next to `Assets`) and reopen it.
3. Unity asks **"Set up Fluff Fight now?"**. Click **Set it up**, or run **Fluff Fight > One-Click Setup**
   later. It creates and saves the scene `Assets/FluffFight/Fluff Fight.unity` with everything built in.
4. If the VRChat SDK panel asks to **Setup Layers for VRChat** / **Set Collision Matrix**, click both.
5. **VRChat SDK > Show Control Panel > Builder > Build & Test**. To publish for Quest, switch the
   platform to Android and upload again.

**Fluff Fight > Build World** rebuilds everything into the open scene, replacing the old `FluffFight` object.

## How it's built

| Piece | File |
|---|---|
| The fluff: hit detection (VR hands, desktop click, dodgeballs), spring float, facing, squash, face, HUD, effects | `Assets/FluffFight/Scripts/FluffyTarget.cs` |
| Synced health, K.O. timer, hit counter, biggest hit, score board, reset | `Assets/FluffFight/Scripts/FluffManager.cs` |
| Weapons (tip tracking in VR, click to swing on desktop) | `Assets/FluffFight/Scripts/FluffWeapon.cs` |
| Builder: ring, room, Fluffy, gear, HUD. All meshes generated in code (7,000 fur strands, eyelids, crown, stars) | `Assets/FluffFight/Editor/FluffFightBuilder.cs` |
| Shaders: toon-lit, fur strands, fluff particles. No realtime lights or shadows needed | `Assets/FluffFight/Shaders/` |
| Sound effects, synthesized from scratch (no samples) | `tools/make_sounds.py` |
| Package builder | `tools/make_unitypackage.py` |

Networking: a hit is detected on the hitter's own client. The hitter takes ownership of the
ball (VRCObjectSync) and pushes it, then takes ownership of the manager, writes the hit and
serializes. Every client plays the hit effects when the hit counter changes.

To change the sounds, edit `tools/make_sounds.py` and run `python tools/make_sounds.py`
(needs numpy). Run `python tools/make_unitypackage.py` to repack.
