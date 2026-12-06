using System.Numerics;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// The four bosses fight with a plan instead of just walking at you.
/// Every boss: furious below two thirds of its health (faster), desperate below one third (calls for help, once),
/// and a special move of its own:
///   Spider Queen - spits venom in a fan, and her spiderlings come when she calls.
///   Bandit Lord  - goes for whoever in your party is weakest, lunges across the room, parries blows once angry.
///   Wraith Lord  - vanishes and reappears behind his target, and drinks the life of whoever he strikes.
///   Ogre King    - raises his club (a warning: step back!) and slams the ground, hitting everyone close by.
///   Jarl Hrimfang (the Shattered Isles) - hurls blocks of ice, and raises his axe to stamp a ring of frost that hurts
///                  and chills (slows) everyone close by; when desperate he calls his ice wolves.
///   Morvanna, the Ember Witch (the finale) - steps between her fire crystals, and once desperate wakes the titan, whose
///                  fists burst up through the floor until the crystals are broken (GameForge.cs).
///   Old Gnasher (the Shattered Isles) - a sea serpent fought from the shore: rises, bites, spits water that knocks you
///                  back, dives out of reach, and calls sea serpents out of the surf (GameGnasher.cs).
///   Cinder Queen (the Shattered Isles) - spits liquid fire that sets the ground alight around her target; when
///                  desperate her young salamanders come.
/// They also talk about what they see: your class, the bosses you've already slain, and they gloat if you fall.
/// Runs on the host (or a single player); a co-op friend sees the results.
/// </summary>
partial class Game
{
    /// <summary>What a boss says. ClassLines are in PartyClass order: warrior, archer, cleric, mage.</summary>
    record BossScript(string[] Spiel, string[] ClassLines, string Furious, string Desperate, string Gloat,
        (string Boss, string Line)[] Deeds, string Minion, int Minions);

    static BossScript? Script(string key) => key switch
    {
        "spiderqueen" => new(
            new[]
            {
                "Another fly has wandered into my web.",
                "My children are hungry, little morsel, and you will feed them well.",
                "I will wrap you in silk, and drink you slowly, while you still squirm.",
            },
            new[]
            {
                "All that metal. You will rattle so nicely in my web.",
                "Your little arrows tickle, archer.",
                "Pray all you like, priest. No god hears inside my web.",
                "A spark of fire? My silk will smother it.",
            },
            "Struggle all you like. The web only tightens.",
            "Children! Come to your mother! Feast!",
            "Hush now. Mother is going to eat.",
            new (string, string)[] { ("banditlord", "You killed the Bandit Lord? Then you will be a meal worth savouring.") },
            "spider", 3),
        "banditlord" => new(
            new[]
            {
                "Well, well. A hero, come for the Captain's Seal?",
                "Every fool who walked through that door is buried under this keep.",
                "I'll take your gold, your boots, and your head. In that order.",
            },
            new[]
            {
                "A sword-swinger. I've buried better.",
                "Keep your distance, archer. It won't save you.",
                "Your god won't stop my blade, priest.",
                "A spell-flinger. You'll die mid-sentence.",
            },
            "Lucky blows. And your luck just ran out.",
            "To me, lads! Cut them to ribbons!",
            "Strip the body. Boots first.",
            new (string, string)[] { ("spiderqueen", "So you're the fool who squashed the Spider Queen. Brave. Stupid, but brave.") },
            "bandit", 2),
        "wraithlord" => new(
            new[]
            {
                "The living. How warm you are.",
                "I was a king when your ancestors were dust.",
                "I will tear the breath from your chest, and you will serve me in the dark, forever.",
            },
            new[]
            {
                "Steel cannot cut what is already dead.",
                "Arrows pass through shadow, little hunter.",
                "Your prayers wither in my presence, priest.",
                "Your fire flickers, mage. Mine is the cold that never ends.",
            },
            "Pain means nothing to the dead. Soon, you will learn that too.",
            "Rise, my servants! Drag them into the dark!",
            "Rise now. You serve me.",
            new (string, string)[] { ("banditlord", "You carry the Bandit Lord's seal. His blood is still on your hands.") },
            "skeleton", 3),
        "ogreking" => new(
            new[]
            {
                "Tiny thing come to Ogre King's hall?",
                "Ogre King crush your little bones, and grind you into bread.",
                "Then Ogre King eat you for supper!",
            },
            new[]
            {
                "Tiny metal man! Ogre King crack you open like nut!",
                "Pointy sticks! Ogre King pick teeth with them!",
                "Little priest pray? Ogre King not listen!",
                "Fire man! Ogre King not afraid of little sparks!",
            },
            "You make Ogre King angry! Now Ogre King smash harder!",
            "Ogres! Come help Ogre King smash!",
            "Ha! Ogre King eat good tonight!",
            new (string, string)[] { ("wraithlord", "You kill Wraith Lord? Ogre King not scared. Ogre King much bigger.") },
            "ogre", 2),
        "hrimfang" => new(
            new[]
            {
                "So. The little hero who killed the Ogre King comes knocking at my door.",
                "The Witch warned me you would come. She did not say you would be so small.",
                "I am Hrimfang, Jarl of Rimeholm. These caverns will be your tomb, and the ice will keep you forever.",
            },
            new[]
            {
                "Your armour will freeze to your skin, warrior.",
                "Shoot, archer. Ice does not bleed.",
                "Pray to your warm gods, priest. They do not come this far north.",
                "Fire? Here? Your little flames will die in my cold, mage.",
            },
            "You draw the blood of a Jarl! Now feel the winter!",
            "Wolves of Rimeholm! To me! Tear them apart!",
            "Another statue for my hall.",
            new (string, string)[] { ("ogreking", "The Ogre King was a fool and a glutton. I am neither.") },
            "icewolf", 3),
        "cinderqueen" => new(
            new[]
            {
                "Sssso. Something soft and cool has crawled into my halls.",
                "The Witch gave me her key to keep. Come and take it, if you can bear the heat.",
                "I am the Cinder Queen. Every stone of these halls was poured molten, and I will pour you with them.",
            },
            new[]
            {
                "Iron armour, warrior? Iron melts.",
                "Your arrows will burn before they reach me, archer.",
                "Pray, priest. The smoke will carry it nowhere.",
                "A mage who plays with fire, in my house? How sweet.",
            },
            "You burn me? Me? Then let it all burn!",
            "My children! Come out of the fire and feed!",
            "Ash. Everything ends as ash.",
            new (string, string)[]
            {
                ("ogreking", "The Ogre King was a brute. The Witch only kept him for his strength."),
                ("hrimfang", "You killed my brother Jarl in his ice. Hrimfang always thought the cold would save him. Fire is not so forgiving."),
            },
            "salamander", 3),
        "morvanna" => new(
            new[]
            {
                "So. The little hero from the mainland, with my three keys in their pocket.",
                "You killed my ogres, my Jarl, my Queen, even my poor old serpent. I suppose I should be flattered.",
                "I am Morvanna. Beneath us sleeps the titan, and when he wakes, the Isles and both your lands will burn.",
                "Kneel, and I may let you watch.",
            },
            new[]
            {
                "Swords. Always swords. This forge made better blades before your grandmother was born, warrior.",
                "Your arrows will melt in the air, archer.",
                "Your gods have no temples here, priest. Only mine.",
                "A mage! Come, let me show you what fire really is.",
            },
            "Enough! Crystals, burn! Carry me!",
            "Titan! Wake! WAKE, and crush them!",
            "Ash and cinders. Now, where was I? Ah, yes. The titan.",
            new (string, string)[] { ("ogreking", "That fat fool of a king was useful, for a while.") },
            "forgeguardian", 2),
        // Old Gnasher has no words (Wordless): his lines are what you see him do.
        "oldgnasher" => new(
            new[] { "The sea heaves, and a head as big as a boat rises from the waves, rows of teeth bared. Old Gnasher!" },
            new[] { "", "", "", "" },
            "Old Gnasher thrashes in fury, churning the sea white!",
            "Old Gnasher bellows, and sea serpents crawl out of the surf!",
            "Old Gnasher slides back under the waves, satisfied.",
            Array.Empty<(string, string)>(),
            "seaserpent", 3),
        _ => null,
    };

    readonly HashSet<Enemy> bossSpoke = new();

    /// <summary>A beast, not a talker: Old Gnasher only roars.</summary>
    static bool Wordless(Enemy e) => e.Def.Key == "oldgnasher";

    /// <summary>A boss has just noticed you: the speech, in the log and out loud, tuned to who you are.</summary>
    void BossSpiel(Enemy e)
    {
        if (!bossSpoke.Add(e) || Script(e.Def.Key) is not { } s) return;
        if (Wordless(e)) { Log(s.Spiel[0], Red); Sfx.Play(Snd.Roar, 1f, 0f, 0.55f); return; }
        var lines = new List<string> { s.Spiel[0] };
        foreach (var (boss, line) in s.Deeds) if (flags.Contains("slain:" + boss)) lines.Add(line);
        lines.Add(s.ClassLines[(int)playerClass]);
        lines.AddRange(s.Spiel.Skip(1));
        foreach (var l in lines) Log($"{e.Name}: \"{l}\"", Orange);
        BossSay(e, string.Join(" ", lines));
    }

    /// <summary>Called whenever a boss is hurt: it turns furious, then desperate (and calls for help).</summary>
    void BossHurt(Enemy e)
    {
        if (!e.Has(Trait.Boss) || e.Hp <= 0 || Script(e.Def.Key) is not { } s) return;
        int phase = e.Hp <= e.MaxHp / 3 ? 2 : e.Hp <= e.MaxHp * 2 / 3 ? 1 : 0;
        if (phase <= e.Phase) return;
        e.Phase = phase;
        e.SpecialCd = MathF.Min(e.SpecialCd, 1.5f);   // and it tries its special move again soon
        string line = phase == 1 ? s.Furious : s.Desperate;
        if (Wordless(e)) Log(line, Orange);
        else { Log($"{e.Name}: \"{line}\"", Orange); BossSay(e, line); }
        Sfx.Play(Snd.Roar, 1f, 0f);
        if (phase == 1) Log($"The {e.Name} is furious!", Red);
        else SummonMinions(e, s.Minion, s.Minions);
    }

    /// <summary>The boss has just killed you: one last word.</summary>
    void BossGloat(Enemy e)
    {
        if (state != GameState.Dead || !e.Has(Trait.Boss) || Script(e.Def.Key) is not { } s) return;
        if (Wordless(e)) { Log(s.Gloat, Orange); return; }
        Log($"{e.Name}: \"{s.Gloat}\"", Orange);
        BossSay(e, s.Gloat);
    }

    /// <summary>Calls its helpers to its side: they appear around the boss, already angry.</summary>
    void SummonMinions(Enemy boss, string key, int count)
    {
        if (!Bestiary.Defs.TryGetValue(key, out var def)) return;
        int made = 0;
        for (int tries = 0; tries < 40 && made < count; tries++)
        {
            float a = rng.NextSingle() * MathF.Tau, r = 1.2f + rng.NextSingle() * 1.6f;
            var at = boss.To + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
            var (x, z) = TileOf(at);
            if (!map.In(x, z) || !map.Walkable(x, z) || HitsWall(at, 0.3f) || Vector2.Distance(at, Me) < 1.2f) continue;
            if (map.Enemies.Any(o => Vector2.Distance(o.To, at) < 0.7f)) continue;
            // On the Shattered Isles the helpers are as strong as the place they're called to.
            int tier = map == world ? (WorldGen.ContinentOf(x) == 2 ? Math.Max(WorldGen.DangerAt(world, x, z), boss.Level - 3) : 0) : map.Place?.Continent == 2 ? map.Tier : 0;
            var m = Bestiary.Make(def, x, z, Math.Max(0, tier - def.Level));
            m.From = m.To = m.NetGoal = at;
            m.Awake = true; m.Live = true; m.AtkCd = 1.2f; m.RangedCd = 2.5f;
            map.Enemies.Add(m);
            flashes.Add(new Flash { Pos = new Vector3(at.X, 0.4f, at.Y), Life = 0.4f });
            made++;
        }
        if (made > 0) Log($"{made} {(made == 1 ? def.Name : def.Name.EndsWith("wolf") ? def.Name[..^1] + "ves" : def.Name + "s")} answer{(made == 1 ? "s" : "")} the {boss.Name}'s call!", Red);
    }

    // ------------------------------------------------------------------ in the fight

    /// <summary>Who the boss goes after. The Bandit Lord picks on the weakest of you; the rest take the nearest.</summary>
    (Vector2 pos, Companion? who) BossTarget(Enemy e, List<(Vector2 pos, Companion? who)> bodies)
    {
        var near = bodies.OrderBy(b => Vector2.DistanceSquared(b.pos, e.To) * (b.who == null ? 0.8f : 1f)).First();
        if (e.Def.Key != "banditlord" || !e.Awake) return near;
        float Health((Vector2 pos, Companion? who) b) => b.who == null ? hp / (float)Math.Max(1, maxHp) : b.who.Hp / (float)Math.Max(1, b.who.MaxHp);
        var close = bodies.Where(b => Vector2.Distance(b.pos, e.To) < 7f).OrderBy(Health).ToList();
        return close.Count > 0 ? close[0] : near;
    }

    /// <summary>How much faster a boss moves and strikes right now.</summary>
    float BossHaste(Enemy e) => (e.Phase >= 1 ? 1.2f : 1f) * (time < e.LungeUntil ? 2.3f : 1f);

    /// <summary>
    /// A boss's special move, once its cooldown is up. Returns true while it's busy (the Ogre King holding his club
    /// up): then it doesn't walk or strike this frame.
    /// </summary>
    bool BossThink(Enemy e, float dt, Vector2 tpos, Companion? who, float d, bool los)
    {
        e.SpecialCd -= dt;
        switch (e.Def.Key)
        {
            case "ogreking" or "hrimfang":
                if (e.SlamAt >= 0)
                {
                    if (time < e.SlamAt) return true;   // the club is up: last chance to back away
                    e.SlamAt = -1f;
                    OgreSlam(e);
                    e.SpecialCd = e.Phase >= 2 ? 4.5f : 7f;
                    e.AtkCd = 1.2f;
                    return true;
                }
                if (e.SpecialCd <= 0 && d < 2.6f)
                {
                    e.SlamAt = time + 0.9f;
                    Log(e.Def.Key == "hrimfang" ? "Jarl Hrimfang raises his great axe, and frost gathers around him! Get back!" : "The Ogre King raises his club high! Get back!", Red);
                    AddFloat(new Vector3(e.To.X, 1.2f, e.To.Y), "!!", Red);
                    Sfx.Play(Snd.Roar, 0.9f, 0f, 0.8f);
                    return true;
                }
                break;
            case "cinderqueen":
                return CinderSpit(e, tpos, who, d, los);   // GameCinder.cs
            case "oldgnasher":
                return GnasherThink(e, dt, tpos, who, d, los);   // GameGnasher.cs
            case "morvanna":
                return MorvannaThink(e, tpos, who);   // GameForge.cs
            case "spiderqueen":
                if (e.SpecialCd <= 0 && los && d < 8f)
                {
                    int shots = e.Phase >= 2 ? 5 : 3;
                    Log("The Spider Queen sprays venom!", Orange);
                    var dir = tpos - e.To;
                    for (int i = 0; i < shots; i++)
                    {
                        float a = (i - (shots - 1) / 2f) * 0.3f;
                        var turned = new Vector2(dir.X * MathF.Cos(a) - dir.Y * MathF.Sin(a), dir.X * MathF.Sin(a) + dir.Y * MathF.Cos(a));
                        EnemyRanged(e, e.To + turned, who, quiet: true);
                    }
                    e.AttackAt = time;
                    e.RangedCd = 2.5f;
                    e.SpecialCd = e.Phase >= 1 ? 5f : 7f;
                }
                break;
            case "banditlord":
                if (e.SpecialCd <= 0 && los && d > 2.2f && d < 5.5f)
                {
                    e.LungeUntil = time + 0.55f;
                    e.AtkCd = MathF.Min(e.AtkCd, 0.2f);
                    Log($"The Bandit Lord lunges at {(who == null ? "you" : who.Name)}!", Red);
                    Sfx.Play(Snd.SwordSwing, 0.9f);
                    e.SpecialCd = e.Phase >= 1 ? 4f : 6f;
                }
                break;
            case "wraithlord":
                if (e.SpecialCd <= 0 && e.Phase >= 1 && d < 9f && BlinkSpot(e, tpos, who) is { } spot)
                {
                    flashes.Add(new Flash { Pos = new Vector3(e.To.X, 0.5f, e.To.Y), Life = 0.4f });
                    e.From = e.To = spot;
                    (e.X, e.Z) = TileOf(spot);
                    flashes.Add(new Flash { Pos = new Vector3(spot.X, 0.5f, spot.Y), Life = 0.4f });
                    Sfx.Play(Snd.Wail, 0.8f);
                    Sfx.Play(Snd.Fade, 0.6f);
                    Log($"The Wraith Lord vanishes... and appears behind {(who == null ? "you" : who.Name)}!", Red);
                    e.AtkCd = 0.35f;
                    e.SpecialCd = e.Phase >= 2 ? 5f : 7.5f;
                }
                break;
        }
        return false;
    }

    /// <summary>A clear spot just behind the target (behind you means where you aren't looking).</summary>
    Vector2? BlinkSpot(Enemy e, Vector2 tpos, Companion? who)
    {
        var back = who == null ? -Flat2 : tpos - e.To;
        if (back.LengthSquared() < 1e-4f) return null;
        back = Vector2.Normalize(back);
        // Straight behind is best; failing that, behind and to one side, then right beside.
        foreach (float turn in new[] { 0f, 0.6f, -0.6f, 1.2f, -1.2f, 1.7f, -1.7f })
            foreach (float dist in new[] { 1.1f, 0.9f, 1.5f })
            {
                var dir = new Vector2(back.X * MathF.Cos(turn) - back.Y * MathF.Sin(turn), back.X * MathF.Sin(turn) + back.Y * MathF.Cos(turn));
                var at = tpos + dir * dist;
                var (x, z) = TileOf(at);
                if (map.In(x, z) && map.Walkable(x, z) && !HitsWall(at, 0.3f) && map.LineOfSight(x, z, TileOf(tpos).x, TileOf(tpos).z)) return at;
            }
        return null;
    }

    /// <summary>The Ogre King's club comes down: everyone within reach is hit hard. Those who stepped back are fine.</summary>
    void OgreSlam(Enemy e)
    {
        bool frost = e.Def.Key == "hrimfang";   // a ring of frost: it chills (slows) whoever it hits
        float reach = frost ? 2.8f : 2.4f;
        e.AttackAt = time;
        if (frost) for (int i = 0; i < 6; i++) flashes.Add(new Flash { Pos = new Vector3(e.To.X + MathF.Cos(i * 1.05f) * 1.6f, 0.1f, e.To.Y + MathF.Sin(i * 1.05f) * 1.6f), Life = 0.5f });
        Sfx.Play(Snd.Boom, 1f);
        Sfx.Play(Snd.Smash, 1f, 0f, 0.6f);
        flashes.Add(new Flash { Pos = new Vector3(e.To.X, 0.1f, e.To.Y), Life = 0.6f });
        int hit = 0;
        if (state == GameState.Playing && hp > 0 && Vector2.Distance(Me, e.To) < reach)
        {
            int dmg = Damage(e.Atk + 6, Defense);
            Log(frost ? $"The frost bites deep! ({dmg} damage)" : $"The slam knocks you off your feet! ({dmg} damage)", Red);
            DamagePlayer(dmg, KillerName(e));
            if (frost) Chill(4f);
            BossGloat(e);
            hit++;
        }
        foreach (var c in party.ToList())
        {
            if (Vector2.Distance(c.To, e.To) >= reach) continue;
            HurtCompanion(c, Damage(e.Atk + 6, c.Defense));
            hit++;
        }
        if (hit == 0) Log(frost ? "The frost cracks across the floor, but reaches no one!" : "The ground shakes, but the slam misses everyone!", Green);
    }
}
