# Ogre Falls: the Unity port

The raylib version in `../OgreFalls` is still the shipping game (6.0.1). This folder is the Unity 6.3 LTS (URP) version,
built up piece by piece next to it. Nothing here changes the raylib game.

## Opening it

1. Install **Unity Hub**, then **Unity 6000.3.4f1** (6.3 LTS) with the **Windows Build Support** and **Mac Build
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
| `Assets/OgreFalls/Editor` | Editor-only tools (project setup). | Editor |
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

## What's left, in order

1. **World on screen:** terrain and tiles from `GameMap` (replaces `Ground3D`, `Terrain3D`, `Walls3D`, `Trees`,
   `Foliage3D`, `Props3D`, `SmoothProps3D`, `Buildings3D`, `Sites3D`, `Underground3D`, `CaveRock3D`,
   `DungeonStone3D`, `Interior3D`), with URP lighting, shadows, fog and post-processing.
2. **Player:** first-person controller and camera, Input System for keyboard, mouse and gamepad (`GameMouse`,
   `GamePad`, `GameAim`, `GameWindow`).
3. **The `Game` class:** `Game.cs`, `GamePlay.cs` and `Realtime.cs` mix rules with raylib calls. Split the rules into
   Core and keep a thin `MonoBehaviour` that drives them each frame. Then `BossBrain`, `Quests`, `Guide`,
   `ShopTalk`, `GameBag`, `GameGoods`, `GameIsles`, `GameCinder`, `GameForge` and `GameGnasher` follow.
4. **Characters:** `CharacterModels` / `GltfFigure` / `Voxel` → prefabs from the `.glb` models with Animator.
5. **UI:** HUD, bag, map, character sheet, shops, dialogue, title and pause menus (`GameUi`, `Art`, `ArtIcons`,
   `ArtWorld`, `Lineup`).
6. **Sound:** `Sfx.cs` makes every sound in code; feed its samples to `AudioClip.Create`, with an Audio Reverb Zone
   for the cave echo.
7. **Voices:** `System.Speech` is Windows-only. Pick pre-recorded clips or a cross-platform TTS plugin.
8. **Co-op:** `Net.cs` / `GameNet.cs` (TCP 7777) can keep their sockets, but switch System.Text.Json to Newtonsoft.
   A Unity build won't play co-op with 6.0.1.
9. **Builds:** Windows and macOS (Apple Silicon + Intel) players, replacing `make-mac-app.ps1` and the Inno Setup installer.
