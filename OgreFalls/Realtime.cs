using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Real-time play: free movement with collision against the map's squares, a third-person camera,
/// foes that chase and strike on their own timers, companions that keep up and fight, and shots that
/// fly through the world and hit whatever they meet.
/// Positions are floats: for every creature, To is where it is now and From where it was a frame ago
/// (so the drawing code's Lerp(From, To, 1) is simply the live position). X/Z stay the rounded square.
/// The old turn counter still ticks once a second for slow things: cooldowns, blessings, heat and cold.
/// </summary>
partial class Game
{
    const float WalkSpeed = 3.3f, TurnSpeed = 150f, BodyRadius = 0.27f;
    const float MeleeCooldown = 0.6f, BowCooldown = 0.5f;
    const float TickSeconds = 1f;

    float camDist = 2.3f;
    float attackReady, shotReady, turnClock, flowClock, wakeClock, stepSound;
    float swingTime = -10f, npcAnim = 1f, waterMsgAt;
    int[,]? flow;
    GameMap? flowMap;
    int tileX = int.MinValue, tileZ = int.MinValue;
    bool autoRun, cursorFree;

    Vector2 Me => posTo;
    Vector2 Flat2 { get { var f = LookDir(yaw, 0f); return new Vector2(f.X, f.Z); } }
    static (int x, int z) TileOf(Vector2 p) => ((int)MathF.Round(p.X), (int)MathF.Round(p.Y));
    static Vector2 YawVec(float yawDeg) { var f = LookDir(yawDeg, 0f); return new Vector2(f.X, f.Z); }

    /// <summary>Called by EnterMap: everyone stands still on their square, and the square you start on doesn't trigger.</summary>
    void ResetRealtime()
    {
        tileX = px; tileZ = pz;
        flow = null; flowMap = null;
        npcAnim = enemyAnim = 1;
        foreach (var e in map.Enemies) { e.Live = true; e.AtkCd = 1f; e.RangedCd = 2f; e.NetGoal = e.To; }
    }

    // ================================================================== collision

    /// <summary>True if a round body of radius r at p overlaps a square nobody can walk on.</summary>
    bool HitsWall(Vector2 p, float r)
    {
        int x0 = (int)MathF.Floor(p.X - r + 0.5f), x1 = (int)MathF.Floor(p.X + r + 0.5f);
        int z0 = (int)MathF.Floor(p.Y - r + 0.5f), z1 = (int)MathF.Floor(p.Y + r + 0.5f);
        for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
            {
                if (map.Walkable(x, z)) continue;
                float cx = Math.Clamp(p.X, x - 0.5f, x + 0.5f), cz = Math.Clamp(p.Y, z - 0.5f, z + 0.5f);
                if ((p.X - cx) * (p.X - cx) + (p.Y - cz) * (p.Y - cz) < r * r) return true;
            }
        return false;
    }

    /// <summary>True if stepping from a to b pushes into a foe or a townsperson (moving away is always allowed).</summary>
    bool BodyBlocks(Vector2 a, Vector2 b, float r)
    {
        foreach (var e in map.Enemies)
        {
            float rr = r + EnemyRadius(e) * 0.8f;
            float db = Vector2.DistanceSquared(b, e.To);
            if (db < rr * rr && db < Vector2.DistanceSquared(a, e.To)) return true;
        }
        foreach (var n in map.Npcs)
        {
            var np = Vector2.Lerp(n.From, n.To, Ease(npcAnim));
            float rr = r + 0.22f;
            float db = Vector2.DistanceSquared(b, np);
            if (db < rr * rr && db < Vector2.DistanceSquared(a, np)) return true;
        }
        return false;
    }

    /// <summary>Moves p by delta, sliding along anything in the way (x and z tried separately, in small steps).</summary>
    static Vector2 Slide(Vector2 p, Vector2 delta, Func<Vector2, Vector2, bool> blocked)
    {
        int n = Math.Max(1, (int)MathF.Ceiling(delta.Length() / 0.15f));
        var step = delta / n;
        for (int i = 0; i < n; i++)
        {
            var nx = new Vector2(p.X + step.X, p.Y);
            if (!blocked(p, nx)) p = nx;
            var nz = new Vector2(p.X, p.Y + step.Y);
            if (!blocked(p, nz)) p = nz;
        }
        return p;
    }

    static float TerrainSpeed(Tile t) => t switch
    {
        Tile.Swamp => 0.55f, Tile.Jungle => 0.8f, Tile.Snow => 0.85f, Tile.Desert => 0.92f, _ => 1f,
    };

    // ================================================================== the player

    /// <summary>The left and right arrow keys turn smoothly while held. (E is the talk key, so Q/E no longer turn.)</summary>
    void TurnKeys(float dt)
    {
        PadLook(dt);
        int k = (Raylib.IsKeyDown(KeyboardKey.Left) ? -1 : 0)
              + (Raylib.IsKeyDown(KeyboardKey.Right) ? 1 : 0);
        if (k == 0) return;
        yawTarget += k * TurnSpeed * dt;
        yaw = yawTarget;
    }

    // ------------------------------------------------------------------ jumping

    const float JumpSpeed = 3.4f, JumpGravity = 15f;
    const float JumpAir = 2 * JumpSpeed / JumpGravity;   // seconds in the air (about half a second)
    float jumpAt = -10f;
    int jumps;          // how many jumps so far; sent to a co-op partner so they see you hop
    bool jumpLanding;

    /// <summary>How high a figure is, this long after it jumped (0 on the ground). The ground is flat, so a jump is just up and down.</summary>
    static float HopHeight(float since) =>
        since <= 0 || since >= JumpAir ? 0f : JumpSpeed * since - 0.5f * JumpGravity * since * since;

    float JumpY => HopHeight(time - jumpAt);

    /// <summary>Space: hop into the air (only from the ground).</summary>
    void Jump()
    {
        if (time - jumpAt < JumpAir) return;
        jumpAt = time;
        jumps++;
        jumpLanding = true;
        Sfx.Play(Snd.Step, 0.3f, 0.08f, 1.2f);
    }

    /// <summary>A soft thud when you land.</summary>
    void UpdateJump()
    {
        if (jumpLanding && time - jumpAt >= JumpAir) { jumpLanding = false; Sfx.Play(Snd.Step, 0.5f, 0.1f, 0.85f); }
    }

    /// <summary>WASD walks (A/D step sideways) relative to where the camera looks; walls and foes are slid along.</summary>
    void PlayerMovement(float dt)
    {
        posFrom = posTo;
        UpdateJump();
        static bool Down(params KeyboardKey[] keys) => keys.Any(k => Raylib.IsKeyDown(k));
        float fwd = (Down(KeyboardKey.W, KeyboardKey.Up) || autoRun ? 1f : 0f) - (Down(KeyboardKey.S, KeyboardKey.Down) ? 1f : 0f);
        float side = (Down(KeyboardKey.D) ? 1f : 0f) - (Down(KeyboardKey.A) ? 1f : 0f);
        // The left stick walks too, slowly if pushed gently; L3 toggles running on without holding it.
        float analog = 1f;
        var stick = LeftStick();
        if (stick.LengthSquared() > 0) { fwd = -stick.Y; side = stick.X; analog = MathF.Min(1f, stick.Length()); autoRunPad = autoRunPad && stick.Y <= 0.5f; }
        else if (autoRunPad && fwd == 0 && side == 0) fwd = 1f;
        var f = Flat2;
        var right = new Vector2(-f.Y, f.X);
        var wish = f * fwd + right * side;
        if (wish.LengthSquared() < 1e-4f) return;
        float speed = WalkSpeed * analog * TerrainSpeed(map.Get(px, pz)) * (fwd < 0 ? 0.65f : 1f) * (time < chillUntil ? 0.55f : 1f);   // chilled: slowed (GameIsles.cs)
        var delta = Vector2.Normalize(wish) * speed * dt;
        var target = posTo + delta;
        var np = Slide(posTo, delta, (a, b) => HitsWall(b, BodyRadius) || BodyBlocks(a, b, BodyRadius));
        if (Vector2.DistanceSquared(np, target) > 1e-6f) Bumped(Vector2.Normalize(delta));
        posTo = np;
        if ((stepSound -= dt) <= 0) { stepSound = 0.36f; Sfx.Play(Snd.Step, map == world ? 0.3f : 0.45f, 0.12f); }

        var (tx, tz) = TileOf(np);
        px = tx; pz = tz;
        if (tx != tileX || tz != tileZ)
        {
            int ox = tileX, oz = tileZ;
            tileX = tx; tileZ = tz;
            UpdateExplored();
            if (!IsGuest) OnEnterTile(ox, oz);
        }
    }

    /// <summary>Walked into something solid: doors open, building doors lead inside, water says why you can't.</summary>
    void Bumped(Vector2 dir)
    {
        var probe = posTo + dir * (BodyRadius + 0.15f);
        var (x, z) = TileOf(probe);
        if (x == px && z == pz) return;
        var t = map.Get(x, z);
        if (t is Tile.HouseDoor or Tile.ExitDoor or Tile.Door or Tile.Secret)
        {
            if (IsGuest) { if (t is Tile.Door or Tile.Secret) GuestUseTile(x, z); return; }
            UseTile(x, z);
        }
        else if (Tiles.IsWater(t) && time > waterMsgAt)
        {
            waterMsgAt = time + 5f;
            Log(t == Tile.Ocean ? "The open sea. Only a ship can cross it." : "The water is too deep to wade. Find a bridge.", Gray);
        }
    }

    /// <summary>Opens a door, enters or leaves a building, or breaks a cracked wall. True if something happened.</summary>
    bool UseTile(int x, int z)
    {
        switch (map.Get(x, z))
        {
            case Tile.HouseDoor:
                var b = map.Buildings.FirstOrDefault(b => b.DoorX == x && b.DoorZ == z);
                if (b == null || pendingTravel != null) return false;
                Sfx.Play(Snd.Door);
                pendingTravel = () => EnterBuilding(b);
                return true;
            case Tile.ExitDoor:
                if (pendingTravel != null) return false;
                Sfx.Play(Snd.Door);
                pendingTravel = ExitBuilding;
                return true;
            case Tile.Door:
                map.Change(x, z, Tile.DoorOpen);
                Sfx.Play(Snd.Door);
                Log("The door creaks open.", Gray);
                UpdateExplored();
                return true;
            case Tile.Secret:
                map.Change(x, z, map.Style == MapStyle.Dungeon ? Tile.DungeonFloor : Tile.CaveFloor);
                Sfx.Play(Snd.Secret);
                Log("The cracked wall crumbles away. A hidden room!", GoldC);
                UpdateExplored();
                return true;
        }
        return false;
    }

    /// <summary>E: talk to the person in front of you, or use the door or wall you face.</summary>
    void UseInFront()
    {
        var f = Flat2;
        var npc = map.Npcs
            .Select(n => (n, d: Vector2.Distance(Vector2.Lerp(n.From, n.To, Ease(npcAnim)), Me)))
            .Where(t => t.d < 1.6f)
            .OrderBy(t => t.d).Select(t => t.n).FirstOrDefault();
        if (npc != null) { Interact(npc); return; }
        for (float d = 0.5f; d <= 1.2f; d += 0.1f)
        {
            var (x, z) = TileOf(Me + f * d);
            if (x == px && z == pz) continue;
            if (UseTile(x, z)) return;
            if (!map.Walkable(x, z)) return;
        }
    }

    /// <summary>What happens when you step onto a new square: pick-ups, traps, stairs, gates, and the ground itself.</summary>
    void OnEnterTile(int prevX, int prevZ)
    {
        PickUp();
        if (state != GameState.Playing) return;
        switch (map.Get(px, pz))
        {
            case Tile.TownSite or Tile.CaveSite or Tile.DungeonSite:
                var place = world.Places.FirstOrDefault(p => p.X == px && p.Z == pz);
                if (place != null) pendingTravel = () => EnterPlace(place);
                return;
            case Tile.TownGate:
                var town = map.Place!;
                pendingTravel = () => LeaveToWorld(town);
                return;
            case Tile.StairsUp:
                Sfx.Play(Snd.Stairs);
                pendingTravel = GoUp;
                return;
            case Tile.StairsDown:
                Sfx.Play(Snd.Stairs);
                pendingTravel = GoDown;
                return;
            case Tile.TrapHidden or Tile.TrapShown:
                TriggerTrap();
                if (state != GameState.Playing) return;
                break;
        }
        SpotTraps();
        var here = map.Get(px, pz);
        var was = map.Get(prevX, prevZ);
        if (here == Tile.Desert && was != Tile.Desert) Log("The desert sun beats down on you. Don't linger out here.", Gray);
        if (here == Tile.Snow && was != Tile.Snow) Log("You trudge into deep snow. The cold bites through your clothes.", Gray);
        if (here == Tile.Ash && was is not (Tile.Ash or Tile.Lava)) Log("Ash crunches underfoot and sulphur fumes sting your eyes.", Gray);
        if (here == Tile.Jungle && was != Tile.Jungle) Log("You push into the steaming jungle. Vines and creepers slow you down.", Gray);
        if (here == Tile.Swamp && was != Tile.Swamp) Log("You wade into the bog. The mud sucks at your boots and slows every step.", Gray);
        if (here == Tile.Lava) BurnOnLava();
    }

    void BurnOnLava()
    {
        if (flags.Contains("cloak")) return;   // the Fireproof Cloak (GameIslesGear.cs)
        int burn = Math.Min(4, hp - 1);
        if (burn > 0) { hp -= burn; hurtFlash = 0.25f; Log($"The lava sears you! (-{burn} health)", Red); Sfx.Play(Snd.Fireball, 0.5f); }
    }

    /// <summary>Once a second: cooldowns, blessings, the heat, the cold and the fumes, wandering townsfolk, new wild foes.</summary>
    void TickTurn()
    {
        turn++;
        if (blessTurns > 0 && --blessTurns == 0) Log("Your blessing of valor fades.", Gray);
        if (abilityCooldown > 0 && --abilityCooldown == 0 && AbilityName != "") Log($"{AbilityName} is ready.", Purple);
        DigestTick();   // food heals a little each second (GameGoods.cs)
        if (recallCooldown > 0 && --recallCooldown == 0 && hasRecall) Log("Your Scroll of Return glows softly. It can be read again.", Purple);
        foreach (var c in party) if (c.Cooldown > 0) c.Cooldown--;
        if (guestMate != null && !party.Contains(guestMate) && guestMate.Cooldown > 0) guestMate.Cooldown--;
        NpcsWander();
        foreach (var e in map.Enemies)
            if (e.Awake && e.Has(Trait.Regen) && e.Hp < e.MaxHp) e.Hp = Math.Min(e.MaxHp, e.Hp + Math.Max(2, e.MaxHp / 40));
        if (map == world && turn % 15 == 0 && world.Enemies.Count < 70) WorldGen.SpawnWild(world, rng, px, pz, 14);

        var here = map.Get(px, pz);
        if (here is (Tile.Desert or Tile.Snow or Tile.Ash) && ++desertSteps % 4 == 0 && hp > 1)
        {
            hp--;
            Log(here switch
            {
                Tile.Desert => "The heat saps your strength. (-1 health)",
                Tile.Snow => "The bitter cold numbs you. (-1 health)",
                _ => "The fumes leave you coughing. (-1 health)",
            }, here == Tile.Snow ? Purple : Orange);
        }
        if (here == Tile.Lava) BurnOnLava();
    }

    int desertSteps;

    /// <summary>Left click: strike what's in front of you (an archer with arrows shoots instead).</summary>
    void PrimaryAttack()
    {
        if (playerClass == PartyClass.Archer && hasBow && arrows > 0) { ShootArrow(); return; }
        if (time < attackReady) return;
        attackReady = time + MeleeCooldown;
        swingTime = time;
        Sfx.Play(SwingSound(playerClass), 0.8f, 0.1f);   // one whoosh per swing, even a warrior cleaving several
        if (IsGuest) { GuestSend(new NetCmd { Kind = "melee", Yaw = MathF.Atan2(Flat2.X, Flat2.Y) }); return; }
        var foes = FoesInArc(Me, Flat2);
        if (foes.Count == 0) return;
        // A warrior's swing cleaves through everything in reach; everyone else hits the nearest foe.
        if (playerClass == PartyClass.Warrior) foreach (var e in foes) PlayerAttack(e);
        else PlayerAttack(foes[0]);
    }

    /// <summary>Foes within arm's reach of <paramref name="at"/> and roughly in front, nearest first.</summary>
    List<Enemy> FoesInArc(Vector2 at, Vector2 facing) =>
        map.Enemies
            .Select(e => (e, d: e.To - at))
            .Where(t =>
            {
                float len = t.d.Length(), reach = 0.6f + t.e.Def.Size * 0.4f + BodyRadius;
                return len <= reach && (len < 0.25f || Vector2.Dot(t.d / len, facing) > 0.3f);
            })
            .OrderBy(t => t.d.LengthSquared()).Select(t => t.e).ToList();

    /// <summary>Where your shots leave from: your chest, a little ahead and to the right.</summary>
    Vector3 ShooterPos()
    {
        var f = LookDir(yaw, 0f);
        var right = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitY));
        return new Vector3(Me.X, 0.55f, Me.Y) + f * 0.3f + right * 0.1f;
    }

    // ================================================================== the third-person camera

    /// <summary>
    /// The camera floats behind and above your right shoulder, looking where you look. It is pulled in
    /// so walls, the ground and low ceilings never come between it and you.
    /// </summary>
    Vector3 CameraEye(Vector2 p, float yawDeg, float pitchDeg)
    {
        var fwd = LookDir(yawDeg, pitchDeg);
        var flat = LookDir(yawDeg, 0f);
        var right = Vector3.Normalize(Vector3.Cross(flat, Vector3.UnitY));
        bool roofed = map.Style != MapStyle.Outdoor;
        var centre = new Vector3(p.X, 0.72f + JumpY * 0.5f, p.Y);   // the camera rises a little as you jump
        var pivot = centre + right * 0.3f;
        if (CamSolid(pivot, roofed)) pivot = centre;
        float d = camDist;
        for (float t = 0.05f; t <= camDist; t += 0.04f)
        {
            if (!CamSolid(pivot - fwd * t, roofed)) continue;
            d = MathF.Max(0f, t - 0.14f);
            break;
        }
        return pivot - fwd * d;
    }

    bool CamSolid(Vector3 q, bool roofed)
    {
        if (q.Y < 0.06f || (roofed && q.Y > 0.94f)) return true;
        int x = (int)MathF.Round(q.X), z = (int)MathF.Round(q.Z);
        var t = map.Get(x, z);
        bool solid = Tiles.IsBlock(t) || t is Tile.Door or Tile.TownTree;
        return solid && q.Y <= (t == Tile.Mountain ? 2.2f : 1.05f);
    }

    // ================================================================== foes

    /// <summary>Everyone a foe can go for: you (who = null) and each party member.</summary>
    IEnumerable<(Vector2 pos, Companion? who)> PartyBodies()
    {
        if (state == GameState.Playing && hp > 0) yield return (Me, null);
        foreach (var c in party) yield return (c.To, c);
    }

    void RefreshFlow(float dt)
    {
        if ((flowClock -= dt) > 0 && flowMap == map && flow != null) return;
        flow = map.DistanceMap(px, pz, 30);
        flowMap = map;
        flowClock = 0.35f;
    }

    /// <summary>The centre of the next square on the shortest walk towards you, or null if there's none.</summary>
    Vector2? FlowStep(int x, int z)
    {
        if (flow == null || !map.In(x, z)) return null;
        int cur = flow[x, z];
        if (cur <= 0) return null;
        int bx = -1, bz = -1, bd = cur;
        for (int k = 0; k < 4; k++)
        {
            int nx = x + Dirs.DX[k], nz = z + Dirs.DZ[k];
            if (!map.In(nx, nz) || flow[nx, nz] < 0 || flow[nx, nz] >= bd) continue;
            bd = flow[nx, nz]; bx = nx; bz = nz;
        }
        return bx < 0 ? null : new Vector2(bx, bz);
    }

    void UpdateEnemies(float dt)
    {
        bool look = (wakeClock -= dt) <= 0;
        if (look) wakeClock = 0.25f;
        var bodies = PartyBodies().ToList();
        foreach (var e in map.Enemies.ToList())
        {
            if (state != GameState.Playing) return;
            if (!map.Enemies.Contains(e)) continue;
            if (!e.Live) { e.From = e.To = new Vector2(e.X, e.Z); e.Live = true; e.AtkCd = 1f; e.RangedCd = 2f; }
            e.From = e.To;
            e.AtkCd -= dt; e.RangedCd -= dt;
            if (time < e.FrozenUntil || e.Has(Trait.Still)) continue;   // held by a Frost Scroll (GameIslesGear.cs), or a fire crystal
            var pos = e.To;
            if (bodies.Count == 0) continue;
            var (tpos, who) = e.Has(Trait.Boss)
                ? BossTarget(e, bodies)   // the Bandit Lord picks on the weakest of you (BossBrain.cs)
                : bodies.OrderBy(b => Vector2.DistanceSquared(b.pos, pos) * (b.who == null ? 0.8f : 1f)).First();
            float d = Vector2.Distance(tpos, pos);
            var (tx, tz) = TileOf(tpos);

            if (!e.Awake)
            {
                if (!look || d > (map == world ? 6f : 7f) || !map.LineOfSight(e.X, e.Z, tx, tz)) continue;
                e.Awake = true;
                if (e.Has(Trait.Boss)) { Sfx.Play(Snd.Roar, 1f, 0f); Log($"The {e.Name} turns to face you!", Orange); BossSpiel(e); }
                else BattleCry(e, spotted: true);   // bandits and orcs shout (GameVoice.cs)
            }
            else if (map == world && d > 18f) { e.Awake = false; if (e.Def.Key == "oldgnasher") { e.Sink = 1f; e.SurfaceUntil = e.DiveUntil = 0f; } continue; }

            bool los = map.LineOfSight(e.X, e.Z, tx, tz);
            HoundTrail(e);   // lava hounds leave fire behind them (GameCinder.cs)
            float reach = 0.42f + e.Def.Size * 0.38f + BodyRadius;
            if (e.Has(Trait.Boss))
            {
                // A boss's special move (BossBrain.cs); while it's busy it neither walks nor strikes.
                if (BossThink(e, dt, tpos, who, d, los)) { (e.X, e.Z) = TileOf(e.To); continue; }
                pos = e.To;   // the Wraith Lord may have just moved
                d = Vector2.Distance(tpos, pos);
            }
            float haste = e.Has(Trait.Boss) ? BossHaste(e) : 1f;
            if (e.Has(Trait.Ranged) && los && d > 2f && d < 8.5f && e.RangedCd <= 0)
            {
                e.RangedCd = 3f + rng.NextSingle();
                e.AttackAt = time;
                EnemyRanged(e, tpos, who);
            }

            if (d > reach * 0.95f)
            {
                var goal = tpos;
                if (!los) goal = FlowStep(e.X, e.Z) ?? tpos;
                var dir = goal - pos;
                if (dir.LengthSquared() > 1e-4f) dir = Vector2.Normalize(dir);
                if (e.Has(Trait.Erratic))
                {
                    float wob = MathF.Sin(time * 3.1f + e.NetId * 1.7f + e.Def.Size * 9f) * 1.1f;
                    dir = new Vector2(dir.X * MathF.Cos(wob) - dir.Y * MathF.Sin(wob), dir.X * MathF.Sin(wob) + dir.Y * MathF.Cos(wob));
                }
                float speed = e.Has(Trait.Slow) ? 1.1f : e.Has(Trait.Fast) ? 3.1f : e.Has(Trait.Flying) ? 2.4f : 2.0f;
                if (e.Has(Trait.Boss)) speed *= 0.9f * haste;
                // Keep a little space between foes so a pack spreads out around you.
                var push = Vector2.Zero;
                foreach (var o in map.Enemies)
                {
                    if (o == e) continue;
                    var away = pos - o.To;
                    float dd = away.Length();
                    if (dd > 0.001f && dd < 0.55f) push += away / dd * (0.55f - dd) * 2.5f;
                }
                var delta = (dir * speed + push) * dt;
                e.To = Slide(pos, delta, (a, b) => HitsWall(b, 0.24f));
            }
            else if (e.AtkCd <= 0)
            {
                e.AtkCd = (e.Has(Trait.Slow) ? 2f : 1.35f) / (e.Phase >= 1 ? 1.3f : 1f);   // a furious boss strikes faster
                e.AttackAt = time;
                // Big creatures sound deeper, small ones higher. Quieter when it's going for a companion.
                Sfx.Play(AttackSound(e), who == null ? 0.85f : 0.5f, 0.08f, 1.2f - e.Def.Size * 0.3f);
                BattleCry(e, spotted: false);
                if (who == null) EnemyAttack(e);
                else EnemyAttackCompanion(e, who);
            }
            (e.X, e.Z) = TileOf(e.To);
        }
    }

    /// <summary>What a creature's close-up attack sounds like.</summary>
    static Snd AttackSound(Enemy e) => e.Def.Key switch
    {
        "rat" or "wolf" or "direwolf" or "frostwolf" or "icewolf" or "hellhound" or "lavahound" or "boar" or "bat" or "seaserpent"
            or "wyvern" or "dunedrake" or "firewyrm" or "salamander" or "cinderqueen" or "oldgnasher" => Snd.Bite,
        "goblin" or "bandit" or "raider" or "banditlord" or "skeleton" or "orc" or "hobgoblin" or "lizardman" or "witchdoctor" => Snd.Slash,
        "golem" or "magmagolem" or "forgeguardian" or "troll" or "marshtroll" or "ogre" or "brute" or "ogreking" or "shaman"
            or "frostgiant" or "yeti" or "ape" or "hrimfang" => Snd.Smash,
        "spider" or "spiderqueen" or "scorpion" or "wasp" => Snd.Sting,
        "slime" or "leech" or "boglurker" => Snd.Squelch,
        "wraith" or "wraithlord" or "frostwraith" or "frostwisp" or "djinn" => Snd.Wail,
        "sandviper" or "python" => Snd.Hiss,
        _ => Snd.Claw, // bears, panther, crab, harpy, zombie, mummy, swamp hag, fire imp...
    };

    /// <summary>A foe with a ranged attack hurls something at whoever it's after. It can be dodged.</summary>
    /// <summary>quiet: one shot of several (the Spider Queen's venom spray), so no message or extra sound.</summary>
    void EnemyRanged(Enemy e, Vector2 targetPos, Companion? who, bool quiet = false)
    {
        var (sprite, what) = e.Def.Key switch
        {
            "spiderqueen" => ("web", "a glob of venom"),
            "wraithlord" => ("bolt", "a bolt of dark magic"),
            "ogreking" => ("boulder", "a boulder"),
            "swamphag" => ("web", "a glob of bog slime"),
            "djinn" => ("fireball", "a blast of burning sand"),
            "frostwraith" => ("bolt", "a shard of freezing cold"),
            "witchdoctor" => ("arrow", "a poisoned dart"),
            "firewyrm" => ("fireball", "a gout of flame"),
            "frostgiant" => ("boulder", "a block of ice"),
            "frostwisp" => ("bolt", "a shard of ice"),
            "hrimfang" => ("boulder", "a great block of ice"),
            "ashimp" => ("fireball", "a burning ember"),
            "cinderqueen" => ("fireball", "a gout of liquid fire"),
            "oldgnasher" => ("web", "a great spout of sea water"),
            "morvanna" => ("fireball", "a ball of witch-fire"),
            _ => ("fireball", "a ball of fire"),
        };
        if (!quiet)
        {
            Log($"The {e.Name} hurls {what}!", Orange);
            if (!e.Has(Trait.Boss)) BattleCry(e, spotted: false);   // an ogre shaman curses as it casts
            Sfx.Play(sprite == "boulder" ? Snd.Smash : Snd.Fireball, sprite == "boulder" ? 0.6f : 1f);
            if (e.Def.Key is "wraithlord" or "frostwraith" or "djinn" or "swamphag") Sfx.Play(Snd.Wail, 0.6f);
        }
        var from = new Vector3(e.To.X, 0.6f, e.To.Y);
        var to = new Vector3(targetPos.X, 0.45f, targetPos.Y);
        float speed = sprite == "boulder" ? 7f : 9f;
        var p = Fire(sprite, sprite == "boulder" ? 0.5f : 0.4f, sprite != "boulder", from, to, speed, hostile: true, range: 11f);
        p.OnFriend = c =>
        {
            if (state != GameState.Playing) return;
            Sfx.Play(Snd.Boom, 0.7f);
            flashes.Add(new Flash { Pos = p.Pos, Life = 0.35f });
            if (c == null)
            {
                int dmg = Damage(e.Atk - 2, Defense / 2);
                Log($"It strikes you for {dmg} damage!", Red);
                DamagePlayer(dmg, KillerName(e));
                if (e.Def.Key is "frostwisp" or "hrimfang") Chill(2.5f);   // GameIsles.cs
                if (e.Def.Key == "oldgnasher" && state == GameState.Playing) GnasherShove(e);   // GameGnasher.cs
                BossGloat(e);
            }
            else if (c.Remote) HurtGuest(c, Damage(e.Atk - 2, c.Defense / 2));
            else EnemyAttackCompanion(e, c);
        };
        p.OnSurface = at => { if (sprite != "boulder") flashes.Add(new Flash { Pos = at, Life = 0.25f }); };
    }

    // ================================================================== companions

    void UpdateCompanions(float dt)
    {
        int slot = 0;
        foreach (var c in party.ToList())
        {
            if (state != GameState.Playing) return;
            if (c.Remote || !party.Contains(c)) continue;
            c.From = c.To;
            c.ActCd -= dt;
            var pos = c.To;
            float toLeader = Vector2.Distance(pos, Me);
            var (cx, cz) = TileOf(pos);

            // Lost the leader (or stuck somewhere unreachable): regroup right behind them.
            if (toLeader > 12f || (flow != null && map.In(cx, cz) && flow[cx, cz] < 0 && toLeader > 3f))
            {
                var back = Me - Flat2 * 0.8f;
                c.To = c.From = HitsWall(back, 0.22f) ? Me : back;
                (c.X, c.Z) = TileOf(c.To);
                slot++;
                continue;
            }

            if (c.Class == PartyClass.Cleric && c.ActCd <= 0 && TryHeal(c)) c.ActCd = 5f;

            var foe = map.Enemies
                .Where(e => e.Awake && Vector2.Distance(e.To, pos) < 6.5f && map.LineOfSight(cx, cz, e.X, e.Z))
                .OrderBy(e => Vector2.DistanceSquared(e.To, pos)).FirstOrDefault();
            Vector2? goal = null;
            float speed = 3.4f;
            if (foe != null && toLeader < 9f)
            {
                float df = Vector2.Distance(foe.To, pos);
                float reach = 0.42f + foe.Def.Size * 0.38f + 0.22f;
                bool ranged = c.Class is PartyClass.Archer or PartyClass.Mage;
                if (ranged && df > 1.4f)
                {
                    if (c.ActCd <= 0)
                    {
                        c.AttackAt = time;
                        if (c.Class == PartyClass.Archer) { CompanionShot(c, foe, "arrow", Damage(c.Attack + 2, foe.Armor)); c.ActCd = 1.5f; }
                        else { CompanionShot(c, foe, "fireball", c.Attack * 2 + 4 + rng.Next(0, 3)); c.ActCd = 2.4f; }
                    }
                    if (df > 5.5f) goal = foe.To;
                }
                else if (df > reach) goal = foe.To;
                else if (c.ActCd <= 0)
                {
                    c.ActCd = 1.1f;
                    c.AttackAt = time;
                    HurtEnemy(foe, Damage(c.Attack, foe.Armor), $"{c.Name} hits", White, false);
                }
            }
            else
            {
                // Follow a little behind the leader, two abreast.
                var f = Flat2;
                var side = new Vector2(-f.Y, f.X);
                var spot = Me - f * (0.95f + 0.5f * (slot / 2)) + side * ((slot % 2 == 0 ? 1f : -1f) * 0.5f);
                if (Vector2.Distance(pos, spot) > 0.3f) goal = spot;
                if (toLeader > 4f) speed = 5f;
            }
            if (goal != null)
            {
                var g = goal.Value;
                var (gx, gz) = TileOf(g);
                if (!map.LineOfSight(cx, cz, gx, gz) || !map.Walkable(gx, gz)) g = FlowStep(cx, cz) ?? g;
                var dir = g - pos;
                float len = dir.Length();
                if (len > 0.02f)
                {
                    var delta = dir / len * MathF.Min(speed * dt, len);
                    c.To = Slide(pos, delta, (a, b) => HitsWall(b, 0.22f));
                }
            }
            (c.X, c.Z) = TileOf(c.To);
            slot++;
        }
    }

    /// <summary>A companion's arrow or fire bolt: it flies at the foe and hurts whatever it hits.</summary>
    void CompanionShot(Companion c, Enemy target, string sprite, int dmg)
    {
        var from = new Vector3(c.To.X, 0.5f, c.To.Y);
        var to = EnemyCentre(target);
        var p = Fire(sprite, sprite == "arrow" ? 0.3f : 0.35f, sprite == "fireball", from, to, sprite == "arrow" ? 15f : 11f, hostile: false, range: 9f);
        p.OnFoe = e => HurtEnemy(e, dmg, $"{c.Name}'s {(sprite == "arrow" ? "arrow" : "fire bolt")}", sprite == "fireball" ? Orange : White, false,
            sprite == "arrow" ? Snd.ArrowHit : Snd.Sizzle);
        if (sprite == "fireball") p.OnSurface = at => flashes.Add(new Flash { Pos = at, Life = 0.25f });
        Sfx.Play(sprite == "arrow" ? Snd.Bow : Snd.Fireball, 0.5f);
    }

    // ================================================================== things in flight

    /// <summary>Sends something flying from <paramref name="from"/> towards <paramref name="toward"/>.</summary>
    Projectile Fire(string sprite, float size, bool glow, Vector3 from, Vector3 toward, float speed, bool hostile, float range)
    {
        var d = toward - from;
        if (d.LengthSquared() < 1e-4f) d = LookDir(yaw, pitch);
        var p = new Projectile
        {
            Pos = from, Vel = Vector3.Normalize(d) * speed, Tex = spr[sprite], Size = size, Glow = glow,
            Hostile = hostile, Life = range / speed,
        };
        projectiles.Add(p);
        return p;
    }

    /// <summary>
    /// Moves everything in flight and settles what it hits: the first body along its path this frame
    /// (foes for your shots, the party for theirs), or else a wall, the ground or the roof.
    /// On a co-op guest the shots are only for show: they vanish where they hit, the host does the damage.
    /// </summary>
    void UpdateProjectiles(float dt)
    {
        bool roofed = map.Style != MapStyle.Outdoor;
        for (int i = projectiles.Count - 1; i >= 0; i--)
        {
            if (i >= projectiles.Count) continue;
            var p = projectiles[i];
            var start = p.Pos;
            var move = p.Vel * dt;
            float len = move.Length();
            p.Life -= dt;
            if (len < 1e-6f) { if (p.Life <= 0) projectiles.RemoveAt(i); continue; }
            var dir = move / len;

            // The first body in the way.
            float bodyT = float.MaxValue;
            Enemy? foe = null;
            Companion? friend = null;
            bool hitMe = false;
            if (!p.Hostile)
            {
                foreach (var e in map.Enemies)
                {
                    float t = RayCylinder(start, dir, EnemyFoot(e), EnemyRadius(e), e.Def.Size);
                    if (t >= 0 && t <= len && t < bodyT) { bodyT = t; foe = e; }
                }
            }
            else
            {
                if (state == GameState.Playing && hp > 0)
                {
                    float t = RayCylinder(start, dir, new Vector3(Me.X, 0, Me.Y), 0.3f, 0.85f);
                    if (t >= 0 && t <= len) { bodyT = t; hitMe = true; }
                }
                foreach (var c in party)
                {
                    if (IsGuest && c.Remote) continue; // that's me, already tested above
                    float t = RayCylinder(start, dir, new Vector3(c.To.X, 0, c.To.Y), 0.3f, 0.85f);
                    if (t >= 0 && t <= len && t < bodyT) { bodyT = t; friend = c; hitMe = false; }
                }
            }

            // The first surface in the way.
            float wallT = float.MaxValue;
            for (float t = 0f; t <= len; t += 0.04f)
            {
                var q = start + dir * t;
                if (q.Y <= 0f || (roofed && q.Y >= 1f)) { wallT = t; break; }
                int tx = (int)MathF.Round(q.X), tz = (int)MathF.Round(q.Z);
                var tile = map.Get(tx, tz);
                bool solid = Tiles.IsBlock(tile) || tile is Tile.Door or Tile.TownTree;
                if (solid && q.Y <= (tile == Tile.Mountain ? 2.2f : 1f)) { wallT = t; break; }
            }

            bool real = !IsGuest;
            if (bodyT < wallT && (foe != null || friend != null || hitMe))
            {
                projectiles.Remove(p);
                p.Pos = start + dir * bodyT;
                if (!real) continue;
                if (foe != null) p.OnFoe?.Invoke(foe);
                else p.OnFriend?.Invoke(hitMe ? null : friend);
                continue;
            }
            if (wallT < float.MaxValue)
            {
                projectiles.Remove(p);
                p.Pos = start + dir * MathF.Max(0f, wallT - 0.05f);
                if (real) p.OnSurface?.Invoke(p.Pos);
                continue;
            }
            p.Pos = start + move;
            p.Traveled += len;
            if (p.Life <= 0)
            {
                projectiles.Remove(p);
                if (real) p.OnSurface?.Invoke(p.Pos);
            }
        }
    }

    // ================================================================== the whole world, every frame

    /// <summary>Runs foes, companions, shots and the once-a-second tick. Host or single player only.</summary>
    void Simulate(float dt)
    {
        npcAnim = MathF.Min(1, npcAnim + dt / 0.45f);
        RefreshFlow(dt);
        UpdateProjectiles(dt);
        if (state != GameState.Playing) return;
        UpdateEnemies(dt);
        if (state != GameState.Playing) return;
        UpdateBurns(dt);   // GameCinder.cs
        UpdateFists();     // GameForge.cs
        if (state != GameState.Playing) return;
        UpdateCompanions(dt);
        if (IsHost) UpdateGuestTile();
        if ((turnClock -= dt) <= 0) { turnClock += TickSeconds; TickTurn(); }
    }
}
