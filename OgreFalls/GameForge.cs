using System.Numerics;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// The finale of the Shattered Isles (step 5): the Titan's Forge on Mount Kharun, and Morvanna, the Ember Witch.
///   The Forge opens with all three Ember Keys and the trust of the Isles (6 of their 8 tasks done).
///   Three fire crystals stand around the Witch. Furious, she steps between them in a burst of flame.
///   Desperate, she wakes the titan: every few seconds his fists of molten stone burst up through the floor where you
///   stand (the stone glows first: move!), one fist for every crystal still burning. Shatter all three and the titan
///   sleeps again, and her power breaks (her armour is halved).
///   When she falls: the ending, and you can play on.
/// Runs on the host (or a single player); a co-op friend sees the results.
/// </summary>
partial class Game
{
    /// <summary>Tasks of the Isles that must be done before the Forge opens (of 8).</summary>
    const int ForgeTasks = 6;

    int IsleTasksDone => SideQuests.Count(q => q.Continent == 2 && QuestPaid(q));

    bool ForgeOpen => EmberKeys == 3 && IsleTasksDone >= ForgeTasks;

    /// <summary>A titan's fist on its way up: where, when it lands, and how hard.</summary>
    readonly List<(Vector2 At, float When, int Power)> fists = new();

    /// <summary>The Forge's gates: why they won't open yet. Null once they will.</summary>
    string[]? ForgeSealedLines()
    {
        if (ForgeOpen) return null;
        if (EmberKeys < 3)
            return new[]
            {
                "Black iron gates bar the way into the mountain, covered in glowing runes. Three keyholes, each shaped like a flame, are set into them.",
                $"You hold {EmberKeys} of the 3 Ember Keys. The townsfolk of the Isles know where the others are.",
            };
        int left = ForgeTasks - IsleTasksDone;
        return new[]
        {
            "The three Ember Keys turn with a grinding of old iron... and the gates hold fast. Below the keyholes, runes flare: the Forge opens only for one the Isles have come to trust.",
            $"Help the towns of the Isles: {left} more {(left == 1 ? "task" : "tasks")} to go. Look for the gold ! over a townsperson's head in Gullhaven, Frostmere and Emberwatch.",
        };
    }

    /// <summary>Morvanna's turn: her crystals carry her about, and the titan's fists come once she's desperate.</summary>
    bool MorvannaThink(Enemy e, Vector2 tpos, Companion? who)
    {
        var crystals = map.Enemies.Where(c => c.Def.Key == "firecrystal").ToList();
        if (e.Phase >= 2 && crystals.Count > 0 && time >= e.TrailAt)
        {
            if (e.TrailAt == 0) Log("The floor shudders. Far below, something vast is waking...", Red);
            e.TrailAt = time + 5f;
            TitanFists(e, crystals.Count);
        }
        if (e.Phase >= 1 && crystals.Count > 0 && e.SpecialCd <= 0)
        {
            e.SpecialCd = e.Phase >= 2 ? 5f : 7f;
            var c = crystals.OrderByDescending(c => Vector2.DistanceSquared(c.To, e.To)).First();
            var toward = tpos - c.To;
            toward = toward.LengthSquared() > 1e-4f ? Vector2.Normalize(toward) : Vector2.UnitX;
            foreach (float turn in new[] { 0f, 1f, -1f, 2f, -2f, 3f })
            {
                var dir = new Vector2(toward.X * MathF.Cos(turn) - toward.Y * MathF.Sin(turn), toward.X * MathF.Sin(turn) + toward.Y * MathF.Cos(turn));
                var spot = c.To + dir * 1.1f;
                var (x, z) = TileOf(spot);
                if (!map.In(x, z) || !map.Walkable(x, z) || HitsWall(spot, 0.3f)) continue;
                flashes.Add(new Flash { Pos = new Vector3(e.To.X, 0.5f, e.To.Y), Life = 0.5f });
                e.From = e.To = spot;
                (e.X, e.Z) = (x, z);
                flashes.Add(new Flash { Pos = new Vector3(spot.X, 0.5f, spot.Y), Life = 0.5f });
                Ignite(spot, 1.5f);
                Sfx.Play(Snd.Fireball, 0.9f);
                Sfx.Play(Snd.Wail, 0.5f, 0f, 0.8f);
                Log("The Ember Witch vanishes in a burst of flame, and steps out beside a fire crystal!", Red);
                e.RangedCd = MathF.Min(e.RangedCd, 0.5f);
                return true;
            }
        }
        return false;
    }

    /// <summary>One fist for every crystal still burning: under you first, then under your companions.</summary>
    void TitanFists(Enemy e, int count)
    {
        var bodies = PartyBodies().ToList();
        if (bodies.Count == 0) return;
        Log(count == 1 ? "The stone glows red beneath you! A titan's fist is coming!" : $"The stone glows red in {count} places! The titan's fists are coming!", Red);
        Sfx.Play(Snd.Roar, 0.8f, 0f, 0.45f);
        for (int i = 0; i < count; i++)
        {
            var at = bodies[i % bodies.Count].pos + new Vector2(rng.NextSingle() - 0.5f, rng.NextSingle() - 0.5f) * (i < bodies.Count ? 0.3f : 2f);
            fists.Add((at, time + 1.4f, e.Atk + 10));
            Ignite(at, 1.4f);   // the glow before the blow
            AddFloat(new Vector3(at.X, 0.6f, at.Y), "!!", Red);
        }
    }

    /// <summary>The fists land: everyone still standing on the glowing stone is struck. Host only.</summary>
    void UpdateFists()
    {
        for (int i = fists.Count - 1; i >= 0; i--)
        {
            var (at, when, power) = fists[i];
            if (time < when) continue;
            fists.RemoveAt(i);
            if (state != GameState.Playing) continue;
            Sfx.Play(Snd.Boom, 1f);
            Sfx.Play(Snd.Smash, 1f, 0f, 0.5f);
            for (int k = 0; k < 5; k++) flashes.Add(new Flash { Pos = new Vector3(at.X + MathF.Cos(k * 1.3f) * 0.5f, 0.2f, at.Y + MathF.Sin(k * 1.3f) * 0.5f), Life = 0.5f });
            bool hit = false;
            if (hp > 0 && Vector2.Distance(Me, at) < 1.2f)
            {
                int dmg = Damage(power, Defense);
                Log($"A titan's fist of molten stone bursts up beneath you! ({dmg} damage)", Red);
                DamagePlayer(dmg, "the titan's fist");
                hit = true;
            }
            foreach (var c in party.ToList())
                if (Vector2.Distance(c.To, at) < 1.2f) { HurtCompanion(c, Damage(power, c.Defense)); hit = true; }
            if (!hit) Log("A titan's fist smashes up through the floor, and catches no one!", Green);
        }
    }

    /// <summary>A fire crystal shatters. The last one breaks the Witch's power.</summary>
    void CrystalBroken()
    {
        int left = map.Enemies.Count(c => c.Def.Key == "firecrystal");
        var witch = map.Enemies.FirstOrDefault(w => w.Def.Key == "morvanna");
        flashes.Add(new Flash { Pos = new Vector3(Me.X, 0.6f, Me.Y), Life = 0.3f });
        if (left > 0) { Log($"A fire crystal shatters! ({left} still burning)", GoldC); return; }
        fists.Clear();
        if (witch == null) { Log("The last fire crystal shatters, and the forge grows dim.", GoldC); return; }
        witch.Armor /= 2;
        Log("The last fire crystal shatters! The titan sinks back into his sleep, and the Ember Witch staggers, her power broken!", GoldC);
        const string line = "No! NO! My crystals!";
        Log($"{witch.Name}: \"{line}\"", Orange);
        BossSay(witch, line);
    }

    /// <summary>The Ember Witch falls: the end of the Shattered Isles.</summary>
    void WitchFalls()
    {
        fists.Clear();
        burns.Clear();
        state = GameState.Won;
        Sfx.Play(Snd.Victory, 1f, 0f);
    }

    /// <summary>The "keep playing" button on the Isles' ending: back into the world, and saved.</summary>
    void PlayOn()
    {
        if (IsGuest) return;
        state = GameState.Playing;
        dialog = new Dialog
        {
            Title = "The Isles are free",
            Lines =
            {
                "With the Ember Witch gone, the fire in the Titan's Forge burns low, and deep below Mount Kharun the titan sleeps on.",
                "The boats are out on the water again, and every inn on the Isles will want to hear the story.",
                "There's still plenty to do: any tasks left undone, and every land to explore. Your game has been saved.",
            },
            Options = { ("Onward", null) },
        };
        SaveGame();
        Sfx.Play(Snd.Secret);
    }
}

partial class Game
{
    /// <summary>
    /// Testing aid (--forgetest): the finale (expansion step 5). The Forge stays shut without the keys and the Isles'
    /// trust, then opens; five floors of forge guardians and fire, three fire crystals around Morvanna; her fight, simulated
    /// (she steps between the crystals, the titan's fists come, breaking the crystals stops them and breaks her power);
    /// and the ending.
    /// </summary>
    void StartForgeTest()
    {
        echoLog = true;
        Sfx.SetMode(2);   // silent, and not saved
        int problems = 0;
        void Fail(string why) { problems++; Console.WriteLine("  PROBLEM: " + why); }
        StartNewGame(PartyClass.Warrior, 11);
        dialog = null;
        flags.Add("seal"); flags.Add("slain:ogreking"); FoundChart(); flags.Add("isles");
        party.Clear();
        var forge = world.Places.First(p => p.Continent == 2 && p.Island == WorldGen.Kharun);

        // The Ogre King's fall is saved at once, so quitting at the victory screen can't lose it.
        {
            int was = Storage.Writes;
            var king = Bestiary.Make(Bestiary.Defs["ogreking"], (int)px, (int)pz, 0);
            map.Enemies.Add(king);
            Kill(king);
            if (state != GameState.Won || Storage.Writes != was + 1) Fail("the Ogre King's fall wasn't saved");
            state = GameState.Playing; dialog = null;
        }

        // Shut: no keys, then keys but too few tasks.
        void Try(bool open, string when)
        {
            map = world; px = forge.X; pz = forge.Z; dialog = null;
            EnterPlace(forge);
            bool went = map != world;
            Console.WriteLine($"  {when}: {(went ? "went in" : string.Join(" | ", dialog?.Lines ?? new()))}");
            if (went != open) Fail(open ? $"the Forge stayed shut ({when})" : $"the Forge opened too soon ({when})");
            map = world; dialog = null;
        }
        Try(false, "no keys");
        foreach (var k in new[] { "hrimfang", "cinderqueen", "oldgnasher" }) flags.Add("slain:" + k);
        flags.Add("emberkey:ice"); flags.Add("emberkey:fire"); flags.Add("emberkey:sea");
        var isleQuests = SideQuests.Where(q => q.Continent == 2).ToList();
        foreach (var q in isleQuests.Take(ForgeTasks - 1)) flags.Add("questdone:" + q.Id);
        px = forge.X; pz = forge.Z; posTo = new Vector2(px, pz);
        Console.WriteLine("  Sheet: " + QuestLine());
        if (!QuestLine().Contains($"{ForgeTasks - 1} of {ForgeTasks}")) Fail("the quest sheet doesn't count the Isles' tasks");
        var gm = GetMap(IslesPort.Key); map = gm;
        var v = gm.Npcs.First(n => n.Role == NpcRole.Villager);
        v.LineIndex = 0;
        Console.WriteLine($"  {v.Name}: {VillagerLine(v)}");
        Try(false, "3 keys, 5 tasks");
        flags.Add("questdone:" + isleQuests[ForgeTasks - 1].Id);
        v.LineIndex = 0; map = gm;
        string said = VillagerLine(v);
        Console.WriteLine($"  {v.Name}: {said}");
        if (!said.Contains("Morvanna")) Fail("the townsfolk don't send you to Morvanna");
        Try(true, "3 keys, 6 tasks");

        // Five floors.
        var fireKin = new[] { "forgeguardian", "magmagolem", "lavahound", "ashimp", "raider", "firewyrm" };
        for (int lvl = 1; lvl <= forge.Levels; lvl++)
        {
            var m = GetMap($"{forge.Key}/L{lvl}");
            var kinds = m.Enemies.GroupBy(e => e.Def.Key).Select(g => $"{g.Key} x{g.Count()} (lv {g.Min(e => e.Level)}-{g.Max(e => e.Level)})");
            Console.WriteLine($"  {m.Name}: {m.Style}, tier {m.Tier}, {string.Join(", ", kinds)}");
            if (!ForgeDungeon(m)) Fail($"{m.Name} doesn't look like the Forge");
            if (m.Enemies.Any(e => !e.Has(Trait.Boss) && !e.Has(Trait.Still) && e.Level < m.Tier)) Fail($"{m.Name} has a foe below level {m.Tier}");
            if (m.Enemies.Any(e => !e.Has(Trait.Boss) && !e.Has(Trait.Still) && !fireKin.Contains(e.Def.Key))) Fail($"{m.Name} has a stranger in it");
            bool last = lvl == forge.Levels;
            if (m.Enemies.Any(e => e.Def.Key == "morvanna") != last) Fail($"{m.Name}: Morvanna in the wrong place");
            if (m.Enemies.Count(e => e.Def.Key == "firecrystal") != (last ? 3 : 0)) Fail($"{m.Name}: {m.Enemies.Count(e => e.Def.Key == "firecrystal")} fire crystals");
        }

        // The fight.
        var bottom = GetMap($"{forge.Key}/L{forge.Levels}");
        var witch = bottom.Enemies.First(e => e.Def.Key == "morvanna");
        Console.WriteLine($"  Morvanna: level {witch.Level}, {witch.MaxHp} health, attack {witch.Atk}, armour {witch.Armor}");
        var near = Enumerable.Range(0, 400).Select(i => (x: bottom.DownX + i % 20 - 10, z: bottom.DownZ + i / 20 - 10))
            .Where(t => bottom.Walkable(t.x, t.z) && Math.Abs(t.x - bottom.DownX) + Math.Abs(t.z - bottom.DownZ) is >= 2 and <= 4)
            .First();
        EnterMap(bottom, near.x, near.z, 0);
        bottom.Enemies.RemoveAll(e => e != witch && !e.Has(Trait.Still));
        state = GameState.Playing; dialog = null;
        hp = maxHp = 50000; baseDef = 8;
        witch.Awake = true;
        var crystals = bottom.Enemies.Where(e => e.Def.Key == "firecrystal").ToList();
        int blinks = 0, fistHits = 0;
        bool fistsCame = false;
        var lastSpot = witch.To;
        int armour = witch.Armor;
        void Run(float secs, Func<bool>? until = null)
        {
            for (int i = 0; i < secs * 60 && state == GameState.Playing; i++)
            {
                time += 1f / 60f;
                Simulate(1f / 60f);
                if (Vector2.Distance(witch.To, lastSpot) > 1.5f) blinks++;
                lastSpot = witch.To;
                if (fists.Count > 0) fistsCame = true;
                if (until?.Invoke() == true) return;
            }
        }
        int hpWas = hp;
        HurtEnemy(witch, witch.MaxHp / 3 + 5, "Test blow on", White, true);   // furious
        Run(12);
        Console.WriteLine($"  Furious: {blinks} blinks, you took {hpWas - hp}");
        if (blinks == 0) Fail("she never stepped between her crystals");
        if (fistsCame) Fail("the titan woke too soon");
        HurtEnemy(witch, witch.Hp - witch.MaxHp / 4, "Test blow on", White, true);   // desperate
        hpWas = hp;
        Run(12);
        Console.WriteLine($"  Desperate: fists {(fistsCame ? "came" : "never came")}, you took {hpWas - hp}, foes {bottom.Enemies.Count}");
        if (!fistsCame) Fail("the titan's fists never came");
        if (!bottom.Enemies.Any(e => e.Def.Key == "forgeguardian")) Fail("no forge guardians came to her call");
        foreach (var c in crystals.Where(bottom.Enemies.Contains).ToList()) HurtEnemy(c, 9999, "Test blow on", White, true);
        if (bottom.Enemies.Any(e => e.Def.Key == "firecrystal")) Fail("a crystal survived");
        if (witch.Armor != armour / 2) Fail("breaking the crystals didn't break her power");
        fistsCame = false; fists.Clear(); blinks = 0;
        Run(10);
        if (fistsCame) Fail("the fists came after the crystals broke");
        if (blinks > 0) Fail("she stepped about with no crystals left");
        Console.WriteLine($"  Crystals broken: armour {armour} to {witch.Armor}");

        // She falls: the ending.
        int writes = Storage.Writes;
        Kill(witch);
        if (Storage.Writes != writes + 1) Fail("her fall wasn't saved");
        Console.WriteLine($"  After: state {state}, {QuestLine()}");
        if (state != GameState.Won) Fail("no ending");
        if (!flags.Contains("slain:morvanna")) Fail("she isn't marked slain");
        state = GameState.Playing;   // PlayOn would save
        cache.Remove(bottom.Key);
        var again = GetMap(bottom.Key);
        if (again.Enemies.Any(e => e.Def.Key is "morvanna" or "firecrystal")) Fail("she or her crystals came back");
        v.LineIndex = 0; map = gm;
        Console.WriteLine($"  Townsfolk: {VillagerLine(v)}");
        if (!QuestLine().Contains("Ember Witch is defeated")) Fail("the quest sheet doesn't know");
        Console.WriteLine(problems == 0 ? "FORGETEST OK" : $"FORGETEST: {problems} problems");
        Environment.Exit(problems == 0 ? 0 : 1);
    }
}
