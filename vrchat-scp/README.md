# SCP Foundation: Site-19, a VRChat world

A playable SCP Foundation facility for VRChat (PC and Quest). It has department offices, Light and
Heavy Containment, a full Class-D Containment Zone, and ten official SCPs. Eight of them can **breach**,
and players **recontain them by hand** with each SCP's own procedure.

![Floor plan](layout.png)

## The site

| Zone | What's there |
|---|---|
| **Entrance Zone** (spawn) | Lobby with the personnel console, site status board, site map and credits, plus a hallway of **department offices**: Administration / Site Director, Research, Medical (respawn point), Ethics Committee, Security (with a Level 3 Armory), Mobile Task Force Command, Containment Engineering and Archives / RAISA. |
| **Checkpoint A** | Level 1 gates into Light Containment. |
| **Light Containment Zone** | SCP-173, SCP-999, SCP-131, SCP-049, SCP-914, SCP-500 and a storage room. |
| **Class-D Containment Zone** | Behind a Level 2 gate off the Light Containment corridor. An access hall between two break rooms (BR-1, BR-2) opens into a tall lobby. **Stairs** lead up to the **CDC Viewing Room**, which looks down on the lobby through a long window and holds the cell-block console. Also: the CDC Armory hallway and Level 3 armory (stun guns), a gym, an open courtyard with **Cell Blocks A and B** (12 barred cells) on either side, a lounge, a cafeteria, a blackmarket dealer, an evacuation shelter, an item dealer, and, behind a Level 3 airlock, the **Class-E cells** and **solitary confinement**. |
| **Checkpoint B** | Level 3 gates into Heavy Containment. |
| **Heavy Containment Zone** | SCP-096, SCP-106, SCP-682 (in its acid vat) and SCP-939, plus a security post with gear. |
| **Pocket dimension** | Where SCP-106 takes its victims. |

Each SCP chamber has an **observation room** with a window into the cell, a plaque (class,
description and procedure) and a console showing the SCP's live status.

## The SCPs

| SCP | Class | When it breaches | How to recontain it |
|---|---|---|---|
| **SCP-173** "The Sculpture" | Euclid | Moves only while **nobody is looking**: it jumps toward the nearest player and snaps their neck. | Keep it in sight. While someone watches it, press **Restrain** on it 5 times. |
| **SCP-096** "Shy Guy" | Euclid | Wanders calmly. **See its face** and it screams, then hunts you down through every door. Looking at its face while it's in its cell breaches it too. | Never look at its face. Take the **Head Bag** from its observation room, sneak up while it's calm and press **Bag**. |
| **SCP-049** "Plague Doctor" | Euclid | Chases anyone it can see. Its touch gives you "the Pestilence": you die in 45 s unless you take **SCP-500**. | 4 **stun gun** hits sedate it for 30 s, then press **Escort**. |
| **SCP-106** "The Old Man" | Keter | Walks straight through walls and doors toward people. Its touch drags you to the **pocket dimension**: 8 exits, and only one leads back. | Stun guns do nothing. In SCP-106 Observation press **Broadcast Lure**. When it's back in its cell, press **Seal Containment** (you have 40 s). |
| **SCP-682** "Hard-to-Destroy Reptile" | Keter | Fast, deadly, regenerates. | 20 stun-gun hits (it heals 1 every 3 s) knock it down for 40 s. Then press **Acid Vat Recall** in its observation room. |
| **SCP-939** "With Many Voices" | Keter | Blind. It hears anyone **running** (or right next to it) and anything making noise. | Walk, don't run. Switch on a **Sound Decoy**, throw it into the cell, and press **Seal Cell** once 939 is inside. |
| **SCP-999** "Tickle Monster" | Safe | Harmless and happy. It wanders up to people and hugs them. | Hold **candy** and press **Give Candy**. It follows you, so walk it back into its cell. |
| **SCP-131** "Eye Pods" | Safe | Curious. They follow people around. | Press **Call**. They follow you, so walk them home. |
| **SCP-914** "The Clockwork" | Safe | Doesn't breach. | Put keycards in **Intake**, set the dial (Rough / Coarse / 1:1 / Fine / Very Fine) and press **Refine**. Fine upgrades a card by one level. |
| **SCP-500** "Panacea" | Safe | Doesn't breach. | Take a pill (pull the trigger while holding it) to cure SCP-049's Pestilence. |

**Breaches:** while random breaches are on, every 4–8 minutes one contained SCP breaches (the
first one comes 2–4 minutes after the instance opens). Keter SCPs are three times as likely as
Safe ones and Euclid SCPs twice as likely, with at most 3 out at once. A breach opens the cell
doors, sounds the siren, pulses every ceiling light red and posts an announcement. Breached SCPs
walk the halls, force open doors in their way and chase players.

**Dying** sends you to the Medical Department, or back to your cell if you're Class-D.

## Keycards and doors

Keycards are on the desks: Level 1 at reception, Level 2 in Research and Containment
Engineering, Level 3 in Security, Level 4 in MTF, and Level 4 and 5 in Administration. Hold a
card and press a door, or pull the trigger (click on desktop) while standing next to it. Each
door's reader shows its level, and its light shows the state: green open, red closed, orange
locked down.

| Door | Level |
|---|---|
| Offices | open (Administration 3, Armory 3) |
| Checkpoint A, Light Containment chambers | 1–3 |
| Class-D gate, Class-D cells, stairs to the viewing room | 2 |
| CDC Armory, Class-E airlock, Class-E and solitary cells | 3 |
| Checkpoint B, SCP-096 | 3 |
| Keter chambers and HCZ cells | 4 |
| Any checkpoint during lockdown | 5 |

SCP-914 can upgrade cards. Very Fine might also turn yours to scrap.

## Roles and consoles

* **Personnel console** (lobby): report as **Foundation staff** or as **Class-D**. Class-D start,
  and respawn, in a locked cell. Also mutes the siren or hides messages, for you only.
* **Site Director console** (Administration, Level 3): random breaches on/off, breach a random
  SCP or any specific one, facility **lockdown** (checkpoints seal and even SCPs can't break
  through, except 106), emergency recontain-all, and reset keycards and items.
* **Cell block console** (CDC Viewing Room, upstairs): open or close all Class-D cells.

## Setup

1. Create a **World** project in the VRChat Creator Companion (Worlds SDK 3.7 or newer, with
   UdonSharp, which VCC includes).
2. Import **`SCPFoundation.unitypackage`** with **Assets > Import Package > Custom Package**.
   (Or copy the `Assets/SCPFoundation` folder into your project's `Assets`.)
3. Unity asks **"Set up the SCP Foundation facility now?"**: click **Set it up** (or use
   **SCP Foundation > One-Click Setup**). It imports TextMeshPro's essentials, compiles the
   scripts, builds the scene `Assets/SCPFoundation/SCP Foundation.unity` and adds it to Build Settings.
4. **VRChat SDK > Show Control Panel > Builder > Build & Test**. For Quest, switch the build
   target to Android and upload again.

**SCP Foundation > Build Facility** rebuilds the site any time; it replaces the old
`SCP Foundation` object.

### Why it runs on Quest
No realtime lights or shadows: the `SCP/Surface` shader fakes the lighting, adds the floor-tile
and wall-panel grid in world space, and uses fog for depth. All the level geometry is marked for
static batching. The sounds are small synthesized clips (1 MB total), and there's one 1024×1536
map texture.

## Changing the facility

Everything about the layout lives in **`tools/make_layout.py`**: rooms, doors and their levels,
windows, which SCP is in which cell, every prop, keycard, item and console button. Run

```
python tools/make_layout.py        # writes Data/layout.json, the in-world map and layout.png
python tools/make_sounds.py        # regenerates the sound effects (needs numpy)
python tools/make_unitypackage.py  # repacks SCPFoundation.unitypackage
```

then **Build Facility** in Unity. `make_layout.py` checks the plan: every door has to sit on a
wall shared by two rooms, rooms can't overlap, and every room has to be reachable on the SCPs'
walking graph.

| Piece | File |
|---|---|
| SCP behaviour, breach and recontainment (all 8 breachable SCPs) | `Assets/SCPFoundation/Scripts/SCPEntity.cs` |
| Random breaches, lockdown, siren and red lights, status boards, announcements | `Scripts/SCPFacility.cs` |
| You: role, dying, Pestilence, pocket dimension, message display | `Scripts/SCPPlayer.cs` |
| Doors, checkpoints, cell doors and bars | `Scripts/SCPDoor.cs` |
| Keycards / equipment (stun gun, head bag, candy, decoy, SCP-500 pill) | `Scripts/SCPKeycard.cs`, `Scripts/SCPItem.cs` |
| SCP-914 | `Scripts/SCP914.cs` |
| Walking graph and path finding | `Scripts/SCPNav.cs` |
| Scene builder / one-click setup | `Assets/SCPFoundation/Editor/` |

### Multiplayer
Everything is synced. Whoever owns an SCP simulates it: they move it, pick its targets and run its
timers, and the state goes out to everyone. Ownership moves to whoever interacts with it. Each
player checks for themselves whether an SCP has caught them. Doors, keycard levels, decoys and
SCP-914's dial are synced too. Late joiners get the current state.

## Credits and license

Based on the **SCP Foundation** (https://scpwiki.com). Its content is licensed under
**CC BY-SA 3.0**, and so is this world's SCP-derived content. Articles used:
[SCP-173](https://scp-wiki.wikidot.com/scp-173), [SCP-096](https://scp-wiki.wikidot.com/scp-096),
[SCP-049](https://scp-wiki.wikidot.com/scp-049), [SCP-106](https://scp-wiki.wikidot.com/scp-106),
[SCP-682](https://scp-wiki.wikidot.com/scp-682), [SCP-939](https://scp-wiki.wikidot.com/scp-939),
[SCP-999](https://scp-wiki.wikidot.com/scp-999), [SCP-131](https://scp-wiki.wikidot.com/scp-131),
[SCP-914](https://scp-wiki.wikidot.com/scp-914) and [SCP-500](https://scp-wiki.wikidot.com/scp-500).
Each article's authors are listed on its page. The credits board in the lobby shows the same
attribution.

The models are simple shapes built from primitives. In particular, **the well-known SCP-173
sculpture photo is not used**: it isn't under the CC license. The plaque texts and procedures
are written fresh for this world, the layout is original, and every sound is synthesized.
