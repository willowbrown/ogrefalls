# Ogre Falls: the Unity port

The raylib version in `../OgreFalls` is still the shipping game (6.0.1). This folder is the Unity 6.6 (URP) version,
built up piece by piece next to it. Nothing here changes the raylib game.

## Opening it

1. Install **Unity Hub**, then **Unity 6000.6.12f1** (6.6) with the **Windows Build Support** and **Mac Build
   Support (Mono)** modules.
2. In Unity Hub: **Add › Add project from disk** and pick this `OgreFallsUnity` folder.
3. The first open takes a few minutes (packages download, models import). `SetupProject.cs` then makes the URP
   pipeline asset and switches the project to it; it's also on the menu as **OgreFalls › Set Up Project**.

This project was written by hand rather than from a Unity template, so Unity fills in the rest of `ProjectSettings/`
and the `.meta` files on first open. Commit those.

## How the code is laid out

| Folder | What | Engine code? |
|---|---|---|
| `Assets/OgreFalls/Core` | Game rules and data: maps, world/town/dungeon generation, enemies, party, shops, gear, saves. Assembly `OgreFalls.Core`. | **No**: `noEngineReferences` is on, so Core can't use `UnityEngine` by mistake. |
| `Assets/OgreFalls/World` | The outdoor world on screen, and the player. Assembly `OgreFalls.World`. | Yes |
| `Assets/OgreFalls/Editor` | Editor-only tools: project setup, screenshots, the play test. | Editor |
| `Assets/OgreFalls/Characters` | The 34 Quaternius `.glb` models (CC0), imported by glTFast. | Assets |

Core files keep their raylib names and are marked "Ported from" at the top. Changes made for Unity's C# 9 /
.NET Standard 2.1:

- Block namespaces and explicit `using`s (no file-scoped namespaces or implicit usings).
- `required` removed; `readonly record struct Room` is a plain struct with the same equality.
- `MathF.Tau` → `MathT.Tau`; `Enum.GetValues<T>()` → `Enum.GetValues(typeof(T))`.
- `PriorityQueue` (`Compat.cs`) is a copy of .NET's 4-ary heap, so ties come out in the same order.
- Saves use Newtonsoft instead of System.Text.Json: same file, same JSON, same folder
  (`%LocalAppData%\OgreFalls` on Windows, `~/Library/Application Support/OgreFalls` on a Mac).

### Checked so far (with `dotnet`, not yet inside Unity)

- Core compiles as C# 9 against .NET Standard 2.1.
- **Same seed, same world:** for 40 seeds, all 3,772 maps (world, towns, every building, every cave and dungeon
  level, wild monsters) are identical to the raylib version's.
- A real save written by 6.0.1 loads with every value intact.

Not checked yet: that Unity's Mono runtime gives the same `System.Random` and float results as .NET 10. It should,
but the first thing to test in Unity is loading a 6.0.1 save and seeing the same world.

## The outdoor world (first pass, done)

Open `Assets/OgreFalls/Scenes/World.unity` and press Play. `WorldBuilder` makes the outdoor map from your saved game's
seed (or the `seed` field, if there's no save or `useSaveSeed` is off):

- `WorldShape`: ground height and ground textures at any point, from the tiles (1 tile = 1 unit, as in the raylib
  game). Beaches, sea floor, ridged mountain ranges with foothills, volcanoes.
- `WorldTerrain`: a Unity Terrain from that (heights, 9 blended ground textures plus rock on slopes and snow up high,
  and grass).
- `GroundTextures`: the ground textures, painted in code for now.
- `Water.shader`: waves, depth colour, sky reflection, sun glints and shore foam.
- `WorldFoliage`: trees (broadleaf, conifers in the cold north, jungle giants, dead trees on ash), bushes and boulders.
- `WorldSites`: towns, caves and dungeon towers on their tiles, ships at the ports, bridges, docks and lava.
- Lighting: sun with soft shadows, sky, fog, and post-processing (ACES tone mapping, bloom, grading, vignette).

**Coordinates.** The raylib game is right-handed (north is -z) and Unity is left-handed, so `GameSpace` maps game
(x, z) to Unity (x, -z). A game yaw is then the same Unity yaw. Game logic keeps the raylib numbers, and only drawing
converts. The world's models are made in game coordinates under a `Models` object mirrored in z. The terrain can't be
mirrored, so it samples the shape flipped instead.

**F1** switches to `FlyCamera`, a free camera:
- WASD and the mouse (hold the right button) to move and look, Space and Ctrl for up and down, Shift to go faster.
- G walks on the ground, Tab goes to the next town, cave or dungeon, and Home goes back to the start.
- N builds a new world, and F12 saves a screenshot.

**OgreFalls › Take World Screenshots** (or `-executeMethod OgreFalls.EditorTools.WorldShots.Run` in batch mode, with
`-seed N`) saves views of the world to `screenshots/unity/`, including you and the four class models.

## The player (first pass, done)

`Player` is you on the outdoor map. It's ported from `Realtime.cs`, `GameAim.cs`, `GameMouse.cs` and `GamePad.cs`
with the same numbers:
- walking at 3.3 per second, slower in swamp, jungle, snow and desert, and slower backwards
- turning at 150° per second
- a body radius of 0.27, sliding along anything that can't be walked on
- a jump 0.39 high
- the third-person camera over your right shoulder, pulled in so the ground never comes between you and it

**Where you start:** where your save puts you, if the save is for this world. If you're inside a town, cave or dungeon,
you start there too (see below). Otherwise you start in your home town. The save is only read, never written.

**Your figure:** your class's model, scaled to 0.84 units tall like the raylib figures, with its idle and walk
animations blended by speed. The stride is timed by distance, so the feet keep pace with the ground.
- warrior: king
- archer: adventurer-woman
- cleric: woman-green-dress
- mage: adventurer-man

`CharacterFigure` plays the clips with the Playables API. `SetupProject` puts the player in the scene with the four
models and their clips.

**Trees:** as in the raylib game, there are no trees on your tile or between you and the camera, so the camera never
ends up inside a crown. Each tile's trees are a range of triangles in their chunk (`FoliageChunk`), which drops
them as you move.

**Keyboard and mouse:**
- WASD or the arrow keys walk. A and D step sideways, and Left and Right turn.
- The mouse looks, the wheel zooms, and holding both buttons walks forward.
- Space jumps.
- Page Up and Page Down look up and down, and Home looks ahead.
- Tab or Esc frees the pointer (then hold the right button to look). Clicking takes it back.
- E talks to whoever is beside you, or uses what is in front of you (doors).
- F12 saves a screenshot.

**Controller:** the left stick walks and the right stick looks. L3 turns auto-run on and off. R3 steps the zoom, or
hold it and push the right stick to zoom smoothly.

**OgreFalls › Play Test** walks the player with a virtual keyboard and checks it. In batch mode, run it with
`-executeMethod OgreFalls.EditorTools.PlayTest.Run` and no `-quit`, because it exits by itself. It checks the walk
speed, a 90° turn, the jump height, and a 12-second walk that must never end up on a tile you can't walk on.

Held weapons are in (`CharacterFigure.Hold`, for you and for the people and creatures that carry one). Controller buttons can be changed under Controller buttons in the pause menu.

## Towns, buildings, caves and dungeons (first pass, done)

Every map of the world can now be visited. `GameMaps` makes them as `GetMap` does in `Game.cs`: same keys ("world",
"place3", "place3/b2", "place5/L1"), same seeds, and your save's changes (opened doors, found secret walls) applied,
read-only. `WorldBuilder.Show` builds a map the first time you go in and keeps the world and the last four places
built (hidden) for going back.

- **Towns** are outdoor maps (`WorldShape`, `WorldTerrain`, `WorldFoliage`) with `TownSites` on top: a log palisade
  with a gatehouse and torches, half-timbered houses with plaster, tiled roofs, chimneys, windows with shutters and
  flower boxes, shop signs, the temple's bell turret, and the well. Hills and forest rise outside the wall.
- **Insides** (`LevelBuilder`, `RoomShape`): plank floors, plaster walls with skirting and beams, a boarded ceiling,
  windows letting in daylight, a lantern, and a stone fireplace with a fire where the raylib game puts it (inn and
  houses). Furniture (beds, tables with stools, barrels, weapon racks, armour stands, bookshelves, candles) is built
  in code where the props are. Shops get a counter and shelves of goods; the inn a bar; the temple an altar.
- **Dungeons**: brick walls with skirting and cornices, flagstones, wall torches (the nearest six burn, as in the raylib
  game), wooden doors that swing open, cracked-looking secret walls.
- **Caves**: every surface is pushed about by one smooth 3D noise field, so walls, floor and roof are lumpy but their
  joins stay closed. Stalagmites, stalactites and glowing crystals; icy rock on Rimeholm, black stone in the Isles'
  dungeons.
- **Stairs**: the way down is a stairwell into the dark; the way up is a ladder through a hole in the roof (daylight
  on the first level).
- **Light**: sun and sky outdoors; indoors a warm dim room lit by its fire, lantern and windows; underground near
  darkness with black fog and the torch you carry, which throws your shadow (Forward+ and point-light shadows are on).

**Travel**, as in `Game.cs`: walking onto a town, cave or dungeon tile goes in (towns at the gate, levels at the foot
of the ladder); the town gate and the first level's ladder lead back out onto the place's tile; walking into a house
door goes inside, the inside door back to the street; stairs go down and ladders up. The screen fades to black on
the way. Walking into a door opens it; so does walking into a secret wall. **E** (or the controller's south button)
does the same to the square in front of you. Your save's map and square are where you start, whatever map it is.

**Checks:** `WorldShots` now also shoots a town (gate, from above, a house), the inn and shop insides, and a cave and a
dungeon level (from the ladder, the ladder, a door, the stairwell). The play test goes on into a dungeon, walks into a
door (it must open) and climbs the ladder (it must end up back on the world).

Not yet:
- As in the raylib game, the shop counter isn't solid: you can walk through it.
- Caves are lit only by your torch and their crystals, so big chambers fade into the dark.

## People, items and creatures (first pass, done)

`Inhabitants` puts the people, the things lying about and the creatures of the map you're on into the scene, and
moves them each frame as `GamePlay.cs` and `Realtime.cs` do. `GameMaps` now also leaves out what your save says is
gone: slain bosses, the fire crystals once Morvanna is dead, and the recruits you've hired.

- **Models:** `CharacterLooks` is the table from `CharacterModels.cs` (which `.glb` each person or creature uses, its
  height, tint, colours and what it holds). `CharacterFigure` scales long beasts by their length, recolours them, plays
  the attack clip, and puts a sword, staff, bow or axe in the hand bone. The fire crystal is built in code. Snakes,
  leeches, sea serpents and salamanders have no `.glb` in the raylib table; they borrow the dragon and the slime,
  tinted.
- **People** stand where the map puts them, face you when you come near, and the ones who wander take a step to a
  free square now and then (a 1-in-4 chance each second, gliding 0.45 s). **E** (or the controller's south button)
  talks to whoever is within reach: villagers go through their lines, and the innkeeper, shopkeepers, priests,
  recruits, ferrymen, boatmen and the captain say what they're there for.
- **Things:** potions, fire scrolls, arrows and the Captain's Seal hover and turn; gold and chests sit on the floor
  (a chest's lock faces open floor). Walking onto one picks it up and says what it was; it's then gone for the rest of
  the run (`Delta.Taken`).
- **Creatures** sleep until you come within 7 (6 outdoors) in their sight, then chase you at their speed (slow, fast,
  flying, erratic), push apart from each other, follow a distance map round corners when they can't see you, and go
  back to sleep outdoors when you're 18 away. Flyers bob in the air. When they reach you they play their attack, but
  it does nothing yet. You can't walk through people or creatures. Outdoors only those within 40 are modelled.

**Checks:** `WorldShots` adds line-ups of people and creatures (trees hidden for those pictures), townsfolk, and
things lying in a cave and a dungeon. The play test now also goes into a town and talks to someone, walks onto
something in the dungeon (it must be picked up), and stands in a creature's sight (it must wake and come at least a
square closer).

Creatures flinch when hit and topple and sink when slain (`InhabitantsFalls.cs`).

## Fighting (first pass, done)

`Fighter` is you in a fight: health, attack, defence, level, experience, gold and potions, read from your save (or
each class's starting kit from `Game.NewGame` if there is none). The rules are `GamePlay.cs`'s.

- **Your swing:** left click (or the controller's west button or right trigger), at most one every 0.6 s, plays your
  attack. It reaches what's within arm's length and roughly in front (`FoesInArc`); a warrior cleaves through all of
  them, anyone else hits the nearest. You miss 8% of the time, more against higher levels (up to 40%); a tenth of
  your hits are critical (double). Damage is attack − armour + (−1 to 2), at least 1.
- **Their blows:** a creature that reaches you strikes (every 1.35 s, 2 s if slow); one in ten misses. The Wraith Lord
  heals by half of what he takes. Creatures that regenerate heal a little each second while awake.
- **Deaths:** a slain creature drops its gold (picked up by walking over it), gives experience (`Bestiary.XpFor`) and
  you level up as in the raylib game (health, attack and defence by class). A slain boss stays dead for this run.
- **Potions:** F (or the controller's north button) drinks one: 20 + 3 per level. Gold, potions, arrows and fire
  scrolls you pick up are now counted.
- **On screen:** a health bar with your level, experience, gold and potions top left; numbers float up where blows
  land ("miss" in grey, criticals in gold, yours in red); the screen flashes red when you're hit.
- **Falling:** at 0 health you're told what killed you; 4 seconds later you wake at the world's start with full
  health. (The raylib game shows its death screen and loads your last save: that waits for menus and saving.)

**Checks:** the play test now faces the creature that came for it and swings until it falls, and checks that its
blows took health off you. The health bar and floating numbers are drawn with `OnGUI`, which the test pictures don't
capture, so they've only been checked by reading the code.

The flinch and the death fall are in (see People, items and creatures). Like the health bar, they have only been checked by reading the code.

## Saving, the bag and shops (first pass, done)

`Fighter` now holds everything your save holds: health and level, gold, potions, elixirs and scrolls, arrows and the
bow, the lantern, the Scroll of Return, what you wear (`Gear`), your bag of spare gear and the bags strapped to it,
and your flags. What isn't ported yet (companions, food and gems, quests, shop memories) is kept as the save had it
and written back unchanged.

- **Saving:** resting at an inn writes `save.json` (`Fighter.ToSave`, as `Game.SaveGame`): you, where you stand,
  your flags (bosses slain), and every map's changes (`GameMaps.Deltas`: opened doors, things picked up). It's the
  same file the raylib game uses, so either version can carry on from the other's save. A new game (no save, or a
  world other than the save's, from N) starts a fresh save, which the first rest writes over the old one, as in the
  raylib game.
- **The inn:** E on the innkeeper. A room costs 10 gold (30 in the east) plus a little per companion; resting heals
  you and your companions, binds your Scroll of Return to the inn (and gives you one if you've lost it) and saves.
- **Shops:** E on a shopkeeper or priest lists the stock (`Shops.Stock`) at list price. Weapons, armour and shields
  go into the bag and you may put them on at once; potions, scrolls, arrows, the bow, the lantern, bags, rings and
  amulets, and the temple's healing work as in `GamePlay.Buy`, with the same bag-space rules (20 to a slot). "Sell to
  the merchant" buys anything you carry for half its value.
- **The bag:** B (or the controller's Select/View) shows what you wear, your supplies, gold, quiver and bags, and the
  spare gear: pick a piece to equip or drop it, or take off what you wear.
- **Menus** (`Dialog`, `DialogBox`): a box in the middle of the screen; choose with 1-9 and 0, a click, the arrow
  keys and Enter, or the controller's d-pad and south button; Esc or east closes. The game stands still meanwhile.

**Checks:** the play test turns saving off (`Storage.Off`, so your real save is never touched) and counts writes. It
rests at an inn (healed, charged, one save written), checks that the save would read back the same through JSON,
buys a potion at a general store, and opens the bag with B.

Since this first pass: haggling, loyal-customer discounts and the keepers' chatter (`TradeTalk.cs`), the temple's Blessing of Valor, food (eat with H, buy at inns) and gems (sell to any merchant), the Scroll of Return (R) and the bag as a grid of icons (`BagIcons.cs`) are all in.

## Bows, spells and scrolls (first pass, done)

Shots fly (`InhabitantsShots`, as `Realtime.Fire` and `UpdateProjectiles`): each goes straight at its speed and
stops at the first body or surface in its way (walls, the ground, a cave or dungeon roof). You aim with the
crosshair: the camera's ray picks the first creature or surface within 30 (`AimPoint`, as `GameAim.CastAim`), and the
shot leaves your chest for it.

- **Arrows:** Z (or the controller's left shoulder; an archer's left click) with a bow and arrows, one every 0.5 s,
  speed 16, range 14. Damage as `ArrowDamage`: an archer adds 6 + level + the bow's bonus.
- **Fire scroll:** X. A fireball (speed 9) bursts on what it meets: 12 + 3 per level to it, half to anyone within
  about a square of the burst.
- **Thunder scroll:** C. Lightning on every foe within 7 squares that you can see: 10 + 3 per level.
- **Frost scroll:** Q. Every foe in sight is frozen where it stands for 4 s (a boss 1.5 s) and takes 6 + level.
- **Class abilities:** T (or the right shoulder). A mage's Firebolt (one a second; ignores armour; 8 + 3 per level +
  twice the staff's bonus); a cleric's Heal (every 6 s; 12 + 3 per level + twice the mace's bonus); an archer shoots.
  Warriors have none.
- **G** drinks an elixir (all your health).
- **Creatures that cast** (`Trait.Ranged`) hurl what the raylib game gives each (fire, dark bolts, venom, boulders,
  ice) from 2 to 8.5 squares away every 3-4 s: attack − 2 against half your defence. Fireballs and bolts glow and
  light what they pass; a burst of light shows where things land.

**Checks:** after the sword fight the play test finds a second creature, holds it still and makes it hard to kill
(for the test only), then shoots an arrow, reads a fire scroll and casts a Firebolt at it: each must hit, and the
arrow and scroll must be used up.

Not yet:
- Not checked by the test: thunder and frost scrolls, a cleric's Heal, and creatures' shots at you (the code is
  ported, but no test or screenshot covers them yet).

Since this first pass (written without Unity to hand, so not yet seen in the editor):
- **Auto-aim:** `Inhabitants.AimedFoe` now measures how close any part of a creature, feet to head, passes to the camera's
  ray, and accepts it within its body plus a quarter of a square plus 5° of spread. Small creatures close by or at your
  feet are no longer missed. A creature the ray passes through always wins over one it only passes near.
- **Arrows and fireballs:** an arrow is a wooden shaft, a steel point and crossed fletching (`MakeArrow`); fireballs and
  bolts have a white-hot core and a tapering tail of flame (`AddFlame`).

## Bosses (first pass, done)

`World/InhabitantsBosses.cs` ports `BossBrain.cs`, and `Core/BossScripts.cs` holds every boss's lines as they are in
the raylib game.

- **Speeches:** when a boss first sees you it speaks. The speech mentions the bosses you've already killed and speaks
  to your class. Old Gnasher has no words, only a line about what it does.
- **Phases:** at two thirds of its health a boss is furious: it says so, moves 20% faster and strikes faster. At a
  third it is desperate and calls its helpers once (bandits, spiders, wraiths, ogres and so on). They appear around
  it, already awake. On the Isles they are as strong as the rest of the map. When you fall to a boss, it has a last
  word.
- **Specials:**
  - The Spider Queen sprays a fan of venom (3 globs, 5 when desperate).
  - The Bandit Lord lunges at you from a few squares off. Once furious, he parries a quarter of your blows.
  - The Wraith Lord, once furious, vanishes and appears just behind you. He still heals from the blows he lands.
  - The Ogre King and Jarl Hrimfang raise a club or axe with a warning, then slam it down 0.9 s later. Step back
    or take a heavy hit.
- **Rewards:** these show in a box.
  - The Bandit Lord: the Captain's Seal (flag `seal`).
  - Hrimfang, the Cinder Queen and Old Gnasher: an Ember Key each (`emberkey:ice/fire/sea`). The box counts which
    key it is.
  - The Ogre King: the sea chart (`chart`). The game saves, and a box tells the victory.
  - Morvanna: "The Isles are free". The game saves.
  - Breaking the last fire crystal halves Morvanna's armour.
  - Other bosses: "With the X dead, this place falls quiet."
- **Play test:** steps 60–62 put a Bandit Lord a few squares from you. The test checks that he speaks, turns furious
  at two thirds and desperate at a third (2 bandits came), then kills him. It then checks that the Captain's Seal
  flag is set and its box is open.

Not yet:
- The raylib victory screen after the Ogre King, and the closing story after Morvanna. A box stands in for each.
- Only the Bandit Lord, the Cinder Queen and Morvanna are tested. The slams, venom fan and blink are ported but no
  test covers them.

## Ferries, sailing and the Forge gates (first pass, done)

`World/Voyages.cs` ports the ferry (`GamePlay.FerryDialog`, `Sail`) and Captain Brannoc and the boatmen
(`GameIsles.CaptainDialog`, `BoatDialog`, `RowTo`). Talk to them with E. The fare comes out of your gold, the screen
fades, and you step ashore on the world map facing the dock you came in by.

- **The ferry** runs between the two old lands. Going east needs the Captain's Seal; coming back west is always open.
  The fare is 40 gold, plus 15 for each companion.
- **Captain Brannoc**, at the eastern port, sails to the Shattered Isles once you have the Ogre King's sea chart. The
  fare is 80 gold, plus 20 for each companion. In a world with no room for him by the dock, the ferryman rows you
  out to his ship instead. The first landing sets the `isles` flag and has its own welcome. He sails you back from
  Gullhaven too.
- **The boatmen** of the Isles row you between the islands. The fare is 15 gold, plus 5 for each companion.
- **The Titan's Forge** (any cave or dungeon on Mount Kharun) stays shut until you hold the three Ember Keys and have
  done 6 of the Isles' 8 tasks. A box says which is missing. Paid tasks are counted from your `questdone:` flags.
- **Play test:** steps 70–73 run after you climb out of the dungeon:
  - The western ferryman refuses without the seal, then sails with it.
  - The captain takes you to the Isles with the chart.
  - The Forge gates hold without the keys.
  - A boatman rows you from Saltspray to another island.

  The test then puts your flags back as they were.

Not yet:
- No ship on the water during the crossing. You fade out and land, as in the raylib game.

## Quests and the guide (first pass, done)

`Core/SideQuests.cs` holds the 18 side quests exactly as in the raylib game. `World/Questbook.cs` ports `Quests.cs`,
`Guide.cs` and `GameIsles.IslesGoal`. Progress lives in your flags, as before, so a raylib save carries over:
`quest:ID` taken, `qby:ID=name` who asked, `qk:ID=N` creatures slain, `questdone:ID` paid, and `told:placeN` marked.

- **Who gives what:** in each town, the first villager in the street gives that town's first task, the second its
  second. A gold **!** floats over anyone with a task for you and a green **?** over anyone waiting to pay you.
  Talking opens the task box with three choices: "I'll do it", "Not now" and "Any news?".
- **Counting:** every kill counts for each task it fits:
  - creatures out in the wilds of the task's land;
  - creatures in the task's cave or dungeon;
  - only the named kinds, where a task names any;
  - bosses never count.

  Boss tasks are done when the boss is slain, and letters are paid by the innkeeper at the port. Tasks pay gold and
  experience.
- **I** opens your tasks: your next step in the story, and how far along each task you've taken is.
- **The guide:** each townsperson's first remark is your next step: the Old Keep for the seal, the tasks, the ferry,
  Ogre Falls, and then on the Isles each Ember Key and the Forge. It says which way the place lies and how far, and
  which road to take. They pass on their own gossip in between.
- **Ogre Falls** stays sealed until every task in the old lands is paid, unless the Ogre King is already dead. The
  last payment tells you where he hides.
- **Play test:**
  - Steps 80–82, in Saltmere: Ivo shows a **!**. You take his Spider Queen task, and once she's slain he shows a
    **?** and pays 180 gold. Ogre Falls stays shut with one task undone.
  - Step 41, in the Old Keep: a spider and 8 skeletons and zombies finish "Restless Bones" (the spider doesn't count).

Not yet:
- The ! and ? are drawn with OnGUI, which the test pictures don't capture. They've been checked only through
  `Questbook.Mark`.
- Carrying a letter and handing it to a port's innkeeper is ported but not tested.

## Companions (first pass, done)

`World/InhabitantsParty.cs` ports `Realtime.UpdateCompanions`, `GamePlay.TryHeal`, `EnemyAttackCompanion` and
`HurtCompanion`. Hire recruits at an inn (talk to them, or **P** for your party). They follow two abreast a little
behind you and regroup if they fall far behind or get stuck. Warriors and clerics strike, archers shoot arrows, mages
throw fire bolts, and a cleric heals whoever is hurt worst. Creatures go for whichever of you is nearest (bosses
always want you). A companion at 0 health falls for good, as in the raylib game. They level up with you.

**Play test:** hires a recruit at the inn (steps 50–51) and checks that the party follows you down into the dungeon (step 32).

## The map (first pass, done)

`World/MapView.cs` ports `GameUi.DrawMinimap` and `GamePlay.UpdateExplored`. **M** shows it in the corner, M again
makes it big, M again hides it; **[** and **]** zoom. Only what you've seen is drawn (saved with your game), plus the
places townsfolk have told you about; the place they sent you to blinks in gold. Creatures you can see are red
(bosses orange), companions green, and you're a yellow arrow. The world map shows the old lands or the Isles, one at
a time. **Play test:** after the dungeon, the picture of what you've seen must cover the world around you.

## The Isles' bosses (first pass, done)

`World/InhabitantsHazards.cs` ports `GameCinder`, `GameGnasher` and `GameForge`:
- **The Cinder Queen** spits fire that leaves burning ground; lava hounds leave a burning trail. The fireproof cloak
  (the `cloak` flag) keeps you from burning.
- **Old Gnasher** swims off Saltspray's shore, dives and rises, shoves you with his spouts and can't be hit while
  under water. His treasure washes up on the shore.
- **Morvanna** calls titan's fists down on you in her later phases. Frost wisps and Jarl Hrimfang chill you (you walk
  slower).

**Play test:** steps 63–65 fight the Cinder Queen (her fire must leave burning ground) and Morvanna (fists must come).
Old Gnasher and the chill are ported but not tested.

## Traps (first pass, done)

Hidden spike traps look like floor. Stepping on one hurts you and shows it from then on; each step you take has a
one-in-four chance of spotting each hidden trap next to you. **Play test:** steps 66–68 walk onto a trap.

## Menus (first pass, done)

`World/PlayerMenus.cs`: the title screen (carry on with your save, or a new adventure as any class), **Esc** or
Start pauses (resume, save, controls, title screen, save and quit), the death screen (wake at your last save, or
start over) and **I** for your character sheet (stats, keys and seal, companions, your next step and tasks). The
title and pause menus stop the world. **Play test:** opens the sheet, pauses and resumes.

## Sound (first pass, done)

`Core/Sfx.cs` is the raylib `Sfx.cs` without raylib: all 51 sounds and the two 16-second background loops are made
from numbers, so there are no audio files. `World/Sounds.cs` makes them on a background thread when the game starts
(about a second), turns them into `AudioClip`s, and plays them from a pool of voices. The echoing cave copies are made
the same way as in the raylib game (no Reverb Zone). Swings, hits, crits, deaths, creatures' attacks, shots and
scrolls, doors, stairs, traps, pickups, shops, potions, level-ups, footsteps and boss roars all sound. **V** cycles
all sound / no music / silent and **-** and **=** set the volume, saved in `settings.json` as before.
**Play test:** makes every sound and the outdoor loop and checks them (batch mode has no audio device, so playing them is
only checked in a build).

### Look: still to do

- Real photo-scanned textures for the ground, bark, leaves and rock (the painted-in-code ones are stand-ins; CC0 sets
  from ambientCG or Poly Haven would drop straight in).
- Leaf cards instead of solid crowns, and wind on trees and grass.
- Screen-space ambient occlusion: add it to `OgreFallsURP_Renderer` (Add Renderer Feature › Screen Space Ambient Occlusion).
- The town/cave/dungeon models are small and simple, as in the raylib game.

## Builds

**OgreFalls › Build Players** (or `-executeMethod OgreFalls.EditorTools.BuildPlayers.Run` in batch mode) builds the
Windows player into `Builds/Windows/` and, if Unity's Mac Build Support module is installed, the Mac one into
`Builds/Mac/`. Builds aren't kept in git; previews go on GitHub Releases as pre-releases beside 6.0.1, zipped.
The game shares `save.json` and `settings.json` with the raylib version.


## Co-op

`Core/Net.cs` is `GameNet.cs`'s wire format (one JSON message per line over TCP, port 7777, protocol version 4) with
Newtonsoft in place of System.Text.Json; `World/PlayerNet.cs` is the host and the friend, `World/InhabitantsNet.cs`
the world's side (foes shown as puppets on the friend's screen, the friend's swings, arrows, bolts and heals on the
host's). The host picks **Host co-op** in the pause menu; the friend picks **Join a friend's game** on the title screen.
The friend's game builds the same world from the host's seed and then follows the host's snapshots ten times a
second; only the host's game is saved (the friend's save is switched off while joined, and a friend is never written
into the host's save). Not yet: buying from a Unity host's shops as the friend (the leader buys for them), and the
host's thrown shots and spell flashes aren't sent. The messages are the raylib game's, so Unity and 6.0.1 should play
together, but only Unity-to-Unity has been checked.

**Checking it:** the play test joins a pretend friend over this machine's network and checks they walk and leave.
For two real copies: `OgreFalls.exe -coopshot -host` and `OgreFalls.exe -coopshot -join 127.0.0.1 Tester Mage`. Each
writes nothing of yours, saves a picture (`coopshot-host.png` / `coopshot-guest.png` in `OgreFalls_Data`) and what it
sees to its log at 30 s, and quits at 40 s.

## What's left

1. **Look:** the "look: still to do" list above.
2. **Characters:** `Voxel` (the classic figures), and fighting moves beyond the one attack clip.
3. **Co-op:** shops for the friend, shots and flashes in the snapshot, and a check against 6.0.1.
4. **Mac:** the build, the voices (`say`) and co-op haven't been tried on a Mac yet.
