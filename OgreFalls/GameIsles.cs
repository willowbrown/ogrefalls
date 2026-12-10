using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// The Shattered Isles, part 1 (see EXPANSION-PLAN.md): the sea chart from the Ogre King's hoard, Captain Brannoc's
/// ship between the eastern port and Gullhaven, and the boatmen who row you between the islands (WorldIsles.cs).
/// The towns are open; the caves, dungeons and the Titan's Forge open in later parts.
/// </summary>
partial class Game
{
    const string ChartFlag = "chart";
    Place IslesPort => world.Places.First(p => p.Continent == 2 && p.IsPort);
    Place EastPort => world.Places.First(p => p.Continent == 1 && p.IsPort);
    int ShipFare => 80 + party.Count * 20;
    int BoatFare => 15 + party.Count * 5;

    /// <summary>Where you are: 0 the west, 1 the east, 2 the Shattered Isles.</summary>
    int HereContinent() => map == world ? WorldGen.ContinentOf(px) : map.Place?.Continent ?? WorldGen.ContinentOf(px);

    // ------------------------------------------------------------------ Rimeholm (step 2)

    float chillUntil = -10f;

    /// <summary>Frost wisps and Jarl Hrimfang's frost slow you down for a few seconds.</summary>
    void Chill(float secs)
    {
        if (time >= chillUntil) { Log("You are chilled to the bone! You move slowly.", C(150, 210, 255)); AddFloat(new System.Numerics.Vector3(Me.X, 1.1f, Me.Y), "chilled", C(150, 210, 255)); }
        chillUntil = MathF.Max(chillUntil, time + secs);
    }

    int EmberKeys => new[] { "emberkey:ice", "emberkey:fire", "emberkey:sea" }.Count(flags.Contains);

    /// <summary>After the Ogre King falls: you find the sea chart, and can play on.</summary>
    void FoundChart() => flags.Add(ChartFlag);

    /// <summary>The "play on" button on the victory screen: back into the world, with the sea chart, and saved.</summary>
    void SailOn()
    {
        if (IsGuest) return;
        state = GameState.Playing;
        FoundChart();
        dialog = new Dialog
        {
            Title = "A sea chart",
            Lines =
            {
                "Among the Ogre King's treasure you find a sea chart, drawn on sealskin. It shows islands far to the east, past reefs no ship from either land has ever crossed: the Shattered Isles.",
                "Scrawled in the corner, in a woman's hand: \"For the ogres' gold. The titan stirs. M.\"",
                "Someone sent the Ogre King his orders. Captain Brannoc, at the docks of " + EastPort.Name + ", might be able to read this chart.",
                "Your game has been saved.",
            },
            Options = { ("Onward", null) },
        };
        SaveGame();
        Sfx.Play(Snd.Secret);
    }

    // ------------------------------------------------------------------ Captain Brannoc

    void CaptainDialog(Npc npc)
    {
        var port = npc.Port!;
        if (port.Continent == 2)
        {
            dialog = new Dialog
            {
                Title = npc.Name,
                Lines = { $"\"Homesick already? The Gull sails back to {EastPort.Name} whenever you like.\"", $"You have {gold} gold." },
                Options = { ($"Sail to {EastPort.Name} ({ShipFare} gold)", () => Sail(EastPort, ShipFare)), ("Stay", null) },
            };
            return;
        }
        if (!flags.Contains(ChartFlag))
        {
            dialog = new Dialog
            {
                Title = npc.Name,
                Lines =
                {
                    "\"Brannoc's the name, and the Gull's my ship. Fastest keel on this coast.\"",
                    "\"East of here? Nothing but reefs and fog. Every captain who tried it fed the fish. Bring me a proper chart and I'll think about it.\"",
                },
                Options = { ("Goodbye", null) },
            };
            return;
        }
        dialog = new Dialog
        {
            Title = npc.Name,
            Lines =
            {
                "\"Let me see that chart... By the deep! A safe passage through the eastern reefs, and islands beyond. The Shattered Isles, it says.\"",
                "\"Folk say there's fire and ice out there, and people too. I'll take you, if your purse can stand it.\"",
                $"You have {gold} gold.",
            },
            Options = { ($"Sail to the Shattered Isles ({ShipFare} gold)", () => Sail(IslesPort, ShipFare)), ("Not yet", null) },
        };
    }

    // ------------------------------------------------------------------ the boatmen of the Isles

    void BoatDialog(Npc npc)
    {
        var here = npc.Landing!;
        var d = new Dialog
        {
            Title = $"Boatman of {here.Name}",
            Lines = { $"\"Need rowing somewhere? The sea's calm enough between the islands, mostly.\"", $"You have {gold} gold." },
        };
        foreach (var l in world.Landings.Where(l => l != here))
        {
            var to = l;
            d.Options.Add(($"Row to {to.Name} ({BoatFare} gold)", () => RowTo(to, BoatFare)));
        }
        d.Options.Add(("Leave", null));
        dialog = d;
    }

    void RowTo(Landing to, int price)
    {
        if (gold < price) { Log("You can't afford the boat.", Red); return; }
        gold -= price;
        int toDock = to.DockX > to.LandX ? 1 : to.DockX < to.LandX ? 3 : to.DockZ > to.LandZ ? 2 : 0;
        EnterMap(GetMap("world"), to.LandX, to.LandZ, toDock);
        fade = 1.5f;
        Sfx.Play(Snd.Door);
        Log($"The boatman rows you across to {to.Name}.", Blue);
    }

    // ------------------------------------------------------------------ not open yet

    /// <summary>The Titan's Forge stays shut until you hold the three Ember Keys and the Isles trust you (GameForge.cs).</summary>
    bool IsleSealed(Place p)
    {
        if (p.Continent != 2 || p.Kind == PlaceKind.Town || p.Island != WorldGen.Kharun) return false;
        if (ForgeSealedLines() is not { } why) return false;
        dialog = new Dialog { Title = FirstUpper(p.Name), Options = { ("Leave", null) } };
        dialog.Lines.AddRange(why);
        return true;
    }

    Place ObsidianHalls => world.Places.First(p => p.Continent == 2 && p.Kind == PlaceKind.Dungeon && p.Island == WorldGen.Cinderreach);

    /// <summary>Towns on the snowy and volcanic islands stand on snow and ash, not meadow grass.</summary>
    static void IsleGround(GameMap town, Place p)
    {
        if (p.Continent != 2) return;
        var ground = p.Island switch { WorldGen.Rimeholm => Tile.Snow, WorldGen.Cinderreach => Tile.Ash, _ => Tile.Grass };
        if (ground == Tile.Grass) return;
        for (int x = 0; x < town.W; x++)
            for (int z = 0; z < town.H; z++)
                if (town.T[x, z] == Tile.Grass) town.T[x, z] = ground;
    }

    /// <summary>What the townsfolk say about the way ahead once the Ogre King is dead.</summary>
    (Place Where, string Why, bool Ferry)? IslesGoal(int continent)
    {
        if (!flags.Contains(ChartFlag) || flags.Contains("slain:morvanna")) return null;   // null once the Isles are free
        bool been = flags.Contains("isles");   // set the first time you sail there
        if (continent == 0)
            return (world.Places.First(p => p.Continent == 0 && p.IsPort),
                $"You slew the Ogre King! And that sea chart... Captain Brannoc at {EastPort.Name} could read it. Take the ferry east first.", true);
        if (continent == 1)
            return (EastPort, been
                ? $"Back from the Shattered Isles? Captain Brannoc at the docks of {EastPort.Name} sails there whenever you like."
                : $"A chart of the eastern sea? Show it to Captain Brannoc at the docks of {EastPort.Name}. If anyone can sail past those reefs, he can.", true);
        var forge = world.Places.First(p => p.Continent == 2 && p.Island == WorldGen.Kharun);
        var icewell = world.Places.First(p => p.Continent == 2 && p.Kind == PlaceKind.Cave);
        var halls = ObsidianHalls;
        bool ice = flags.Contains("slain:hrimfang"), fire = flags.Contains("slain:cinderqueen");
        if (!ice)
            return (icewell, fire
                ? $"You have the Cinder Queen's key already! Another lies with Jarl Hrimfang, a frost giant who rules {icewell.Name} on {WorldGen.IsleName(WorldGen.Rimeholm)} with his wolves."
                : $"So the Ogre King had a mistress! The Ember Witch, we call her. She hides in the Titan's Forge on {WorldGen.IsleName(WorldGen.Kharun)}, sealed shut by three Ember Keys, and she gave one to each of her lieutenants. The first is Jarl Hrimfang, a frost giant who rules {icewell.Name} on {WorldGen.IsleName(WorldGen.Rimeholm)} with his wolves.", false);
        if (!fire)
            return (halls, $"You took the first Ember Key from Jarl Hrimfang! The second lies with his sister, the Cinder Queen, a great fire salamander in {halls.Name} on {WorldGen.IsleName(WorldGen.Cinderreach)}. Mind the burning ground.", false);
        if (!flags.Contains("slain:oldgnasher"))
            return (GnasherReach, $"Two Ember Keys, from the Jarl and the Cinder Queen! The third went into the sea: they say the Witch fed it to Old Gnasher, the great serpent that sinks our boats off the shore of {WorldGen.IsleName(WorldGen.Saltspray)}. Fight him from the beach, and stay back when he spits.", false);
        if (!ForgeOpen)
        {
            // The Forge's runes want the Isles' trust: a task first, someone to talk to or the place a task sends you.
            string intro = $"All three Ember Keys! But the old folk say the Forge's runes open only for one the Isles trust. Help our towns: {ForgeTasks - IsleTasksDone} more {(ForgeTasks - IsleTasksDone == 1 ? "task" : "tasks")} to go.";
            var open = SideQuests.Where(q => q.Continent == 2 && !QuestPaid(q)).ToList();
            if (open.FirstOrDefault(q => !QuestTaken(q) || QuestReady(q)) is { } talk)
                return (QuestTown(talk), QuestReady(talk)
                    ? $"{intro} {QuestGiver(talk)} in {QuestTown(talk).Name} is waiting to pay you."
                    : $"{intro} Someone in {QuestTown(talk).Name} needs your help: look for the gold ! over their head.", false);
            if (open.FirstOrDefault() is { } work)
                return (QuestPlace(work), $"{intro} Your task, {work.Title}: {QuestProgress(work)}", false);
        }
        return (forge, $"The Isles trust you, and you hold all three Ember Keys: the Titan's Forge on {WorldGen.IsleName(WorldGen.Kharun)} will open for you. Morvanna, the Ember Witch, waits at the bottom, trying to wake the titan. Break her fire crystals, and watch the floor.", false);
    }
}

partial class Game
{
    /// <summary>
    /// Testing aid (--islestest): many worlds keep their old lands exactly, and every island is whole and reachable;
    /// then a voyage: Captain Brannoc, the boats, a town, a sealed cave, and home again. Also an old save's world changes.
    /// </summary>
    void StartIslesTest()
    {
        echoLog = true;
        Sfx.SetMode(2);   // silent, and not saved
        int problems = 0;
        void Fail(string why) { problems++; Console.WriteLine("  PROBLEM: " + why); }

        for (int s = 1; s <= 60; s++)
        {
            int a = s, b = s;
            WorldGen.SkipIsles = true; var before = GenerateWorld(ref a);
            WorldGen.SkipIsles = false; var after = GenerateWorld(ref b);
            if (a != b) { Fail($"seed {s}: the Isles changed which seed the world uses ({a} vs {b})"); continue; }
            if (after.W != WorldGen.WorldW) Fail($"seed {s}: world is {after.W} wide");
            for (int x = 0; x < before.W; x++)
                for (int z = 0; z < before.H; z++)
                    if (before.T[x, z] != after.T[x, z]) { Fail($"seed {s}: old land changed at {x},{z}"); x = before.W; break; }
            for (int i = 0; i < before.Places.Count; i++)
                if (before.Places[i].X != after.Places[i].X || before.Places[i].Z != after.Places[i].Z || before.Places[i].Name != after.Places[i].Name)
                    Fail($"seed {s}: {before.Places[i].Name} moved");
            if (before.Enemies.Count != after.Enemies.Count || before.Enemies.Zip(after.Enemies).Any(p => p.First.X != p.Second.X || p.First.Def != p.Second.Def))
                Fail($"seed {s}: the old lands' creatures changed");
            var isles = after.Places.Where(p => p.Continent == 2).ToList();
            if (isles.Count != 6) Fail($"seed {s}: {isles.Count} places on the Isles");
            if (after.Landings.Count != 4) Fail($"seed {s}: {after.Landings.Count} jetties");
            if (!after.Npcs.Any(n => n.Role == NpcRole.Captain && n.Port?.Continent == 1)) Console.WriteLine($"  note: seed {s} has no captain beside the eastern dock");
            // Everything on an island can be walked to from its jetty, and nothing is on the wrong island.
            foreach (var l in after.Landings)
            {
                var seen = new HashSet<(int, int)> { (l.LandX, l.LandZ) };
                var q = new Queue<(int, int)>(seen);
                while (q.Count > 0)
                {
                    var (x, z) = q.Dequeue();
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + Dirs.DX[k], nz = z + Dirs.DZ[k];
                        if (Tiles.Walkable(after.Get(nx, nz)) && seen.Add((nx, nz))) q.Enqueue((nx, nz));
                    }
                }
                if (!seen.Contains((l.DockX, l.DockZ))) Fail($"seed {s}: {l.Name}'s jetty can't be reached from the shore");
                if (!Tiles.Walkable(after.Get(l.LandX, l.LandZ)) || after.Get(l.BoatX, l.BoatZ) != Tile.Ocean) Fail($"seed {s}: {l.Name}'s jetty is badly placed");
                foreach (var p in isles.Where(p => p.Island == l.Island))
                    if (!seen.Contains((p.X, p.Z))) Fail($"seed {s}: {p.Name} can't be walked to from the {l.Name} jetty");
                if (seen.Any(t => t.Item1 < WorldGen.MainW)) Fail($"seed {s}: {l.Name} is joined to the old lands");
            }
            foreach (var t in after.Places.Where(p => p.Kind == PlaceKind.Town))
                for (int dx = -2; dx <= 2; dx++) for (int dz = -2; dz <= 2; dz++)
                    if (after.Get(t.X + dx, t.Z + dz) is Tile.Mountain or Tile.Volcano) Fail($"seed {s}: {t.Name} sits beside a mountain at {dx},{dz}");
            var tf = isles.First(p => p.Name == "the Titan's Forge");
            { var vt = new List<(int x, int z)>(); for (int xx = WorldGen.MainW; xx < after.W; xx++) for (int zz = 0; zz < after.H; zz++) if (after.T[xx, zz] == Tile.Volcano) vt.Add((xx, zz)); double kd = vt.Count == 0 ? 99 : Math.Sqrt(Math.Pow(tf.X - vt.Average(v => v.x), 2) + Math.Pow(tf.Z - vt.Average(v => v.z), 2)); if (kd < 5.9) Fail($"seed {s}: the Titan's Forge is only {kd:0.0} tiles from the volcano"); }
            for (int dx = -4; dx <= 4; dx++) for (int dz = -4; dz <= 4; dz++)
                if (after.Get(tf.X + dx, tf.Z + dz) == Tile.Mountain) Fail($"seed {s}: mountain {dx},{dz} from the Titan's Forge");
            for (int dx = -2; dx <= 2; dx++) for (int dz = -2; dz <= 2; dz++)
                if (after.Get(tf.X + dx, tf.Z + dz) is Tile.Mountain or Tile.Volcano) Fail($"seed {s}: the Titan's Forge is inside rock at {dx},{dz}");
            var gull = isles.FirstOrDefault(p => p.IsPort);
            if (gull == null || after.Get(gull.DockX, gull.DockZ) != Tile.Dock || after.Get(gull.ShipX, gull.ShipZ) != Tile.Ocean) Fail($"seed {s}: Gullhaven's harbour is wrong");
            for (int k = 0; k < 40; k++) WorldGen.SpawnWild(after, rng, -1, -1, 7);
            var wild = after.Enemies.Where(e => e.X >= WorldGen.MainW).ToList();
            if (wild.Any(e => e.Level < 14)) Fail($"seed {s}: a weak creature on the Isles: level {wild.Min(e => e.Level)}");
            if (s == 1) Console.WriteLine($"  Isles creatures (seed 1): {string.Join(", ", wild.Select(e => $"{e.Def.Key} {e.Level}").Distinct().Take(12))}");
        }
        Console.WriteLine("worlds checked");

        // An old save's world: changes and explored land stay where they were.
        {
            var d = new MapDelta();
            d.Tiles[10 * WorldGen.MainW + 20] = (byte)Tile.Road;
            d.Explored = new byte[(WorldGen.MainW * 64 + 7) / 8];
            int i = 30 * WorldGen.MainW + 50;
            d.Explored[i >> 3] |= (byte)(1 << (i & 7));
            int sd = 5; var w = GenerateWorld(ref sd);
            w.ApplyDelta(d);
            if (w.T[20, 10] != Tile.Road) Fail("an old save's world change moved");
            if (!w.Explored[50, 30] || w.Explored.Cast<bool>().Count(e => e) != 1) Fail("an old save's explored land moved");
            if (d.W != w.W) Fail("the world's changes don't remember its width");
        }

        // A voyage.
        StartNewGame(PartyClass.Warrior, 11);
        dialog = null;
        gold = 5000;
        string Say() => dialog == null ? "(no dialog)" : dialog.Title + " | " + string.Join(" | ", dialog.Lines) + " || " + string.Join(" / ", dialog.Options.Select(o => o.Label));
        void Choose(string start)
        {
            var o = dialog?.Options.FirstOrDefault(o => o.Label.StartsWith(start));
            if (o == null) { Fail($"no option \"{start}\": {Say()}"); dialog = null; return; }
            dialog = null; o.Value.Act?.Invoke();
        }
        var east = EastPort;
        var captain = world.Npcs.FirstOrDefault(n => n.Role == NpcRole.Captain && n.Port == east);
        if (captain == null) { Fail("no captain at the eastern port for seed 11"); Finish(); return; }
        map = world; px = captain.X; pz = captain.Z;
        Interact(captain);
        if (dialog?.Options.Any(o => o.Label.StartsWith("Sail")) == true) Fail("the captain sails before you have the chart");
        Console.WriteLine("  Before the chart: " + Say());
        flags.Add("seal"); flags.Add("slain:ogreking"); FoundChart();
        Console.WriteLine("  Townsfolk now: " + GuideLine(GetMap(world.Places.First(p => p.IsHome).Key).Npcs.First(n => n.Role == NpcRole.Villager)));
        Console.WriteLine("  Sheet: " + QuestLine());
        Interact(captain);
        Console.WriteLine("  With the chart: " + Say());
        Choose("Sail to the Shattered Isles");
        if (map != world || WorldGen.ContinentOf(px) != 2) Fail($"didn't land on the Isles: {px},{pz}");
        if (!flags.Contains("isles")) Fail("the first voyage wasn't remembered");
        Console.WriteLine($"  Landed at {px},{pz}. Sheet: {QuestLine()}");

        var boat = world.Npcs.First(n => n.Role == NpcRole.Boatman && n.Landing!.Island == WorldGen.Saltspray);
        Interact(boat);
        Console.WriteLine("  Boatman: " + Say());
        if (dialog?.Options.Count != 4) Fail("the boatman doesn't offer the three other islands");
        Choose("Row to Rimeholm");
        var rime = world.Landings[WorldGen.Rimeholm];
        if (px != rime.LandX || pz != rime.LandZ) Fail("the boat didn't land on Rimeholm");

        var frost = world.Places.First(p => p.Name == "Frostmere");
        EnterPlace(frost);
        if (map.Place != frost) Fail("couldn't enter Frostmere");
        var v = map.Npcs.FirstOrDefault(n => n.Role == NpcRole.Villager);
        if (v == null) Fail("nobody lives in Frostmere");
        else { v.LineIndex = 0; Console.WriteLine($"  {v.Name} of Frostmere: {VillagerLine(v)}"); Console.WriteLine($"  and: {string.Join(" / ", v.Lines)}"); }
        if (map.Npcs.Count(n => n.Role == NpcRole.Innkeeper) == 0 && !map.Buildings.Any(b => b.Kind == BuildingKind.Inn)) Fail("Frostmere has no inn");
        LeaveToWorld(frost);

        var cave = world.Places.First(p => p.Continent == 2 && p.Island == WorldGen.Kharun && p.Kind == PlaceKind.Dungeon);
        dialog = null; EnterPlace(cave);
        if (map != world || dialog == null) Fail("the Titan's Forge isn't sealed");
        Console.WriteLine("  " + Say());
        dialog = null;

        Interact(world.Npcs.First(n => n.Role == NpcRole.Boatman && n.Landing!.Island == WorldGen.Rimeholm));
        Choose("Row to Saltspray");
        var gullNpc = world.Npcs.First(n => n.Role == NpcRole.Captain && n.Port!.Continent == 2);
        Interact(gullNpc);
        Console.WriteLine("  At Gullhaven: " + Say());
        Choose($"Sail to {east.Name}");
        if (WorldGen.ContinentOf(px) != 1) Fail("didn't sail home to the east");
        Console.WriteLine($"  Home at {px},{pz}: {QuestLine()}");

        // The ferry still crosses between the old lands only.
        var ferry = world.Npcs.First(n => n.Role == NpcRole.Ferryman && n.Port == east);
        Interact(ferry);
        if (dialog?.Options.Any(o => o.Label.Contains(world.Places.First(p => p.Continent == 0 && p.IsPort).Name)) != true) Fail("the eastern ferry doesn't go west: " + Say());

        // A world with no room for the captain beside the eastern dock: the ferryman takes you to his ship.
        StartNewGame(PartyClass.Warrior, 18);
        dialog = null;
        if (!world.Npcs.Any(n => n.Role == NpcRole.Captain && n.Port == EastPort))
        {
            flags.Add("slain:ogreking"); FoundChart(); gold = 500;
            Interact(world.Npcs.First(n => n.Role == NpcRole.Ferryman && n.Port == EastPort));
            Console.WriteLine("  Seed 18 ferryman: " + Say());
            Choose("Sail to the Shattered Isles");
            if (WorldGen.ContinentOf(px) != 2) Fail("the eastern ferryman doesn't take you to the Isles when the captain has no room");
        }
        Finish();

        void Finish()
        {
            Console.WriteLine(problems == 0 ? "ISLESTEST OK" : $"ISLESTEST: {problems} problems");
            Environment.Exit(problems == 0 ? 0 : 1);
        }
    }
}

partial class Game
{
    /// <summary>
    /// Testing aid (--islessnap picture.png where): three pictures on the Shattered Isles, standing by a jetty and looking
    /// inland. where = saltspray, rimeholm, kharun, cinderreach, gullhaven (beside the Gull), or map (the whole Isles, explored).
    /// </summary>
    void StartIslesSnap(string outPath, string where)
    {
        Sfx.SetMode(2);   // silent, and not saved
        StartShowcase(outPath);
        party.Clear();
        flags.Add("seal"); flags.Add("slain:ogreking"); FoundChart(); flags.Add("isles");
        world.Enemies.Clear();
        int island = where switch { "rimeholm" => WorldGen.Rimeholm, "kharun" => WorldGen.Kharun, "cinderreach" => WorldGen.Cinderreach, _ => WorldGen.Saltspray };
        var l = world.Landings[island];
        int x = l.LandX, z = l.LandZ, dx = l.LandX - l.DockX, dz = l.LandZ - l.DockZ;
        if (where == "gullhaven") { var g = IslesPort; x = g.LandX; z = g.LandZ; dx = g.LandX - g.DockX; dz = g.LandZ - g.DockZ; dx = -dx; dz = -dz; }
        EnterMap(world, x, z, 0);
        yaw = yawTarget = MathF.Atan2(dx, -dz) * 180f / MathF.PI;
        if (world.Places.FirstOrDefault(p => p.Continent == 2 && p.Kind == PlaceKind.Town && p.Name.ToLower() == where) is { } town)
        {
            EnterPlace(town);
            yaw = yawTarget = 0;
            Console.WriteLine($"islessnap: in {town.Name}");
        }
        if (where is "icewell" or "icewell3" or "obsidian" or "obsidian4" or "forge" or "forge5")
        {
            bool deep = where is "icewell3" or "obsidian4" or "forge5";
            var cave = where.StartsWith("icewell") ? world.Places.First(p => p.Continent == 2 && p.Kind == PlaceKind.Cave)
                : where.StartsWith("forge") ? world.Places.First(p => p.Continent == 2 && p.Island == WorldGen.Kharun) : ObsidianHalls;
            var lvl = GetMap(cave.Key + (deep ? $"/L{cave.Levels}" : "/L1"));
            int sx = !deep ? lvl.UpX : lvl.DownX, sz = !deep ? lvl.UpZ : lvl.DownZ;
            var spot = Enumerable.Range(0, 400).Select(i => (x: sx + i % 20 - 10, z: sz + i / 20 - 10))
                .Where(t => lvl.Walkable(t.x, t.z) && Math.Abs(t.x - sx) + Math.Abs(t.z - sz) is >= 4 and <= 6)
                .DefaultIfEmpty((sx, sz)).First();
            EnterMap(lvl, spot.Item1, spot.Item2, 0);
            yaw = yawTarget = MathF.Atan2(sx - spot.Item1, -(sz - spot.Item2)) * 180f / MathF.PI;
            foreach (var e in lvl.Enemies) if (!e.Has(Trait.Boss)) e.Awake = false;
            lvl.Enemies.RemoveAll(e => !e.Has(Trait.Boss) && Math.Abs(e.X - spot.Item1) + Math.Abs(e.Z - spot.Item2) < 8 && deep);
            hp = maxHp = 5000;
        }
        if (where == "map")
        {
            for (int ix = WorldGen.MainW; ix < world.W; ix++)
                for (int iz = 0; iz < world.H; iz++)
                    world.Explored[ix, iz] = true;
            showMap = true;
        }
        dialog = null;
        Console.WriteLine($"islessnap: {where} at {x},{z}");
    }
}

partial class Game
{
    /// <summary>
    /// Testing aid (--rimetest): Rimeholm (expansion step 2). The Icewell Caverns open, with Rimeholm's creatures grown to
    /// the cave's danger and Jarl Hrimfang at the bottom; ice wolf packs and frost wisps in the snow; slaying the Jarl gives
    /// the first Ember Key, and the townsfolk move on to the Forge.
    /// </summary>
    void StartRimeTest()
    {
        echoLog = true;
        Sfx.SetMode(2);   // silent, and not saved
        int problems = 0;
        void Fail(string why) { problems++; Console.WriteLine("  PROBLEM: " + why); }
        StartNewGame(PartyClass.Warrior, 11);
        dialog = null;
        flags.Add("seal"); flags.Add("slain:ogreking"); FoundChart(); flags.Add("isles");
        var icewell = world.Places.First(p => p.Continent == 2 && p.Kind == PlaceKind.Cave);
        var forge = world.Places.First(p => p.Continent == 2 && p.Island == WorldGen.Kharun && p.Kind == PlaceKind.Dungeon);

        // The townsfolk send you to the Jarl.
        var frost = GetMap(world.Places.First(p => p.Name == "Frostmere").Key);
        var v = frost.Npcs.First(n => n.Role == NpcRole.Villager);
        v.LineIndex = 0;
        string said = VillagerLine(v);
        Console.WriteLine($"  {v.Name} of Frostmere: {said}");
        if (!said.Contains("Hrimfang") || !said.Contains(icewell.Name)) Fail("Frostmere doesn't point to the Jarl");
        Console.WriteLine("  Sheet: " + QuestLine());

        // The caverns open; the Titan's Forge stays shut.
        map = world; px = icewell.X; pz = icewell.Z;
        dialog = null; EnterPlace(icewell);
        if (map.Place != icewell || dialog != null) Fail("the Icewell Caverns didn't open");
        dialog = null; map = world; EnterPlace(forge);
        if (dialog == null) Fail("the Titan's Forge opened too soon");
        dialog = null;

        for (int lvl = 1; lvl <= icewell.Levels; lvl++)
        {
            var m = GetMap($"{icewell.Key}/L{lvl}");
            var kinds = m.Enemies.GroupBy(e => e.Def.Key).Select(g => $"{g.Key} x{g.Count()} (lv {g.Min(e => e.Level)}-{g.Max(e => e.Level)})");
            Console.WriteLine($"  {m.Name}: {m.Style}, {string.Join(", ", kinds)}");
            if (m.Style != MapStyle.Cave) Fail($"{m.Name} isn't a cave");
            if (m.Enemies.Any(e => !e.Has(Trait.Boss) && e.Level < m.Tier)) Fail($"{m.Name} has a foe below level {m.Tier}");
            if (m.Enemies.Any(e => !e.Has(Trait.Boss) && !new[] { "icewolf", "frostwisp", "frostwraith", "yeti", "polarbear" }.Contains(e.Def.Key))) Fail($"{m.Name} has a stranger in it");
            bool boss = m.Enemies.Any(e => e.Def.Key == "hrimfang");
            if (boss != (lvl == icewell.Levels)) Fail($"{m.Name}: Jarl Hrimfang {(boss ? "is" : "isn't")} here");
        }

        // The wilds of Rimeholm.
        world.Enemies.Clear();
        for (int i = 0; i < 2500; i++) WorldGen.SpawnWild(world, rng, -1, -1, 7);
        var rime = world.Enemies.Where(e => WorldGen.ContinentOf(e.X) == 2 && WorldGen.HabitatAt(world, e.X, e.Z) == Habitat.Cold).ToList();
        Console.WriteLine($"  Rimeholm's wilds: {string.Join(", ", rime.GroupBy(e => e.Def.Key).Select(g => $"{g.Key} x{g.Count()}"))}");
        if (!rime.Any(e => e.Def.Key == "icewolf") || !rime.Any(e => e.Def.Key == "frostwisp")) Fail("no ice wolves or frost wisps in Rimeholm's snow");
        if (world.Enemies.Any(e => e.Def.Key is "icewolf" or "frostwisp" && WorldGen.ContinentOf(e.X) != 2)) Fail("Rimeholm's creatures wandered to the old lands");
        int packs = rime.Count(a => a.Def.Key == "icewolf" && rime.Any(b => b != a && b.Def.Key == "icewolf" && Math.Abs(a.X - b.X) + Math.Abs(a.Z - b.Z) == 1));
        if (packs == 0) Fail("ice wolves never hunt in packs");

        // Chilled.
        Chill(2f);
        if (time >= chillUntil) Fail("chill didn't take");

        // The Jarl falls.
        var bottom = GetMap($"{icewell.Key}/L{icewell.Levels}");
        map = bottom;
        var jarl = bottom.Enemies.First(e => e.Def.Key == "hrimfang");
        Console.WriteLine($"  Jarl Hrimfang: level {jarl.Level}, {jarl.MaxHp} health, attack {jarl.Atk}, armour {jarl.Armor}");
        if (Script("hrimfang") == null) Fail("the Jarl has nothing to say");
        Kill(jarl);
        Console.WriteLine("  " + (dialog == null ? "(no dialog)" : dialog.Title + " | " + string.Join(" | ", dialog.Lines)));
        if (!flags.Contains("emberkey:ice") || EmberKeys != 1) Fail("no Ember Key");
        if (dialog?.Title != "The first Ember Key") Fail("no Ember Key dialog");
        dialog = null;
        cache.Remove(bottom.Key);
        if (GetMap(bottom.Key).Enemies.Any(e => e.Def.Key == "hrimfang")) Fail("the Jarl came back");
        v.LineIndex = 0;
        said = VillagerLine(v);
        Console.WriteLine($"  After: {said}");
        if (!said.Contains("first Ember Key") || !said.Contains("Cinder Queen")) Fail("the townsfolk don't know the Jarl is dead, or don't send you on to the Cinder Queen");
        Console.WriteLine("  Sheet: " + QuestLine());

        Console.WriteLine(problems == 0 ? "RIMETEST OK" : $"RIMETEST: {problems} problems");
        Environment.Exit(problems == 0 ? 0 : 1);
    }
}
