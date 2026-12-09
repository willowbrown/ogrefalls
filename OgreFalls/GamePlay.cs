using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>Input, movement, combat, the party, enemies, items and talking to people.</summary>
partial class Game
{
    Enemy? EnemyAt(int x, int z) => map.Enemies.FirstOrDefault(e => e.X == x && e.Z == z);
    Npc? NpcAt(int x, int z) => map.Npcs.FirstOrDefault(n => n.X == x && n.Z == z);
    Companion? CompanionAt(int x, int z) => party.FirstOrDefault(c => c.X == x && c.Z == z);
    bool Occupied(int x, int z) => (x == px && z == pz) || EnemyAt(x, z) != null || NpcAt(x, z) != null || CompanionAt(x, z) != null;
    static int Dist(int x0, int z0, int x1, int z1) => Math.Abs(x0 - x1) + Math.Abs(z0 - z1);

    // ------------------------------------------------------------------ frame update

    void Update(float dt)
    {
        if (lineupOut != null) { LineupTick(dt); return; }
        ShowcaseTick(); BossTestTick();   // testing aid (Lineup.cs)
        time += dt;
        yaw += (yawTarget - yaw) * MathF.Min(1f, dt * 12f);
        pitch += (pitchTarget - pitch) * MathF.Min(1f, dt * 12f);
        hurtFlash = MathF.Max(0, hurtFlash - dt);
        fade = MathF.Max(0, fade - dt * 1.4f);
        foreach (var e in map.Enemies) e.Hurt = MathF.Max(0, e.Hurt - dt);
        foreach (var c in party) c.Hurt = MathF.Max(0, c.Hurt - dt);
        foreach (var f in floats) { f.Life -= dt; f.Pos.Y += dt * 0.5f; }
        floats.RemoveAll(f => f.Life <= 0);
        foreach (var m in messages) m.Age += dt;
        foreach (var f in flashes) f.Life -= dt;
        flashes.RemoveAll(f => f.Life <= 0);

        UpdatePad(dt);             // game controller (GamePad.cs)
        Voice.Update();            // bosses and townsfolk speaking out loud (GameVoice.cs)
        UpdateTownTalk();
        if (prompt == null && Raylib.IsKeyPressed(KeyboardKey.V)) { Sfx.Toggle(); settings.Sound = Sfx.Mode; Storage.SaveSettings(settings); }
        if (prompt == null && (Raylib.IsKeyPressed(KeyboardKey.Minus) || Raylib.IsKeyPressed(KeyboardKey.KpSubtract))) ChangeVolume(-10);
        if (prompt == null && (Raylib.IsKeyPressed(KeyboardKey.Equal) || Raylib.IsKeyPressed(KeyboardKey.KpAdd))) ChangeVolume(10);
        if (DisplayKeys()) return; // so Alt+Enter doesn't also press Enter in a menu
        NetUpdate(dt);             // co-op (GameNet.cs)
        if (IsGuest && joined && state == GameState.Playing) { GuestUpdate(dt); return; }
        // The world runs in real time (Realtime.cs). A menu pauses it, unless a co-op friend is playing too.
        bool paused = (dialog != null || prompt != null || padPage) && !(IsHost && guestMate != null);
        if (state == GameState.Playing && !paused) Simulate(dt);
        UpdateMouseLock();
        if (padPage) { PadPageInput(); return; }
        if (prompt != null) { PromptInput(); return; }
        if (dialog != null) { DialogInput(); return; }
        if (state != GameState.Playing && (HandleButtons() || PadButtons())) return;

        switch (state)
        {
            case GameState.Title:
                if (Raylib.IsKeyPressed(KeyboardKey.N)) NewGame();
                else if (Raylib.IsKeyPressed(KeyboardKey.C) && Storage.HasSave) LoadGame();
                else if (Raylib.IsKeyPressed(KeyboardKey.J)) JoinPrompt();
                else if (Raylib.IsKeyPressed(KeyboardKey.K)) OpenPadPage();
                else if (Raylib.IsKeyPressed(KeyboardKey.Escape)) quit = true;
                return;
            case GameState.Dead:
                if (Raylib.IsKeyPressed(KeyboardKey.L)) { if (Storage.HasSave) LoadGame(); else NewGame(); }
                else if (Raylib.IsKeyPressed(KeyboardKey.T)) EnterTitle();
                return;
            case GameState.Won:
                if (Raylib.IsKeyPressed(KeyboardKey.C) && !IsGuest) { if (flags.Contains("slain:morvanna")) PlayOn(); else SailOn(); }   // play on (GameForge.cs), or to the Shattered Isles (GameIsles.cs)
                else if (Raylib.IsKeyPressed(KeyboardKey.T)) EnterTitle();
                return;
        }

        if (Raylib.IsKeyPressed(KeyboardKey.Escape) || Bound(PadAction.Menu)) { PauseMenu(); return; }
        if (Raylib.IsKeyPressed(KeyboardKey.M) || Bound(PadAction.Map)) CycleMap();
        MapKeys();
        if (pendingTravel != null)
        {
            var travel = pendingTravel;
            pendingTravel = null;
            travel();
            return;
        }

        TurnKeys(dt);
        UpdatePitchKeys(dt);
        UpdateHover();
        HandleMouse();
        PlayerMovement(dt);
        if (state != GameState.Playing) return;

        if (PadActions()) return;
        static bool Pressed(KeyboardKey k) => Raylib.IsKeyPressed(k);
        if (Pressed(KeyboardKey.Space)) Jump();   // jumping doesn't stop you doing anything else
        if (Pressed(KeyboardKey.E)) TalkKey();   // talk, open, use (GameMouse.cs)
        else if (Pressed(KeyboardKey.F)) DrinkPotion();
        else if (Pressed(KeyboardKey.G)) DrinkElixir();
        else if (Pressed(KeyboardKey.Z)) ShootArrow();
        else if (Pressed(KeyboardKey.X)) CastFire();
        else if (Pressed(KeyboardKey.C)) CastThunder();
        else if (Pressed(KeyboardKey.Q)) CastFrost();   // GameIslesGear.cs
        else if (Pressed(KeyboardKey.R)) ReadRecall();
        else if (Pressed(KeyboardKey.T)) UseAbility();
        else if (Pressed(KeyboardKey.P)) PartyMenu();
        else if (Pressed(KeyboardKey.I)) CharacterSheet();
        else if (Pressed(KeyboardKey.B)) InventoryMenu();
        else if (Pressed(KeyboardKey.H)) Eat();
    }

    void DialogInput()
    {
        var d = dialog!;
        if (PadDialog(d)) return;
        if (Raylib.IsMouseButtonPressed(MouseButton.Left))
            for (int i = 0; i < Math.Min(gridRects.Count, d.Grid.Count); i++)
                if (Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), gridRects[i]))
                {
                    if (d.Grid[i].Act is { } act) { dialog = null; act(); }   // an empty slot does nothing
                    return;
                }
        if (Raylib.IsMouseButtonPressed(MouseButton.Left))
            for (int i = 0; i < Math.Min(optionRects.Count, d.Options.Count); i++)
                if (Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), optionRects[i]))
                {
                    dialog = null;
                    d.Options[i].Act?.Invoke();
                    return;
                }
        if (Raylib.IsMouseButtonPressed(MouseButton.Right)) { dialog = null; return; }
        // Keys 1-9, then 0 for a tenth option.
        for (int i = 0; i < Math.Min(10, d.Options.Count); i++)
            if (Raylib.IsKeyPressed(i < 9 ? (KeyboardKey)((int)KeyboardKey.One + i) : KeyboardKey.Zero))
            {
                dialog = null;
                d.Options[i].Act?.Invoke();
                return;
            }
        if (d.Options.Count <= 1 && (Raylib.IsKeyPressed(KeyboardKey.Enter) || Raylib.IsKeyPressed(KeyboardKey.Space)))
        {
            dialog = null;
            if (d.Options.Count == 1) d.Options[0].Act?.Invoke();
            return;
        }
        if (Raylib.IsKeyPressed(KeyboardKey.Escape)) dialog = null;
    }

    // ------------------------------------------------------------------ movement

    // Walking, turning and bumping into things are in Realtime.cs.

    /// <summary>Townsfolk amble from square to square now and then (once a second, gliding over about half a second).</summary>
    void NpcsWander()
    {
        foreach (var n in map.Npcs) n.From = n.To;
        bool any = false;
        foreach (var n in map.Npcs)
        {
            if (!n.Wanders || rng.Next(4) != 0) continue;
            int k = rng.Next(4), nx = n.X + Dirs.DX[k], nz = n.Z + Dirs.DZ[k];
            if (map.Get(nx, nz) is not (Tile.Cobble or Tile.Grass) || !map.Walkable(nx, nz) || Occupied(nx, nz)) continue;
            if (Vector2.Distance(new Vector2(nx, nz), Me) < 0.9f) continue;
            n.X = nx; n.Z = nz;
            n.To = new Vector2(nx, nz);
            any = true;
        }
        if (any) npcAnim = 0;
    }

    void UpdateExplored()
    {
        int r = map == world ? 8 : map.Style is MapStyle.Cave or MapStyle.Dungeon ? 6 + SightBonus : 12;
        bool needSight = map != world;
        for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int x = px + dx, z = pz + dz;
                if (map.In(x, z) && dx * dx + dz * dz <= r * r && (!needSight || map.LineOfSight(px, pz, x, z)))
                    map.Explored[x, z] = true;
            }
    }

    // ------------------------------------------------------------------ items and hazards

    void PickUp() => PickUp(px, pz);

    /// <summary>Picks up whatever lies at (x, z) into the party's stock (a co-op friend's finds go there too).</summary>
    void PickUp(int x, int z)
    {
        foreach (var it in map.Items.Where(i => i.X == x && i.Z == z).ToList())
        {
            // A potion or scroll that would need a new stack stays on the ground when the bag is full.
            bool full = it.Kind switch
            {
                ItemKind.Potion => !Fits(potions, Math.Max(1, it.Amount)),
                ItemKind.FireScroll => !Fits(fireScrolls),
                ItemKind.Arrows => arrows >= QuiverSize,
                _ => false,
            };
            if (full)
            {
                Log(it.Kind == ItemKind.Arrows ? $"Your quiver is full ({QuiverSize} arrows), so you leave the arrows where they lie."
                    : $"Your bag is full, so you leave the {(it.Kind == ItemKind.Potion ? "healing potion" : "fire scroll")} where it lies.", Gray);
                continue;
            }
            map.Items.Remove(it);
            if (it.Id >= 0) map.Delta.Taken.Add(it.Id);
            switch (it.Kind)
            {
                case ItemKind.Potion:
                    potions += Math.Max(1, it.Amount);
                    Sfx.Play(Snd.BottleClink);
                    Log("You find a healing potion.", Green);
                    break;
                case ItemKind.Gold:
                    gold += it.Amount;
                    Sfx.Play(Snd.CoinJingle);
                    Log($"You pick up {it.Amount} gold.", GoldC);
                    break;
                case ItemKind.Arrows:
                    int took = AddArrows(it.Amount);
                    Sfx.Play(Snd.ArrowRattle);
                    string spare = took < it.Amount ? $" Your quiver is full, so you leave the other {it.Amount - took}." : "";
                    Log((hasBow ? $"You find {took} arrows." : $"You find {took} arrows. You'll need a bow.") + spare, White);
                    break;
                case ItemKind.FireScroll:
                    fireScrolls++;
                    Sfx.Play(Snd.ScrollRustle);
                    Log("You find a fire scroll.", Orange);
                    break;
                case ItemKind.Seal:
                    flags.Add("seal");
                    Sfx.Play(Snd.Treasure, 1f, 0f);
                    Log("You have the Captain's Seal!", GoldC);
                    break;
                case ItemKind.Chest:
                    OpenChest();
                    break;
            }
        }
    }

    void OpenChest()
    {
        int tier = Math.Max(1, map.Tier);
        var found = new List<string>();
        int g = rng.Next(10, 31) * tier;
        gold += g;
        found.Add($"{g} gold");
        // Each find goes on its stack if there's room; otherwise it stays in the chest.
        void Stack(ref int have, string what)
        {
            if (Fits(have)) { have++; found.Add(what); }
            else found.Add($"{what}, but your bag is full so you leave it");
        }
        if (rng.NextDouble() < 0.35) Stack(ref potions, "a healing potion");
        if (rng.NextDouble() < 0.2)
        {
            int took = AddArrows(8);
            found.Add(took == 8 ? "8 arrows" : took > 0 ? $"{took} arrows (your quiver is now full)" : "8 arrows, but your quiver is full so you leave them");
        }
        if (rng.NextDouble() < 0.15) Stack(ref fireScrolls, "a fire scroll");
        if (rng.NextDouble() < 0.1) Stack(ref thunderScrolls, "a thunder scroll");
        if (rng.NextDouble() < 0.07) Stack(ref elixirs, "an elixir");
        if (rng.NextDouble() < 0.3) found.Add(FindGood(RandomFood(), rng.Next(1, 3)));
        if (rng.NextDouble() < 0.25) found.Add(FindGood(RandomGem(tier)));
        if (rng.NextDouble() < 0.2 && map.Place != null)
        {
            // Now and then a chest holds a weapon or piece of armor from the region's shops.
            var pool = Shops.Stock(BuildingKind.Weapons, map.Place).Concat(Shops.Stock(BuildingKind.Armor, map.Place))
                .Concat(Shops.Stock(BuildingKind.Magic, map.Place).Where(s => s.Ware == Ware.Weapon)).ToList();
            var gear = GearItem.From(pool[rng.Next(pool.Count)]);
            if (BagFree > 0) { bag.Add(gear); found.Add($"a {gear.Name} (in your bag)"); }
            else found.Add($"a {gear.Name}, but your bag is full so you leave it");
        }
        Sfx.Play(Snd.ChestOpen, 1f, 0.04f);
        if (found.Count >= 3) Sfx.Play(Snd.Treasure, 0.6f, 0f); // a good haul
        Log($"You open the chest: {string.Join(", ", found)}.", GoldC);
    }

    void TriggerTrap()
    {
        map.Change(px, pz, Tile.TrapShown);
        int dmg = Math.Max(1, 3 + map.Tier * 2 + rng.Next(0, 4) - Defense / 2);
        Sfx.Play(Snd.Trap);
        Log($"Spikes burst from the floor! You take {dmg} damage.", Red);
        DamagePlayer(dmg, "a spike trap");
    }

    void SpotTraps()
    {
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if (map.Get(px + dx, pz + dz) == Tile.TrapHidden && rng.NextDouble() < 0.25)
                {
                    map.Change(px + dx, pz + dz, Tile.TrapShown);
                    Log("You spot a hidden spike trap.", Gray);
                }
    }

    void DrinkPotion()
    {
        if (potions == 0) { Log("You have no healing potions.", Gray); return; }
        if (hp == maxHp) { Log("You are already at full health.", Gray); return; }
        potions--;
        Heal(20 + level * 3, "the potion");
    }

    void DrinkElixir()
    {
        if (elixirs == 0) { Log("You have no elixirs. (G)", Gray); return; }
        if (hp == maxHp) { Log("You are already at full health.", Gray); return; }
        elixirs--;
        Heal(maxHp, "the elixir");
    }

    /// <summary>A spot just in front of you, at chest height: where your own numbers float up.</summary>
    Vector3 InFront => new Vector3(Me.X, 0.45f, Me.Y) + LookDir(yaw, 0f) * 0.6f;

    void Heal(int amount, string source)
    {
        int heal = Math.Min(maxHp - hp, amount);
        hp += heal;
        Sfx.Play(Snd.Potion);
        Log($"You drink {source} and recover {heal} health.", Green);
        AddFloat(InFront, $"+{heal}", Green);
    }

    // ------------------------------------------------------------------ combat

    int Damage(int atk, int def) => Math.Max(1, atk - def + rng.Next(-1, 3));

    /// <summary>The whoosh of each class's weapon: a warrior's sword, a cleric's mace, a dagger or staff otherwise.</summary>
    static Snd SwingSound(PartyClass c) => c switch
    {
        PartyClass.Warrior => Snd.SwordSwing, PartyClass.Cleric => Snd.MaceSwing, _ => Snd.LightSwing,
    };

    /// <summary>What each class's weapon sounds like when it lands.</summary>
    static Snd MeleeHitSound(PartyClass c) => c switch
    {
        PartyClass.Warrior => Snd.Cleave, PartyClass.Cleric => Snd.MaceHit, PartyClass.Mage => Snd.StaffHit, _ => Snd.KnifeHit,
    };

    void PlayerAttack(Enemy e)
    {
        double missChance = Math.Min(0.4, 0.08 + Math.Max(0, e.Level - level) * 0.03);
        if (rng.NextDouble() < missChance)
        {
            e.Awake = true;
            Log($"You miss the {e.Name}.", Gray);
            AddFloat(LabelPos(e), "miss", Gray);
            return;
        }
        if (e.Def.Key == "banditlord" && e.Phase >= 1 && rng.NextDouble() < 0.25)
        {
            // Once he's angry, the Bandit Lord turns some of your blows aside (BossBrain.cs).
            e.Awake = true;
            Log("The Bandit Lord parries your blow!", Orange);
            AddFloat(LabelPos(e), "parry", Orange);
            Sfx.Play(Snd.KnifeHit, 0.7f, 0.05f, 1.4f);
            return;
        }
        int dmg = Damage(Attack, e.Armor);
        bool crit = rng.NextDouble() < 0.1;
        if (crit) { dmg *= 2; Sfx.Play(Snd.Crit, 0.7f); }
        HurtEnemy(e, dmg, crit ? "A critical hit on" : "You hit", crit ? GoldC : White, true, MeleeHitSound(playerClass));
    }

    static Vector3 LabelPos(Enemy e) => new(e.To.X, Math.Min(0.95f, e.Def.Size * 0.85f), e.To.Y);

    void HurtEnemy(Enemy e, int dmg, string verb, Color color, bool log, Snd impact = Snd.Hit)
    {
        if (Submerged(e)) { if (log) Log("Old Gnasher is under the water, out of reach!", Gray); return; }   // GameGnasher.cs
        e.Awake = true;
        e.Hp -= dmg;
        e.Hurt = 0.3f;
        AddFloat(LabelPos(e), dmg.ToString(), color);
        Sfx.Play(impact, log ? 1f : 0.6f);
        BossHurt(e);   // a badly hurt boss snarls at you (GameVoice.cs)
        if (e.Hp <= 0) Kill(e);
        else if (log) Log($"{verb} the {e.Name} for {dmg}.", White);
    }

    void Kill(Enemy e)
    {
        bool saveWin = false;
        map.Enemies.Remove(e);
        if (e.Def.Key == "oldgnasher") (e.X, e.Z) = GnasherShore(e);   // his treasure washes up on the shore
        if (e.Def.Key == "firecrystal") CrystalBroken();   // GameForge.cs
        kills++;
        int g = e.Def.GoldMax > 0 ? rng.Next(e.Def.GoldMin, e.Def.GoldMax + 1) : 0;
        if (g > 0) map.Items.Add(new Item { Kind = ItemKind.Gold, X = e.X, Z = e.Z, Amount = g });
        if (!IsGuest) FoeGem(e);   // GameGoods.cs
        int gain = Bestiary.XpFor(e, level);
        Log($"The {e.Name} is slain! (+{gain} xp)", GoldC);
        // Big creatures die deeper, small ones higher; bosses get their full voice.
        Sfx.Play(DeathSound(e), e.Has(Trait.Boss) ? 1f : 0.85f, 0.08f, e.Has(Trait.Boss) ? 0.75f : 1.2f - e.Def.Size * 0.3f);

        if (e.Has(Trait.Boss))
        {
            flags.Add("slain:" + e.Def.Key);
            flashes.Add(new Flash { Pos = new Vector3(e.X, 0.5f, e.Z), Life = 0.8f });
            Sfx.Play(Snd.Boom);
            switch (e.Def.Key)
            {
                case "banditlord":
                    flags.Add("seal");
                    dialog = new Dialog
                    {
                        Title = "The Captain's Seal",
                        Lines = { "Among the Bandit Lord's plunder you find the Captain's Seal!", "The ferryman at the port will now carry you east, to the land of the ogres." },
                        Options = { ("Onward", null) },
                    };
                    break;
                case "hrimfang" or "cinderqueen" or "oldgnasher":
                    EmberKey(e);   // an Ember Key (GameCinder.cs)
                    break;
                case "morvanna":
                    WitchFalls();   // the end of the Shattered Isles (GameForge.cs)
                    saveWin = true;
                    break;
                case "ogreking":
                    FoundChart();   // the way to the Shattered Isles (GameIsles.cs)
                    state = GameState.Won;
                    Sfx.Play(Snd.Victory, 1f, 0f);
                    saveWin = true;
                    break;
                default:
                    Log($"With the {e.Name} dead, {map.Place?.Name ?? "this place"} falls quiet.", GoldC);
                    break;
            }
        }
        QuestKill(e);   // Quests.cs
        GainXp(gain);
        if (saveWin && !IsGuest) SaveGame();   // the win is kept even if you quit at the victory screen
    }

    /// <summary>The sound a creature makes as it dies.</summary>
    static Snd DeathSound(Enemy e) => e.Def.Key switch
    {
        "rat" or "wolf" or "direwolf" or "frostwolf" or "icewolf" or "hellhound" or "lavahound" or "boar" or "bat" or "panther"
            or "bear" or "polarbear" or "ape" or "yeti" => Snd.Yelp,
        "skeleton" => Snd.Rattle,
        "slime" or "leech" or "boglurker" => Snd.Splat,
        "spider" or "spiderqueen" or "scorpion" or "wasp" or "harpy" or "sandviper" or "python" or "seaserpent" or "oldgnasher" or "crab" => Snd.Screech,
        "golem" or "magmagolem" or "forgeguardian" or "firecrystal" => Snd.Crumble,
        "wraith" or "wraithlord" or "frostwraith" or "frostwisp" or "djinn" or "fireimp" or "ashimp" or "salamander" or "cinderqueen" or "morvanna" => Snd.Fade,
        _ => Snd.Groan, // goblins, bandits, orcs, ogres, trolls, the undead, giants, drakes...
    };

    void GainXp(int n)
    {
        xp += n;
        while (xp >= xpNext && state == GameState.Playing)
        {
            xp -= xpNext;
            xpNext = (int)(xpNext * 1.45f) + 5;
            level++;
            int hpGain = playerClass switch { PartyClass.Warrior => 11, PartyClass.Mage => 6, _ => 8 };
            maxHp += hpGain;
            hp = Math.Min(maxHp, hp + hpGain + 4);
            baseAtk += level % 3 == 0 ? 2 : 1;
            if (level % 2 == 0 || (playerClass == PartyClass.Warrior && level % 3 == 0)) baseDef += 1;
            foreach (var c in party) Party.LevelUp(c);
            Sfx.Play(Snd.LevelUp, 1f, 0f);
            Log($"You reach level {level}!{(party.Count > 0 ? " Your companions grow stronger too." : "")}", GoldC);
        }
    }

    void DamagePlayer(int dmg, string killer)
    {
        hp -= dmg;
        hurtFlash = 0.35f;
        Sfx.Play(Snd.Hurt);
        if (hp > 0) return;
        hp = 0;
        state = GameState.Dead;
        dialog = null;
        pendingTravel = null;
        Sfx.Play(Snd.Death, 1f, 0f);
        Log($"You were slain by {killer}.", Red);
    }

    static string KillerName(Enemy e) => e.Has(Trait.Boss) ? $"the {e.Name}" : $"a {e.Name}";

    void EnemyAttack(Enemy e)
    {
        if (rng.NextDouble() < 0.1) { Log($"The {e.Name} misses you.", Gray); return; }
        int dmg = Damage(e.Atk, Defense);
        Log($"The {e.Name} hits you for {dmg}.", Red);
        DamagePlayer(dmg, KillerName(e));
        LifeDrain(e, dmg);
        BossGloat(e);
    }

    void EnemyAttackCompanion(Enemy e, Companion c)
    {
        if (rng.NextDouble() < 0.12) return;
        int dmg = Damage(e.Atk, c.Defense);
        HurtCompanion(c, dmg);
        LifeDrain(e, dmg);
    }

    /// <summary>The Wraith Lord heals by half of what his touch takes from you.</summary>
    void LifeDrain(Enemy e, int dmg)
    {
        if (e.Def.Key != "wraithlord" || e.Hp <= 0 || e.Hp >= e.MaxHp) return;
        int gain = Math.Min(e.MaxHp - e.Hp, Math.Max(1, dmg / 2));
        e.Hp += gain;
        AddFloat(new Vector3(e.To.X, 1f, e.To.Y), $"+{gain}", Purple);
    }

    /// <summary>A party member takes a hit; at zero health they fall (a co-op friend gets back up later).</summary>
    void HurtCompanion(Companion c, int dmg)
    {
        if (c.Remote) { HurtGuest(c, dmg); return; }
        c.Hp -= dmg;
        c.Hurt = 0.3f;
        AddFloat(new Vector3(c.X, 0.8f, c.Z), dmg.ToString(), Red);
        if (c.Hp > 0) return;
        if (c.Remote) { GuestFalls(c); return; }
        party.Remove(c);
        Sfx.Play(Snd.Hurt, 1f, 0f);
        Log($"{c.Title} has fallen in battle!", Red);
    }

    // Foes moving, striking and throwing things, and companions fighting, are in Realtime.cs.

    // ------------------------------------------------------------------ the party in battle

    bool TryHeal(Companion cleric)
    {
        string who = "you";
        float worst = (float)hp / maxHp;
        Companion? patient = null;
        foreach (var c in party)
        {
            float r = (float)c.Hp / c.MaxHp;
            if (r < worst && Dist(c.X, c.Z, cleric.X, cleric.Z) <= 6) { worst = r; patient = c; who = c.Name; }
        }
        if (worst >= 0.55f) return false;
        int amount = 8 + cleric.Attack * 2;
        if (patient == null)
        {
            if (Dist(px, pz, cleric.X, cleric.Z) > 6) return false;
            amount = Math.Min(amount, maxHp - hp);
            hp += amount;
            AddFloat(InFront, $"+{amount}", Green);
        }
        else
        {
            amount = Math.Min(amount, patient.MaxHp - patient.Hp);
            patient.Hp += amount;
            AddFloat(new Vector3(patient.To.X, 0.8f, patient.To.Y), $"+{amount}", Green);
        }
        Sfx.Play(Snd.Potion, 0.5f);
        Log($"{cleric.Name} heals {who} for {amount}.", Green);
        return true;
    }

    // ------------------------------------------------------------------ the player's ranged attacks and magic

    // Every shot is aimed through the crosshair: a ray from the camera finds the point under it (CastAim in
    // GameAim.cs), and the shot flies from your chest towards that point. It really flies (Realtime.cs), so it
    // hits the first foe in its path, or a wall, and a foe that moves can dodge it.
    (Vector3 end, int x, int z, Enemy? hit, bool solid) Trace(Vector3? aim, float range)
    {
        var (eye, dir) = ShotRay(aim);
        return CastAim(eye, dir, range);
    }

    /// <summary>Launches one of your shots from <paramref name="from"/> (your chest by default) at <paramref name="aimPoint"/>.</summary>
    Projectile Launch(string sprite, float size, bool glow, Vector3 aimPoint, float speed, float range,
        Action<Enemy> onFoe, Action<Vector3>? onSurface = null, Vector3? from = null)
    {
        var p = Fire(sprite, size, glow, from ?? ShooterPos(), aimPoint, speed, hostile: false, range);
        p.OnFoe = onFoe;
        p.OnSurface = onSurface;
        return p;
    }

    int ArrowDamage(Enemy target) =>
        Damage(4 + level + Attack / 3 + (playerClass == PartyClass.Archer ? 6 + level + weaponBonus : 0), target.Armor);

    /// <summary>Looses an arrow at whatever is under the crosshair (Z, or left click as an archer). Hold to keep shooting.</summary>
    void ShootArrow(Vector3? aim = null)
    {
        if (IsGuest)
        {
            if (playerClass != PartyClass.Archer) { if (time > shotReady) { Log("Only archers carry a bow.", Gray); shotReady = time + 2f; } return; }
            if (time < shotReady) return;
            shotReady = time + BowCooldown;
            GuestShootCmd("shoot", aim);
            return;
        }
        if (time < shotReady) return;
        if (!hasBow) { Log("You don't have a bow. General stores sell them.", Gray); shotReady = time + 1f; return; }
        if (arrows <= 0) { Log("You're out of arrows.", Gray); shotReady = time + 1f; return; }
        shotReady = time + BowCooldown;
        arrows--;
        var (end, _, _, _, _) = Trace(aim, 30f);
        Sfx.Play(Snd.Bow);
        Launch("arrow", 0.3f, false, end, 16f, 14f, foe => HurtEnemy(foe, ArrowDamage(foe), "Your arrow hits", White, true, Snd.ArrowHit));
    }

    void CastFire()
    {
        if (fireScrolls <= 0) { Log("You have no fire scrolls. Magic shops sell them.", Gray); return; }
        fireScrolls--;
        var (end, _, _, _, _) = Trace(null, 30f);
        Sfx.Play(Snd.Fireball);
        Log("You read the scroll. Fire roars from your hands!", Orange);
        void Burst(Vector3 at, Enemy? struck)
        {
            Sfx.Play(Snd.Boom);
            flashes.Add(new Flash { Pos = at, Life = 0.5f });
            int dmg = 12 + level * 3;
            // The blast catches the foe it struck and anyone whose body is within about a tile of the burst.
            foreach (var v in map.Enemies.Where(e => e == struck || BlastReaches(e, at, 1.1f)).ToList())
                HurtEnemy(v, v == struck ? dmg : dmg / 2, "The fireball scorches", Orange, true, Snd.Sizzle);
        }
        Projectile? ball = null;
        ball = Launch("fireball", 0.4f, true, end, 9f, 12f, foe => Burst(ball!.Pos, foe), at => Burst(at, null));
    }

    void CastThunder()
    {
        if (thunderScrolls <= 0) { Log("You have no thunder scrolls. Magic shops sell them.", Gray); return; }
        thunderScrolls--;
        Sfx.Play(Snd.Thunder);
        hurtFlash = 0f;
        var victims = map.Enemies.Where(e => Dist(e.X, e.Z, px, pz) <= 7 && map.LineOfSight(px, pz, e.X, e.Z)).ToList();
        if (victims.Count == 0) Log("Thunder rolls overhead, but strikes nothing.", Gray);
        else Log($"Lightning lances down on {victims.Count} foe{(victims.Count > 1 ? "s" : "")}!", Purple);
        foreach (var v in victims)
        {
            flashes.Add(new Flash { Pos = new Vector3(v.X, 0.6f, v.Z), Life = 0.45f });
            HurtEnemy(v, 10 + level * 3, "Lightning strikes", Purple, false);
        }
    }

    /// <summary>How much further you see underground: +2 with a lantern, +1 for an archer's sharp eyes.</summary>
    int SightBonus => (hasLantern ? 2 : 0) + (playerClass == PartyClass.Archer ? 1 : 0);

    // A cleric's mace strengthens healing; a mage's staff strengthens fire.
    int HealAmount => 12 + level * 3 + (playerClass == PartyClass.Cleric ? weaponBonus * 2 : 0);
    /// <summary>Seconds between Firebolts (the player's and a co-op friend's).</summary>
    const float FireboltCooldown = 1f;

    int FireboltDamage => 8 + level * 3 + (playerClass == PartyClass.Mage ? weaponBonus * 2 : 0);

    string AbilityName => playerClass switch { PartyClass.Cleric => "Heal", PartyClass.Mage => "Firebolt", _ => "" };

    /// <summary>Uses your class ability. A mage's Firebolt goes through the crosshair, or along <paramref name="aim"/>.</summary>
    void UseAbility(Vector3? aim = null)
    {
        if (IsGuest)
        {
            if (playerClass == PartyClass.Warrior) { Log("Warriors have no spells. Left click to swing at a foe.", Gray); return; }
            GuestShootCmd("ability", aim);
            return;
        }
        switch (playerClass)
        {
            case PartyClass.Warrior:
                Log("Warriors have no spells. Left click to swing at a foe.", Gray);
                return;
            case PartyClass.Archer:
                ShootArrow(aim);
                return;
        }
        if (playerClass == PartyClass.Mage && time < boltReadyAt) return;   // a moment between Firebolts
        if (abilityCooldown > 0) { Log($"{AbilityName} will be ready in {abilityCooldown} second{(abilityCooldown > 1 ? "s" : "")}.", Gray); return; }

        if (playerClass == PartyClass.Cleric)
        {
            int amount = HealAmount;
            var hurt = party.Where(c => c.Hp < c.MaxHp && Dist(c.X, c.Z, px, pz) <= 6).ToList();
            if (hp == maxHp && hurt.Count == 0) { Log("No one needs healing.", Gray); return; }
            int self = Math.Min(amount, maxHp - hp);
            hp += self;
            if (self > 0) AddFloat(InFront, $"+{self}", Green);
            foreach (var c in hurt)
            {
                int h = Math.Min(amount, c.MaxHp - c.Hp);
                c.Hp += h;
                AddFloat(new Vector3(c.To.X, 0.8f, c.To.Y), $"+{h}", Green);
            }
            abilityCooldown = 6;
            Sfx.Play(Snd.Secret);
            Log(hurt.Count > 0 ? $"Healing light washes over you and {hurt.Count} companion{(hurt.Count > 1 ? "s" : "")}." : $"Healing light restores {self} health.", Green);
            return;
        }

        // Mage: Firebolt, a bolt that ignores armor. It flies at the crosshair and burns the first foe it meets.
        var (end, _, _, _, _) = Trace(aim, 30f);
        boltReadyAt = time + FireboltCooldown;
        Sfx.Play(Snd.Fireball);
        Projectile? bolt = null;
        bolt = Launch("fireball", 0.35f, true, end, 12f, 12f,
            foe => { flashes.Add(new Flash { Pos = bolt!.Pos, Life = 0.35f }); HurtEnemy(foe, FireboltDamage + rng.Next(0, 3), "Your firebolt burns", Orange, true, Snd.Sizzle); },
            at => flashes.Add(new Flash { Pos = at, Life = 0.3f }));
    }

    void ReadRecall()
    {
        if (!hasRecall) { Log("You have no Scroll of Return. Any innkeeper will give you one when you rest.", Gray); return; }
        if (recallCooldown > 0) { Log($"The Scroll of Return is still gathering its power. Ready in {RecallWait}.", Gray); return; }
        recallCooldown = RecallCooldownSecs;   // the scroll stays in the bag
        Sfx.Play(Snd.Secret);
        Log("The scroll whisks you away in a swirl of light...", Purple);
        var m = GetMap(recallKey);
        EnterMap(m, recallX, recallZ, 0);
    }

    // ------------------------------------------------------------------ talking

    void Interact(Npc npc)
    {
        StartTalk(npc);   // they speak out loud (GameVoice.cs)
        switch (npc.Role)
        {
            case NpcRole.Innkeeper: if (!DeliverLetter(npc)) InnDialog(); break;   // a letter for a port innkeeper (Quests.cs)
            case NpcRole.Shopkeeper or NpcRole.Priest: ShopDialog(npc, fresh: true); break;
            case NpcRole.Recruit: RecruitDialog(npc); break;
            case NpcRole.Ferryman: FerryDialog(npc); break;
            case NpcRole.Captain: CaptainDialog(npc); break;   // the Shattered Isles (GameIsles.cs)
            case NpcRole.Boatman: BoatDialog(npc); break;
            default:
                if (QuestDialog(npc)) break;   // someone with a task for you (Quests.cs)
                string line = VillagerLine(npc);
                dialog = new Dialog { Title = npc.Name, Lines = { $"\"{line}\"" }, Options = { ("Goodbye", null) } };
                break;
        }
    }

    void InnDialog()
    {
        var town = map.Place!;
        int price = (town.Continent == 0 ? 10 : 30) + party.Count * (town.Continent == 0 ? 5 : 12);
        dialog = new Dialog
        {
            Title = map.Name,
            Lines =
            {
                "Innkeeper: \"A warm bed and a hot meal, friend. Rest here and your deeds will be remembered.\"",
                "Resting restores you and your companions and saves your progress.",
                hasRecall ? "Your Scroll of Return will bring you back here." : "The innkeeper will also hand you a Scroll of Return, bound to this inn.",
                $"You have {gold} gold.",
            },
            Options = { ($"Rest the night ({price} gold)", () => Rest(price)), ("Buy food for the road", ProvisionsMenu), ("Leave", null) },
        };
    }

    void Rest(int price)
    {
        if (gold < price) { Log("You can't afford a room.", Red); return; }
        gold -= price;
        hp = maxHp;
        EnsureGuestInParty(fullHealth: true); // a fallen co-op friend is back too
        foreach (var c in party) c.Hp = c.MaxHp;
        recallKey = map.Key; recallX = map.StartX; recallZ = map.StartZ;
        // Lost or dropped your Scroll of Return? The innkeeper writes you a new one. Its cooldown carries on regardless.
        string scrollNote = "";
        if (!hasRecall)
        {
            if (BagFree > 0) { hasRecall = true; scrollNote = " The innkeeper hands you a Scroll of Return."; }
            else scrollNote = " The innkeeper has a Scroll of Return for you, but your bag is full.";
        }
        SaveGame();
        fade = 1.3f;
        Sfx.Play(Snd.LevelUp, 0.8f, 0f);
        Log("You sleep soundly and wake refreshed. Progress saved." + scrollNote, Green);
    }

    static string Greeting(BuildingKind k) => k switch
    {
        BuildingKind.Weapons => "Steel for every hand. Have a look.",
        BuildingKind.Armor => "Nothing stops a claw like good plate.",
        BuildingKind.Magic => "Scrolls, trinkets and wonders. Mind the bookshelves.",
        BuildingKind.General => "Potions, arrows, supplies. Everything a traveller needs.",
        BuildingKind.Temple => "Peace be with you, traveller. How may the temple help?",
        _ => "Welcome.",
    };

    /// <summary>fresh: you've just walked up to the counter, so the keeper greets you (ShopTalk.cs).</summary>
    void ShopDialog(Npc npc, bool fresh = false)
    {
        var stock = Shops.Stock(npc.Shop, npc.Town!);
        if (fresh || shopTalkFor != ShopKey(npc))
        {
            shopTalkFor = ShopKey(npc);
            var said = ShopChatter(npc, stock);
            shopTalk = new List<string> { $"{npc.Name}: \"{said[0]}\"" };
            shopTalk.AddRange(said.Skip(1).Select(l => $"\"{l}\""));
        }
        var d = new Dialog { Title = $"{map.Name}  -  {Shops.Title(npc.Shop)}" };
        d.Lines.AddRange(shopTalk.TakeLast(5));
        int off = DiscountPct(npc);
        string money = $"You have {gold} gold.   Bag: {BagUsed}/{BagSize}";
        if (off > 0) money += $"   Your price: {off}% off";
        d.Lines.Add(money);
        foreach (var item in stock)
        {
            int price = PriceFor(item, npc);
            d.Options.Add(($"{item.Name}  -  {price}g   {item.Desc}{item.ForWhom}", () =>
            {
                if (item.Ware is Ware.Weapon or Ware.Armor or Ware.Shield) BuyGear(item, npc, price);
                else { if (Buy(item with { Price = price })) NoteSpent(npc, price); ShopDialog(npc); }
            }));
        }
        if (npc.Shop != BuildingKind.Temple && !haggled.ContainsKey(ShopKey(npc))) d.Options.Add(("Haggle for a better price", () => Haggle(npc)));
        if (npc.Shop != BuildingKind.Temple) d.Options.Add(("Sell to the merchant", () => SellMenu(npc, 0)));
        if (d.Options.Count < 10) d.Options.Add(("Leave", null));   // ten fit on screen; Esc always closes
        dialog = d;
    }

    /// <summary>Bought gear goes into the bag; then you may equip it straight away on whoever can use it.</summary>
    void BuyGear(ShopItem s, Npc shop, int price)
    {
        if (gold < price) { Log($"You can't afford the {s.Name}.", Red); ShopDialog(shop); return; }
        if (BagFree <= 0) { Log($"Your bag is full ({BagSize} slots). Sell or drop something, or buy a bigger bag at a general store.", Red); ShopDialog(shop); return; }
        gold -= price;
        NoteSpent(shop, price);
        var item = GearItem.From(s);
        bag.Add(item);
        Sfx.Play(Snd.Coin);
        Log($"You buy the {item.Name}. It's in your bag.", GoldC);
        EquipMenu(item, () => ShopDialog(shop), "Keep it in the bag");
    }

    /// <summary>Lists everyone whose class can use the item, with what they wear now.</summary>
    void EquipMenu(GearItem item, Action back, string backLabel = "Back")
    {
        var d = new Dialog { Title = item.Name, Lines = { $"{item.Label}.   A merchant would pay {item.SellPrice} gold for it." } };
        if (item.UsableBy(playerClass))
            d.Options.Add(($"Equip on you (now: {myGear.Get(item.Slot)?.Short ?? "nothing"})", () => { Equip(item, null); back(); }));
        foreach (var c in party.Where(c => item.UsableBy(c.Class)))
            d.Options.Add(($"Equip on {c.Name} the {c.Class} (now: {c.Kit.Get(item.Slot)?.Short ?? "nothing"})", () => { Equip(item, c); back(); }));
        if (d.Options.Count == 0) d.Lines.Add("No one in your party can use this. You could sell it to a merchant.");
        d.Options.Add((backLabel, back));
        dialog = d;
    }

    /// <summary>Moves gear from the bag into someone's slot; whatever they wore before goes into the bag.</summary>
    void Equip(GearItem item, Companion? who)
    {
        if (!item.UsableBy(who?.Class ?? playerClass)) return;
        var kit = who?.Kit ?? myGear;
        bag.Remove(item);
        var old = kit.Set(item.Slot, item);
        if (old != null) bag.Add(old);
        Sfx.Play(Snd.Pickup);
        string stat = item.Slot == Ware.Weapon ? $"attack {(who == null ? Attack : who.Attack)}" : $"defense {(who == null ? Defense : who.Defense)}";
        Log($"{(who == null ? "You equip" : $"{who.Name} equips")} the {item.Name} ({stat}).{(old != null ? $" The {old.Name} goes in the bag." : "")}", GoldC);
    }

    void ItemMenu(GearItem item, int page)
    {
        EquipMenu(item, InventoryMenu);
        dialog!.Options.Insert(dialog.Options.Count - 1, ("Drop it", () =>
        {
            bag.Remove(item);
            Log($"You leave the {item.Name} behind.", Gray);
            InventoryMenu();
        }));
    }

    void RecallMenu(int page)
    {
        var d = new Dialog
        {
            Title = "Scroll of Return",
            Lines =
            {
                $"Takes you and your party back to the inn where you last rested, in {GetMap(recallKey).Name}. (R)",
                recallCooldown > 0 ? $"Its power returns in {RecallWait}." : "It is ready to read.",
                $"Once read, it needs {RecallCooldownSecs / 60} minutes to recover. It takes up one slot in your bag.",
                "If you drop it, any innkeeper will give you another when you rest.",
            },
        };
        if (recallCooldown == 0) d.Options.Add(("Read it", () => { dialog = null; ReadRecall(); }));
        d.Options.Add(("Drop it", () =>
        {
            hasRecall = false;
            Log("You leave the Scroll of Return behind.", Gray);
            InventoryMenu();
        }));
        d.Options.Add(("Back", InventoryMenu));
        dialog = d;
    }

    static string BagName(int slots) => slots switch { >= 32 => "Merchant's Trunk", >= 16 => "Bottomless Sack", >= 12 => "Large Satchel", _ => "Traveler's Pack" };

    void TakeOffMenu()
    {
        var d = new Dialog { Title = "Take off gear", Lines = { "Gear you take off goes into your bag." } };
        void AddSlots(string who, Gear kit)
        {
            foreach (var slot in new[] { Ware.Weapon, Ware.Armor, Ware.Shield })
            {
                var it = kit.Get(slot);
                if (it == null) continue;
                d.Options.Add(($"{who}: {it.Short} ({Gear.SlotName(slot)})", () =>
                {
                    if (BagFree <= 0) { Log("Your bag is full.", Red); TakeOffMenu(); return; }
                    kit.Set(slot, null);
                    bag.Add(it);
                    Log($"The {it.Name} goes into your bag.", Gray);
                    TakeOffMenu();
                }));
            }
        }
        AddSlots("You", myGear);
        foreach (var c in party) AddSlots(c.Name, c.Kit);
        if (d.Options.Count > 9) d.Options.RemoveRange(9, d.Options.Count - 9);
        d.Options.Add(("Back", () => InventoryMenu()));
        dialog = d;
    }

    // ------------------------------------------------------------------ selling to merchants

    /// <summary>Every merchant buys anything you carry, for half its value.</summary>
    List<(string Label, int Price, Action Take)> Sellables()
    {
        var list = new List<(string, int, Action)>();
        foreach (var g in bag) list.Add((g.Label, g.SellPrice, () => bag.Remove(g)));
        if (potions > 0) list.Add(($"Healing potion  (you have {potions})", 10, () => potions--));
        if (arrows >= 10) list.Add(($"10 arrows  (you have {arrows})", 12, () => arrows -= 10));
        if (fireScrolls > 0) list.Add(($"Fire scroll  (you have {fireScrolls})", 35, () => fireScrolls--));
        if (thunderScrolls > 0) list.Add(($"Thunder scroll  (you have {thunderScrolls})", 60, () => thunderScrolls--));
        if (frostScrolls > 0) list.Add(($"Frost scroll  (you have {frostScrolls})", 75, () => frostScrolls--));
        if (elixirs > 0) list.Add(($"Elixir  (you have {elixirs})", 55, () => elixirs--));
        // Gems fetch their full worth; food half what the inn charges.
        foreach (var g in Gems.Concat(Foods).Where(g => Count(g) > 0))
            list.Add(($"{GoodName(g)}  (you have {Count(g)})", IsFood(g) ? Math.Max(1, GoodValue(g) / 2) : GoodValue(g), () => LoseGood(g, 1)));
        return list;
    }

    void SellMenu(Npc npc, int page)
    {
        const int per = 7;
        var goods = Sellables();
        int pages = Math.Max(1, (goods.Count + per - 1) / per);
        page = Math.Clamp(page, 0, pages - 1);
        var d = new Dialog
        {
            Title = $"Sell to the {Shops.Title(npc.Shop)}",
            Lines =
            {
                Loyalty(npc) > 0
                    ? $"{npc.Name}: \"For a good customer like you, I'll pay a little over the usual.\""
                    : $"{npc.Name}: \"I'll take anything off your hands, for half what it's worth.\"",
                $"You have {gold} gold.",
            },
        };
        if (goods.Count == 0) d.Lines.Add("You have nothing to sell. Equipped gear must be taken off first (B, then Take off gear).");
        foreach (var (label, basePrice, take) in goods.Skip(page * per).Take(per))
        {
            int price = SellPriceAt(basePrice, npc);
            d.Options.Add(($"{label}  -  {price}g", () =>
            {
                take();
                gold += price;
                Sfx.Play(Snd.Coin);
                Log($"Sold for {price} gold.", GoldC);
                SellMenu(npc, page);
            }));
        }
        if (page + 1 < pages) d.Options.Add(("Next page", () => SellMenu(npc, page + 1)));
        if (page > 0) d.Options.Add(("Previous page", () => SellMenu(npc, page - 1)));
        d.Options.Add(("Back to buying", () => ShopDialog(npc)));
        dialog = d;
    }

    const string BagFullForStack = "Your bag is full and that stack can't grow (20 per slot). Sell or drop something, or buy a bigger bag.";

    /// <summary>True if it was bought (the money changed hands).</summary>
    bool Buy(ShopItem item)
    {
        if (gold < item.Price) { Log($"You can't afford the {item.Name}.", Red); return false; }
        string? refuse = null;
        switch (item.Ware)
        {
            case Ware.Potion:
                if (!Fits(potions, item.Power)) refuse = BagFullForStack;
                else potions += item.Power;
                break;
            case Ware.Arrows:
                if (arrows + item.Power > QuiverSize) refuse = $"Your quiver can't take {item.Power} more. It holds {QuiverSize} arrows and you have {arrows}.";
                else arrows += item.Power;
                break;
            case Ware.Bow:
                if (hasBow) refuse = "You already have a bow.";
                else { hasBow = true; AddArrows(5); }
                break;
            case Ware.Lantern:
                if (hasLantern) refuse = "You already have a lantern.";
                else hasLantern = true;
                break;
            case Ware.FireScroll:
                if (!Fits(fireScrolls)) refuse = BagFullForStack;
                else fireScrolls++;
                break;
            case Ware.ThunderScroll:
                if (!Fits(thunderScrolls)) refuse = BagFullForStack;
                else thunderScrolls++;
                break;
            case Ware.Bag:
                if (extraBags.Count < MaxExtraBags) extraBags.Add(item.Power);
                else if (extraBags.Min() < item.Power)
                {
                    // Every strap is taken: the new bag replaces your smallest one, contents and all.
                    int small = extraBags.Min();
                    if (BagFree + item.Power - small < 0) { refuse = "Your gear wouldn't fit. Make room first."; break; }
                    extraBags.Remove(small);
                    extraBags.Add(item.Power);
                    Log($"You swap your {BagName(small)} for the bigger bag.", Gray);
                }
                else refuse = $"Your pack already carries {MaxExtraBags} bags, none smaller than this one.";
                break;
            case Ware.Elixir:
                if (!Fits(elixirs)) refuse = BagFullForStack;
                else elixirs++;
                break;
            case Ware.VigorRing:
                if (!flags.Add("vigor")) refuse = "You already wear a Ring of Vigor.";
                else { maxHp += item.Power; hp += item.Power; }
                break;
            case Ware.WardAmulet:
                if (!flags.Add("ward")) refuse = "You already wear an Amulet of Warding.";
                else wardBonus += item.Power;
                break;
            case Ware.FrostScroll:
                if (!Fits(frostScrolls)) refuse = BagFullForStack;
                else frostScrolls++;
                break;
            case Ware.FireCloak:
                if (!flags.Add("cloak")) refuse = "You already wear a Fireproof Cloak.";
                break;
            case Ware.IslesRing:
                if (!flags.Add("islesring")) refuse = "You already wear a Ring of the Isles.";
                else { maxHp += item.Power; hp += item.Power; }
                break;
            case Ware.Healing:
                if (hp == maxHp && party.All(c => c.Hp == c.MaxHp)) refuse = "You and your companions are already in good health.";
                else { hp = maxHp; foreach (var c in party) c.Hp = c.MaxHp; }
                break;
            case Ware.Blessing:
                blessTurns = 150;
                blessBonus = item.Power;
                break;
        }
        if (refuse != null) { Log(refuse, Gray); return false; }
        gold -= item.Price;
        Sfx.Play(item.Ware is Ware.Healing or Ware.Blessing ? Snd.Secret : Snd.Coin);
        Log(item.Ware switch
        {
            Ware.Healing => "The priest's prayer washes over your party. You are fully healed.",
            Ware.Blessing => "You feel the blessing of valor. (+3 attack for 150 steps)",
            Ware.Bag => $"You buy the {item.Name} and strap it to your pack. Your bag now holds {BagSize}.",
            _ => $"You buy the {item.Name}.",
        }, GoldC);
        return true;
    }

    static string Pitch(PartyClass c) => c switch
    {
        PartyClass.Warrior => "Need a shield wall? I'll stand between you and whatever comes.",
        PartyClass.Archer => "I can put an arrow in a goblin's eye at forty paces.",
        PartyClass.Cleric => "The gods mend what monsters break. Take me with you.",
        _ => "Fire answers when I call. For the right price, it answers for you.",
    };

    void RecruitDialog(Npc npc)
    {
        var c = npc.Hire!;
        dialog = new Dialog
        {
            Title = npc.Name,
            Lines =
            {
                $"\"{Pitch(c.Class)}\"",
                $"{c.Role}  Health {c.MaxHp}, attack {c.Atk}, defense {c.Def}. Grows with you.",
                $"Your party: {party.Count}/{Party.MaxSize}.   You have {gold} gold.",
            },
            Options = { ($"Hire {c.Name} ({npc.HirePrice} gold)", () => Hire(npc)), ("Not now", null) },
        };
    }

    void Hire(Npc npc)
    {
        int fallenFriend = guestMate != null && !party.Contains(guestMate) ? 1 : 0; // keeps a place for a fallen co-op friend
        if (party.Count + fallenFriend >= Party.MaxSize) { Log("Your party is full. Press P to manage it.", Gray); return; }
        if (gold < npc.HirePrice) { Log($"You can't afford to hire {npc.Hire!.Name}.", Red); return; }
        gold -= npc.HirePrice;
        var c = npc.Hire!;
        for (int i = 1; i < level; i++) Party.LevelUp(c);
        c.Hp = c.MaxHp;
        c.X = npc.X; c.Z = npc.Z;
        c.From = c.To = new Vector2(c.X, c.Z);
        party.Add(c);
        flags.Add("hired:" + npc.Name);
        map.Npcs.Remove(npc);
        Sfx.Play(Snd.LevelUp, 0.8f, 0f);
        Log($"{c.Title} joins your party!", Green);
    }

    void FerryDialog(Npc npc)
    {
        var port = npc.Port!;
        var dest = world.Places.First(p => p.IsPort && p.Continent == (port.Continent == 0 ? 1 : 0));
        int price = 40 + party.Count * 15;
        if (port.Continent == 0 && !flags.Contains("seal"))
        {
            dialog = new Dialog
            {
                Title = "Ferryman",
                Lines =
                {
                    "\"East? Not without the Captain's Seal, friend. No captain sails without it.\"",
                    "\"The Bandit Lord of the Old Keep stole it. Get it back and I'll take you across.\"",
                },
                Options = { ("Leave", null) },
            };
            return;
        }
        dialog = new Dialog
        {
            Title = "Ferryman",
            Lines = { $"\"Bound for {dest.Name}? It's a rough crossing, but she's a good ship.\"", $"You have {gold} gold." },
            Options = { ($"Sail to {dest.Name} ({price} gold)", () => Sail(dest, price)), ("Leave", null) },
        };
        // No room for Captain Brannoc beside this dock (a few worlds): the ferryman books you on his ship instead.
        if (port.Continent == 1 && flags.Contains("chart") && !world.Npcs.Any(n => n.Role == NpcRole.Captain && n.Port == port))
        {
            dialog.Lines.Insert(1, "\"Got a chart for the Isles, have you? Captain Brannoc's Gull is moored right behind me. I'll row you out to her.\"");
            dialog.Options.Insert(1, ($"Sail to the Shattered Isles ({ShipFare} gold)", () => Sail(IslesPort, ShipFare)));
        }
    }

    void Sail(Place dest, int price)
    {
        if (gold < price) { Log("You can't afford the passage.", Red); return; }
        gold -= price;
        int toDock = dest.DockX > dest.LandX ? 1 : dest.DockX < dest.LandX ? 3 : dest.DockZ > dest.LandZ ? 2 : 0;
        EnterMap(GetMap("world"), dest.LandX, dest.LandZ, toDock);
        fade = 2f;
        Sfx.Play(Snd.Door);
        if (dest.Continent == 2 && flags.Add("isles"))
            Log($"After a week at sea, threading the reefs by the chart, the Gull drops anchor at {dest.Name}, on the island of {WorldGen.IsleName(WorldGen.Saltspray)}. Welcome to the Shattered Isles.", GoldC);
        else
            Log($"After days at sea, you step ashore near {dest.Name}.", Blue);
    }

    // ------------------------------------------------------------------ menus

    void PartyMenu()
    {
        var d = new Dialog { Title = $"Your party ({party.Count}/{Party.MaxSize})" };
        if (party.Count == 0) d.Lines.Add("You travel alone. Adventurers wait for hire in the inns.");
        foreach (var c in party)
        {
            d.Lines.Add($"{c.Title}:  health {c.Hp}/{c.MaxHp}   attack {c.Attack}   defense {c.Defense}");
            d.Lines.Add($"      {c.Kit.Describe()}");
        }
        if (!IsGuest)
            foreach (var c in party.Where(c => !c.Remote)) d.Options.Add(($"Dismiss {c.Name}", () => ConfirmDismiss(c)));
        d.Options.Add(("Close", null));
        dialog = d;
    }

    void ConfirmDismiss(Companion c)
    {
        dialog = new Dialog
        {
            Title = "Dismiss",
            Lines = { $"Send {c.Title} away? They will not return." },
            Options =
            {
                ($"Yes, farewell {c.Name}", () =>
                {
                    party.Remove(c);
                    // They hand back the gear you bought them, as far as the bag allows.
                    int returned = 0;
                    foreach (var slot in new[] { Ware.Weapon, Ware.Armor, Ware.Shield })
                    {
                        var it = c.Kit.Get(slot);
                        if (it == null || BagFree <= 0) continue;
                        c.Kit.Set(slot, null);
                        bag.Add(it);
                        returned++;
                    }
                    Log($"{c.Title} leaves your party{(returned > 0 ? " and hands back their gear" : "")}.", Gray);
                }),
                ("No", PartyMenu),
            },
        };
    }

    void CharacterSheet()
    {
        dialog = new Dialog
        {
            Title = "Your adventurer",
            Lines =
            {
                $"Level {level} {playerClass}   ({xp}/{xpNext} xp)    Health {hp}/{maxHp}    Gold {gold}    Foes slain {kills}",
                playerClass switch
                {
                    PartyClass.Warrior => "Warrior: extra health and defense with every level.",
                    PartyClass.Archer => "Archer: arrows hit harder, and you see further in the dark.",
                    PartyClass.Cleric => $"Cleric: Heal (T or right click) restores {HealAmount} health to you and nearby companions. {(abilityCooldown > 0 ? $"Ready in {abilityCooldown} s." : "Ready.")}",
                    _ => $"Mage: Firebolt (T or right click) deals {FireboltDamage} damage, ignoring armor. It can be cast once a second.",
                },
                $"Attack {Attack}:  {myGear.Weapon?.Short ?? "bare hands"}{(blessTurns > 0 ? $", blessed for {blessTurns} more seconds" : "")}",
                $"Defense {Defense}:  {myGear.Armor?.Short ?? "no armor"}, {myGear.Shield?.Short ?? "no shield"}{(wardBonus > 0 ? ", Amulet of Warding" : "")}   (B: bag)",
                $"Potions {potions} (F)   Elixirs {elixirs} (G)   Fire {fireScrolls} (X)   Thunder {thunderScrolls} (C)   {(frostScrolls > 0 ? $"Frost {frostScrolls} (Q)   " : "")}Return (R): {(!hasRecall ? "none" : recallCooldown > 0 ? RecallWait : "ready")}",
                $"{(hasBow ? $"Hunting bow, {arrows} arrows (Z)" : "No bow")}    {(hasLantern ? "Lantern" : "No lantern")}    {(flags.Contains("vigor") ? "Ring of Vigor" : "")}{(flags.Contains("islesring") ? "  Ring of the Isles" : "")}{(flags.Contains("cloak") ? "  Fireproof Cloak" : "")}",
                $"Food (H): {string.Join(", ", Foods.Where(f => Count(f) > 0).Select(f => GoodPlural(f, Count(f))).DefaultIfEmpty("none"))}"
                    + $"    Gems: {string.Join(", ", Gems.Where(g => Count(g) > 0).Select(g => GoodPlural(g, Count(g))).DefaultIfEmpty("none"))}",
                QuestLine(),
            },
            Options = { ("Close", null) },
        };
        dialog.Lines.AddRange(QuestSheetLines());   // side quests you've taken (Quests.cs)
    }

    /// <summary>Turns the master volume up or down by <paramref name="by"/> percent and remembers it.</summary>
    void ChangeVolume(int by)
    {
        Sfx.SetVolume(Sfx.Volume + by);
        settings.Volume = Sfx.Volume;
        Storage.SaveSettings(settings);
        Sfx.Play(Snd.Pickup, 0.8f, 0f);   // a sample of the new level
    }

    void PauseMenu()
    {
        dialog = new Dialog
        {
            Title = "Paused",
            Lines =
            {
                "Progress is only saved when you rest at an inn.",
                "WASD: move (A/D step sideways)   Mouse: look   Left click: attack (hold to keep going)   E: talk, open, use   Space: jump   H: eat",
                "Hold both mouse buttons to walk forward, steering with the mouse. Tab frees the pointer. Wheel: camera distance.",
                pad >= 0 ? PadHelp : "Plug in a game controller to play with one (Xbox or PlayStation style).",
                $"Display: {DisplayModeName}. F11 or Alt+Enter switches between full screen and a window.",
            },
            Options =
            {
                ("Resume", null),
                (fullscreen ? "Switch to windowed" : "Switch to full screen", ToggleFullscreen),
                ($"Volume: {Sfx.Volume}% (choose to turn down; - and = keys also work)", () => { ChangeVolume(Sfx.Volume <= 0 ? 100 : -10); PauseMenu(); }),
                ("Controller buttons...", OpenPadPage),
                (IsHost ? "Stop hosting co-op" : "Host co-op: let a friend join your party", () => { if (IsHost) StopHosting(); else StartHosting(); }),
                ("Quit to title (lose progress since your last rest)", EnterTitle),
                ("Quit game", () => quit = true),
            },
        };
    }

    void Log(string text, Color color)
    {
        text = text.Replace("The Old Gnasher", "Old Gnasher").Replace("the Old Gnasher", "Old Gnasher");   // a name, not a kind of beast
        messages.Add(new Message { Text = text, Color = color });
        if (echoLog) Console.WriteLine(text);   // testing aids (Lineup.cs)
        if (IsHost && guestMate != null) pendingLines.Add(new NetLine { Text = text, Color = Pack(color) });
        if (messages.Count > 6) messages.RemoveAt(0);
    }

    void AddFloat(Vector3 pos, string text, Color color) =>
        floats.Add(new FloatText { Pos = pos, Text = text, Color = color });
}
