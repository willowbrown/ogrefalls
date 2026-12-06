using System.Numerics;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>A patch of burning ground: it hurts whoever stands in it until it burns out.</summary>
class Burn { public Vector3 Pos; public float Life; }

/// <summary>
/// Cinderreach (the Shattered Isles, step 3): burning ground. Lava hounds leave a trail of fire as they run, and the
/// Cinder Queen spits liquid fire that sets the ground alight around her target. Fire creatures don't mind it.
/// The host decides who it burns; a co-op guest is sent the patches to see them.
/// </summary>
partial class Game
{
    readonly List<Burn> burns = new();
    float burnTick;

    const float BurnRadius = 0.5f;

    /// <summary>Sets the ground alight at (x, z) for a few seconds, unless it's a wall or water.</summary>
    void Ignite(Vector2 at, float secs)
    {
        var (x, z) = TileOf(at);
        if (!map.In(x, z) || !map.Walkable(x, z)) return;
        var old = burns.FirstOrDefault(b => Vector2.Distance(new Vector2(b.Pos.X, b.Pos.Z), at) < 0.35f);
        if (old != null) { old.Life = MathF.Max(old.Life, secs); return; }
        burns.Add(new Burn { Pos = new Vector3(at.X, 0.05f, at.Y), Life = secs });
    }

    /// <summary>Burns out old patches and, twice a second, hurts everyone standing in one. Host only.</summary>
    void UpdateBurns(float dt)
    {
        foreach (var b in burns) b.Life -= dt;
        burns.RemoveAll(b => b.Life <= 0);
        if (burns.Count == 0 || state != GameState.Playing) return;
        if ((burnTick -= dt) > 0) return;
        burnTick = 0.5f;
        bool In(Vector2 p) => burns.Any(b => Vector2.Distance(new Vector2(b.Pos.X, b.Pos.Z), p) < BurnRadius);
        int heat = Math.Max(4, (map.Tier > 0 ? map.Tier : level) / 2);
        if (hp > 0 && In(Me) && !flags.Contains("cloak"))   // the Fireproof Cloak keeps it off you
        {
            int dmg = Math.Max(2, heat + rng.Next(3) - Defense / 6);
            Log($"The ground burns you! ({dmg} damage)", Orange);
            AddFloat(new Vector3(Me.X, 1.1f, Me.Y), "burning", Orange);
            DamagePlayer(dmg, "the burning ground");
        }
        foreach (var c in party.ToList())
            if (In(c.To)) HurtCompanion(c, Math.Max(2, heat - c.Defense / 6));
    }

    /// <summary>A lava hound leaves fire where it runs.</summary>
    void HoundTrail(Enemy e)
    {
        if (e.Def.Key != "lavahound" || !e.Awake) return;
        if (time < e.TrailAt) return;
        e.TrailAt = time + 0.45f;
        Ignite(e.To, 2.6f);
    }

    /// <summary>
    /// The Cinder Queen rears up and spits liquid fire: a gout at her target, and the ground around it catches.
    /// Furious, she does it more often and the ring of fire is wider.
    /// </summary>
    bool CinderSpit(Enemy e, Vector2 tpos, Companion? who, float d, bool los)
    {
        if (e.SpecialCd > 0 || !los || d > 7.5f) return false;
        e.SpecialCd = e.Phase >= 1 ? 4.5f : 6f;
        e.AttackAt = time;
        e.RangedCd = MathF.Max(e.RangedCd, 2f);
        Log($"The Cinder Queen rears up and spits liquid fire at {(who == null ? "you" : who.Name)}!", Red);
        Sfx.Play(Snd.Hiss, 1f, 0f, 0.7f);
        Sfx.Play(Snd.Fireball, 1f);
        EnemyRanged(e, tpos, who, quiet: true);
        Ignite(tpos, 5f);
        int ring = e.Phase >= 1 ? 8 : 6;
        float r = e.Phase >= 1 ? 1.5f : 1.1f;
        float turn = rng.NextSingle() * MathF.Tau;
        for (int i = 0; i < ring; i++)
        {
            float a = turn + i * MathF.Tau / ring;
            Ignite(tpos + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r, 5f);
        }
        flashes.Add(new Flash { Pos = new Vector3(tpos.X, 0.3f, tpos.Y), Life = 0.6f });
        return false;
    }

    /// <summary>A boss falls and drops an Ember Key: ice (Hrimfang), fire (the Cinder Queen) or sea (Old Gnasher).</summary>
    void EmberKey(Enemy e)
    {
        bool fire = e.Def.Key == "cinderqueen", sea = e.Def.Key == "oldgnasher";
        flags.Add(sea ? "emberkey:sea" : fire ? "emberkey:fire" : "emberkey:ice");
        Sfx.Play(Snd.Secret);
        int n = EmberKeys;
        string nth = n switch { 1 => "first", 2 => "second", _ => "third" };
        string left = n switch
        {
            1 => "Two more keys remain, with the Ember Witch's other lieutenants.",
            2 => "One key remains, with the last of the Ember Witch's lieutenants.",
            _ => "All three are yours. The Titan's Forge on Mount Kharun awaits.",
        };
        string later = n < 3 ? "" : ForgeOpen ? " The Isles trust you, so its gates will open for you."
            : $" But the Forge's runes also want the trust of the Isles: help their towns ({ForgeTasks} of their 8 tasks), and the gates will open.";
        burns.Clear();
        dialog = new Dialog
        {
            Title = $"The {nth} Ember Key",
            Lines =
            {
                sea ? "Old Gnasher rolls over in the surf and sinks for the last time. Along the shore, the fishermen of the Isles will cheer tonight."
                : fire ? "The Cinder Queen sinks into the cooling stone with a last long hiss, and the Obsidian Halls go dark."
                     : "Jarl Hrimfang crashes to the ice, and the caverns fall silent.",
                sea ? "In the wreckage washed up on the sand, tangled in a broken net, you find a key of black iron with an ember glowing in it: the Ember Witch hid her third key in the belly of the beast."
                : fire ? "Among the embers where she lay is a key of black iron, still glowing: an Ember Key, one of the three that seal the Titan's Forge."
                     : "On a chain around his neck hangs a key of black iron, warm to the touch, with a red ember glowing at its heart: an Ember Key, one of the three that seal the Titan's Forge.",
                left + later,
            },
            Options = { ("Onward", null) },
        };
    }
}

partial class Game
{
    /// <summary>
    /// Testing aid (--cindertest): Cinderreach (expansion step 3). The Obsidian Halls open, with fire creatures grown to
    /// the dungeon's danger and the Cinder Queen at the bottom; ash imps and lava hounds on the ash; burning ground hurts
    /// you and burns out; the Queen spits fire that sets the ground alight; slaying her gives the second Ember Key.
    /// </summary>
    void StartCinderTest()
    {
        echoLog = true;
        Sfx.SetMode(2);   // silent, and not saved
        int problems = 0;
        void Fail(string why) { problems++; Console.WriteLine("  PROBLEM: " + why); }
        StartNewGame(PartyClass.Mage, 11);
        dialog = null;
        flags.Add("seal"); flags.Add("slain:ogreking"); FoundChart(); flags.Add("isles");
        flags.Add("slain:hrimfang"); flags.Add("emberkey:ice");
        var halls = ObsidianHalls;
        var forge = world.Places.First(p => p.Continent == 2 && p.Island == WorldGen.Kharun && p.Kind == PlaceKind.Dungeon);

        // The townsfolk of Emberwatch, and the guide, send you to the Queen.
        var ember = GetMap(world.Places.First(p => p.Name == "Emberwatch").Key);
        var v = ember.Npcs.First(n => n.Role == NpcRole.Villager);
        v.LineIndex = 0;
        string said = VillagerLine(v);
        Console.WriteLine($"  {v.Name} of Emberwatch: {said}");
        if (!said.Contains("Cinder Queen") || !said.Contains(halls.Name)) Fail("Emberwatch doesn't point to the Cinder Queen");

        // The halls open; the Forge stays shut.
        map = world; px = halls.X; pz = halls.Z; posFrom = posTo = new Vector2(px, pz);
        Console.WriteLine("  Sheet: " + QuestLine());
        if (!QuestLine().Contains("Cinder Queen")) Fail("the quest sheet doesn't mention the Queen");
        dialog = null; EnterPlace(halls);
        if (map.Place != halls || dialog != null) Fail("the Obsidian Halls didn't open");
        dialog = null; map = world; EnterPlace(forge);
        if (dialog == null) Fail("the Titan's Forge opened too soon");
        dialog = null;

        var fire = new[] { "ashimp", "lavahound", "salamander", "magmagolem", "hellhound" };
        for (int lvl = 1; lvl <= halls.Levels; lvl++)
        {
            var m = GetMap($"{halls.Key}/L{lvl}");
            var kinds = m.Enemies.GroupBy(e => e.Def.Key).Select(g => $"{g.Key} x{g.Count()} (lv {g.Min(e => e.Level)}-{g.Max(e => e.Level)})");
            Console.WriteLine($"  {m.Name}: {m.Style}, tier {m.Tier}, {string.Join(", ", kinds)}");
            if (m.Style != MapStyle.Dungeon) Fail($"{m.Name} isn't a dungeon");
            if (!ObsidianDungeon(m)) Fail($"{m.Name} isn't made of obsidian");
            if (Underground.Region(halls) != "obsidian") Fail("the halls aren't the obsidian region");
            if (m.Enemies.Any(e => !e.Has(Trait.Boss) && e.Level < m.Tier)) Fail($"{m.Name} has a foe below level {m.Tier}");
            if (m.Enemies.Any(e => !e.Has(Trait.Boss) && !fire.Contains(e.Def.Key))) Fail($"{m.Name} has a stranger in it");
            bool boss = m.Enemies.Any(e => e.Def.Key == "cinderqueen");
            if (boss != (lvl == halls.Levels)) Fail($"{m.Name}: the Cinder Queen {(boss ? "is" : "isn't")} here");
        }

        // The wilds of Cinderreach.
        world.Enemies.Clear();
        for (int i = 0; i < 2500; i++) WorldGen.SpawnWild(world, rng, -1, -1, 7);
        var ash = world.Enemies.Where(e => WorldGen.ContinentOf(e.X) == 2 && WorldGen.HabitatAt(world, e.X, e.Z) == Habitat.Volcanic).ToList();
        Console.WriteLine($"  The ash fields: {string.Join(", ", ash.GroupBy(e => e.Def.Key).Select(g => $"{g.Key} x{g.Count()} (lv {g.Min(e => e.Level)}-{g.Max(e => e.Level)})"))}");
        if (!ash.Any(e => e.Def.Key == "ashimp") || !ash.Any(e => e.Def.Key == "lavahound")) Fail("no ash imps or lava hounds on the ash");
        if (world.Enemies.Any(e => e.Def.Key is "ashimp" or "lavahound" && WorldGen.ContinentOf(e.X) != 2)) Fail("Cinderreach's creatures wandered to the old lands");

        // Burning ground: it hurts, then burns out. Into the halls, beside the stairs.
        var top = GetMap($"{halls.Key}/L1");
        EnterMap(top, top.UpX, top.UpZ, 0);
        top.Enemies.Clear();
        party.Clear();
        state = GameState.Playing; dialog = null;
        hp = maxHp = 500;
        Ignite(Me, 1.2f);
        if (burns.Count != 1) Fail("the ground didn't catch fire");
        int before = hp;
        for (int i = 0; i < 30; i++) { time += 0.05f; UpdateBurns(0.05f); }
        Console.WriteLine($"  Burning ground: {before - hp} damage in 1.5s, {burns.Count} patches left");
        if (hp >= before) Fail("the burning ground didn't hurt");
        if (burns.Count != 0) Fail("the fire didn't burn out");

        // A lava hound leaves a trail.
        var hound = Bestiary.Make(Bestiary.Defs["lavahound"], top.UpX, top.UpZ, 0);
        hound.From = hound.To = Me + new Vector2(0.01f, 0); hound.Awake = true;
        HoundTrail(hound);
        if (burns.Count == 0) Fail("the lava hound left no fire");
        burns.Clear();

        // The Queen spits fire, and fire rings her target.
        var bottom = GetMap($"{halls.Key}/L{halls.Levels}");
        var queen = bottom.Enemies.First(e => e.Def.Key == "cinderqueen");
        Console.WriteLine($"  The Cinder Queen: level {queen.Level}, {queen.MaxHp} health, attack {queen.Atk}, armour {queen.Armor}");
        if (Script("cinderqueen") == null) Fail("the Queen has nothing to say");
        queen.From = queen.To = Me + new Vector2(3f, 0);
        queen.SpecialCd = 0;
        CinderSpit(queen, Me, null, 3f, true);
        Console.WriteLine($"  Her spit: {burns.Count} patches of fire, {projectiles.Count} shots");
        if (burns.Count < 4) Fail("the Queen's fire didn't set the ground alight");
        if (projectiles.Count == 0) Fail("the Queen spat nothing");
        burns.Clear(); projectiles.Clear();

        // Desperate, she calls her young: as strong as the halls.
        EnterMap(bottom, bottom.UpX, bottom.UpZ, 0);
        queen.From = queen.To = new Vector2(bottom.DownX, bottom.DownZ);
        int had = bottom.Enemies.Count;
        SummonMinions(queen, "salamander", 3);
        var young = bottom.Enemies.Skip(had).ToList();
        Console.WriteLine($"  Her young: {string.Join(", ", young.Select(e => $"{e.Def.Key} lv {e.Level}"))}");
        if (young.Count == 0) Fail("no salamanders came");
        if (young.Any(e => e.Level < bottom.Tier)) Fail("her young are weaker than the halls");
        bottom.Enemies.RemoveAll(young.Contains);

        // She falls.
        Kill(queen);
        Console.WriteLine("  " + (dialog == null ? "(no dialog)" : dialog.Title + " | " + string.Join(" | ", dialog.Lines)));
        if (!flags.Contains("emberkey:fire") || EmberKeys != 2) Fail("no second Ember Key");
        if (dialog?.Title != "The second Ember Key") Fail("no 'second Ember Key' dialog");
        dialog = null;
        cache.Remove(bottom.Key);
        if (GetMap(bottom.Key).Enemies.Any(e => e.Def.Key == "cinderqueen")) Fail("the Queen came back");
        v.LineIndex = 0;
        said = VillagerLine(v);
        Console.WriteLine($"  After: {said}");
        if (!said.Contains("Two Ember Keys")) Fail("the townsfolk don't know the Queen is dead");
        Console.WriteLine("  Sheet: " + QuestLine());

        Console.WriteLine(problems == 0 ? "CINDERTEST OK" : $"CINDERTEST: {problems} problems");
        Environment.Exit(problems == 0 ? 0 : 1);
    }
}
