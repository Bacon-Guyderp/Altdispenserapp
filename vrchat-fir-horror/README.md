# Fir Warning: a Quest-friendly VRChat horror world about animatronic talking trees

The singing Douglas firs were recalled after "the incident". Tonight one of them got up, and it only moves
while nobody is looking at it. Get through six rooms, solve each one's puzzle to unlock the next, and lead
the tree to the furnace. Made for two players, about 45 minutes. Everything is fullbright or lit by your
own "lantern" (no realtime lights), so it runs on Quest.

## Rattlebone Manor: a separate world, a mansion of gags

A second world built from Fir Warning's parts: the same voiced skeletons, gags, captions and buttons, with **no
trees in it at all**. There's no hunting tree, no tree wallpaper and no tree props; the mansion has its own
wallpapers and floors. It comes as its own package, `RattleboneManor.unitypackage`, with a one-click setup (see Setup below). The
setup creates its own scene, `Assets/FirHorror/Rattlebone Manor.unity`, and you upload it as its own world.

* **The way in:** you start on the front lawn, outside the gate. A path between flower beds and lamp posts leads up
  to the porch and the open front doors. The house is brick, with lit windows, a slate mansard roof, chimneys and
  dormers, and a crenellated stair tower at the east end.
* **The rooms are big:** 10 x 11 m (the secret rooms 6 x 11).
* **The house** has four floors: the basement, the ground floor, upstairs and the attic. Each has a corridor (with a
  red runner, lamps, framed skull portraits and a name plate over every door) and **seven small rooms on each side**.
* **Three wings** stand behind it, joined by a lamp-lit garden path from each building's garden door (the west end of
  its ground floor). The East and Far Wings are seven floors tall and the Tribute Wing is **32 floors tall**, each
  with six rooms down each side of every corridor, and **every room has its own secret room right next door**:
  * **the East Wing:** hobbies, a spa, science, food, an office, weather and the ocean
  * **the Tribute Wing:** unofficial fan tributes to real franchises (see below)
  * **the Far Wing:** a haunted floor, sports, music, travel, animals, history and space
* **In all: 608 rooms and 561 secret rooms.**
* **Every room has at least three skeletons and two gags:** its host, and two more either side of the rug (press
  them all). That's 3,507 voiced, captioned skeletons and 2,338 voiced gags. Each room has its own wallpaper or panelling, its own floor, a rug, a
  chandelier, furniture to suit it, a window (above ground), and its title on the back wall.
* **The stairs** are in the tower at the east end of each corridor. Each flight runs east up the north half of
  the tower to the next floor; walk back along that floor's walkway to its corridor. To go down, go along the
  walkway and round the far end. **The manor directory** (on every landing, and in the foyer by the door)
  teleports you to any floor or back to the front lawn.
* **The foyer** has the founder's portrait, and a board that counts the **secret rooms you've found**. It's your
  own count, out of 561.
* **The Tribute Wing** is done the way Fir Warning did its fan rooms:
  * Each room names the franchise it celebrates on its sign: Super Mario, Sonic, Zelda, Pac-Man, Tetris,
    Minecraft, Pokemon, Among Us, Portal, SpongeBob, Scooby-Doo, the Simpsons, Ben 10, Bluey, Star Wars,
    Jurassic Park, Ghostbusters, Back to the Future, Shrek, Toy Story, Doctor Who, Star Trek, Stranger Things,
    LEGO, Monopoly, Batman, Spider-Man, the Turtles, Dungeons and Dragons, and more (84 in all) on its first seven
    floors.
  * Its 25 floors above those add 300 more, a floor to a theme: retro arcade games, console classics, modern
    games, party and puzzle games, platform games, racing and sports games, adventure and RPG games, building and
    sandbox games, multiplayer party games, animated movies (two floors), Saturday morning cartoons, kids' TV, sci-fi,
    adventure movies, monster movies, spies and detectives, sports legends, game shows, board games, storybooks,
    myths and legends, musicals, robots and machines, and anime (384 franchises in all). The tribute directory has
    three columns of buttons so all 32 floors fit on the landing wall.
  * Each also says "an unofficial fan tribute; not affiliated".
  * The people in them are skeleton fans and cosplayers, and the jokes are new: no logos, likenesses or catchphrases.
  * Each tribute room's secret room is a deeper cut: the warp pipe, the special stage, the cake that was real
    after all...

The house's rooms:

| Floor | North side (west to east) | South side (west to east) |
|---|---|---|
| The Basement | Wine Cellar, Boiler Room, Laundry, Pantry, Workshop, Bowling Alley, Cold Storage | Furnace Room, Bone Storage, Old Gym, Pipe Organ Bellows, Lost and Found, Echo Chamber, Dungeon |
| The Ground Floor | Library, Music Room, Billiards Room, Study, Portrait Gallery, Trophy Room, Tea Room | Cloakroom, Parlour, Dining Room, Foyer, Kitchen, Ballroom, Conservatory |
| Upstairs | Master Bedroom, Nursery, Bathroom, Dressing Room, Linen Closet, Sewing Room, Sleepover Room | Guest Room, Twins' Room, Room of Mirrors, Clock Room, Snoring Room, Reading Nook, Phone Room |
| The Attic | Trunk Room, Dollhouse Room, Costume Closet, Telescope Room, Model Train Room, Artist's Studio, Drafty Corner | Bat Loft, Box of Boxes, Old Toy Room, Maid's Quarters, Room Nobody Remembers, Storm Window, Attic Stairs Landing |

### Moving about

You run faster than in most VRChat worlds and you can jump. Running is 7 m/s (VRChat's default is 4), walking is
3 m/s (default 2), and a jump lifts you about 0.8 m: onto the lava stepping stones, or over a bowling ball. To change
the numbers, select **Player movement** in the scene and edit its FirMovement fields. They're set for each player
on their own computer, so nothing about it is synced.

At the far end of every corridor (all 50 floors), a gold **BACK TO THE STAIRS** button on the end wall takes you
straight back to the start of that corridor, on the landing by the stairs and the directory. On ground floors it's
beside the garden door.

### Sound

Every sound in the manor is spatial: a 3D AudioSource (Spatial Blend 1) with its **Spatialize** box ticked and a
**VRC Spatial Audio Source** on it,
so you hear each skeleton, gag and game from where it is. The spatial component uses each AudioSource's own volume
curve and range (Near = the AudioSource's Min Distance, Far = its Max Distance, Gain 0 dB), so nothing reaches further
or plays louder than before. The builder sets all of this, so there's nothing to tick by hand. The teleport whoosh
moves to where you land before it plays, and the all-secrets-found fanfare plays where you're standing, so you still
hear both.

### Games

**A room has a game only when one suits what it's about, and no two rooms play the same one.** Each room's game is one of fifteen
kinds, set up with its own mix of rules, and it has its own name. A plaque beside the scoreboard says how it's played.
Some rooms have a hand-picked game (bowling in the Bowling Alley, basketball on the courts, the code breaker in the
Library). The rest get a game only if a word in the room's name or description matches one (a kitchen gets stacking plates, a
ghost room a ghost shooting gallery, the ocean rooms sharks or fish); rooms nothing fits have no game. Among the kinds
that fit, the least-used one is picked, to keep them about even. About 420 of the 607 rooms have one.

| Kind | What changes from room to room |
|---|---|
| Bowling / skittles | 3, 4, 5, 6, 9 or 10 pins in different set-ups, 1 to 3 balls, long or short lane, bumpers |
| Toss | 1 to 3 targets (further ones score more), tubs, buckets on stools or hoops on poles, moving targets, 3 or 5 things to throw, short or long throw |
| Hoops, penalties, mini golf | hoop height, line distance, a sliding hoop; goal width, a goalkeeper, long shots; six obstacle courses, three hole positions |
| Whack-a-mole | 4 to 9 holes, slow to fast, 20 to 45-second rounds, bombs (-2), a golden one (+3) |
| Shooting gallery | 3 to 7 targets, slide speed, round length, skeletons you mustn't hit |
| Copy the tune | 3 to 6 pads, first tune 1 to 3 notes, tempo, play it back BACKWARDS |
| Shell game | 3 to 6 cups, 5 to 12 swaps, shuffle speed |
| The floor is lava | 5 to 9 stones, zig-zag, slalom, staircase or scattered, stones that slide, beat-the-clock courses |
| Pairs | 6 to 16 tiles, flip-back time, a turn limit, a peek at the start |
| Tower | 5 to 10 blocks, plates, planks, tall blocks or little cubes, a gold line to reach, big or small build spot |
| Quick draw | 1 to 3 lamps (hit the green one's button), 1 to 5 rounds averaged, short or long wait, a yellow fake-out |
| **New:** Lights out | 3x3 to 5x5 lamps; a press flips a plus, an X, or its row and column; edges that wrap; easy to hard |
| **New:** Code breaker | 3 to 5 pegs, 3 to 7 colours (never fewer than pegs), 6 to 10 guesses, repeats or not. The board tells you how many are right and how many are close |

* **Sharing:** only the five big physics games (bowling, the courts, the goal and the golf green) are synced,
  so everyone sees the same balls and pins. That's 19 synced objects in the whole world, which keeps Quest happy.
* **Everything else is local:** each player plays their own round, with their own score. Balls in local games
  reset for you alone.
* **Quest:** a game's scripts only run while you're in its room, like everything else in the room.

### The secret rooms

In the house there are nine, hidden between rooms and behind walls; in the wings, every room has one.

**Each secret door now opens with a puzzle.** It's on a table in the front corner of the room next door, by the
hidden door, with a clue on the wall above. Nine kinds take turns, and every room's answer is its own:
* **Candles:** light four coloured candles in the order the clue gives.
* **Books:** pull out the three books with the founder's little white skull on the spine. A wrong book puts them all back.
* **Busts:** turn three skull busts until they all stare at the hidden door.
* **Levers:** set four levers up or down like the picture.
* **Clock:** set the clock to the hour on the calendar.
* **Chimes:** play a five-note tune on coloured chimes.
* **Switches:** find three tiny switches hidden around the room.
* **Skull:** find the missing skull somewhere in the room and put it back on its plinth.
* **Coloured digits:** four coloured numbers are hidden around the room; type them into the keypad in the clue's
  colour order.

A wrong candle or chime starts that puzzle again. The Bone Vault keeps its keypad (the founder's year), and the
secret-secret room opens with the marked books. Each opens from something in a neighbouring room that's
not quite right; press it and the door slides out of the way. Each player finds each secret for themselves
(nothing is synced). Every secret room has its own skeleton host, two gags and a gold plaque. The doorman's line,
the librarian's warning about the red book, the founder's portrait and the tour guide's last line are all hints.

<details><summary>Where the house's nine are (spoilers)</summary>

| Secret room | Floor | How to get in |
|---|---|---|
| Smugglers' Tunnel | The Basement | a candlestick that doesn't quite sit straight (candlestick), in the Wine Cellar |
| Bone Vault | The Basement | the year it all began (keypad), in the Dungeon |
| Hidden Reading Room | The Ground Floor | an odd red book (bookcase), in the Library |
| Butler's Secret Office | The Ground Floor | the clock at midnight (grandfather clock), in the Dining Room |
| Ghost's Bedroom | Upstairs | a smudge on the mirror (mirror), in the Dressing Room |
| Panic Room | Upstairs | the portrait's eyes (painting), in the Phone Room |
| Secret Observatory | The Attic | a loose brick in the chimney breast (fireplace), in the Telescope Room |
| Secret Stage | The Attic | the armour's raised visor (suit of armour), in the Old Toy Room |
| Secret Secret Room | The Attic | a book called 'not a secret' (bookcase), inside the Secret Observatory |

The Bone Vault's keypad wants the year on the founder's portrait in the foyer (1847).

In the wings, each secret room opens from the room just west of it, by one of the same eight ways in (the keypads
want the same year).
</details>

### Quest

Rattlebone Manor is built to run on Quest as well as PC:
* **Lighter skeletons:** a fifth of the original's vertices (`Models/skeleton_parts_lite.txt`, from
  `tools/mansion/make_lite_skeleton.py`).
* **Room-by-room sleeping:** each of the 569 rooms sleeps unless you're in it, or passing it in the corridor. That
  means its skeletons, gags, furniture, puzzle, game and secret door are switched off, so standing in a room only
  that room is drawn and about 25 scripts run.
* **Smaller voices on Quest:** there are about 5,800 voice lines (eight and a half hours). They're recorded with the
  silence trimmed off, and on Quest they import as telephone-quality speech (8 kHz, Vorbis quality 0.1: about 63 MB in
  all) where PC gets 16 kHz. That alone still left the Android build at 132 MB, over VRChat's 100 MB limit, so the
  Quest upload keeps only the hosts' lines (about 30% of the speech): while building for Android,
  `Editor/FirQuestVoices.cs` takes the gags' lines and the extra skeletons' lines off their sound sources in the copy
  of the scene that's uploaded, so those clips aren't in the Quest download. The gags still move and show their text,
  the saved scene and the PC upload keep every line, and nothing needs rebuilding. `FirQuestVoices.QuestKeeps` chooses
  what Quest keeps (h: hosts, x0/x1: the extra skeletons, g0/g1: gags).
* **No realtime lights or shadows.** Fullbright materials with GPU instancing, ASTC textures on Android, static
  batching for everything that doesn't move, and a 220 m draw distance.
* **Synced balls and pins never sleep,** so their sync is never lost.

To upload for Quest, switch the build target to Android (File > Build Settings) and upload the same scene again.

### How it's built

* **The rooms:**
  * The house's rooms are in `tools/mansion/rooms.py`.
  * The two other skeletons in every room are in `tools/mansion/extras/*.txt`: each one is the room's title,
    then a role, a voice and a line. Each gets a bone for a surname, a colour and a routine.
  * The wings are in `tools/mansion/wings/*.txt`, one line per thing (the format is at the top of the WINGS section
    of `gen.py`). The walls, floors, routines and ways into the secret rooms are picked for them.
  * Run `python tools/mansion/gen.py` to write
  `Assets/FirHorror/Data/mansion.txt` (it also checks that every material, style, voice and routine exists, and
  that nothing mentions a tree).
  * Then run `python tools/make_voices.py --mansion` to record the 5,845 lines into `Audio/Mansion/` and add their
    captions.
  * They're recorded with the silence trimmed off (15% shorter), at 16 kHz, and Unity compresses them harder than the
    rest (FirAudioImport: 8 kHz on Quest), so the world stays small enough to upload.
* **The textures:** `tools/mansion/make_textures.py` draws the manor's own (a skull damask, stripes,
  panelling, parquet, checker tiles, stone, slate and a neutral carpet). Then run `python tools/bake_textures.py`.
* **The builder:** `Editor/FirMansion.cs` builds the house: grounds, floors, rooms, secret doors, the stair
  tower, the roof and the directories. Every room is built in its own frame (south rooms are turned round), so
  one routine furnishes them all.
* **The new scripts:**
  * `Scripts/FirSecret.cs`: a secret door with a giveaway prop.
  * `Scripts/FirSecretTally.cs`: the foyer's count.
  * The keypad is Fir Warning's `FirCodeLock`, which now also tells the count.
  * `FirCuller` can now take a height band, so each half of each floor sleeps (hosts, gags, furniture and secret
    doors) unless you're on it. That leaves about 50 per-frame scripts awake instead of 3,305.
* **The games and puzzles:** `Editor/FirMansionGames.cs` builds them. Their scripts are `FirBallGame`, `FirWhack`,
  `FirSimon`, `FirShells`, `FirLava` and `FirPuzzleLock`. Their sounds are in `Audio/Mansion/sfx_*.ogg` (made with
  ffmpeg: sine notes, a noise burst for the pins).
* **The test:** `bash tools/sim/run_mansion.sh` builds the manor in the simulator and runs its checks:
  * it walks from the lawn through the gate and the front door, into every room, up every flight of stairs,
    and along the garden path to every wing
  * it checks every room has at least three skeletons, none of them in the way in
  * it presses every skeleton and gag
  * it plays every game
  * it solves every secret-room puzzle (reading each keypad's code from its hidden digits), and walks into every secret room
  * it uses every directory and checks the culler
  * it checks that nothing tree-like is in the world
  * its fixed counts were written for the 25-floor manor, when every room had a game; it hasn't been re-run
    since the Tribute Wing grew to 32 floors and games became theme-only, so update those counts before you next run it

## The lobby (the start room)

* **North wall:** the title, the story, how to play, a status board, **START** (starts a game, or joins
  one that's running) and **RESET**.
* The lobby is a safe room: the tree never comes in, and it stays lit during the game.
* **West wall:** a small button to the **systems check room**. It has the 11 script tests that prove
  UdonSharp is running in your build. Press them all; each says PASS or FAIL.

## The game

Until someone presses START, the map is an open, lit museum of gags. START pulls everyone into the first
room. The map goes dark, so you only see by your lantern. Every exit is locked until its room's puzzle is
solved, 12 jump-scare trees arm, and the hunting tree starts at the far end.

| Room | Puzzle |
|---|---|
| Gift Wrap Hall | Find 5 batteries, then press the power box by the exit |
| Rainbow Hall | 4 glowing numbers are hidden in the hall. Type them in rainbow order (red, yellow, green, blue) |
| Toy Workshop | 4 numbered notes give an order. Press the toys on the exit panel in that order |
| Chimney Lounge | Find 4 ornaments, then hang them on the bare tree |
| Talent Show | The stage manager's memo: performers on stage, then seats in the house (the babies don't count) |
| The Bone Yard | Open 3 gas valves, then pull the furnace lever. The tree goes into the fire, and you escape |

The codes and the toy order change every game. Each room's task board, by its door, tracks your progress.

**The hunting tree** freezes whenever any player has it near the middle of their view with nothing in the
way. Otherwise it walks toward the nearest player, through the doorways, faster in later rooms. You hear a
heartbeat as it gets close. If it reaches you, a tree face fills your view and you're sent back to the
room's entrance while it backs off. **Throw a toilet at it** (there are 12 around the map) to stun it for
6 seconds. A wrong code or toy also earns you a tree in the face. Random whispers and rustles play behind
you.

## The Root Cellar: the horror expansion

Through the doorway in the lobby's east wall is a potting shed with its own START. It's a second,
harder game, separate from the first (both can even run at once).

| Room | Puzzle |
|---|---|
| The Greenhouse | Find 4 seed packets, then plant them in the big pot |
| The Sawmill | Numbers carved into 4 stumps glow red, yellow, green and blue; type them in that order |
| The Tool Room | 4 notes give an order; press the tools on the lock in that order |
| The Generator | Find 3 fuses, then fix the fuse box |
| The Woodchipper | The foreman's code: how many skeletons work the night shift, then how many saw blades hang in the sawmill. Both trees go into the chipper |

* **Two hunting trees:** the second wakes up when you reach the Tool Room.
* **The lights fail:** for a moment every so often.
* **Also:** 10 more jump scares, 10 toilets, and 12 skeletons on the night shift.

## Boneanza Park: the amusement park

The **Station** board in the lobby (by the west wall) teleports you to the park, and there's a "Back to
the lobby" button by the park gates. Future far-off areas get Station buttons too.

* **5 working rides:** you sit in a seat (a VRChat station) and get carried along; jump to get off.
  * the big wheel (its gondolas stay level)
  * the carousel (horses bob)
  * the spinning teacups
  * a drop tower that climbs, hangs and drops, with a scream
  * a ghost train whose carts loop through a pitch-black shed full of things that jump out
* **In step for everyone:** the rides move by the server clock, like Bonetown's wanderers, so every player
  sees the same thing.
* **30 skeletons, each voiced:**
  * snack vendors, game booths (ring toss, test your strength, dunk the skeleton) and a ticket seller
  * a fortune teller, a juggler, a clown and a balloon seller
  * ride operators, plus riders on the wheel, the carousel and the teacups
  * 8 wanderers: kids racing round the teacups, their parent chasing them, and visitors
* **20 gags** (`Data/park_gags.txt`) along the fences, and **7 always-armed jump scares** (5 on the ghost
  train).

## Precinct 206: deadpan cop comedy

Reached from the Station: an original police-station gag area in the spirit of the deadpan spoof films.

* **35 gags** (`Data/precinct_gags.txt`). Signs, frames and talking trees: the "take a number" sign stuck
  on 7 since 1987, the crime map with one pin, the evidence that's still warm, the officer of the month
  (the coffee machine)...
* **The rooms:** a front desk, the bullpen, a line-up of five identical trees, an interrogation room
  (the suspect is a vending machine), the chief's office, a briefing room, the evidence locker and a
  holding cell.
* **14 skeleton cops,** each voiced, in police caps:
  * Sgt. Marrow at the front desk, Detective Femur grilling the vending machine, and Captain Sternum.
  * Radius tailing Ulna, who knows he's being tailed.
  * Vertebra in endless hot pursuit of Pelvis round a desk.

## Pine Pete's Pizza Palace: the night shift

Reached from the Station: an original take on the haunted-pizzeria genre, with Christmas-tree mascots.

**The night.** Press START in the security office (at the back, through either staff hall).
* **The goal:** survive from 12 AM to 6 AM, about 4.5 minutes.
* **The animatronics:** three of them creep from the stage toward your doors, room by room, and you can
  see them in the building.
  * Pine Pete (chef hat) comes down the west side.
  * Holly (bow) comes down the east.
  * Sprucey (drum) picks a side.
* **Doors:** close a door when one is in it, and it goes back to the stage. Leave it open and it gets you.
* **Lights:** a door light shows who's there.
* **Cameras:** the 6 camera buttons show who's where on the monitor.
* **Power:** doors and lights drain it. Keep both doors shut and it runs out after about 3.5 minutes; then
  the doors open, the lights die, and Pete comes.
* **The jump scare:** only players inside the office see the face when someone's caught.
* **The voicemail:** the office phone plays a 48-second message from the last night guard (he's a
  skeleton now; unrelated, probably), with captions.

**By day:** a dining room, the stage, a party table, an arcade, the counter, the kitchen and Parts &
Service. There are 7 voiced staff and guests (one of them mops the dining room) and 12 gags.

## Pixel Hollow: a retro pixel-RPG zone

Reached from the Station: an original, gentle pixel-RPG adventure. It has blocky trees, a checkerboard
path, an inn, a shop and skeleton villagers.

* **Three encounters block the path:** a Shy Pinecone, a Grumbling Stump and a Nervous Lamp.
  * Each has a battle menu: BONK, CHAT (three things to say each round), SNACK and PARDON.
  * Say the right things and its FRIENDSHIP fills; then PARDON makes a friend, and it steps aside.
  * BONK sends you back to the start; PARDON too early doesn't work.
  * The text types itself out, RPG-style.
* **A tile gate:** tapping a tile flips it and its neighbours. Light them all to open it.
* **Each player has their own adventure:** your monsters step aside, and your gate opens, only for you.
* **Also:** a sparkling save point, a chest (with a smaller chest inside), and 10 gags.
* **An original skeleton duo at Castle Cardboard:** lanky lighthouse-keeper Captain Lumen (raincoat,
  knit hat, lantern) and tiny Sir Rattleton (saucepan helmet, cardboard armour, wooden sword). Each
  has their own line, plus their combo act, *The Quest*.

## The Test Annex and Blocklands

Two more Station destinations, both original takes on their genres.

**The Bonewell Testing Annex** is a white-panelled test lab. PROCTOR, a deadpan announcer, speaks
(voiced, captioned) as you enter each test.
* **Test 1:** the door is a locked fake; step into the purple portal and out of the green one, over the wall.
* **Test 2:** carry the test crate onto the floor button to open the door.
* **Test 3:** the crate is behind glass. Take a portal to it, carry it back through, and put it on the
  button. TESTING COMPLETE lights up (the sign is the reward).
* **Shared crates:** they use object sync, so everyone sees the buttons and doors the same. A RESPAWN
  CRATE button sends them home.

**Blocklands** is a blocky voxel meadow.
* **Mining:** press blocks in the quarry to mine them; ore glows.
* **Building:** press the floating ghost markers on the plot to build with what's in your pocket. The
  second layer needs a block underneath.
* **Shared world:** the world is synced for everyone; your pocket is your own. RESET WORLD puts it all back.
* **Also:** cube-headed skeleton villagers, blocky sheep, square wheat, and 8 gags across the two areas.

## The Cold North: meme parodies

A small snowy Station destination of affectionate parodies of famous open-world RPG memes, all in new
wording.

* **The cart:** ride it round the road. The passenger says: "Hey. You. You're finally awake. Oh. You're
  a skeleton too. Never mind."
* **The guards** wear horned helmets:
  * "I used to wander like you. Then I took a pine cone to the knee."
  * "Let me guess. Someone stole your pine roll."
  * A Bone District snob.
* **The shopkeeper** has a bucket on his head and can't see you.
* **The gags:**
  * a skeleton shouts *FIR! ROH! DAH!* and a tree flies off
  * a giant swats a skeleton into orbit
  * a wheel-of-cheese avalanche
  * a horse that decides the cliff is a road

## The Mystery Hut: a roadside tourist trap in the woods

A Station destination: an original take on the small-town-mystery genre, set at night among trees
that are (literally) watching.

* **The exhibits,** each voiced and captioned by the owner's recorded tour:
  * a six-legged squirrel (two legs taped on), Bigfoot's toenail, and a rock that looks like a rock
  * a "genuine unicorn" (a goat with a cone), and the mirror of truth
  * a shrinking tree, a head in a jar, and a bottomless pit you can drop a pebble into
* **The secret:**
  * 4 signs in the woods are written in a letter-shift code, and a decoder board in the hut explains
    how to read them.
  * Decoded, they give the keypad code by the bookcase, which swings open (per player).
  * Behind it is a secret room: a journal, a weirdness detector, floating books, and furniture on the
    ceiling.
* **The people:** owner Marrowby (bowler hat, cane), Pip at the gift shop (everything is a mug), a
  tourist and his kid ("Dad, it's a goat"), and a lumberjack.
* **Outside:** a garden gnome that pops out of a bush, and a lake monster that is very obviously a
  cardboard cutout.

## The later Station stops

All original takes on their genres, each with voiced skeletons and gags (`Data/more_gags.txt`):

* **The Redemption Inn:** a cheerful hotel somewhere very warm. A radio-voiced host, a bartender, a
  bellhop, a musical number ("The Redemption Song") and an elevator that only goes down.
* **The Speed Zone:** a checkered track with boost pads, springs, rings to collect (with a counter),
  a runner who laps it forever, a coach and an exhausted skeleton at the finish.
* **The Platform World:** floating platforms, bonk blocks that pop coins, two pairs of warp tubes,
  a cloud you can ride and a flagpole at the end.
* **North Carolina:** the Blue Ridge, the Outer Banks with a banded lighthouse, wild ponies,
  longleaf pines with cardinals, sweet tea, a Venus flytrap, the first flight over the dunes, and a
  barbecue shack where Vern and Kay argue about vinegar against tomato.
* **The Digital Circus:** a big top inside a computer, with a TV-headed ringmaster, performers, a mime
  in his box, floating shapes, an EXIT that drops you back at the entrance, and the void.
* **The Skits:** 10 rapid-fire stick-figure skits in a white room.
* **The Corn Flakes Room:** a giant bowl, a talking cereal box, a chef, a swimmer, and 9 corn flake jokes.

## The second batch of Station stops

More original takes on favourite genres, plus two real places. Each has voiced, captioned skeletons:

* **Crystal Cove:** a beach town with a temple in the cliff (a four-armed statue), warp pads up the
  cliff, a donut shop, crystal skeletons with gems in their ribs, and a fusion dance that goes wrong.
* **Critter Meadow:** tall grass where a critter jumps out, a lab with three starter critters, a critter
  center, a gym, a battle arena (the trainer's critter is a rock) and a rival who runs laps.
* **The Shadow Below:** a classroom whose supply closet opens on a dark world to explore: cliffs on a
  glowing path, the Glimmerwood, a candy field, floating cards, a tile-puzzle gate, a castle town with the
  Chess King, a shop, a jester, and a roaring pillar of light. Wake up to get back.
* **Ink Plaza:** walk on the turf to ink it in your colour (per player, with a score), ink pads, a
  dripping tower, squid-kid skeletons and an ink cannon.
* **The Dread Depths:** a space cave with energy orbs, a high-jump pad up to a ledge, a morph tube, a
  bounty hunter in her suit, a jelly in a jar, a save station and a talking computer.
* **Hero's Glade:** a sword that won't come out, pots, a chest (with a smaller chest inside), chickens
  you should not hit, a fairy, an old man's cave and a heart container.
* **Honeycomb Hollow:** notes to collect up a climbable hill, a jigsaw piece at the top, a bear with a
  bird in his backpack, a rhyming witch's lair and a mole.
* **Dragon Shore:** gems to collect, a glide pad on a tower, crystal dragons to free, a dragonfly, an
  egg thief, and a sheep that becomes a butterfly.
* **Hero Tower:** a superhero team's headquarters, a hammer nobody has tried to lift, a gauntlet that
  snaps, and a scene after the credits.
* **Gloom City:** night-time rooftops, a vigilante on a gargoyle, a flying hero circling the skyline, a
  clown villain, a butler, a reporter, and the bone signal.
* **Myrtle Beach:** the boardwalk, a big wheel you can ride, pancake houses #47, #48 and #49, mini golf
  with a volcano, a beach shop, saltwater taffy, shag dancers and a fry-stealing seagull.
* **Boone, NC:** King Street, a bluegrass porch, a swinging bridge between two peaks, the rock where the
  snow falls up, a ski slope, a steam train you can ride, fog, and fall colours.
* **The Dachshund Room:** sleepy doxies, portraits, a sausage couch, the longest dachshund in the world
  (still arriving), a hot dog costume, stairs (the stairs win), a race, and a dachshund skeleton.
* **Extremely Christmas:** an enormous tree, a train round it you can ride, Santa Bones on his throne,
  the workshop, a sleigh and reindeer, a snowman, cocoa, a gingerbread house, giant candy canes, far too
  many lights (and a switch for more), presents all the way down, snow, and a carol on the console.

## Cellbound (1955): a tribute room

A room dedicated to the MGM cartoon by Tex Avery and Michael Lah, built from original skeleton scenes
(no frames or artwork from the film). A plaque reads out what the film is. The cell has its door left open,
tally marks, a hole and the spoon that dug it. Crawl into the tunnel and you come out behind the warden's
TV, in his living room, where the escaped convict is hiding inside the set. Press the remote and he has to
act out whatever is on: the news, a cowboy show, a cooking show and a dance party (per player).

## Even more rooms

* **Three fan rooms** (unofficial tributes, each with a plaque saying so). Original skeleton gags about the
  kinds of videos each creator makes: no likenesses, logos or catchphrases, and nobody plays the creator.
  * **The Markiplier Room:** a let's-play corner with a screaming streamer, a superfan, a jump-scare
    monitor, door A and door B, and a heist vault.
  * **The Flamingo Room:** lawn flamingos everywhere, a FREE ADMIN button (it sends you back to the start), a
    troll door, a dancing flamingo, "the floor is lava" and a blocky obby.
  * **The Ryan Trahan Room:** a penny you can trade up (paperclip, pencil, bicycle, car), a road-trip map, a
    vlogger, a hitchhiker and a donation jar.
* **The Scream Room:** a scream booth and meter, a screaming choir on the console, a screaming goat, a
  kettle, a rubber chicken, a void to scream into, and a famous painting with more bones.
* **The Inventors' Backyard:** a rollercoaster in the garden that vanishes the moment Mom pulls in, a big
  sister, a secret-agent gnome, and a shrink ray next door.
* **The Notebook School:** a middle school drawn on lined paper, with lockers, the cursed cheese, a gym rope
  and a basement band.
* **The Seabed Town:** kelp, bubbles, a jellyfish field, the Crusty Clam burger shack (with a flying burger),
  a rock house, a glass dome and a starfish.
* **Battle Island:** a bus flying round on a balloon, a storm that closes in, a chest, a supply drop, ramps,
  and dancing skeletons.
* **Site Bone (the SCP room):** a containment facility in the style of collaborative online horror fiction,
  with brand-new anomalies:
  * the sock dryer, the polite void, the too-comfortable chair, the duck that knows your name, and a vending
    machine that only sells spoons
  * BONE-999, a door that always leads to the lobby
  * a breach alarm and a records terminal

* **The Interdimensional Garage:** a cranky genius, an anxious assistant, a thingamaflux, a TV that picks up
  other dimensions, and a green portal to a world of dimensions: the sideways one, the sandwich one, the
  pink garage, a galactic market and a flying saucer to ride.
* **Splashbone Water Park:**
  * **The Bone Bowl,** a bowl slide: climb the tower and sit in a raft. It goes down an enclosed tube into
    the rim of a big striped bowl, spirals two and a half times down to the middle, drops through the hole
    and splashes out into a pool.
  * A wave pool, a lazy river with inner tubes to ride, a giant tipping bucket, a snack shack and a
    lifeguard.

* **The Chris and Tripp Show:** a room recreating Episode 1's five scenes (the kitchen on fire, the crime
  scene, the office, the dark, the couch), with the episode's own dialogue. Every line is cut from the
  episode's audio (`tools/make_chris_tripp.py`) and captioned. Each set has a PLAY SCENE button, and the
  whole script is on the wall.

## 40 new skeletons and 15 new moves

There are 40 more skeletons, each with its own colour and voiced gag:

| Where | How many |
|---|---|
| The original rooms' free wall spots | 18 |
| Doormen by the lobby's south door | 2 |
| Bonetown picnickers | 4 |
| New Bonetown wanderers | 4 |
| The Root Cellar's night shift | 12 |

The 15 new moves are twirl, boo lunge, salute-and-march, head off, moonwalk, jumping jacks, head spin,
robot, deep bow, air guitar, chicken dance, rattle-shiver, peekaboo, can-can and limbo.

## Bonetown: the expansion

Go through the doorway in the lobby's west wall to reach a sunny little town where the skeletons live.
It's an original take on the life-sim genre, and none of it is scary.

* **10 residents at home**, each with a voiced gag:
  * Mint is just moving in, and Peach dances with a broom.
  * Lavender is sleepy, Coral works out, Sky composes songs, and Navy hides from the landlord.
  * Rust runs the Snack Shack, and Olive reads the news (a ticker rolls the headlines).
  * Cream keeps tripping over the rug, and Plum keeps eating.
* **10 wanderers** stroll, jog and play tag round the plaza and the fountain: Lime, Amber, Turquoise,
  Crimson, Cocoa, Neon, Magenta, Ivory, Denim and Bubblegum. Press one to say hi, and it stops, turns to
  you, waves and talks, then carries on. They're harmless and walk right through you. Where they are
  comes from the server clock, so everyone sees them in the same place with no network traffic.
* **The Bonetown Band** is Scarlet, Cobalt, Emerald and Mustard, on the bandstand. Each has its own line,
  and the console has 4 combo acts: The Squabble, Town Band, The Proposal and the Bonetown Finale.
* **22 more gags** (`Data/town_gags.txt`): signs, frames, pop-ups, spinners, waddlers and talking trees.
* That's 24 new skeleton colours. The game's tree never goes to Bonetown.
* **Bonetown is bigger** (98 x 130 m, under one sky). It wraps round the Marrow Arms, whose grounds sit
  behind a hedge with three gates. Lanes lead out of the old town's west end:
  * **Main Street (south):** a bakery, Skull Cuts (the barber), a toy shop, the post office, the Boneplex
    cinema, Cafe Calcium, a florist, and an empty shop to lease. Also the town hall with a clock tower
    (and the mayor), a market, a bus stop where Patience has waited since 1962, and a park behind the
    shops with a duck pond, a pigeon man and a merry-go-round you can ride.
  * **Clavicle Avenue (north):** houses with fences and mailboxes, Bonetown Elementary (with a bell), the
    library (shh), the fire station (the ladder goes up), a farm with a scarecrow and a cow skeleton, and
    a lookout hill.
  * 19 new voiced, captioned townsfolk, 6 gags, and 6 more wanderers: a postie, a jogger, a kid on a
    scooter, a dog walker and two tourists.
* **The Marrow Arms** (through the doorway in Bonetown's west wall) is an apartment building with
  grounds of its own:
  * **Outside:** brick walls with lit windows, an awning and the building's name over the door, and a
    front yard with a for-rent sign. Round the sides are parking with two cars, a back yard (a dumpster
    with a raccoon in it, a washing line and a shed), and a north yard with a pool, a vegetable patch and
    a basketball hoop.
  * **Ground floor:** a lobby (clock, mailboxes, a lift that has never gone up), a hallway, 7 flats, a gym,
    a common room and a laundry.
  * **Second floor:** a ramp from the yard to an open balcony with flats 8-11, and a side walkway round
    to the roof.
  * **The roof terrace:** a water tower, a garden (with Gerald the tomato), a telescope, a barbecue, an
    open-mic corner and string lights.
  * **12 residents** live their own days on the Bonetown clock (a day is 12 minutes). Their walks are
    worked out on a graph of doorways, the ramp, the balcony and the roof:
    * Clavicle works out, Mortimer plays sad guitar all night, Granny Tibia waters plastic plants and
      knocks on Mortimer's door at 11 pm, and Coccyx works from home.
    * Ribsy gossips, Phalange cleans the clean, Scapula teaches a dance class nobody comes to, and Femur
      the superintendent fixes the lift (and the water tower).
    * Upstairs: Humerus does open-mic comedy on the roof, Mandible grows one tomato, tiny Stapes
      stargazes, and Hyoid is still moving in (box 37 of 200).
  * A caption over each head says what they're doing ("on the way: ..." while walking). Press one and
    they stop and talk, captioned, for everyone. It all comes from the server clock, so everyone sees
    the same day with no network traffic.
* **Captions everywhere:** every voiced skeleton shows what it says under its name while it talks, and
  combo acts show each line on their button (`Data/captions.txt`, written by `make_voices.py --captions`).

## Bonetown, inside

Every Main Street shop is furnished (`Editor/FirTownInteriors.cs`): the counters sit further back so each shop has
a real floor, and each has its own fittings. The bakery has bread racks, an oven, a cake case and a table. Skull
Cuts has two barber chairs with mirrors. The toy shop has shelves of toys, a rocking horse and balloons. The post
office has PO boxes, parcels, mail sacks and a queue rope. The Boneplex has a popcorn machine, a candy case and
film posters. Cafe Calcium has tables and an espresso machine, the florist has buckets of flowers and hanging
baskets, and the empty unit for lease has dust sheets, a ladder and paint cans. The solid buildings are opened up
with a door and a room inside:
* **The town hall:** a council chamber on a raised floor.
* **The school:** a classroom with desks, a chalkboard and a skeleton model.
* **The library:** bookcases and a reading table.
* **The fire station:** a spare engine, a pole, lockers and coats.
* **The barn:** hay, stalls and chickens.
* **The three houses on Clavicle Avenue:** a living room and a kitchen in each.

## The expansion

Every Station area has a new wing through a doorway in its far wall (and a shortcut button beside its
entrance; inside each wing, buttons go back to the entrance and the lobby). Each wing has 3 new voiced,
captioned people and 3 new voiced gags, and many have something to collect. 42 wings in all
(`Editor/FirExpansion*.cs`, voices in `tools/make_voices.py` AREAS3, `Audio/More`):

The Grand Ballroom (Inn) · Loop Canyon (Speed Zone) · Cloud Kingdom (Platform World) · The Outer Banks (North
Carolina) · Backstage (Digital Circus) · The Writers' Room (Skits) · The Cereal Aisle (Corn Flakes) · The Moon
Temple (Crystal Cove) · Critter Cave · The School Library (Shadow Below) · Ink Tower Stage · The Reactor Core
(Dread Depths) · The Sunken Shrine (Hero's Glade) · The Great Hive (Honeycomb Hollow) · The Dragon Hatchery ·
The Training Room (Hero Tower) · The Rooftops (Gloom City) · The Boardwalk Arcade (Myrtle Beach) · The Mountain
Trail (Boone) · The Dog Park (Dachshunds) · The Toy Workshop (Extremely Christmas) · The Warden's Office
(Cellbound) · The Fan Art Gallery, The Pool Party, The Road Trip (the fan rooms; unofficial tributes, fans and
crew only) · The Whisper Room (Scream Room) · The Rocket Garage (Inventors' Backyard) · The Cafeteria (Notebook
School) · The Kelp Forest (Seabed Town) · The Storm's Edge (Battle Island) · Containment Wing B (Site Bone, three
new anomalies) · The Invention Shed (Garage) · The Wave Pool and Lazy River (Water Park) · Behind the Scenes
(Chris and Tripp; crew and a fan) · The Midway (Boneanza Park) · Evidence and Interrogation (Precinct 206) ·
The Kitchen (Pine Pete's) · The Old Ruins (Pixel Hollow) · The Observation Deck (Test Annex) · The Mines
(Blocklands) · The Mead Hall (the Cold North, through a tunnel in the mountain) · The Deep Woods (Mystery Hut).

## The new rooms (and rideable rides)

Twenty-nine more Station stops (`Editor/FirRooms.cs`, `Editor/FirRooms2.cs`, `Editor/FirRooms3.cs`, `Editor/FirZoo.cs`, `Editor/FirOrlando.cs`; voices in `tools/make_voices.py`
ROOMS, `Audio/Rooms`; `make_voices.py --rooms` re-records just these). The Station board is seven across now (71 stops). The
cartoon rooms are original takes on a kind of show: new names, new characters and new jokes, with no logos,
theme songs or catchphrases. Every person is voiced and captioned, and every gag speaks.

* **The Cutaway House** (a cartoon family sitcom): the living room, a scheming baby, a dog writing a novel, a
  giant rooster and a cutaway.
* **Yellowville** (a yellow cartoon town): the family house, a power plant, the tavern, a donut shop, a couch gag.
* **The Spooky Mansion Case** (teen mystery-solvers and a van): a hallway of doors, a haunted dining hall, an unmasking.
* **Paper Mountain Town** (a cut-out paper mountain town): paper houses, a bus stop, an angry mob, a cardboard cow.
* **Four Oaks, NC**: Main Street, the water tower, four oaks, a cotton field, the Bentonville Battlefield marker,
  the I-95 sign, sweet tea, the old depot and ten acorns to collect.
* **The Dino Sing-Along Studio** (a kids' TV dinosaur show): Dudley the Dinosaur, a treehouse, a toy chest.
* **The Back Rooms**: 60 by 60 metres of yellow wallpaper, damp carpet and humming lights in a maze.
* **The Quiet Town, 1962** (a black-and-white small-town sheriff show): the sheriff's office, the barber, a pond.
* **Castaway Island** (shipwrecked castaways): the wreck of the S.S. Sardine, huts, a coconut radio, a bamboo car.
* **The Wishing Hills** (friendly storybook dragons): a wishing stone, a rainbow, a castle on a cloud.
* **The Kitchen Counter Theatre** (singing vegetables): a radish, a squash, a pea choir and an onion on a giant counter.
* **The Clubhouse on the Hill** (a cartoon clubhouse): a gizmo picker and a garden.
* **The Suspicious Starship** (a crew with one impostor): the emergency button, vents, wiring, a medbay scan.
* **The Meme Museum**: five skeleton memes behind velvet ropes and a statue of the first meme.
* **Orlando, Florida**: two **roller coasters** (Gator Gulch, the family one, and the Storm Chaser: a 30 m
  lift, about 70 km/h at the bottom of the drop), two **dark rides** (the Haunted Orange Grove, with trees that
  jump out, and Mission: Space Coast), **swan boats** on the lake, an **observation wheel**, an orange grove, a
  gator pond and the I-4. Orlando is the only room with rides.
* **Monster Choir Island** (singing monsters): four monsters on singing pads, each with its own part, a castle, eggs.
* **The Shifting Bureau** (a brutalist bureau of strange objects): floating desks, a black pyramid, a red phone.
* **The Dark Lake** (a writer lost in a lakeside town at night): the diner, a lighthouse, shadow figures, ten
  manuscript pages to find.
* **The Spectrum Squad** (five colour-coded teen heroes): the command centre, the mentor in a tube, clay goons, and
  a statue of their five-vehicle giant robot.
* **The Bone Dry Cafe**: a counter, an espresso machine, pastries, tables, a sofa. Wing: the Roastery.
* **The Dreamy Star Hills** (a round puffball hero): round hills, a little castle, a warp star, a cake. Wing: the Cloud Kitchen.
* **The Brawl Arena** (an everyone-versus-everyone fighting game): a floating stage, platforms, stands, items. Wing: the Trophy Hall.
* **The Glitch Show** (a cartoon being eaten by a glitch): a bright set, glitch blocks, a small hero with a sock
  puppet. Wing: the Corrupted Set.
* **The Rhythm Battle Stage** (arrow-rhythm rap battles): giant speakers, four arrows, a rapper versus a rock-star dad.
  Wing: the Back Alley Stage.
* **The Pony Meadow** (talking ponies): a library tree, a cloud house, three ponies. Wing: the Sparkle Castle.
* **The Four Element Isles** (element masters): water, earth, fire and air isles and their masters. Wing: the Spirit Forest.
* **The Gorilla Chase Forest** (arm-running gorilla tag): giant trees, platforms, a lava gorilla. Wing: the Cave.
* **Sunny Bay City** (a sunny crime-caper city): a boulevard, the bank, a car dealership, a police car, the wanted
  stars. Wing: the Beach Pier.

* **The Bonetown Zoo**: elephants and zebras on the plains, giraffes under an acacia, a lion pride on its rock, a
  penguin pool, a flamingo lagoon, a monkey island, a reptile house with glass tanks, an ice cream stall and ten
  animal stickers to collect; five keepers and eight animal gags. Wing: the Night House (bats, an owl, eyes in the dark).

Every one of the twenty-nine has a wing through its far wall, like the expansion's (3 voiced people and 3 gags each,
`Audio/More/mo_r*`): the Salty Barnacle, Yellowville Elementary, the Secret Basement, the Community Center, the
Acorn Festival, the Dressing Room, Level Two: the Pipes, the Town Square, the Other Side of the Island, the Cloud
Castle, Backstage in the Fridge, the Gadget Garage, the Engine Room, the Gift Shop, the Rocket Garden, the Cold
Island, the Research Sector, the Old Boathouse and the Villains' Moon Base.

The coasters use a new kind of `FirRide` (kind 3): the cars follow a 3D track, pitch up and down with it, bank
into
the turns, crawl through the station and up the lift chain, and speed up the further below the top of the lift
they are. As with every ride, the motion comes from the server clock, so everyone sees the same train in the same
place without syncing. Sit in any seat to ride; jump to get off, and you land back on the platform. The builder
checks that each coaster's track never runs through itself.

## Four wings a room

Every Station area and every new room has 4 wings: its first wing, then 3 more chained north, each through a
doorway at the east end of the far wall of the one before (`Editor/FirWings4.cs`). Each has its own shortcut
button by the room's entrance (stacked above the first wing's), and buttons back to the entrance and the lobby. That's 213
more wings, each with 3 voiced, captioned people and 3 voiced gags (1,278 new lines). Their contents are in one data
file, `Data/wings_more.txt`, written from `tools/wings4/a.py` to `d.py` by `tools/wings4/gen.py`. The builder and
`make_voices.py --wings4` (which records on every core at once) both read that file. The fan rooms' wings are fans
and crew only.

## The horror game has moved out

The horror map (south of the lobby) and the Root Cellar (east of it) now live in their own world. The lobby's south
and east walls are solid, and the west doorway still leads to Bonetown. Set `FirCheckBuilder.WithHorror` to `true`
to build them back into this world; their tests run again when it is. Pine Pete's night shift stays, and its
restaurant sleeps like any other area when you're not in it (the synced night-shift system itself stays on).

## Optimising (nothing looks or sounds different)

* **Only the area you're in is awake.** A `FirCuller` switches off the contents of every area you're not in: the
  Station rooms and their wings, Bonetown, the Marrow Arms, the park and the rest. Their scripts stop and they aren't
  drawn. Floors, walls, ceilings and doors always stay on, and so does anything synced (the voxel world, throwables,
  the shared-press system). The lobby and the horror game's areas are never switched off. Every teleport button wakes
  the place it's sending you to before you land, and walking toward Bonetown wakes it before you can see in.
  Everything that moves runs off the server clock, so an area wakes with everything in the right place. In the
  lobby, 100 of the world's per-frame scripts run (there were 3,002 before any of this).
* **Draw distance.** The world's reference camera stops drawing at 300 m. Every area is walled in, and nothing
  inside one is that far away, so nothing visible is lost.
* **A cheaper shader for Quest.** The remaster's shading depends only on which way a surface faces, so it's now
  worked out per vertex instead of per pixel (on the world's flat faces that gives exactly the same result). The
  grain uses a sine-free hash and isn't worked out beyond 30 m, where it had already faded out. Fullbright surfaces
  (nearly all of the world) skip the lantern maths entirely. Nothing looks different.
* **One material per skeleton colour.** Skeletons used to get a material each (about 1,500 of them); skeletons of the
  same colour now share one, so Unity can batch them. The horror game still gets its own copies of whatever it darkens.
* **Static batching.** Every mesh that never moves is marked static (25,000 of them), so Unity can draw them in far
  fewer batches. Anything a script moves or points at is left dynamic (this also fixes a few moving props that were
  marked static). They're also marked as occluders, so occlusion culling can be baked in Unity
  (Window > Rendering > Occlusion Culling > Bake) for a further gain.
* **Audio loading.** The voice lines load in the background when first needed rather than all at start-up
  (`Editor/FirAudioImport.cs`). Sound effects and music keep Unity's defaults so
  scares are never late.

## The remaster

Everything except the talking trees' models and the voices has been remastered:

* **Shading.** The world's one shader (`FirLantern`) now gives every surface form: a soft key light and a
  sky/ground fill shade each face by which way it points, a fine world-space grain breaks up flat colours, and
  edges catch a faint rim. The lantern-lit horror rooms get the grain and a little sky light on top of the
  lantern. The trees' materials (`Needles`, `Pot`, `Stand`, `Trunk`, `Eye`, `Pupil`, `Mouth`, `Teeth`, the hat
  and the jump-scare green) set `_Remaster` to 0 and look exactly as before.
* **Geometry.** Props and furniture up to 4 m (every builder box, and plain-coloured decoration cubes) are
  bevelled boxes now, with chamfered edges that catch the light; big walls and floors stay plain boxes to keep
  the vertex count down on Quest. Colliders are unchanged.
* **Textures.** Brick, wood floor, concrete, metal, ceiling tiles, both carpets, the wallpaper, paper and
  cardboard are repainted at 1024 px with real-world sizes (25 cm bricks and planks, 67 cm ceiling tiles,
  50 cm carpet tiles), mortar, plank gaps, knots, rivets, cracks, stains and wear
  (`tools/remaster_textures.py`). The needles texture and the window picture are untouched.
* **Sound effects and music.** 44.1 kHz, with a convolution reverb sized for each sound, a sub layer under the
  hits and the music box's tines clicking. The trees' talking, singing, laughing, notes, whisper and screams,
  and every voice line, are untouched.

## Gags (all game long)

* **53 original gags** and **12 skeleton routines** line the Gift Wrap Hall, Toy Workshop, Chimney Lounge
  and Bone Yard.
* **The RED SKELETON closet** is in the Chimney Lounge.
* **The rainbow of skeletons** in the Rainbow Hall, and **the skeleton crew** on the Talent Show stage:
  17 skeletons (your uploaded model), each with its own voiced gag.
* **7 combo acts** run from the consoles.
* **30 throwable babies** fill the audience seats.
* Anything someone presses plays for everyone. Walk-in gags play for whoever walks in.

## Networking

Every shared thing is a few manually synced ints. Whoever presses something takes ownership, changes them
and sends them, and every client applies the same state.

* **FirHunt:** running, round, stage, items found, stuns, catches. The puzzle codes come from the round
  number, so they're never sent.
* **FirShare:** the last gag pressed.
* **FirStalker:** the tree's position, sent by its owner 4 times a second.

Late joiners get the current state quietly: no teleport, no replayed gags. They press START to join.

## Setup

1. Create a world project in the **VRChat Creator Companion** (Worlds SDK 3.5 or newer, with UdonSharp).
2. Import **`FirWarning.unitypackage`** with **Assets > Import Package > Custom Package**. Build it with
   `python tools/make_unitypackage.py`. If the package won't import, unzip **`FirWarning-folder.zip`**
   into the project folder instead, so you get `Assets/FirHorror`.
3. Unity asks **"Set up Fir Warning now?"**. Click **Set it up**, or use **Fir Warning > One-Click Setup**
   later. It imports TextMeshPro's essentials, creates and saves `Assets/FirHorror/Fir Warning.unity`, builds
   the world and adds the scene to Build Settings.
4. **VRChat SDK > Show Control Panel > Builder > Build & Test**. For Quest, switch the platform to
   **Android** and upload the same world again.

**Rattlebone Manor** (the mansion of gags, a separate world) has its own package:
1. Build it with `python tools/make_unitypackage.py --mansion`. That writes **`RattleboneManor.unitypackage`**, about
   100 MB: the same scripts and builder, but only the manor's voices and the shared sound effects.
2. Import it into a VRChat world project (Worlds SDK 3.5 or newer, with UdonSharp).
3. Unity asks **"Set up Rattlebone Manor now?"**. Click **Set it up**, or use **Rattlebone Manor > One-Click Setup**
   later. Either way it waits for Unity to finish importing and compiling, imports TextMeshPro's essentials if
   they're missing, and builds and saves `Assets/FirHorror/Rattlebone Manor.unity`. Then it adds the scene to Build
   Settings. The build takes a few minutes.
4. **VRChat SDK > Show Control Panel > Builder > Build & Test**.

The sounds fix themselves: whenever a scene with the mansion in it is open (after Unity loads, or when the scene is
opened), any sound without VRChat's spatial audio component gets one, a missing spawn point goes back in the scene
descriptor, and the scene is saved. If the SDK's **Review Any Alerts** still says the scene has no spawn point, or
that a 3D audio source has no VRC Spatial Audio component, use **Rattlebone Manor > Fix Upload Alerts**. It puts the front-lawn spawn point in the scene
descriptor (removing any extra descriptor, such as a dragged-in VRCWorld prefab), gives every sound in the scene
VRChat's spatial audio component, and saves the scene. The build does the same at its end, and still does it if the
build stops partway (the error then shows in a dialog and in the Console). The two "unsupported shader" notes
(FirHorror/Lantern and TextMeshPro's mobile text shader) are advice only and don't block an upload.

In the full Fir Warning package, the first dialog offers Rattlebone Manor too. **Rattlebone Manor > Rebuild In This
Scene** rebuilds it in whatever scene is open.

**Fir Warning > Build World** rebuilds everything in the open scene, replacing the old world object.
Re-run it after changing the builder. It works in any open scene, saved or not.

### Regenerating the assets
```
cd tools
python make_audio.py       # numpy + ffmpeg: writes Assets/FirHorror/Audio/*.ogg
python make_textures.py    # numpy + Pillow: writes the source PNGs to tools/textures/
python bake_textures.py    # packs them into Assets/FirHorror/Data/textures_baked.txt (run after any texture change)
python make_voices.py      # espeak-ng + mbrola: skeleton voices (add --rainbow / --combo / --more / --rooms for those lines)
python make_unitypackage.py
```

## How it's built

* `Assets/FirHorror/Editor/FirCheckBuilder.cs` builds the whole world: lobby, systems check room, the six
  rooms, gags, skeletons, the game, materials and baked textures.
* `Assets/FirHorror/Scripts/` holds the UdonSharp scripts:
  * FirHunt, FirHuntButton, FirStalker: the game
  * FirGag, FirSkeletonGag, FirCloset, FirRainbowSkeleton, FirSkeletonCombo: the gags
  * FirShare: shares pressed gags with everyone
  * FirWanderer, FirTicker: Bonetown's walkers and the news ticker
  * FirRide, FirSeat, FirTeleport: rides, ride seats and the Station's teleporters
  * FirNight: the pizzeria's night shift
  * FirEncounter, FirTiles, FirSay: Pixel Hollow's encounters, tile gate and talking props
  * FirPortal, FirPad, FirVoxel: the Test Annex's portals and buttons, and Blocklands
  * FirCodeLock: the Mystery Hut's secret keypad
  * FirBoost: the Speed Zone's boost pads, springs and rings
  * FirResident: the Marrow Arms residents' daily routines
  * FirInkTurf: the Ink Plaza's turf
  * FirChannels: the Cellbound room's TV (and the trade-up pedestal)
  * FirThrowable: toilets and babies
  * FirCheck*: the systems check
* `legacy/` holds the previous map's code, for reference only. Nothing uses it.

## Testing without Unity

* `bash tools/verify/check_code.sh` compiles every script and the builder against stubs, lints for
  TextMeshPro members Udon doesn't expose, and checks the shaders.
* `bash tools/sim/run_check.sh` builds the world inside a VRChat/UdonSharp simulator and runs 595
  checks with several players. It covers:
  * every systems-check test, gag, routine, combo and skeleton
  * walking the whole route
  * sharing gags, and late joiners
  * a full two-player playthrough of the game (wrong answers too)
  * the tree freezing when watched, hunting, catching and being stunned by a thrown toilet
  * Bonetown's wanderers staying in step on every client, keeping to their paths, and stopping to chat
  * a full Root Cellar playthrough, its second tree and flickering lights, and every new skeleton and move
  * the Station, every park ride (riding the wheel and the ghost train), and the park's wanderers
  * the precinct, and three pizzeria nights: a sensible guard survives, a careless one doesn't, and the
    power runs out
  * Pixel Hollow's encounters, tile gate and path, per player
  * the Test Annex's portals, crates, buttons and doors, and mining and building in Blocklands
