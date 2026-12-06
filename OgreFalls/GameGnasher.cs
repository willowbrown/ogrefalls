using System.Numerics;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Old Gnasher (the Shattered Isles, step 4): a huge sea serpent that sinks the islanders' boats. He haunts the sea off
/// Saltspray's far shore, Gnasher's Reach, and carries the third Ember Key. You fight him from the shore:
///   he lurks under the water until you come close, then bursts out;
///   risen, he bites anyone on the water's edge and spits spouts of sea water that knock you back;
///   every few seconds he dives (nothing can hurt him then) and rises again wherever you are along the shore;
///   furious, he stays up for less time and spits twice; desperate, sea serpents crawl out of the surf to help.
/// He has no words, only a roar. Runs on the host; a co-op friend sees him rise and sink (NetEnemy.Sink).
/// </summary>
partial class Game
{
    const string GnasherKey = "oldgnasher";

    GameMap? reachWorld;
    Place? reach;
    List<(int x, int z)> reachWater = new(), reachShore = new();

    /// <summary>
    /// Gnasher's Reach: the stretch of sea he haunts, and the shore beside it. Worked out from the world itself (nothing
    /// random, so it's the same every time a save loads): the open sea along Saltspray's coast that faces Mount Kharun,
    /// well away from the jetty and Gullhaven. Not one of the world's places: just a spot the guide and quests can name.
    /// </summary>
    Place GnasherReach
    {
        get
        {
            if (reach != null && reachWorld == world) return reach;
            reachWorld = world;
            var gull = IslesPort;
            var jetty = world.Landings[WorldGen.Saltspray];
            var kharun = world.Places.First(p => p.Continent == 2 && p.Island == WorldGen.Kharun);
            // Saltspray: every square you can walk to from Gullhaven.
            var land = new HashSet<(int, int)>();
            var todo = new Queue<(int x, int z)>();
            todo.Enqueue((gull.X, gull.Z)); land.Add((gull.X, gull.Z));
            while (todo.Count > 0)
            {
                var (x, z) = todo.Dequeue();
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + Dirs.DX[k], nz = z + Dirs.DZ[k];
                    if (world.In(nx, nz) && world.Walkable(nx, nz) && world.Get(nx, nz) != Tile.Dock && land.Add((nx, nz))) todo.Enqueue((nx, nz));
                }
            }
            bool Sea(int x, int z) => world.In(x, z) && world.Get(x, z) is Tile.Ocean or Tile.Water;
            int OpenSea(int x, int z) { int n = 0; for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (Sea(x + dx, z + dz)) n++; return n; }
            int Far(int x, int z, int ax, int az) => Math.Abs(x - ax) + Math.Abs(z - az);
            (int x, int z) best = (-1, -1);
            double bestScore = double.MaxValue;
            foreach (var (x, z) in land)
            {
                bool coast = Enumerable.Range(0, 4).Any(k => Sea(x + Dirs.DX[k], z + Dirs.DZ[k]) && OpenSea(x + Dirs.DX[k], z + Dirs.DZ[k]) >= 6);
                if (!coast || Far(x, z, jetty.DockX, jetty.DockZ) < 9 || Far(x, z, gull.X, gull.Z) < 8) continue;
                if (gull.IsPort && Far(x, z, gull.DockX, gull.DockZ) < 8) continue;
                double score = Math.Sqrt((x - kharun.X) * (x - kharun.X) + (z - kharun.Z) * (z - kharun.Z));
                if (score < bestScore) { bestScore = score; best = (x, z); }
            }
            if (best.x < 0) best = (jetty.LandX, jetty.LandZ);   // never expected: some coast is always free
            reach = new Place
            {
                Index = 900, Name = "Gnasher's Reach", Kind = PlaceKind.Cave, X = best.x, Z = best.z,
                Continent = 2, Island = WorldGen.Saltspray, Tier = 23,
            };
            // The sea he swims in, and the shore he bites at, near the Reach.
            reachWater = new(); reachShore = new();
            for (int x = best.x - 6; x <= best.x + 6; x++)
                for (int z = best.z - 6; z <= best.z + 6; z++)
                {
                    if (Sea(x, z)) reachWater.Add((x, z));
                    else if (land.Contains((x, z)) && Enumerable.Range(0, 4).Any(k => Sea(x + Dirs.DX[k], z + Dirs.DZ[k]))) reachShore.Add((x, z));
                }
            return reach;
        }
    }

    bool InReachWater(Vector2 p)
    {
        var (x, z) = TileOf(p);
        return reachWater.Contains((x, z));
    }

    /// <summary>Puts Old Gnasher in his sea, lurking, unless he's slain (or already there). Call whenever you're in the world.</summary>
    void EnsureGnasher()
    {
        if (map != world || IsGuest || flags.Contains("slain:" + GnasherKey) || !flags.Contains(ChartFlag)) return;
        if (world.Enemies.Any(e => e.Def.Key == GnasherKey)) return;
        var r = GnasherReach;
        var home = reachWater.OrderBy(w => Math.Abs(w.x - r.X) + Math.Abs(w.z - r.Z)).ThenBy(w => w.x).ThenBy(w => w.z).FirstOrDefault((r.X, r.Z));
        var g = Bestiary.Make(Bestiary.Defs[GnasherKey], home.Item1, home.Item2, 0);
        g.From = g.To = g.NetGoal = new Vector2(home.Item1, home.Item2);
        g.Sink = 1f;
        world.Enemies.Add(g);
    }

    /// <summary>The water square next to the shore nearest the target: where he rises to strike.</summary>
    Vector2 RiseSpot(Vector2 target)
    {
        var shore = reachWater
            .Where(w => Enumerable.Range(0, 4).Any(k => world.Walkable(w.x + Dirs.DX[k], w.z + Dirs.DZ[k])))
            .OrderBy(w => Vector2.DistanceSquared(new Vector2(w.x, w.z), target))
            .DefaultIfEmpty((GnasherReach.X, GnasherReach.Z)).First();
        // Not right up on the sand: a little way out to sea from the shoreline, still within a sword's reach of it.
        var away = Vector2.Zero;
        for (int k = 0; k < 4; k++)
            if (world.Walkable(shore.Item1 + Dirs.DX[k], shore.Item2 + Dirs.DZ[k])) away -= new Vector2(Dirs.DX[k], Dirs.DZ[k]);
        if (away.LengthSquared() < 1e-4f) return new Vector2(shore.Item1, shore.Item2);
        away = Vector2.Normalize(away);
        // The beach drawing reaches over the first row of sea, so he rises from just beyond it.
        foreach (float out_ in new[] { 0.8f, 0.6f, 0.4f })
        {
            var at = new Vector2(shore.Item1, shore.Item2) + away * out_;
            if (InReachWater(at)) return at;
        }
        return new Vector2(shore.Item1, shore.Item2);
    }

    /// <summary>Old Gnasher's turn. Always true: he never walks or strikes the ordinary way.</summary>
    bool GnasherThink(Enemy e, float dt, Vector2 tpos, Companion? who, float d, bool los)
    {
        _ = GnasherReach;
        bool under = time < e.DiveUntil;
        e.Sink = Math.Clamp(e.Sink + (under ? dt * 1.4f : -dt * 1.8f), 0f, 1f);
        if (under)
        {
            // Swimming beneath the waves to wherever he'll rise next.
            e.To = SwimToward(e.To, RiseSpot(tpos), 3.4f * dt);
            if (e.DiveUntil - time < dt * 1.5f)
            {
                e.SurfaceUntil = time + (e.Phase >= 1 ? 4.5f : 6.5f);
                Log("Old Gnasher bursts out of the sea!", Red);
                Splash(e.To, 6);
                Sfx.Play(Snd.Roar, 1f, 0f, 0.6f);
                e.AtkCd = MathF.Max(e.AtkCd, 0.6f);
            }
            return true;
        }
        if (e.SurfaceUntil <= 0) e.SurfaceUntil = time + 6.5f;   // just woke up
        if (time >= e.SurfaceUntil)
        {
            e.DiveUntil = time + (e.Phase >= 2 ? 1.8f : 2.5f);
            Log("Old Gnasher dives beneath the waves. Watch the water!", Orange);
            Splash(e.To, 4);
            return true;
        }
        if (e.Sink > 0.35f) return true;   // still rising

        // Risen: slide along the shore towards his prey, bite whoever's at the water's edge, spit at the rest.
        var spot = RiseSpot(tpos);
        if (Vector2.Distance(e.To, spot) > 0.3f) e.To = SwimToward(e.To, spot, 1.3f * dt);
        float reach = 2.3f;   // a long neck: he strikes from the water at whoever's on the water's edge
        if (d < reach)
        {
            if (e.AtkCd > 0) return true;
            e.AtkCd = e.Phase >= 1 ? 1.1f : 1.5f;
            e.AttackAt = time;
            Sfx.Play(Snd.Bite, 1f, 0.05f, 0.6f);
            if (who == null) EnemyAttack(e);
            else EnemyAttackCompanion(e, who);
            return true;
        }
        if (d < 9f && e.RangedCd <= 0)
        {
            e.RangedCd = e.Phase >= 1 ? 2f : 3f;
            e.AttackAt = time;
            EnemyRanged(e, tpos, who);
            if (e.Phase >= 1)
            {
                var side = tpos - e.To;
                side = new Vector2(-side.Y, side.X) * 0.12f;
                EnemyRanged(e, tpos + side, who, quiet: true);
            }
        }
        return true;
    }

    /// <summary>Moves through his stretch of sea only: never up onto the land.</summary>
    Vector2 SwimToward(Vector2 from, Vector2 to, float step)
    {
        var dir = to - from;
        float len = dir.Length();
        if (len < 1e-4f) return from;
        var next = from + dir / len * MathF.Min(step, len);
        if (InReachWater(next)) return next;
        // Blocked by a spit of land: slip round it along the water.
        foreach (float turn in new[] { 0.7f, -0.7f, 1.4f, -1.4f })
        {
            var t = new Vector2(dir.X * MathF.Cos(turn) - dir.Y * MathF.Sin(turn), dir.X * MathF.Sin(turn) + dir.Y * MathF.Cos(turn)) / len;
            var n = from + t * step;
            if (InReachWater(n)) return n;
        }
        return from;
    }

    void Splash(Vector2 at, int n)
    {
        Sfx.Play(Snd.Splat, 0.9f, 0.1f, 0.7f);
        for (int i = 0; i < n; i++)
            flashes.Add(new Flash { Pos = new Vector3(at.X + MathF.Cos(i * 2.4f) * 0.8f, 0.1f, at.Y + MathF.Sin(i * 2.4f) * 0.8f), Life = 0.3f });
    }

    /// <summary>His spout of sea water knocks you back from the shore.</summary>
    void GnasherShove(Enemy e)
    {
        var away = Me - e.To;
        if (away.LengthSquared() < 1e-4f) return;
        var np = Slide(posTo, Vector2.Normalize(away) * 1.4f, (a, b) => HitsWall(b, BodyRadius));
        posTo = np;
        (px, pz) = TileOf(np);
        Log("The water knocks you off your feet!", Orange);
    }

    /// <summary>Under the water nothing reaches him.</summary>
    bool Submerged(Enemy e) => e.Def.Key == GnasherKey && (e.Sink > 0.5f || !e.Awake);

    /// <summary>Where his treasure washes up when he dies: the nearest dry land.</summary>
    (int x, int z) GnasherShore(Enemy e)
    {
        _ = GnasherReach;
        return reachShore.OrderBy(s => Vector2.DistanceSquared(new Vector2(s.x, s.z), e.To)).DefaultIfEmpty((GnasherReach.X, GnasherReach.Z)).First();
    }
}

partial class Game
{
    /// <summary>
    /// Testing aid (--gnashertest): the rest of step 4. Old Gnasher lurks in his sea and fights from it (rises, bites,
    /// spits and shoves, dives out of reach, calls serpents), never leaves the water, and gives the third Ember Key.
    /// The Isles' shops sell the new gear, the islanders are for hire, and the Frost Scroll, Fireproof Cloak and Ring of the
    /// Isles work. Raiders and yetis roam the Isles.
    /// </summary>
    void StartGnasherTest()
    {
        echoLog = true;
        Sfx.SetMode(2);   // silent, and not saved
        int problems = 0;
        void Fail(string why) { problems++; Console.WriteLine("  PROBLEM: " + why); }
        StartNewGame(PartyClass.Warrior, 11);
        dialog = null;
        flags.Add("seal"); flags.Add("slain:ogreking"); FoundChart(); flags.Add("isles");
        foreach (var k in new[] { "hrimfang", "cinderqueen" }) flags.Add("slain:" + k);
        flags.Add("emberkey:ice"); flags.Add("emberkey:fire");
        party.Clear();

        // The Reach, and the guide pointing to it.
        var r = GnasherReach;
        Console.WriteLine($"  Gnasher's Reach at {r.X},{r.Z}: {reachWater.Count} squares of sea, {reachShore.Count} of shore");
        if (reachWater.Count < 10 || reachShore.Count < 3) Fail("the Reach is too small");
        if (WorldGen.ContinentOf(r.X) != 2) Fail("the Reach isn't on the Isles");
        var gull = GetMap(IslesPort.Key);
        var v = gull.Npcs.First(n => n.Role == NpcRole.Villager);
        v.LineIndex = 0; map = gull;
        string said = VillagerLine(v);
        Console.WriteLine($"  {v.Name} of Gullhaven: {said}");
        if (!said.Contains("Old Gnasher")) Fail("Gullhaven doesn't point to Old Gnasher");

        // He lurks, unseen, until you come.
        EnterMap(world, r.X, r.Z, 0);
        state = GameState.Playing; dialog = null;
        var g = world.Enemies.FirstOrDefault(e => e.Def.Key == GnasherKey);
        if (g == null) { Fail("Old Gnasher isn't in the sea"); Finish(); return; }
        EnterMap(world, r.X, r.Z, 0);
        if (world.Enemies.Count(e => e.Def.Key == GnasherKey) != 1) Fail("more than one Old Gnasher");
        Console.WriteLine($"  Old Gnasher: level {g.Level}, {g.MaxHp} health, at {g.To.X:0.0},{g.To.Y:0.0}");
        for (int dz = -3; dz <= 3; dz++) Console.WriteLine("  map " + string.Concat(Enumerable.Range(-4, 9).Select(dx => (g.X + dx, g.Z + dz) == (g.X, g.Z) ? "G" : (r.X + 0, r.Z) == (g.X + dx, g.Z + dz) ? "R" : world.Get(g.X + dx, g.Z + dz) switch { Tile.Ocean => "~", Tile.Water => "w", Tile.Sand => "s", Tile.Grass => ".", _ => "#" })));
        if (!Submerged(g)) Fail("he can be hit while lurking");
        world.Enemies.RemoveAll(e => e != g);

        // The fight, simulated: you stand on the shore and he comes for you.
        hp = maxHp = 20000; baseDef = 6;
        float minSink = 1, maxSink = 0;
        bool leftSea = false, dove = false, rose = false;
        int start = hp, refused = 0, landed = 0;
        // A few steps back from the water, so he has to spit as well as bite.
        var inland = Vector2.Normalize(Me - g.To);
        var startPos = Me;
        for (float back = 3f; back >= 0; back -= 0.5f)
        {
            var p = Me + inland * back;
            var (tx, tz) = TileOf(p);
            if (world.Walkable(tx, tz) && !HitsWall(p, BodyRadius)) { startPos = p; break; }
        }
        posTo = posFrom = startPos; (px, pz) = TileOf(startPos);
        bool shoved = false;
        for (int i = 0; i < 60 * 40 && g.Hp > 0; i++)
        {
            float dt = 1f / 60f;
            time += dt;
            Simulate(dt);
            if (state != GameState.Playing) break;
            minSink = MathF.Min(minSink, g.Sink); maxSink = MathF.Max(maxSink, g.Sink);
            if (!InReachWater(g.To)) leftSea = true;
            if (g.Awake && g.Sink > 0.9f) dove = true;
            if (dove && g.Sink < 0.1f) rose = true;
            if (Vector2.Distance(Me, startPos) > 0.6f) shoved = true;
            if (i % 30 == 0 && g.Awake)
            {
                int before = g.Hp;
                HurtEnemy(g, 30, "Test blow on", White, false);
                if (g.Hp == before) refused++; else landed++;
            }
            if (i % 120 == 0) { posTo = startPos; (px, pz) = TileOf(startPos); }   // walk back to the water's edge
        }
        Console.WriteLine($"  The fight: you took {start - hp}, his health {g.Hp}/{g.MaxHp}, sink {minSink:0.00}-{maxSink:0.00}, blows landed {landed}, refused {refused}, phase {g.Phase}, foes {world.Enemies.Count}");
        if (!g.Awake) Fail("he never woke");
        if (start - hp <= 0) Fail("he never hurt you");
        if (minSink > 0.1f) Fail("he never rose out of the water");
        if (!dove || !rose) Fail("he never dived and rose again");
        if (leftSea) Fail("he came out of the sea");
        if (refused == 0) Fail("nothing was refused while he was under the water");
        if (landed == 0) Fail("no blow ever landed");
        if (!shoved) Fail("his water never knocked you back");
        var serpents = world.Enemies.Where(e => e.Def.Key == "seaserpent").ToList();
        Console.WriteLine($"  His serpents: {string.Join(", ", serpents.Select(e => $"lv {e.Level}"))}");
        if (g.Phase >= 2 && serpents.Count == 0) Fail("no sea serpents came");
        if (serpents.Any(e => e.Level < g.Level - 3)) Fail("the serpents are too weak for the Isles");

        // He dies: the third key, on the shore.
        g.Sink = 0; g.Awake = true;
        if (map.Enemies.Contains(g)) Kill(g);
        Console.WriteLine("  " + (dialog == null ? "(no dialog)" : dialog.Title + " | " + string.Join(" | ", dialog.Lines)));
        if (!flags.Contains("emberkey:sea") || EmberKeys != 3) Fail("no third Ember Key");
        if (dialog?.Title != "The third Ember Key") Fail("no 'third Ember Key' dialog");
        if (!world.Items.Any(it => it.Kind == ItemKind.Gold && reachShore.Contains((it.X, it.Z)))) Fail("his gold didn't wash up on the shore");
        dialog = null;
        EnterMap(world, r.X, r.Z, 0);
        if (world.Enemies.Any(e => e.Def.Key == GnasherKey)) Fail("Old Gnasher came back");
        Console.WriteLine("  Sheet: " + QuestLine());
        v.LineIndex = 0; map = gull;
        Console.WriteLine($"  After: {VillagerLine(v)}");

        // The shops.
        foreach (var town in world.Places.Where(p => p.Continent == 2 && p.Kind == PlaceKind.Town))
            foreach (var kind in new[] { BuildingKind.Weapons, BuildingKind.Armor, BuildingKind.Magic, BuildingKind.General })
            {
                var stock = Shops.Stock(kind, town);
                if (kind != BuildingKind.General) Console.WriteLine($"  {town.Name} {kind}: {string.Join(", ", stock.Select(s => $"{s.Name} {s.Price}"))}");
                if (stock.Count > 10) Fail($"{town.Name}'s {kind} shop has {stock.Count} lines (10 fit)");
            }
        var magic = Shops.Stock(BuildingKind.Magic, IslesPort);
        foreach (var want in new[] { "Titanforged Blade", "Dawnbringer", "Stormstring Bow", "Emberheart Staff", "Dragonscale Plate", "Wolfpelt Leathers", "Sunward Mail", "Frostweave Robes", "Frost Scroll", "Fireproof Cloak", "Ring of the Isles" })
            if (!new[] { BuildingKind.Weapons, BuildingKind.Armor, BuildingKind.Magic }.Any(k => Shops.Stock(k, IslesPort).Any(s => s.Name == want))) Fail($"nobody sells the {want}");
        if (Shops.Stock(BuildingKind.Weapons, EastPort).Any(s => s.Name == "Titanforged Blade")) Fail("the east sells Isles gear");

        // The new goods work.
        map = world; EnterMap(world, r.X, r.Z, 0); state = GameState.Playing;
        gold = 100000;
        int hpBefore = maxHp;
        Buy(magic.First(s => s.Ware == Ware.IslesRing));
        if (maxHp != hpBefore + 20) Fail("the Ring of the Isles didn't add 20 health");
        if (Buy(magic.First(s => s.Ware == Ware.IslesRing))) Fail("bought a second Ring of the Isles");
        Buy(magic.First(s => s.Ware == Ware.FrostScroll));
        if (frostScrolls != 1) Fail("no frost scroll in the bag");
        var wolf = Bestiary.Make(Bestiary.Defs["icewolf"], r.X, r.Z, 0);
        wolf.From = wolf.To = Me + new Vector2(1.5f, 0); (wolf.X, wolf.Z) = TileOf(wolf.To); wolf.Awake = true; wolf.Live = true;
        world.Enemies.Add(wolf);
        CastFrost();
        if (frostScrolls != 0 || time >= wolf.FrozenUntil) Fail("the frost scroll froze nothing");
        var at = wolf.To;
        for (int i = 0; i < 60; i++) { time += 1f / 60f; Simulate(1f / 60f); }
        if (Vector2.Distance(at, wolf.To) > 0.01f) Fail("the frozen wolf moved");
        world.Enemies.Remove(wolf);
        hp = maxHp;
        Ignite(Me, 3f);
        int h0 = hp;
        for (int i = 0; i < 40; i++) { time += 0.05f; UpdateBurns(0.05f); }
        if (hp >= h0) Fail("burning ground didn't hurt without the cloak");
        burns.Clear();
        Buy(magic.First(s => s.Ware == Ware.FireCloak));
        if (!flags.Contains("cloak")) Fail("no Fireproof Cloak");
        Ignite(Me, 3f); h0 = hp;
        for (int i = 0; i < 40; i++) { time += 0.05f; UpdateBurns(0.05f); }
        if (hp != h0) Fail("the Fireproof Cloak didn't keep the fire off");
        burns.Clear();
        BurnOnLava();
        if (hp != h0) Fail("the Fireproof Cloak didn't keep the lava off");

        // The islanders for hire.
        foreach (var town in world.Places.Where(p => p.Continent == 2 && p.Kind == PlaceKind.Town))
        {
            var hire = Party.RecruitsFor(town);
            Console.WriteLine($"  {town.Name}'s inn: {string.Join(", ", hire.Select(h => $"{h.who.Title} ({h.who.MaxHp} hp, atk {h.who.Atk}, def {h.who.Def}) {h.price}g"))}");
            var east = Party.RecruitsFor(EastPort)[0].who;
            if (hire.Count != 2 || hire.Any(h => h.who.MaxHp <= Party.Make(h.who.Class, "x", true).MaxHp)) Fail($"{town.Name}'s islanders aren't stronger than the east's");
        }
        if (!Party.RecruitsFor(IslesPort).Any(h => h.who.Name == "Kira Stormblade")) Fail("Kira Stormblade isn't in Gullhaven");

        // Raiders and yetis in the wilds.
        world.Enemies.Clear();
        for (int i = 0; i < 2500; i++) WorldGen.SpawnWild(world, rng, -1, -1, 7);
        var isles = world.Enemies.Where(e => WorldGen.ContinentOf(e.X) == 2).ToList();
        Console.WriteLine($"  The Isles' wilds: {string.Join(", ", isles.GroupBy(e => e.Def.Key).OrderByDescending(x => x.Count()).Select(x => $"{x.Key} x{x.Count()}"))}");
        if (!isles.Any(e => e.Def.Key == "raider")) Fail("no raiders on the Isles");
        if (!isles.Any(e => e.Def.Key == "yeti")) Fail("no yetis on the Isles");
        if (world.Enemies.Any(e => e.Def.Key == "raider" && WorldGen.ContinentOf(e.X) != 2)) Fail("raiders in the old lands");
        Finish();

        void Finish()
        {
            Console.WriteLine(problems == 0 ? "GNASHERTEST OK" : $"GNASHERTEST: {problems} problems");
            Environment.Exit(problems == 0 ? 0 : 1);
        }
    }
}
