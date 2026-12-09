using System.Linq;
using System.Collections.Generic;
using System.IO;
using OgreFalls.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace OgreFalls.EditorTools
{
    /// <summary>
    /// A scripted walk in Play mode, for checking the player without anyone at the keys: presses keys on a virtual
    /// keyboard (walk, turn, jump, then a long walk that should end at a coast or a mountain), logs what happened and
    /// saves pictures to screenshots/unity. Menu: OgreFalls > Play Test; or in batch mode (no -quit, it exits itself):
    /// Unity -batchmode -projectPath . -executeMethod OgreFalls.EditorTools.PlayTest.Run
    /// </summary>
    static class PlayTest
    {
        const string SessionKey = "OgreFalls.PlayTest";

        [MenuItem("OgreFalls/Play Test")]
        public static void Run()
        {
            EditorSceneManager.OpenScene(SetupProject.ScenePath, OpenSceneMode.Single);
            SessionState.SetInt(SessionKey, 1);
            Storage.Off = true;   // the test never writes over your real save
            // ...nor reads it: the game's files go to a folder of the test's own, starting from a level-14 hero (TestData/save.json).
            string data = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "PlayTestData"));
            if (Directory.Exists(data)) Directory.Delete(data, true);
            Directory.CreateDirectory(data);
            File.Copy(Path.Combine(Application.dataPath, "OgreFalls", "Editor", "TestData", "save.json"), Path.Combine(data, "save.json"));
            System.Environment.SetEnvironmentVariable("OGREFALLS_DATA_DIR", data);
            EditorApplication.EnterPlaymode();
        }

        // Entering Play mode reloads the scripts, so the test picks itself up again here.
        [InitializeOnLoadMethod]
        static void Resume()
        {
            if (SessionState.GetInt(SessionKey, 0) == 0) return;
            EditorApplication.update += Tick;
        }

        static int step, offTiles;
        static NetLink fakeLink; static NetSnap coopSnap; static bool signsShown, aimedOk, startsInTown, holdsWeapon, named; static bool coopWelcomed, coopJoined, coopMoved, coopLeft, coopOk; static Vector2 coopFrom, coopTo;
        static float began;
        static float stepStart;
        static Keyboard kb;
        static Vector2 mark;
        static float markYaw, highest;

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (began == 0) began = Time.realtimeSinceStartup;
            var player = Object.FindAnyObjectByType<Player>();
            var world = Object.FindAnyObjectByType<WorldBuilder>();
            if (Time.realtimeSinceStartup - began > 240f) { Finish("timed out at step " + step, 1); return; }
            if (player == null || world == null || world.Map == null || player.transform.childCount == 0) return;

            if (kb == null)
            {
                Storage.Off = true;   // again: entering Play mode reloaded the scripts
                var s = ScriptableObject.CreateInstance<InputSettings>();   // just for this run, not saved
                s.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                s.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;   // batch mode never has focus
                InputSystem.settings = s;
                kb = InputSystem.AddDevice<Keyboard>("PlayTestKeyboard");
                kb.MakeCurrent();
            }

            var map = world.Current;
            var pos = player.GamePosition;
            if (!map.Walkable(Mathf.RoundToInt(pos.x), Mathf.RoundToInt(pos.y))) offTiles++;
            float t = Time.time - stepStart;
            float footY = player.transform.GetChild(0).position.y;

            switch (step)
            {
                case 0:   // arrived; settle for a moment
                    if (t < 1f) return;
                    Log($"start at {pos} yaw {player.Yaw:0} on {map.Get(Mathf.RoundToInt(pos.x), Mathf.RoundToInt(pos.y))}, feet at y {footY:0.00}");
                    Shot("play-1-start");
                    mark = pos;
                    Next(Keys(UnityEngine.InputSystem.Key.W));
                    return;
                case 1:   // walk forward 1.5 s
                    if (t < 1.5f) return;
                    Log($"walked W 1.5 s: moved {Vector2.Distance(mark, pos):0.00} (raylib speed 3.3/s => ~5 on open grass) to {pos}");
                    Shot("play-2-walked");
                    markYaw = player.Yaw;
                    Next(Keys(UnityEngine.InputSystem.Key.RightArrow));
                    return;
                case 2:   // turn right 0.6 s
                    if (t < 0.6f) return;
                    Log($"turned right 0.6 s: yaw {markYaw:0} -> {player.Yaw:0} (150 deg/s => ~90)");
                    highest = footY;
                    mark = pos;
                    Next(Keys(UnityEngine.InputSystem.Key.Space));
                    return;
                case 3:   // jump
                    if (t < 0.05f) return;
                    Next(Keys());
                    return;
                case 4:
                    highest = Mathf.Max(highest, footY);
                    if (t < 0.25f) return;
                    if (t < 0.3f) { Shot("play-3-jump"); return; }
                    if (t < 0.7f) return;
                    Log($"jumped: feet rose to {highest - footY:0.00} above where they landed (raylib: 0.39)");
                    mark = pos;
                    Next(Keys(UnityEngine.InputSystem.Key.W, UnityEngine.InputSystem.Key.A));
                    return;
                case 5:   // a long walk forward-left; should stop at water or mountains and slide along
                    if (t < 12f) return;
                    Log($"long walk 12 s: from {mark} to {pos} on {map.Get(Mathf.RoundToInt(pos.x), Mathf.RoundToInt(pos.y))}; frames standing on an unwalkable tile: {offTiles}");
                    Shot("play-4-end");
                    Next(Keys());
                    var town = world.Map.Places.Find(p => p.Kind == PlaceKind.Town);
                    if (town == null || !player.TravelTo(town.Key)) { Finish("no town to go into", 3); return; }
                    Goto(20);
                    return;
                case 20:   // in a town: stand beside someone and talk to them
                    if (t < 1f) return;
                    talkedTo = null;
                    foreach (var n in map.Npcs)
                    {
                        for (int k = 0; k < 4 && talkedTo == null; k++)
                            if (map.Walkable(n.X + Dirs.DX[k], n.Z + Dirs.DZ[k]))
                            {
                                player.StandAt(n.X + Dirs.DX[k], n.Z + Dirs.DZ[k], (k + 2) % 4);
                                talkedTo = n.Name;
                            }
                        if (talkedTo != null) break;
                    }
                    Next(Keys());
                    return;
                case 21:
                    if (t < 0.3f) return;
                    said = player.TalkToNearest(2.5f);
                    Log($"in {map.Name}, beside {talkedTo ?? "nobody"} ({map.Npcs.Count} people here): talking gives {said ?? "nothing"}");
                    Shot("play-5a-talk");
                    // The inn and the general store of this town: rest, then buy a potion and open the bag.
                    innKey = storeKey = null;
                    foreach (var b in map.Buildings)
                    {
                        string key = $"{map.Key}/b{b.Index}";
                        if (!world.Maps.TryGet(key, out var inside)) continue;
                        foreach (var n in inside.Npcs)
                        {
                            if (n.Role == NpcRole.Innkeeper && innKey == null) innKey = key;
                            if (n.Role == NpcRole.Shopkeeper && n.Shop == BuildingKind.General && storeKey == null) storeKey = key;
                        }
                    }
                    Goto(80);
                    return;
                case 80:   // a quest giver here: a gold !, the task taken, then (its boss slain) a green ? and the reward
                {
                    if (t < 0.3f) return;
                    if (player.OpenDialog != null) player.ChooseOption(player.OpenDialog.Options.Count - 1);
                    questFlags = new HashSet<string>(player.Me.Flags);
                    var book = player.Quests;
                    giver = map.Npcs.Find(n => book.QuestFor(n) != null && book.QuestFor(n).Goal == QuestGoal.Boss);
                    if (giver == null || !StandBeside(player, map, giver.X, giver.Z)) { Log("no quest giver with a boss to slay in " + map.Name); questTaken = questPaid = true; Goto(82); return; }
                    quest = book.QuestFor(giver);
                    player.Me.Flags.RemoveWhere(f => f.Contains(":" + quest.Id) || f == "slain:" + quest.Boss);
                    char before = book.Mark(giver);
                    string title = player.TalkToNearest(1.6f);
                    var d = player.OpenDialog;
                    bool offered = d != null && d.Options.Count > 0 && d.Options[0].Label == "I'll do it";
                    Log($"{giver.Name} ({before}): \"{title}\" {(d != null ? d.Lines[0] : "no dialog")}");
                    if (offered) player.ChooseOption(0);
                    questTaken = before == '!' && offered && player.Me.Flags.Contains("quest:" + quest.Id) && book.Mark(giver) == ' ';
                    Shot("play-5b-quest");
                    Goto(81);
                    return;
                }
                case 81:
                {
                    if (t < 0.3f) return;
                    var book = player.Quests;
                    player.Me.Flags.Add("slain:" + quest.Boss);
                    char ready = book.Mark(giver);
                    int gold = player.Me.Gold;
                    player.TalkToNearest(1.6f);
                    var d = player.OpenDialog;
                    questPaid = ready == '?' && player.Me.Gold == gold + quest.Gold && player.Me.Flags.Contains("questdone:" + quest.Id);
                    Log($"{quest.Title}, its boss slain ({ready}): {(d != null ? string.Join(" ", d.Lines) : "no dialog")}; gold {gold} -> {player.Me.Gold}");
                    if (d != null) player.ChooseOption(0);
                    Goto(82);
                    return;
                }
                case 82:   // Ogre Falls stays sealed while a task in the old lands is undone; then a task to count kills for, in the Old Keep
                {
                    if (t < 0.3f) return;
                    var falls = world.Map.Places.Find(p => p.IsFinal);
                    player.Me.Flags.Remove("slain:ogreking");
                    player.Me.Flags.Remove("questdone:w_wilds");
                    player.Enter(falls);
                    var d = player.OpenDialog;
                    fallsShut = d != null && d.Title == falls.Name && d.Lines.Count > 1 && d.Lines[1].Contains("undone");
                    Log($"{falls.Name} with a task undone: {(d != null ? d.Lines[1] : "it OPENED")}");
                    if (d != null) player.ChooseOption(0);
                    player.Me.Flags.Clear(); player.Me.Flags.UnionWith(questFlags);
                    player.Me.Flags.RemoveWhere(f => f.Contains(":w_undead"));
                    player.Me.Flags.Add("quest:w_undead");   // fresh: eight skeletons or zombies in the Old Keep
                    if (innKey == null || !player.TravelTo(innKey)) { Finish("no inn in " + map.Name, 3); return; }
                    Goto(50);
                    return;
                }
                case 50:
                case 52:   // inside the inn, then the store: stand beside the keeper
                    if (t < 1f) return;
                    var keeper = map.Npcs.Find(n => n.Role == (step == 50 ? NpcRole.Innkeeper : NpcRole.Shopkeeper));
                    if (keeper != null)
                        for (int k = 0; k < 4; k++)
                            if (map.Walkable(keeper.X + Dirs.DX[k], keeper.Z + Dirs.DZ[k]))
                            {
                                player.StandAt(keeper.X + Dirs.DX[k], keeper.Z + Dirs.DZ[k], (k + 2) % 4);
                                break;
                            }
                    Next(Keys());
                    return;
                case 51:   // talk to the innkeeper and rest: the save is written (to nowhere: Storage.Off) and you're healed
                {
                    if (t < 0.3f) return;
                    string title = player.TalkToNearest(2.5f);
                    int writes = Storage.Writes, gold = player.Me.Gold;
                    player.Me.Hp = Mathf.Max(1, player.Me.MaxHp / 2);
                    if (player.OpenDialog != null) player.ChooseOption(0);   // "Rest the night"
                    rested = Storage.Writes == writes + 1 && player.Me.Hp == player.Me.MaxHp && player.Me.Gold < gold;
                    Log($"the inn ({title ?? "no menu"}): rested, gold {gold} -> {player.Me.Gold}, health {player.Me.Hp}/{player.Me.MaxHp}, saves written {Storage.Writes - writes}");
                    // What would have been written: it must come back the same through JSON (as Storage.Load reads it).
                    var made = player.MakeSave();
                    var back = Newtonsoft.Json.JsonConvert.DeserializeObject<SaveData>(Newtonsoft.Json.JsonConvert.SerializeObject(made));
                    roundTrip = back != null && back.Gold == made.Gold && back.MapKey == made.MapKey && back.Hp == made.Hp
                        && back.Deltas.Count == made.Deltas.Count && back.Bag.Count == made.Bag.Count && back.Flags.Count == made.Flags.Count;
                    Log($"the save: {made.MapKey} at ({made.X}, {made.Z}), {made.Deltas.Count} maps changed, {made.Flags.Count} flags; read back {(roundTrip ? "the same" : "DIFFERENT")}");
                    Shot("play-5b-inn");
                    // A recruit waiting here: hire them (letting one companion go first if the party is full).
                    var recruit = map.Npcs.Find(n => n.Role == NpcRole.Recruit && n.Hire != null);
                    if (recruit == null) { hired = true; Log("no recruit waiting in this inn"); }
                    else
                    {
                        var party = player.Me.Data.Party;
                        if (party.Count >= OgreFalls.Party.MaxSize) party.RemoveAt(party.Count - 1);
                        int before = party.Count, cost = recruit.HirePrice, g = player.Me.Gold;
                        player.Hire(recruit);
                        hired = party.Count == before + 1 && !map.Npcs.Contains(recruit) && player.Me.Gold == g - cost;
                        Log($"hired {recruit.Name} for {cost} gold: party {before} -> {party.Count} ({string.Join(", ", party.ConvertAll(c => $"{c.Title} {c.Hp}/{c.MaxHp}"))})");
                    }
                    if (storeKey == null || !player.TravelTo(storeKey)) { Finish("no general store", 3); return; }
                    Goto(52);
                    return;
                }
                case 53:   // the store: buy a healing potion
                {
                    if (t < 0.3f) return;
                    string title = player.TalkToNearest(2.5f);
                    int potions = player.Me.Potions, gold = player.Me.Gold;
                    var d = player.OpenDialog;
                    int pick = d == null ? -1 : d.Options.FindIndex(o => o.Label.StartsWith("Healing Potion"));
                    if (pick >= 0) player.ChooseOption(pick);
                    bought = player.Me.Potions == potions + 1 && player.Me.Gold < gold;
                    Log($"the store ({title ?? "no menu"}): bought a potion: potions {potions} -> {player.Me.Potions}, gold {gold} -> {player.Me.Gold}");
                    Shot("play-5c-shop");
                    {
                        var shopD = player.OpenDialog;
                        Log(shopD == null ? "no shop box after buying" : $"the keeper: {string.Join(" | ", shopD.Lines)}");
                        int hg = shopD == null ? -1 : shopD.Options.FindIndex(o => o.Label.StartsWith("Haggle"));
                        if (hg >= 0) player.ChooseOption(hg);
                        var after = player.OpenDialog;
                        haggleOk = hg >= 0 && shopD.Lines.Count >= 2 && after != null && !after.Options.Exists(o => o.Label.StartsWith("Haggle"));
                        Log($"haggled: {(after == null ? "no box" : after.Lines[after.Lines.Count - 2])}");
                    }
                    while (player.OpenDialog != null) player.ChooseOption(player.OpenDialog.Options.Count - 1);   // Leave
                    Next(Keys(UnityEngine.InputSystem.Key.B));
                    return;
                }
                case 54:   // B opens the bag
                    if (t < 0.2f) return;
                    Next(Keys());
                    return;
                case 55:
                {
                    if (t < 0.2f) return;
                    var d = player.OpenDialog;
                    bagOpened = d != null && d.Title.StartsWith("Bag");
                    {
                        var me = player.Me;
                        me.Hp = me.MaxHp / 2; int hp0 = me.Hp;
                        me.Gain("Bread");
                        int bread = me.Count("Bread");
                        string ate = me.Eat("Bread", null);
                        for (int s = 0; s < Fighter.MealSecs; s++) me.Tick(null);
                        ate_ = me.Count("Bread") == bread - 1 && me.Hp > hp0;
                        Log($"ate: \"{ate}\" health {hp0} -> {me.Hp}, bread {bread} -> {me.Count("Bread")}");
                        me.Hp = me.MaxHp;
                    }
                    Log(d == null ? "B opened nothing" : $"B opened \"{d.Title}\": {string.Join(" | ", d.Lines)}");
                    Shot("play-5d-bag");
                    if (d != null)
                    {
                        var me = player.Me;
                        var scroll = d.Grid.Find(c => c.Name == "Scroll of Return");
                        bool gridOk = d.Grid.Count == me.BagSize && d.Grid.Exists(c => c.Name == "Healing potion");
                        me.Data.RecallCooldown = 0;
                        scroll?.Act?.Invoke();
                        var rd = player.OpenDialog;
                        bool menuOk = rd != null && rd.Title == "Scroll of Return" && rd.Options[0].Label == "Read it";
                        if (menuOk) player.ChooseOption(0);
                        recalled = gridOk && scroll != null && menuOk && me.Data.RecallCooldown == Trade.RecallCooldownSecs;
                        Log($"bag grid: {d.Grid.Count}/{me.BagSize} cells, scroll {scroll != null}, recall menu {menuOk}, cooldown {me.Data.RecallCooldown}");
                        me.Data.RecallCooldown = 0;
                        player.Me.Data.RecallCooldown = 0;
                        player.StopTravel();
                    }
                    while (player.OpenDialog != null) player.ChooseOption(player.OpenDialog.Options.Count - 1);   // Close
                    var dungeon = world.Map.Places.Find(p => p.Kind == PlaceKind.Dungeon);
                    if (dungeon == null || !player.TravelTo(dungeon.Key + "/L1")) { Finish("no dungeon to go into", 3); return; }
                    Goto(6);
                    return;
                }
                case 6:   // in the dungeon, at the foot of the ladder
                    if (t < 1f) return;
                    int lit = 0;
                    foreach (var l in Object.FindObjectsByType<Light>()) if (l.enabled && l.gameObject.activeInHierarchy && l.type == LightType.Point) lit++;
                    Log($"went into {player.MapKey} ({map.Name}), at {pos}; point lights on: {lit}");
                    Shot("play-5-dungeon");
                    // Stand a square away from a closed door, facing it, and walk into it.
                    doorAt = new Vector2Int(-1, -1);
                    for (int x = 0; x < map.W && doorAt.x < 0; x++)
                        for (int z = 0; z < map.H && doorAt.x < 0; z++)
                        {
                            if (map.T[x, z] != Tile.Door) continue;
                            for (int k = 0; k < 4; k++)
                                if (map.Walkable(x + Dirs.DX[k], z + Dirs.DZ[k]))
                                {
                                    doorAt = new Vector2Int(x, z);
                                    player.StandAt(x + Dirs.DX[k], z + Dirs.DZ[k], (k + 2) % 4);
                                    break;
                                }
                        }
                    Next(Keys());
                    return;
                case 7:
                    if (t < 0.6f) return;
                    Next(Keys(UnityEngine.InputSystem.Key.W));
                    return;
                case 8:   // walk into the door: it opens
                    if (t < 1.2f) return;
                    doorOpened = doorAt.x < 0 || map.Get(doorAt.x, doorAt.y) == Tile.DoorOpen;
                    Log(doorAt.x < 0 ? "no closed door on this level" : $"walked into the door at {doorAt}: it is now {map.Get(doorAt.x, doorAt.y)}");
                    Next(Keys());
                    return;
                case 9:
                    if (t < 0.6f) return;
                    Shot("play-6-door");
                    // Stand beside something lying on the floor, facing it, and walk onto it: it's picked up.
                    item = null;
                    foreach (var it in map.Items)
                    {
                        for (int k = 0; k < 4 && item == null; k++)
                            if (map.Walkable(it.X + Dirs.DX[k], it.Z + Dirs.DZ[k]) && map.Get(it.X + Dirs.DX[k], it.Z + Dirs.DZ[k]) is not (Tile.StairsUp or Tile.StairsDown))
                            {
                                player.StandAt(it.X + Dirs.DX[k], it.Z + Dirs.DZ[k], (k + 2) % 4);
                                item = it;
                            }
                        if (item != null) break;
                    }
                    Goto(30);
                    return;
                case 30:
                    if (t < 0.5f) return;
                    Next(Keys(UnityEngine.InputSystem.Key.W));
                    return;
                case 31:
                    if (t < 0.8f) return;
                    Next(Keys());
                    return;
                case 32:
                    if (t < 0.3f) return;
                    {
                        // Your companions came along: then they wait outside, so the fights below are yours alone.
                        int near = 0, all = 0;
                        foreach (var (c, at) in life(player).MatesAt()) { all++; if (Vector2.Distance(at, pos) < 3.5f) near++; }
                        followed = all > 0 && near == all;
                        Log($"companions: {near} of {all} within 3.5 of you");
                        stashed = new List<Companion>(player.Me.Data.Party);
                        player.Me.Data.Party.Clear();
                    }
                    picked = item == null || !map.Items.Contains(item);
                    Log(item == null ? "nothing lying on this level" : $"walked onto the {item.Kind} at ({item.X}, {item.Z}): {(picked ? "picked up" : "still there")}; standing at {pos}");
                    // Stand a few squares from a creature that moves, in its sight, and wait: it should come for you.
                    foe = null;
                    foreach (var e in map.Enemies)
                    {
                        if (e.Has(Trait.Still)) continue;
                        for (int dx = -5; dx <= 5 && foe == null; dx++)
                            for (int dz = -5; dz <= 5 && foe == null; dz++)
                            {
                                int x = e.X + dx, z = e.Z + dz;
                                float d = Mathf.Sqrt(dx * dx + dz * dz);
                                if (d < 3.5f || d > 5.5f || !map.Walkable(x, z) || map.Get(x, z) is Tile.StairsUp or Tile.StairsDown) continue;
                                if (!map.LineOfSight(x, z, e.X, e.Z)) continue;
                                int face = Mathf.Abs(dx) > Mathf.Abs(dz) ? (dx > 0 ? DirTo(-1, 0) : DirTo(1, 0)) : (dz > 0 ? DirTo(0, -1) : DirTo(0, 1));
                                player.StandAt(x, z, face);
                                foe = e;
                                foeStart = d;
                                hpAtFoe = player.Me.Hp;
                            }
                        if (foe != null) break;
                    }
                    Next(Keys());
                    return;
                case 33:
                    if (t < 3f) return;
                    if (foe != null)
                    {
                        float d = Vector2.Distance(pos, new Vector2(foe.To.X, foe.To.Y));
                        approached = foe.Awake && d < foeStart - 1f;
                        Log($"stood {foeStart:0.0} from a {foe.Def.Key}: 3 s later it is {(foe.Awake ? "awake" : "asleep")} and {d:0.0} away; your health {hpAtFoe} -> {player.Me.Hp}");
                    }
                    else { approached = true; Log("no creature that moves on this level"); }
                    Shot("play-6b-foe");
                    hpBefore = player.Me.Hp;
                    killsBefore = player.Me.Kills;
                    nextSwing = 0f;
                    Goto(40);
                    return;
                case 40:   // fight it: face it and swing until it falls (or 15 s)
                    bool gone = foe == null || !map.Enemies.Contains(foe);
                    if (!gone && !player.IsDead && t < 15f)
                    {
                        if (Time.time >= nextSwing)
                        {
                            player.FaceTowards(new Vector2(foe.To.X, foe.To.Y));
                            swings++;
                            if (player.SwingNow() > 0) landed++;
                            nextSwing = Time.time + 0.65f;
                        }
                        if (swings == 2 && !fightShot) { fightShot = true; Shot("play-6c-fight"); }
                        return;
                    }
                    killed = foe == null || gone;
                    Log(foe == null ? "no foe to fight" : $"fought the {foe.Def.Key}: {swings} swings, {landed} in reach; it is {(gone ? "slain" : $"still alive with {foe.Hp} hp")}; your health {hpBefore} -> {player.Me.Hp}, kills {killsBefore} -> {player.Me.Kills}, level {player.Me.Level}, gold {player.Me.Gold}{(player.IsDead ? " (you fell)" : "")}");
                    Goto(41);
                    return;
                case 45:   // the Firebolt lands
                {
                    if (t < 1.2f) return;
                    bool hit = !map.Enemies.Contains(foe) || foe.Hp < foeHp;
                    Log($"Firebolt at the {foe.Def.Key}: {(hit ? $"hit, {foeHp} -> {foe.Hp} hp" : "missed")}");
                    Shot("play-6e-firebolt");
                    ranged = rangedHits >= 2 && hit;
                    Goto(60);
                    return;
                }
                case 41:   // a second creature, a few squares off and in sight: held still (as a frost scroll would), to be shot at
                {
                    // First, the task taken in town: eight skeletons or zombies slain here count (a spider doesn't).
                    var book = player.Quests;
                    book.Killed(Bestiary.Make(Bestiary.Defs["spider"], 0, 0, 0));
                    for (int i = 0; i < 8; i++) book.Killed(Bestiary.Make(Bestiary.Defs[i % 2 == 0 ? "skeleton" : "zombie"], 0, 0, 0));
                    var sheet = book.Sheet();
                    string line = sheet.Lines.Find(l => l.Contains("Restless Bones"));
                    questCounted = line != null && line.Contains("done!");
                    Log($"in {map.Name}, after a spider and 8 skeletons and zombies: {line ?? "no Restless Bones task"}");
                }
                    foe = null;
                    foreach (var e in map.Enemies)
                    {
                        for (int dx = -5; dx <= 5 && foe == null; dx++)
                            for (int dz = -5; dz <= 5 && foe == null; dz++)
                            {
                                int x = e.X + dx, z = e.Z + dz;
                                float d = Mathf.Sqrt(dx * dx + dz * dz);
                                if (d < 2.5f || d > 4.5f || !map.Walkable(x, z) || map.Get(x, z) is Tile.StairsUp or Tile.StairsDown) continue;
                                if (!map.LineOfSight(x, z, e.X, e.Z)) continue;
                                player.StandAt(x, z, 0);
                                foe = e;
                            }
                        if (foe != null) break;
                    }
                    if (foe != null) { foe.FrozenUntil = 1e9f; foe.Hp = foe.MaxHp = 100000; }   // test only: it stands and lasts
                    if (foe != null) player.FaceTowards(new Vector2(foe.To.X, foe.To.Y));   // for the crosshair: it should find the foe
                    Next(Keys());
                    return;
                case 42:
                case 43:
                case 44:   // an arrow, then a fire scroll, then a Firebolt, each aimed at its chest
                {
                    if (t < (step == 42 ? 0.6f : 1.2f)) return;
                    if (foe == null) { ranged = true; Log("no second creature to shoot at"); Goto(60); return; }
                    if (step == 42)
                    {
                        aimedOk = player.Aimed == foe;
                        Log($"crosshair: on {(player.Aimed == null ? "nothing" : "the " + player.Aimed.Def.Key)}, the {foe.Def.Key} is {Vector2.Distance(pos, new Vector2(foe.To.X, foe.To.Y)):0.0} away");
                    }
                    bool alive = map.Enemies.Contains(foe);
                    if (step > 42)
                    {
                        string what = step == 43 ? "arrow" : "fire scroll";
                        bool hit = !alive || foe.Hp < foeHp;
                        bool spent = step == 43 ? player.Me.Arrows == ammo - 1 : player.Me.FireScrolls == ammo - 1;
                        Log($"{what} at the {foe.Def.Key}: {(hit ? (alive ? $"hit, {foeHp} -> {foe.Hp} hp" : "hit, slain") : "missed")}; {(spent ? "one used" : "NOT used")}");
                        rangedHits += hit && spent ? 1 : 0;
                        if (step == 43) Shot("play-6d-arrow");
                    }
                    if (!alive || step == 44)
                    {
                        if (alive && player.Me.Class == PartyClass.Mage)
                        {
                            int before = foe.Hp;
                            player.Ability(life(player).ChestOf(foe));
                            foeHp = before;
                            Goto(45);
                            return;
                        }
                        ranged = rangedHits >= 2;
                        Goto(60);
                        return;
                    }
                    var chest = life(player).ChestOf(foe);
                    player.FaceTowards(new Vector2(foe.To.X, foe.To.Y));
                    foeHp = foe.Hp;
                    if (step == 42) { ammo = player.Me.Arrows; player.Shoot("arrow", chest); }
                    else { ammo = player.Me.FireScrolls; player.Shoot("fire", chest); }
                    Next(Keys());
                    return;
                }
                case 60:   // a Bandit Lord, put down a few squares off: it should see you and speak
                {
                    if (t < 0.3f) return;
                    boss = null;
                    int px = Mathf.RoundToInt(pos.x), pz = Mathf.RoundToInt(pos.y);
                    for (int r = 3; r <= 5 && boss == null; r++)
                        for (int k = 0; k < 8 && boss == null; k++)
                        {
                            int x = px + Mathf.RoundToInt(Mathf.Cos(k * Mathf.PI / 4f) * r), z = pz + Mathf.RoundToInt(Mathf.Sin(k * Mathf.PI / 4f) * r);
                            if (!map.In(x, z) || !map.Walkable(x, z) || !map.LineOfSight(px, pz, x, z)) continue;
                            boss = life(player).Bring("banditlord", new Vector2(x, z));
                            player.FaceTowards(new Vector2(x, z));
                        }
                    player.Me.Hp = player.Me.MaxHp = Mathf.Max(player.Me.MaxHp, 400);   // test only: you outlast it
                    if (boss == null) { bossDone = true; Log("no room for a boss"); GotoLadder(player, map); return; }
                    enemiesBefore = map.Enemies.Count;
                    Goto(61);
                    return;
                }
                case 61:   // hurt it to two thirds (furious), then to a third (desperate: it calls its men)
                {
                    if (t < 1.5f) return;
                    bool spoke = life(player).Spoke(boss);
                    life(player).Wound(boss, Mathf.Max(1, boss.Hp - boss.MaxHp * 2 / 3 + 1));
                    int phase1 = boss.Phase;
                    life(player).Wound(boss, Mathf.Max(1, boss.Hp - boss.MaxHp / 3 + 1));
                    int called = map.Enemies.Count - enemiesBefore;
                    Log($"Bandit Lord: {(spoke ? "spoke" : "said NOTHING")}; at {boss.MaxHp * 2 / 3 - 1} hp phase {phase1}, now {boss.Hp} hp phase {boss.Phase}; {called} came to its call; your health {player.Me.Hp}");
                    bossPhases = spoke && phase1 >= 1 && boss.Phase == 2 && called > 0;
                    Shot("play-8a-boss");
                    Goto(62);
                    return;
                }
                case 62:   // let it fight a moment (lunges, parries), then finish it: the Captain's Seal
                {
                    if (t < 2.5f) return;
                    int hp = player.Me.Hp;
                    bool alive = map.Enemies.Contains(boss);
                    if (alive) life(player).Wound(boss, boss.Hp + 5);
                    var box = player.OpenDialog;
                    bool seal = player.Me.Flags.Contains("seal") && player.Me.Flags.Contains("slain:banditlord");
                    Log($"Bandit Lord {(alive ? "slain" : "was already dead")}; your health {player.Me.MaxHp} -> {hp}; seal {seal}; dialog \"{box?.Title}\": {(box != null ? string.Join(" ", box.Lines) : "none")}");
                    bossReward = seal && box?.Title == "The Captain's Seal";
                    Shot("play-8b-seal");
                    foreach (var e in map.Enemies.ToArray()) if (e.Def.Key == "bandit" && e.Awake) life(player).Wound(e, e.Hp + 5);   // its men, so the climb out is quiet
                    if (box != null) player.ChooseOption(0);
                    bossDone = true;
                    Goto(63);
                    return;
                }
                case 63:   // the Cinder Queen, a few squares off: she spits liquid fire and the ground burns
                {
                    if (t < 0.3f) return;
                    int px = Mathf.RoundToInt(pos.x), pz = Mathf.RoundToInt(pos.y);
                    isleBoss = null;
                    for (int r = 3; r <= 5 && isleBoss == null; r++)
                        for (int k = 0; k < 8 && isleBoss == null; k++)
                        {
                            int x = px + Mathf.RoundToInt(Mathf.Cos(k * Mathf.PI / 4f) * r), z = pz + Mathf.RoundToInt(Mathf.Sin(k * Mathf.PI / 4f) * r);
                            if (!map.In(x, z) || !map.Walkable(x, z) || !map.LineOfSight(px, pz, x, z)) continue;
                            isleBoss = life(player).Bring("cinderqueen", new Vector2(x, z));
                            player.FaceTowards(new Vector2(x, z));
                        }
                    player.Me.Hp = player.Me.MaxHp;
                    if (isleBoss == null) { fireBurned = fistsCame = true; Log("no room for the Cinder Queen"); GotoLadder(player, map); return; }
                    Goto(64);
                    return;
                }
                case 64:
                {
                    if (t < 6f && life(player).Burning == 0) return;
                    fireBurned = life(player).Burning > 0;
                    Log($"Cinder Queen: {life(player).Burning} patches of burning ground after {t:0.0} s; your health {player.Me.Hp}/{player.Me.MaxHp}");
                    Shot("play-8c-cinder");
                    if (map.Enemies.Contains(isleBoss)) life(player).Wound(isleBoss, isleBoss.Hp + 5);
                    if (player.OpenDialog != null) { Log($"\"{player.OpenDialog.Title}\""); player.ChooseOption(0); }
                    // Morvanna, with two fire crystals beside her: desperate, she calls the titan's fists.
                    var at = new Vector2(isleBoss.To.X, isleBoss.To.Y);
                    isleBoss = life(player).Bring("morvanna", at);
                    int ax = Mathf.RoundToInt(at.x), az = Mathf.RoundToInt(at.y), crystals = 0;
                    for (int k = 0; k < 8 && crystals < 2; k++)
                    {
                        int x = ax + Dirs.DX[k % 4] * (1 + k / 4), z = az + Dirs.DZ[k % 4] * (1 + k / 4);
                        if (map.In(x, z) && map.Walkable(x, z)) { life(player).Bring("firecrystal", new Vector2(x, z)); crystals++; }
                    }
                    player.Me.Hp = player.Me.MaxHp;
                    life(player).Wound(isleBoss, Mathf.Max(1, isleBoss.Hp - isleBoss.MaxHp / 3 + 1));
                    Goto(65);
                    return;
                }
                case 65:
                {
                    if (t < 2.5f) return;
                    fistsCame = life(player).FistsCalled > 0;
                    Log($"Morvanna at phase {isleBoss.Phase}: {life(player).FistsCalled} titan's fists called; your health {player.Me.Hp}/{player.Me.MaxHp}");
                    Shot("play-8d-fists");
                    foreach (var e in map.Enemies.ToArray()) if (e != foe && (e.Awake || e.Def.Key == "firecrystal")) life(player).Wound(e, e.Hp + 5);
                    if (player.OpenDialog != null) { wonScreen = player.OpenDialog.Big && player.OpenDialog.Title == "THE EMBER WITCH IS DEFEATED" && player.IsFrozen; Log($"\"{player.OpenDialog.Title}\" (victory screen {wonScreen}, haggle {haggleOk}, ate {ate_})"); player.ChooseOption(0); }
                    if (player.OpenDialog != null) { Log($"then \"{player.OpenDialog.Title}\""); player.ChooseOption(0); }
                    player.Me.Hp = player.Me.MaxHp;
                    Goto(66);
                    return;
                }
                case 66:   // a hidden spike trap on this level: stand beside it and walk on
                {
                    if (t < 0.3f) return;
                    trapAt = null;
                    for (int x = 0; x < map.W && trapAt == null; x++)
                        for (int z = 0; z < map.H && trapAt == null; z++)
                        {
                            if (map.Get(x, z) != Tile.TrapHidden) continue;
                            for (int k = 0; k < 4; k++)
                            {
                                int bx = x - Dirs.DX[k], bz = z - Dirs.DZ[k];
                                if (!map.Walkable(bx, bz) || map.Get(bx, bz) is Tile.TrapHidden or Tile.TrapShown or Tile.StairsUp or Tile.StairsDown) continue;
                                player.StandAt(bx, bz, k);
                                trapAt = new Vector2Int(x, z);
                                break;
                            }
                        }
                    if (trapAt == null) { trapSprung = true; Log("no hidden trap on this level"); GotoLadder(player, map); return; }
                    trapHp = player.Me.Hp;
                    Next(Keys(UnityEngine.InputSystem.Key.W));
                    return;
                }
                case 67:
                    if (t < 0.45f) return;
                    Next(Keys());
                    return;
                case 68:
                {
                    if (t < 0.3f) return;
                    var v = trapAt.Value;
                    trapSprung = map.Get(v.x, v.y) == Tile.TrapShown && player.Me.Hp < trapHp;
                    Log($"the spike trap at ({v.x}, {v.y}): now {map.Get(v.x, v.y)}; your health {trapHp} -> {player.Me.Hp}; standing at {pos}");
                    Shot("play-8e-trap");
                    GotoLadder(player, map);
                    return;
                }
                case 10:
                    if (t < 0.5f) return;
                    Next(Keys(UnityEngine.InputSystem.Key.W));
                    return;
                case 11:
                    if (t < 1.5f) return;
                    Next(Keys());
                    return;
                case 12:
                    if (t < 1f) return;
                    bool out_ = player.MapKey == "world";
                    if (stashed != null) { player.Me.Data.Party.AddRange(stashed); stashed = null; }   // back with you for the voyages
                    Log($"climbed the ladder: now on {player.MapKey} at {pos}");
                    Shot("play-7-out");
                    {
                        int seen = 0;
                        foreach (bool b in map.Explored) if (b) seen++;
                        var pic = player.MapPicture;
                        File.WriteAllBytes(Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "screenshots", "unity")), "play-7b-map.png"), pic.EncodeToPNG());
                        mapped = seen > 50;
                        Log($"the map: {seen} squares of the world seen, picture {pic.width}x{pic.height}");
                    }
                    outOk = out_;
                    Goto(70);
                    return;
                case 70:   // the western ferryman: no passage east without the seal, then with it
                {
                    if (t < 0.5f) return;
                    flagsBefore = new HashSet<string>(player.Me.Flags);
                    var ferryman = map.Npcs.Find(n => n.Role == NpcRole.Ferryman && n.Port?.Continent == 0);
                    if (ferryman == null || !StandBeside(player, map, ferryman.X, ferryman.Z)) { Log("no western ferryman to talk to"); EndSea(player); return; }
                    player.Me.Flags.Remove("seal");
                    string title = player.TalkToNearest(1.6f);
                    var no = player.OpenDialog;
                    bool refused = title == "Ferryman" && no != null && no.Options.Count == 1;
                    if (no != null) player.ChooseOption(0);
                    player.Me.Flags.Add("seal");
                    player.TalkToNearest(1.6f);
                    var yes = player.OpenDialog;
                    bool offered = yes != null && yes.Options.Count >= 2 && yes.Options[0].Label.StartsWith("Sail to");
                    Log($"ferryman at {ferryman.Port.Name}: without the seal {(refused ? "refused" : "did NOT refuse")}; with it: \"{yes?.Options[0].Label}\"");
                    seaGold = player.Me.Gold;
                    if (!refused || !offered) { EndSea(player); return; }
                    player.ChooseOption(0);
                    Goto(71);
                    return;
                }
                case 71:   // ashore in the east, and the captain there: to the Isles with the chart
                {
                    if (t < 1.5f) return;
                    var east = map.Places.Find(p => p.IsPort && p.Continent == 1);
                    float d = Vector2.Distance(pos, new Vector2(east.LandX, east.LandZ));
                    ferried = d < 1.5f && player.Me.Gold < seaGold;
                    Log($"after the ferry: {d:0.0} from {east.Name}'s landing, gold {seaGold} -> {player.Me.Gold}");
                    Shot("play-9a-ferry");
                    var captain = map.Npcs.Find(n => n.Role == NpcRole.Captain && n.Port == east) ?? map.Npcs.Find(n => n.Role == NpcRole.Ferryman && n.Port == east);
                    if (captain == null || !StandBeside(player, map, captain.X, captain.Z)) { Log("no captain at the eastern port"); EndSea(player); return; }
                    player.Me.Flags.Add("chart");
                    player.TalkWith(captain);   // the ferryman may stand nearer
                    var box = player.OpenDialog;
                    int sail = box == null ? -1 : box.Options.FindIndex(o => o.Label.StartsWith("Sail to the Shattered Isles"));
                    Log($"{box?.Title}: {(sail >= 0 ? box.Options[sail].Label : "no passage to the Isles")}");
                    if (sail < 0) { if (box != null) player.ChooseOption(box.Options.Count - 1); EndSea(player); return; }
                    seaGold = player.Me.Gold;
                    player.ChooseOption(sail);
                    Goto(72);
                    return;
                }
                case 72:   // on the Isles: the Forge gates hold without the keys; then a boatman rows you to another island
                {
                    if (t < 1.5f) return;
                    var isles = map.Places.Find(p => p.IsPort && p.Continent == 2);
                    float d = Vector2.Distance(pos, new Vector2(isles.LandX, isles.LandZ));
                    sailed = d < 1.5f && player.Me.Flags.Contains("isles");
                    Log($"after the Gull: {d:0.0} from {isles.Name}'s landing, gold {seaGold} -> {player.Me.Gold}, isles flag {player.Me.Flags.Contains("isles")}");
                    Shot("play-9b-isles");
                    var forge = map.Places.Find(p => p.Continent == 2 && p.Island == WorldGen.Kharun && p.Kind != PlaceKind.Town);
                    if (forge != null)
                    {
                        foreach (var k in new[] { "emberkey:ice", "emberkey:fire", "emberkey:sea" }) player.Me.Flags.Remove(k);
                        player.Enter(forge);
                        var gate = player.OpenDialog;
                        forgeShut = gate != null && gate.Lines.Count > 1 && gate.Lines[1].Contains("0 of the 3");
                        Log($"{forge.Name} without the keys: {(gate != null ? gate.Lines[1] : "it OPENED")}");
                        if (gate != null) player.ChooseOption(0);
                    }
                    else { forgeShut = true; Log("no place on Mount Kharun"); }
                    var boatman = map.Npcs.Find(n => n.Role == NpcRole.Boatman && n.Landing != null && n.Landing.Island == WorldGen.Saltspray);
                    if (boatman == null || !StandBeside(player, map, boatman.X, boatman.Z)) { Log("no boatman on Saltspray"); EndSea(player); return; }
                    player.TalkToNearest(1.6f);
                    var row = player.OpenDialog;
                    if (row == null || row.Options.Count < 2) { Log("the boatman offers nothing"); EndSea(player); return; }
                    rowTo = map.Landings.Find(l => row.Options[0].Label.Contains(l.Name));
                    Log($"{row.Title}: \"{row.Options[0].Label}\"");
                    player.ChooseOption(0);
                    Goto(73);
                    return;
                }
                case 73:
                {
                    if (t < 1.5f) return;
                    float d = rowTo == null ? 99f : Vector2.Distance(pos, new Vector2(rowTo.LandX, rowTo.LandZ));
                    rowed = d < 1.5f;
                    Log($"rowed to {rowTo?.Name}: {d:0.0} from its landing");
                    Shot("play-9c-rowed");
                    EndSea(player);
                    return;
                }
                case 74:
                {
                    var sheet = player.Sheet();
                    player.Pause();
                    bool frozen = player.IsFrozen;
                    player.ChooseOption(0);
                    var t0 = Time.realtimeSinceStartup;
                    var made = Sfx.RenderAll();
                    var loop = Sfx.OutdoorAmbience();
                    sounds = made.Length == System.Enum.GetValues(typeof(Snd)).Length && made.All(m => m.Dry.Length >= 2 && m.Dry.All(x => x.Length > 100 && x.All(v => !float.IsNaN(v) && System.Math.Abs(v) <= 1f)) && m.Cave.Length == m.Dry.Length) && loop.Length == Sfx.Rate * 16;
                    Log($"sounds: {made.Length} made, {made.Sum(m => m.Dry.Length)} takes, loop {loop.Length / (float)Sfx.Rate:0.0} s, in {Time.realtimeSinceStartup - t0:0.0} s");
                    string swapped = player.AssignPad(PadAction.Eat, PadMap.LeftFaceUp);
                    bool remapOk = player.PadButton(PadAction.Eat) == PadMap.LeftFaceUp && player.PadButton(PadAction.Elixir) == PadMap.NotSet;
                    player.ResetPad();
                    remapped = remapOk && player.PadButton(PadAction.Elixir) == PadMap.LeftFaceUp && player.PadButton(PadAction.Eat) == PadMap.NotSet;
                    string keySwap = player.AssignKey(KeyAction.Eat, UnityEngine.InputSystem.Key.F);
                    bool keysOk = player.KeyFor(KeyAction.Eat) == UnityEngine.InputSystem.Key.F && player.KeyFor(KeyAction.Potion) == UnityEngine.InputSystem.Key.H;
                    player.ResetKeys();
                    keysOk = keysOk && player.KeyFor(KeyAction.Eat) == UnityEngine.InputSystem.Key.H && player.KeyFor(KeyAction.Potion) == UnityEngine.InputSystem.Key.F;
                    remapped = remapped && keysOk;
                    Log($"controller: {swapped} Reset: {remapped}");
                    Log($"keys: {keySwap} Reset: {keysOk}");
                    menus = sheet.Lines.Count > 3 && frozen && !player.IsFrozen;
                    Log($"menus: sheet \"{sheet.Title}\" with {sheet.Lines.Count} lines, first \"{sheet.Lines[0]}\"; paused {frozen}, resumed {!player.IsFrozen}");
                }
                    Goto(90);
                    return;
                case 90:   // the chill: walk a second as you are, then a second chilled, from the same spot
                {
                    if (t < 0.3f) return;
                    if (player.OpenDialog != null) player.ChooseOption(player.OpenDialog.Options.Count - 1);
                    player.TravelTo("world");
                    var w = world.Current;
                    var st = w.Places.Find(p => p.Kind == PlaceKind.Town && p.Continent == 0);
                    chillFrom = new Vector2Int(st.X, st.Z); chillDir = 0;
                    int best = -1;
                    foreach (var (x, z) in Around(st.X, st.Z, 6))
                        for (int k = 0; k < 4; k++)
                        {
                            int run = 0;
                            while (run < 8 && w.Walkable(x + Dirs.DX[k] * (run + 1), z + Dirs.DZ[k] * (run + 1)) && w.Get(x + Dirs.DX[k] * (run + 1), z + Dirs.DZ[k] * (run + 1)) == w.Get(x, z)) run++;
                            if (w.Get(x, z) == Tile.Grass && run > best) { best = run; chillFrom = new Vector2Int(x, z); chillDir = k; }
                        }
                    player.StandAt(chillFrom.x, chillFrom.y, chillDir);
                    mark = player.GamePosition;
                    Goto(91);
                    InputSystem.QueueStateEvent(kb, Keys(UnityEngine.InputSystem.Key.W));
                    return;
                }
                case 91:
                    if (t < 1f) return;
                    walkFree = Vector2.Distance(mark, pos);
                    InputSystem.QueueStateEvent(kb, Keys());
                    Goto(92);
                    return;
                case 92:
                    if (t < 0.3f) return;
                    player.StandAt(chillFrom.x, chillFrom.y, chillDir);
                    mark = player.GamePosition;
                    life(player).ChillAt(mark, 4f);
                    Goto(93);
                    InputSystem.QueueStateEvent(kb, Keys(UnityEngine.InputSystem.Key.W));
                    return;
                case 93:
                {
                    if (t < 1f) return;
                    float walkCold = Vector2.Distance(mark, pos);
                    InputSystem.QueueStateEvent(kb, Keys());
                    float ratio = walkCold / Mathf.Max(0.01f, walkFree);
                    chilled = life(player).Chilled && ratio > 0.4f && ratio < 0.7f;
                    Log($"the chill: walked {walkFree:0.00} in a second, {walkCold:0.00} chilled (x{ratio:0.00}, raylib x0.55), still chilled {life(player).Chilled}");
                    Goto(94);
                    return;
                }
                case 94:   // Old Gnasher: put in his sea with the chart in hand; he surfaces, dives, and his death gives an Ember Key
                {
                    if (t < 0.3f) return;
                    flagsBefore = new HashSet<string>(player.Me.Flags);
                    player.Me.Flags.Add("chart");
                    foreach (var f in new[] { "slain:oldgnasher", "emberkey:sea" }) player.Me.Flags.Remove(f);
                    gnasher = life(player).SummonGnasher();
                    if (gnasher == null) { Log("Old Gnasher didn't come"); Goto(96); return; }
                    var sea = GnasherSea.For(world.Current);
                    var g = new Vector2(gnasher.X, gnasher.Z);
                    var shore = sea.Shore.Where(s => world.Current.Walkable(s.x, s.z)).OrderBy(s => (new Vector2(s.x, s.z) - g).sqrMagnitude).First();
                    var to = g - new Vector2(shore.x, shore.z);
                    int dir = Mathf.Abs(to.x) > Mathf.Abs(to.y) ? DirTo(to.x > 0 ? 1 : -1, 0) : DirTo(0, to.y > 0 ? 1 : -1);
                    player.StandAt(shore.x, shore.z, dir);
                    gnasherUnder = life(player).IsSubmerged(gnasher);
                    surfaced = dived = false;
                    Log($"Old Gnasher at {g}, {Vector2.Distance(g, new Vector2(shore.x, shore.z)):0.0} from you on the shore; under the water {gnasherUnder}");
                    Goto(95);
                    return;
                }
                case 95:
                {
                    player.Me.Hp = player.Me.MaxHp;   // this is about him, not about you
                    if (gnasher.Awake && gnasher.Sink < 0.35f) surfaced = true;
                    if (surfaced && !dived && gnasher.Sink > 0.5f)
                    {
                        dived = true;
                        int hp0 = gnasher.Hp;
                        life(player).Wound(gnasher, 10);
                        immune = gnasher.Hp == hp0;
                    }
                    if (!(dived && gnasher.Sink < 0.35f) && t < 22f) return;   // wait for him to come up again
                    if (surfaced && !gnasherShot) { gnasherShot = true; Shot("play-10-gnasher"); }
                    bool alive = world.Current.Enemies.Contains(gnasher);
                    if (alive) life(player).Wound(gnasher, gnasher.Hp + 5);
                    fell = life(player).Falls > 0;
                    var box = player.OpenDialog;
                    bool key = player.Me.Flags.Contains("emberkey:sea") && player.Me.Flags.Contains("slain:oldgnasher");
                    gnasherOk = gnasherUnder && surfaced && dived && immune && fell && key && box != null && box.Title.EndsWith("Ember Key");
                    Log($"Old Gnasher: surfaced {surfaced}, dived {dived}, out of reach under water {immune}, toppled {fell} (after {t:0.0} s); slain {alive}, key {key}, \"{box?.Title}\": {(box != null ? box.Lines[0] : "")}");
                    while (player.OpenDialog != null) player.ChooseOption(0);
                    player.Me.Flags.Clear(); player.Me.Flags.UnionWith(flagsBefore);
                    Goto(96);
                    return;
                }
                case 96:   // a letter to carry: a gold ! over the one who asks, gone once taken; the port's innkeeper pays
                {
                    if (t < 0.3f) return;
                    var book = player.Quests;
                    var q = SideQuests.All.First(s => s.Id == "w_letter");
                    flagsBefore = new HashSet<string>(player.Me.Flags);
                    player.Me.Flags.RemoveWhere(f => f.Contains(":" + q.Id));
                    Npc asker = null;
                    foreach (var tn in world.Map.Places.Where(p => p.Kind == PlaceKind.Town && p.Continent == q.Continent))
                    {
                        player.TravelTo(tn.Key);
                        asker = world.Current.Npcs.Find(n => book.QuestFor(n) == q);
                        if (asker != null) break;
                    }
                    if (asker == null || !StandBeside(player, world.Current, asker.X, asker.Z)) { Log("nobody asks for a letter to be carried"); Goto(97); return; }
                    char before = book.Mark(asker);
                    bool overHead = life(player).Heads().Any(h => h.who == asker);
                    player.TalkToNearest(1.6f);
                    var d = player.OpenDialog;
                    bool offered = d != null && d.Options.Count > 0 && d.Options[0].Label == "I'll do it";
                    if (offered) player.ChooseOption(0);
                    while (player.OpenDialog != null) player.ChooseOption(player.OpenDialog.Options.Count - 1);
                    char after = book.Mark(asker);
                    var port = world.Map.Places.Find(p => p.Kind == PlaceKind.Town && p.IsPort && p.Continent == q.Continent);
                    player.TravelTo(port.Key);
                    int gold = player.Me.Gold;
                    bool handed = book.DeliverLetter(null);
                    var paid = player.OpenDialog;
                    letterOk = before == '!' && overHead && offered && after == ' ' && handed && player.Me.Gold == gold + q.Gold && book.Paid(q);
                    marksOk = before == '!' && after == ' ' && overHead;
                    Log($"{asker.Name} ({before}, over their head {overHead}) offers \"{q.Title}\": taken {offered}, then ({after}); at {port.Name}'s inn: {(paid != null ? string.Join(" ", paid.Lines) : "nothing")}; gold {gold} -> {player.Me.Gold}");
                    while (player.OpenDialog != null) player.ChooseOption(0);
                    player.Me.Flags.Clear(); player.Me.Flags.UnionWith(flagsBefore);
                    Goto(97);
                    return;
                }
                case 97:   // Ogre Falls: the waterfall stands at the place, its water flowing
                {
                    if (t < 0.3f) return;
                    player.TravelTo("world");
                    var w = world.Current;
                    var falls = w.Places.Find(p => p.IsFinal);
                    int k = GameMaps.OpenDir(w, falls.X, falls.Z);
                    int sx = falls.X + Dirs.DX[k] * 4, sz = falls.Z + Dirs.DZ[k] * 4;
                    player.StandAt(sx, sz, DirTo(-Dirs.DX[k], -Dirs.DZ[k]));
                    var water = GameObject.Find("Ogre Falls water");
                    fallsShown = water != null && water.GetComponent<MeshFilter>().sharedMesh.vertexCount > 20;
                    Log($"Ogre Falls at ({falls.X}, {falls.Z}), opening {k}: water sheet {fallsShown}");
                    Goto(98);
                    return;
                }
                case 98:
                    if (t < 1.5f) return;
                    Shot("play-11-falls");
                    Goto(99);
                    return;
                case 99:   // voices: a townsperson's words are read out in their voice, and the computer's speech really makes sound
                {
                    if (t < 0.3f) return;
                    var home = world.Map.Places.Find(p => p.Kind == PlaceKind.Town && p.Continent == 0);
                    player.TravelTo(home.Key);
                    var v = world.Current.Npcs.Find(n => n.Role == NpcRole.Villager);
                    Voice.LastWho = Voice.LastText = "";
                    if (v != null && StandBeside(player, world.Current, v.X, v.Z)) player.TalkToNearest(1.6f);
                    while (player.OpenDialog != null) player.ChooseOption(player.OpenDialog.Options.Count - 1);
                    townVoice = Voice.LastWho.StartsWith("villager") && Voice.LastText.Length > 0 && !Voice.LastText.Contains("\"");
                    Log($"{v?.Name} speaks as {Voice.LastWho}: \"{Voice.LastText}\"");
                    Voice.Off = false;
                    voiceMade = Voice.Made;
                    Voice.Speak("The road east is not safe, traveller.", "innkeeper#3");
                    Goto(100);
                    return;
                }
                case 100:
                    Voice.Update();
                    if (Voice.Made == voiceMade && !Voice.Broken && t < 25f) return;
                    spoke = Voice.Made > voiceMade;
                    Log($"computer speech: made {Voice.Made - voiceMade} line(s) in {t:0.0} s, broken {Voice.Broken}");
                    Voice.Stop();
                    Voice.Off = true;
                    Goto(101);
                    return;
                case 101:   // co-op: a pretend friend joins over the network (this machine), walks, swings, and leaves
                {
                    var pty = player.Me.Data.Party;
                    if (pty != null && pty.Count >= Party.MaxSize) pty.RemoveAt(pty.Count - 1);   // room for the friend
                    player.StartHosting(quiet: true);
                    fakeLink = new NetLink(new System.Net.Sockets.TcpClient("127.0.0.1", NetLink.Port));
                    fakeLink.Send(new NetMsg { T = "hello", Hello = new NetHello { Version = NetLink.Version, Name = "Tester", Class = PartyClass.Archer } });
                    Goto(102);
                    return;
                }
                case 102:
                {
                    while (fakeLink.TryReceive(out var msg))
                    {
                        if (msg.T == "welcome") coopWelcomed = true;
                        if (msg.T == "snap" && msg.Snap != null) coopSnap = msg.Snap;
                    }
                    if ((coopSnap == null || player.GuestMate == null) && t < 10f) return;
                    var g = player.GuestMate;
                    var me = coopSnap?.Party.Find(m => m.Remote);
                    coopJoined = coopWelcomed && g != null && me != null && me.Name == "Tester" && coopSnap.Seed == world.BuiltSeed;
                    Log($"co-op: welcomed {coopWelcomed}, in the party {g != null}, snapshot {coopSnap != null} ({coopSnap?.Party.Count} in party, {coopSnap?.Enemies.Count} foes, map {coopSnap?.MapKey})");
                    if (g != null && coopSnap != null)
                    {
                        coopFrom = new Vector2(g.To.X, g.To.Y);
                        var to = coopFrom;
                        foreach (var d in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
                            if (world.Current.Walkable(Mathf.RoundToInt(coopFrom.x + d.x * 0.4f), Mathf.RoundToInt(coopFrom.y + d.y * 0.4f))) { to = coopFrom + d * 0.4f; break; }
                        coopTo = to;
                        fakeLink.Send(new NetMsg { T = "cmd", Cmd = new NetCmd { Kind = "state", X = to.x, Z = to.y, Yaw = 0f, Warp = coopSnap.Warp } });
                        fakeLink.Send(new NetMsg { T = "cmd", Cmd = new NetCmd { Kind = "melee", Yaw = 0f } });
                    }
                    Goto(103);
                    return;
                }
                case 103:
                {
                    while (fakeLink.TryReceive(out var msg)) if (msg.T == "snap" && msg.Snap != null) coopSnap = msg.Snap;
                    if (t < 1f) return;
                    var g = player.GuestMate;
                    coopMoved = g != null && Vector2.Distance(new Vector2(g.To.X, g.To.Y), coopTo) < 0.05f && coopTo != coopFrom;
                    var me = coopSnap?.Party.Find(m => m.Remote);
                    Log($"co-op: the friend walked {coopFrom} -> {(g == null ? "?" : new Vector2(g.To.X, g.To.Y).ToString())} (asked {coopTo}); the next snapshot has them at ({me?.X}, {me?.Z})");
                    fakeLink.Send(new NetMsg { T = "bye" });
                    Goto(104);
                    return;
                }
                case 104:
                    if (player.GuestMate != null && t < 3f) return;
                    coopLeft = player.GuestMate == null && !(player.Me.Data.Party?.Exists(c => c.Remote) ?? false);
                    Log($"co-op: the friend left cleanly {coopLeft}");
                    fakeLink.Dispose();
                    player.StopHosting();
                    coopOk = coopJoined && coopMoved && coopLeft;
                    Goto(105);
                    return;
                case 105:   // the shops' name boards: stand in the street before the inn and look at its door
                {
                    var tn = world.Map.Places.Find(p => p.Kind == PlaceKind.Town && p.Continent == 0);
                    player.TravelTo(tn.Key);
                    var m = world.Current;
                    var inn = m.Buildings.Find(bd => bd.Kind == BuildingKind.Inn);
                    var boards = GameObject.Find("Shop signs");
                    int shops = m.Buildings.Count(bd => bd.Kind != BuildingKind.House);
                    signsShown = boards != null && boards.GetComponent<MeshFilter>().sharedMesh.vertexCount == shops * 4 && shops > 0;
                    for (int back = 2; inn != null && back <= 4; back++)
                        if (m.Walkable(inn.DoorX, inn.DoorZ + back)) { player.StandAt(inn.DoorX, inn.DoorZ + back, DirTo(0, -1)); break; }
                    Log($"shop signs: {shops} shops, board faces {(boards == null ? 0 : boards.GetComponent<MeshFilter>().sharedMesh.vertexCount / 4)}");
                    Goto(106);
                    return;
                }
                case 106:
                {
                    if (t < 1.5f) return;
                    // Look straight at the inn's board from the street (the camera is put back by the next frame).
                    var boards = GameObject.Find("Shop signs");
                    var inn = world.Current.Buildings.Find(bd => bd.Kind == BuildingKind.Inn);
                    if (boards != null && inn != null)
                    {
                        var v = boards.GetComponent<MeshFilter>().sharedMesh.vertices;
                        int best = 0;
                        for (int q = 0; q < v.Length; q += 4)
                            if (Far(v, q, inn) < Far(v, best, inn)) best = q;
                        var centre = boards.transform.TransformPoint((v[best] + v[best + 2]) / 2f);
                        var facing = boards.transform.TransformDirection(Vector3.forward).normalized;
                        var cam = Camera.main;
                        cam.transform.position = centre + facing * 1.1f + Vector3.down * 0.15f;
                        cam.transform.LookAt(centre + Vector3.down * 0.25f);
                    }
                    Shot("play-12-signs");
                    Goto(107);
                    return;
                }
                case 107:   // a new adventure: you start inside your home town, not on the world map outside it
                    player.NewGame(PartyClass.Archer, "Wren");   // as if you'd picked Archer and typed Wren
                    Goto(108);
                    return;
                case 108:
                {
                    if (t < 1.5f) return;
                    var home = world.Map.Places.Find(p => p.IsHome);
                    startsInTown = home != null && world.Current.Key == home.Key && player.Me.Level == 1 && player.Me.Data.RecallKey == home.Key;
                    var heldThing = player.GetComponentsInChildren<Transform>(true).FirstOrDefault(tr => tr.name.StartsWith("Held "));
                    holdsWeapon = heldThing != null && heldThing.GetComponentsInChildren<Renderer>().Length > 0;
                    named = player.Me.Data.Name == "Wren" && player.MakeSave().Name == "Wren" && player.HeroName == "Wren";
                    Log($"your hero is called {player.HeroName}; the save would say \"{player.MakeSave().Name}\"");
                    Log($"your archer holds: {heldThing?.name ?? "nothing"}");
                    Log($"new adventure: starts on {world.Current.Key} ({world.Current.Name}), home is {home?.Key}, Scroll of Return bound to {player.Me.Data.RecallKey}");
                    Shot("play-13-new-adventure");
                    Goto(109);
                    return;
                }
                case 109:
                    Finish($"done: door {doorOpened}, talked {said != null}, picked up {picked}, foe came {approached}, killed it {killed}, shot it {ranged}, rested {rested}, save reads back {roundTrip}, bought {bought}, bag {bagOpened}, boss phases {bossPhases}, boss reward {bossReward}, out {outOk}, ferry {ferried}, ship {sailed}, forge shut {forgeShut}, rowed {rowed}, quest taken {questTaken}, paid {questPaid}, counted {questCounted}, falls shut {fallsShut}, hired {hired}, companions follow {followed}, map {mapped}, burning ground {fireBurned}, titan fists {fistsCame}, trap {trapSprung}, menus {menus}, sounds {sounds}, victory screen {wonScreen}, haggle {haggleOk}, ate {ate_}, recall {recalled}, chill {chilled}, Old Gnasher {gnasherOk}, letter {letterOk}, quest marks {marksOk}, controller buttons {remapped}, waterfall {fallsShown}, town voices {townVoice}, speech {spoke}, crosshair on the foe {aimedOk}, co-op {coopOk}, new adventure in town {startsInTown}, weapon in hand {holdsWeapon}, named {named}, shop signs {signsShown}, frames off the walkable squares {offTiles}", offTiles == 0 && menus && sounds && wonScreen && haggleOk && ate_ && recalled && chilled && gnasherOk && letterOk && marksOk && remapped && fallsShown && townVoice && spoke && aimedOk && startsInTown && holdsWeapon && named && coopOk && signsShown && hired && followed && mapped && fireBurned && fistsCame && trapSprung && doorOpened && outOk && ferried && sailed && forgeShut && rowed && questTaken && questPaid && questCounted && fallsShut && said != null && picked && approached && killed && ranged && rested && roundTrip && bought && bagOpened && (bossDone && bossPhases && bossReward) ? 0 : 2);
                    return;
            }
        }

        static Vector2Int doorAt;
        static bool doorOpened, picked, approached;
        static bool menus, sounds, wonScreen, haggleOk, ate_, recalled, chilled, gnasherOk, letterOk, marksOk, surfaced, dived, gnasherUnder, gnasherShot, immune, remapped, fell, fallsShown, townVoice, spoke; static int voiceMade;
        static Vector2Int chillFrom; static int chillDir; static float walkFree; static Enemy gnasher;
        static System.Collections.Generic.IEnumerable<(int x, int z)> Around(int cx, int cz, int r) { for (int x = cx - r; x <= cx + r; x++) for (int z = cz - r; z <= cz + r; z++) yield return (x, z); }
        static string talkedTo, said;
        static Item item;
        static Enemy foe;
        static float foeStart;
        static int foeHp, ammo, rangedHits;
        static bool ranged;
        static string innKey, storeKey;
        static bool rested, bought, bagOpened, roundTrip;
        static int hpAtFoe, hpBefore, killsBefore, swings, landed;
        static float nextSwing;
        static bool killed, fightShot;
        static Enemy boss;
        static int enemiesBefore;
        static bool bossDone, bossPhases, bossReward;
        static HashSet<string> questFlags;
        static Npc giver;
        static SideQuest quest;
        static bool questTaken, questPaid, questCounted, fallsShut;
        static bool hired, followed;
        static Enemy isleBoss;
        static Vector2Int? trapAt;
        static int trapHp;
        static bool trapSprung;
        static bool fireBurned, fistsCame;
        static bool mapped;
        static List<Companion> stashed;
        static bool outOk, ferried, sailed, forgeShut, rowed;
        static int seaGold;
        static Landing rowTo;
        static HashSet<string> flagsBefore;

        /// <summary>Stands you on a free square beside someone, facing them. False if there's none.</summary>
        /// <summary>How far a board (its four corners from vertex q) is from a building's door, across the ground.</summary>
        static float Far(Vector3[] v, int q, Building b) => Vector2.Distance(new Vector2((v[q].x + v[q + 1].x) / 2f, v[q].z), new Vector2(b.DoorX, b.DoorZ));

        static bool StandBeside(Player player, GameMap map, int x, int z)
        {
            for (int k = 0; k < 4; k++)
            {
                int nx = x + Dirs.DX[k], nz = z + Dirs.DZ[k];
                if (!map.In(nx, nz) || !map.Walkable(nx, nz)) continue;
                player.StandAt(nx, nz, (k + 2) % 4);
                return true;
            }
            return false;
        }

        /// <summary>The voyages are done (or couldn't be tried): your flags as they were, and on to the end.</summary>
        static void EndSea(Player player)
        {
            if (player.OpenDialog != null) player.ChooseOption(player.OpenDialog.Options.Count - 1);
            if (flagsBefore != null) { player.Me.Flags.Clear(); player.Me.Flags.UnionWith(flagsBefore); }
            Goto(74);
        }

        static int DirTo(int dx, int dz)
        {
            for (int k = 0; k < 4; k++) if (Dirs.DX[k] == dx && Dirs.DZ[k] == dz) return k;
            return 0;
        }

        static Inhabitants life(Player p) => p.Life;

        /// <summary>Stand beside the ladder, facing it, then walk onto it: back out to the world (steps 10-12).</summary>
        static void GotoLadder(Player player, GameMap map)
        {
            for (int k = 0; k < 4; k++)
                if (map.Walkable(map.UpX + Dirs.DX[k], map.UpZ + Dirs.DZ[k]))
                {
                    player.StandAt(map.UpX + Dirs.DX[k], map.UpZ + Dirs.DZ[k], (k + 2) % 4);
                    break;
                }
            Goto(10);
        }

        static void Goto(int s)
        {
            step = s;
            stepStart = Time.time;
        }

        static KeyboardState Keys(params Key[] keys) => new KeyboardState(keys);

        static void Next(KeyboardState state)
        {
            InputSystem.QueueStateEvent(kb, state);
            step++;
            stepStart = Time.time;
        }

        static void Log(string s) => Debug.Log("OgreFalls play test: " + s);

        static void Shot(string name)
        {
            var cam = Camera.main;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "screenshots", "unity"));
            Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            WorldShots.Render(cam, rt);
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
        }

        static void Finish(string why, int code)
        {
            Log(why);
            EditorApplication.update -= Tick;
            Storage.Off = false;
            SessionState.SetInt(SessionKey, 0);
            System.Environment.SetEnvironmentVariable("OGREFALLS_DATA_DIR", null);
            if (kb != null) InputSystem.RemoveDevice(kb);
            if (Application.isBatchMode) EditorApplication.Exit(code);
            else EditorApplication.ExitPlaymode();
        }
    }
}
