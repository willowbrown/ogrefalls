using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Num = System.Numerics;

namespace OgreFalls.World
{
    /// <summary>
    /// The people, things lying about and creatures of the map you're on, ported from the raylib game: townsfolk amble
    /// from square to square and turn to look at you (GamePlay.NpcsWander, Voxel.Facing); potions, scrolls, arrows and the
    /// Captain's Seal hover and spin, gold and chests lie on the ground (Props3D.cs) and you pick them up by walking onto
    /// them; creatures wake when they see you, come for you along the shortest way and strike when they reach you
    /// (Realtime.UpdateEnemies), at the same speeds. You fight them with the rules of GamePlay.cs (Swing, StrikeYou, Kill):
    /// they miss, hit, die, drop gold and give you experience.
    /// </summary>
    sealed partial class Inhabitants
    {
        sealed class Person { public Npc N; public CharacterFigure Fig; public GameObject Stand; public float Yaw; public bool Turned; public Vector2 Last; }
        sealed class Foe { public Enemy E; public CharacterFigure Fig; public GameObject Stand; public float Yaw; public bool Turned; public Vector2 Last; public int Seed; }
        sealed class Thing { public Item It; public GameObject Go; }

        readonly WorldBuilder world;
        readonly GameMap map;
        readonly MapShape shape;
        readonly Transform root;
        readonly System.Action<string> say;
        readonly List<Person> people = new List<Person>();
        readonly List<Foe> foes = new List<Foe>();
        readonly List<Thing> things = new List<Thing>();
        readonly System.Random rng;
        float time, npcAnim = 1f, wanderClock, wakeClock, flowClock, toldAt = -100f;
        int[,] flow;
        float regenClock;

        const float PersonHeight = 0.84f, ShowFoesWithin = 40f, HideFoesBeyond = 50f;

        public Inhabitants(WorldBuilder world, GameMap map, MapShape shape, System.Action<string> say)
        {
            this.world = world;
            this.map = map;
            this.shape = shape;
            this.say = say ?? (_ => { });
            rng = new System.Random(map.Key.GetHashCode() ^ 7919);
            root = new GameObject("Inhabitants of " + map.Name).transform;
            root.SetParent(world.transform, false);

            foreach (var n in map.Npcs)
            {
                n.X = Mathf.RoundToInt(n.To.X); n.Z = Mathf.RoundToInt(n.To.Y);
                n.From = n.To = new Num.Vector2(n.X, n.Z);
                var p = new Person { N = n, Last = new Vector2(n.X, n.Z) };
                MakeFigure(n.Sprite, PersonHeight, out p.Fig, out p.Stand);
                people.Add(p);
            }
            for (int i = 0; i < map.Enemies.Count; i++)
                foes.Add(new Foe { E = map.Enemies[i], Seed = i * 7 + map.Enemies[i].X * 3 });
            foreach (var it in map.Items) things.Add(new Thing { It = it, Go = ItemObject(it) });
        }

        public void Destroy()
        {
            foreach (var p in people) p.Fig?.Destroy();
            foreach (var m in mates) m.Fig?.Destroy();
            foreach (var f in foes) f.Fig?.Destroy();
            foreach (var f in falls) f.Fig?.Destroy();
            if (root != null) { if (Application.isPlaying) Object.Destroy(root.gameObject); else Object.DestroyImmediate(root.gameObject); }
        }

        // ------------------------------------------------------------------ figures

        void MakeFigure(string key, float size, out CharacterFigure fig, out GameObject stand)
        {
            fig = null; stand = null;
            var look = CharacterLooks.For(key);
            var model = look != null ? world.ModelFile(look.File) : null;
            if (model != null && model.prefab != null)
            {
                fig = new CharacterFigure(model, size * look.Height, look.Colours, look.Tint, look.Long);
                if (look.Held != null) fig.Hold(world.ModelFile(look.Held.File), look.Held);
                fig.Root.transform.SetParent(root, false);
                return;
            }
            if (key == "firecrystal") { stand = CrystalObject(size); stand.transform.SetParent(root, false); return; }
            // No model: a plain stand-in of the right height.
            stand = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Object.DestroyImmediate(stand.GetComponent<Collider>());
            stand.name = key;
            stand.transform.SetParent(root, false);
            stand.transform.localScale = new Vector3(size * 0.35f, size * 0.5f, size * 0.35f);
        }

        static void Place(CharacterFigure fig, GameObject stand, Vector3 foot, float yaw, float size)
        {
            var rot = Quaternion.Euler(0f, yaw, 0f);
            if (fig != null) fig.Root.transform.SetPositionAndRotation(foot, rot);
            if (stand != null) stand.transform.SetPositionAndRotation(foot + Vector3.up * (stand.name == "firecrystal" ? 0f : size * 0.5f), rot);
        }

        static float Ease(float t) => t * t * (3f - 2f * t);
        static Vector2 V(Num.Vector2 v) => new Vector2(v.X, v.Y);
        static Num.Vector2 N(Vector2 v) => new Num.Vector2(v.x, v.y);

        /// <summary>Turns smoothly: towards where it walks while moving, else towards you when you're near.</summary>
        static float Facing(ref float cur, ref bool turned, Vector2 from, Vector2 to, Vector2 at, Vector2 you, bool faceYou, float dt)
        {
            float target;
            if ((to - from).sqrMagnitude > 1e-8f) target = GameSpace.YawOf(to - from);
            else if (!turned || (faceYou && Mathf.Max(Mathf.Abs(you.x - at.x), Mathf.Abs(you.y - at.y)) < 3.5f)) target = GameSpace.YawOf(you - at);
            else target = cur;
            if (!turned) { cur = target; turned = true; }
            cur += Mathf.DeltaAngle(cur, target) * Mathf.Min(1f, dt * 7f);
            return cur;
        }

        // ------------------------------------------------------------------ each frame

        /// <summary>Moves and poses everyone; you are at <paramref name="you"/> (game coordinates).</summary>
        public void Update(float dt, Vector2 you)
        {
            time += dt;
            UpdatePeople(dt, you);
            if (Puppet) UpdatePuppetFoes(dt, you); else UpdateFoes(dt, you);
            UpdateThings(you);
            UpdateShots(dt, you);
            UpdateParty(dt, you);
            if (!Puppet) { EnsureGnasher(); UpdateBurns(dt, you); UpdateFists(you); Restock(dt, you); }
            UpdateFalls(dt);
        }

        float restockClock, huntClock;
        /// <summary>The kinds of creature your open hunting tasks on a continent name (set by the player; they are kept stocked).</summary>
        public System.Func<int, string[]> Hunted;

        /// <summary>
        /// Out in the wilds, a new creature wanders in every 15 seconds (up to 70 on the map), at least 14 tiles from you, as in
        /// the raylib game (Realtime.TickTurn). Without it the wilds empty out and the "slay creatures" quests can't be finished.
        /// </summary>
        void Restock(float dt, Vector2 you)
        {
            var lair = map.Place;   // a cave or dungeon level, which fills again too: see RestockLair
            if (map.Key != "world" && lair == null) return;
            int px = Mathf.RoundToInt(you.x), pz = Mathf.RoundToInt(you.y);
            // In the wilds, what counts is the land around you: new creatures appear within 40 tiles of you, so the count that
            // limits them is the creatures within 40 tiles of you too (a count of the whole continent filled up with creatures
            // on the far islands, and stopped any more coming near you).
            int land = WorldGen.ContinentOf(px);
            int here = lair == null ? map.Enemies.Count(e => WorldGen.ContinentOf(e.X) == land && System.Math.Abs(e.X - px) + System.Math.Abs(e.Z - pz) <= 40) : 0;
            // A hunting task for Isles creatures (ice wolves, yetis, raiders) keeps its quarry about: the wilds are filled with
            // whatever is random, so a task for one kind could otherwise find none of them near you.
            if (lair == null && Hunted != null && (huntClock += dt) >= 4f)
            {
                huntClock = 0f;
                var want = Hunted(land);
                int near(string k) => map.Enemies.Count(e => e.Def.Key == k && System.Math.Abs(e.X - px) + System.Math.Abs(e.Z - pz) <= 40);
                if (want.Length > 0 && want.Where(k => k is "icewolf" or "yeti" or "raider").Any(k => near(k) < 6) && here < 30)
                {
                    int had = map.Enemies.Count;
                    var short_ = want.Where(k => near(k) < 6).ToArray();
                    if (WorldGen.SpawnHunted(map, rng, short_, px, pz, 14, land, 40))
                        for (int i = had; i < map.Enemies.Count; i++)
                            foes.Add(new Foe { E = map.Enemies[i], Seed = i * 7 + map.Enemies[i].X * 3 });
                }
            }
            if ((restockClock += dt) < (lair != null ? 10f : here < 8 ? 3f : 15f)) return;
            restockClock = 0f;
            int before = map.Enemies.Count;
            if (lair == null)
            {
                if (here >= 18) return;
                WorldGen.SpawnWild(map, rng, px, pz, 14, land, 40);   // within 40 tiles of you, so the land around you fills first
            }
            else RestockLair(lair, px, pz);
            for (int i = before; i < map.Enemies.Count; i++)
                foes.Add(new Foe { E = map.Enemies[i], Seed = i * 7 + map.Enemies[i].X * 3 });
        }

        /// <summary>
        /// Caves and dungeons were stocked once, when first entered, so clearing one left it empty for good (and the "slay
        /// them in the halls" quests stuck). Now a creature of the lair's own kind turns up every 10 seconds, out of your
        /// sight and away from the stairs, until it's back to the number the level started with. Never a boss.
        /// </summary>
        void RestockLair(Place lair, int px, int pz)
        {
            int cap = 9 + map.Level * 3;
            if (map.Enemies.Count(e => !e.Has(Trait.Boss) && e.Def.Key != "firecrystal") >= cap) return;
            var (x, z) = map.RandomTile(rng, (x, z) => map.Walkable(x, z) && map.T[x, z] is Tile.CaveFloor or Tile.DungeonFloor
                && System.Math.Abs(x - map.UpX) + System.Math.Abs(z - map.UpZ) > 6 && System.Math.Abs(x - px) + System.Math.Abs(z - pz) >= 10
                && !map.Enemies.Any(e => e.X == x && e.Z == z) && !map.Items.Any(i => i.X == x && i.Z == z));
            if (x < 0) return;
            var d = Bestiary.ForLair(Underground.Region(lair), rng);
            if ((d.Traits & Trait.Boss) != 0) return;
            map.Enemies.Add(Bestiary.Make(d, x, z, System.Math.Max(map.Level - 1, (lair.Continent == 2 ? map.Tier : 0) - d.Level)));
        }

        void UpdatePeople(float dt, Vector2 you)
        {
            if ((wanderClock += dt) >= 1f) { wanderClock -= 1f; Wander(you); }
            npcAnim = Mathf.Min(1f, npcAnim + dt / 0.45f);
            float nt = Ease(npcAnim);
            foreach (var p in people)
            {
                var at = Vector2.Lerp(V(p.N.From), V(p.N.To), nt);
                float yaw = Facing(ref p.Yaw, ref p.Turned, V(p.N.From), V(p.N.To), at, you, true, dt);
                if (npcAnim >= 1f && (V(p.N.To) - V(p.N.From)).sqrMagnitude > 0) p.N.From = p.N.To;
                var foot = GameSpace.ToUnity(at, shape.WalkHeight(at.x, at.y));
                Place(p.Fig, p.Stand, foot, yaw, PersonHeight);
                p.Fig?.Animate(Vector2.Distance(at, p.Last), dt);
                p.Last = at;
            }
        }

        /// <summary>Once a second, each townsperson who wanders has a one-in-four chance to step to a free square beside them.</summary>
        void Wander(Vector2 you)
        {
            foreach (var p in people) p.N.From = p.N.To;
            bool any = false;
            foreach (var p in people)
            {
                var n = p.N;
                if (!n.Wanders || rng.Next(4) != 0) continue;
                int k = rng.Next(4), nx = n.X + Dirs.DX[k], nz = n.Z + Dirs.DZ[k];
                var t = map.Get(nx, nz);
                if ((t != Tile.Cobble && t != Tile.Grass) || !map.Walkable(nx, nz) || Occupied(nx, nz)) continue;
                if (Vector2.Distance(new Vector2(nx, nz), you) < 0.9f) continue;
                n.X = nx; n.Z = nz;
                n.To = new Num.Vector2(nx, nz);
                any = true;
            }
            if (any) npcAnim = 0f;
        }

        bool Occupied(int x, int z)
        {
            foreach (var p in people) if (p.N.X == x && p.N.Z == z) return true;
            foreach (var f in foes) if (f.E.X == x && f.E.Z == z) return true;
            return false;
        }

        static float Radius(Enemy e)
        {
            var look = CharacterLooks.For(e.Def.Key);
            return Mathf.Clamp(e.Def.Size * (look != null && look.Long ? 0.55f : 0.32f), 0.15f, 0.48f);
        }

        void UpdateFoes(float dt, Vector2 you)
        {
            bool look = (wakeClock -= dt) <= 0;
            if (look) wakeClock = 0.25f;
            int yx = Mathf.RoundToInt(you.x), yz = Mathf.RoundToInt(you.y);
            if ((flowClock -= dt) <= 0 || flow == null) { flow = map.DistanceMap(yx, yz, 30); flowClock = 0.35f; }
            bool outdoors = map.Key == "world";
            bool second = (regenClock += dt) >= 1f;
            if (second) regenClock -= 1f;
            foreach (var f in foes)
            {
                var e = f.E;
                if (!e.Live) { e.From = e.To = new Num.Vector2(e.X, e.Z); e.Live = true; e.AtkCd = 1f; e.RangedCd = 2f; }
                e.From = e.To;
                e.AtkCd -= dt; e.RangedCd -= dt;
                if (second && e.Awake && e.Has(Trait.Regen) && e.Hp < e.MaxHp) e.Hp = Mathf.Min(e.MaxHp, e.Hp + Mathf.Max(2, e.MaxHp / 40));
                var pos = V(e.To);
                var (tpos, who) = Target(e, you);   // you, or whichever of your companions is nearest
                int tx = Mathf.RoundToInt(tpos.x), tz = Mathf.RoundToInt(tpos.y);
                float d = Vector2.Distance(tpos, pos);

                if (!e.Has(Trait.Still))
                {
                    if (!e.Awake)
                    {
                        if (look && d <= (outdoors ? 6f : 7f) && map.LineOfSight(e.X, e.Z, tx, tz))
                        {
                            e.Awake = true;
                            if (e.Has(Trait.Boss)) { Sounds.Play(Snd.Roar, 1f, 0f); BossSpiel(e); }
                            else BattleCry(e, you, true);
                        }
                    }
                    else if (outdoors && d > 18f) { e.Awake = false; if (e.Def.Key == "oldgnasher") { e.Sink = 1f; e.SurfaceUntil = e.DiveUntil = 0f; } }
                }

                if (e.Awake && !e.Has(Trait.Still) && time >= e.FrozenUntil)   // a frost scroll holds it still
                {
                    bool los = map.LineOfSight(e.X, e.Z, tx, tz);
                    HoundTrail(e);   // lava hounds leave fire behind them
                    if (e.Has(Trait.Boss) && BossThink(e, dt, tpos, d, los)) { e.X = Mathf.RoundToInt(e.To.X); e.Z = Mathf.RoundToInt(e.To.Y); Show(f, you, dt); continue; }
                    float reach = 0.42f + e.Def.Size * 0.38f + 0.27f;
                    if (e.Has(Trait.Ranged) && los && d > 2f && d < 8.5f && e.RangedCd <= 0)
                    {
                        e.RangedCd = 3f + (float)rng.NextDouble();
                        e.AttackAt = time;
                        if (who != null) EnemyRanged(e, you, tpos, false, who);
                        else if (Me != null && !Me.Dead) EnemyRanged(e, you);
                    }
                    if (d > reach * 0.95f)
                    {
                        var goal = tpos;
                        if (!los && FlowStep(e.X, e.Z) is Vector2 step) goal = step;
                        var dir = goal - pos;
                        if (dir.sqrMagnitude > 1e-4f) dir.Normalize();
                        if (e.Has(Trait.Erratic))
                        {
                            float wob = Mathf.Sin(time * 3.1f + f.Seed * 1.7f + e.Def.Size * 9f) * 1.1f;
                            dir = new Vector2(dir.x * Mathf.Cos(wob) - dir.y * Mathf.Sin(wob), dir.x * Mathf.Sin(wob) + dir.y * Mathf.Cos(wob));
                        }
                        float speed = e.Has(Trait.Slow) ? 1.1f : e.Has(Trait.Fast) ? 3.1f : e.Has(Trait.Flying) ? 2.4f : 2.0f;
                        if (e.Has(Trait.Boss)) speed *= 0.9f * BossHaste(e);
                        // A little space between foes, so a pack spreads out around you.
                        var push = Vector2.zero;
                        foreach (var o in foes)
                        {
                            if (o == f) continue;
                            var away = pos - V(o.E.To);
                            float dd = away.magnitude;
                            if (dd > 0.001f && dd < 0.55f) push += away / dd * (0.55f - dd) * 2.5f;
                        }
                        var delta = (dir * speed + push) * dt;
                        var np = Slide(pos, delta, b => HitsWall(b, 0.24f) || Vector2.Distance(b, tpos) < reach * 0.9f && Vector2.Distance(b, tpos) < Vector2.Distance(pos, tpos));
                        e.To = N(np);
                    }
                    else if (e.AtkCd <= 0)
                    {
                        e.AtkCd = (e.Has(Trait.Slow) ? 2f : 1.35f) / (e.Has(Trait.Boss) ? BossHaste(e) : 1f);
                        e.AttackAt = time;
                        if (who != null) StrikeMate(e, who);
                        else if (Me != null && !Me.Dead) StrikeYou(e, you);
                    }
                    e.X = Mathf.RoundToInt(e.To.X); e.Z = Mathf.RoundToInt(e.To.Y);
                }
                Show(f, you, dt);
            }
        }

        void Tell(string s)
        {
            if (time - toldAt < 4f) return;
            toldAt = time;
            say(s);
        }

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
            return bx < 0 ? (Vector2?)null : new Vector2(bx, bz);
        }

        bool HitsWall(Vector2 p, float r)
        {
            int x0 = Mathf.FloorToInt(p.x - r + 0.5f), x1 = Mathf.FloorToInt(p.x + r + 0.5f);
            int z0 = Mathf.FloorToInt(p.y - r + 0.5f), z1 = Mathf.FloorToInt(p.y + r + 0.5f);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if (map.Walkable(x, z)) continue;
                    float cx = Mathf.Clamp(p.x, x - 0.5f, x + 0.5f), cz = Mathf.Clamp(p.y, z - 0.5f, z + 0.5f);
                    if ((p.x - cx) * (p.x - cx) + (p.y - cz) * (p.y - cz) < r * r) return true;
                }
            return false;
        }

        static Vector2 Slide(Vector2 p, Vector2 delta, System.Func<Vector2, bool> blocked)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / 0.15f));
            var step = delta / n;
            for (int i = 0; i < n; i++)
            {
                var nx = new Vector2(p.x + step.x, p.y);
                if (!blocked(nx)) p = nx;
                var nz = new Vector2(p.x, p.y + step.y);
                if (!blocked(nz)) p = nz;
            }
            return p;
        }

        /// <summary>A creature's figure, made when you come near and dropped when you're far.</summary>
        void Show(Foe f, Vector2 you, float dt)
        {
            var e = f.E;
            var at = V(e.To);
            float d = Vector2.Distance(at, you);
            if (f.Fig == null && f.Stand == null)
            {
                if (d > ShowFoesWithin) return;
                MakeFigure(e.Def.Key, e.Def.Size, out f.Fig, out f.Stand);
                f.Last = at;
            }
            else if (d > HideFoesBeyond)
            {
                f.Fig?.Destroy(); f.Fig = null;
                if (f.Stand != null) { if (Application.isPlaying) Object.Destroy(f.Stand); else Object.DestroyImmediate(f.Stand); }
                f.Stand = null; f.Turned = false;
                return;
            }
            float y = shape.WalkHeight(at.x, at.y);
            if (e.Has(Trait.Flying)) y += 0.55f - e.Def.Size / 2f + Mathf.Sin(time * 6f + f.Seed * 3f + e.Def.Size * 5f) * 0.07f;
            if (e.Def.Key == "oldgnasher") { y -= e.Sink * 1.6f; f.Fig?.Root.SetActive(e.Sink < 0.95f); }
            float yaw = Facing(ref f.Yaw, ref f.Turned, V(e.From), at, at, you, true, dt);
            Place(f.Fig, f.Stand, GameSpace.ToUnity(at, y), yaw, e.Def.Size);
            f.Fig?.Animate(e.Has(Trait.Flying) ? 0f : Vector2.Distance(at, f.Last), dt, time - e.AttackAt);
            if (e.Hurt > 0f) e.Hurt = Mathf.Max(0f, e.Hurt - dt);
            Flinch(f.Fig, f.Stand, e.Hurt / 0.3f, yaw);
            f.Last = at;
        }

        /// <summary>True if stepping from a to b pushes you into someone (moving away is always allowed).</summary>
        public bool Blocks(Vector2 a, Vector2 b, float r)
        {
            foreach (var f in foes)
            {
                var at = V(f.E.To);
                float rr = r + Radius(f.E) * 0.8f;
                float db = (b - at).sqrMagnitude;
                if (db < rr * rr && db < (a - at).sqrMagnitude) return true;
            }
            float nt = Ease(npcAnim);
            foreach (var p in people)
            {
                var at = Vector2.Lerp(V(p.N.From), V(p.N.To), nt);
                float rr = r + 0.22f;
                float db = (b - at).sqrMagnitude;
                if (db < rr * rr && db < (a - at).sqrMagnitude) return true;
            }
            return false;
        }

        /// <summary>The nearest person within reach, for E.</summary>
        public Npc PersonNear(Vector2 you, float reach)
        {
            Npc best = null;
            float bd = reach;
            float nt = Ease(npcAnim);
            foreach (var p in people)
            {
                float d = Vector2.Distance(Vector2.Lerp(V(p.N.From), V(p.N.To), nt), you);
                if (d < bd) { bd = d; best = p.N; }
            }
            return best;
        }

        /// <summary>What someone says when you talk to them (shops, the inn and hiring aren't in the Unity version yet).</summary>
        /// <summary>Creatures you can see from where you stand (within 8 squares), for the map.</summary>
        public IEnumerable<(int x, int z, bool boss)> SeenFoes(Vector2 you)
        {
            int px = Mathf.RoundToInt(you.x), pz = Mathf.RoundToInt(you.y);
            foreach (var f in foes)
            {
                var e = f.E;
                if (Mathf.Abs(e.X - px) + Mathf.Abs(e.Z - pz) <= 8 && map.LineOfSight(px, pz, e.X, e.Z)) yield return (e.X, e.Z, e.Has(Trait.Boss));
            }
        }

        /// <summary>Everyone in the street, and the point just over their head (Unity space).</summary>
        public IEnumerable<(Npc who, Vector3 head)> Heads()
        {
            float nt = Ease(npcAnim);
            foreach (var p in people)
            {
                var at = Vector2.Lerp(V(p.N.From), V(p.N.To), nt);
                yield return (p.N, GameSpace.ToUnity(at, shape.WalkHeight(at.x, at.y) + 1.35f));
            }
        }

        public static string Talk(Npc n, GameMap map)
        {
            string line;
            switch (n.Role)
            {
                case NpcRole.Innkeeper: line = "A warm bed and a hot meal, friend. Rest here and your deeds will be remembered."; break;
                case NpcRole.Shopkeeper: line = "Welcome! Have a look around."; break;
                case NpcRole.Priest: line = "May the light keep you on the road."; break;
                case NpcRole.Recruit: line = $"Looking for a sword arm? {n.HirePrice} gold and I'm yours."; break;
                case NpcRole.Ferryman: line = n.Port != null ? $"I can take you across to {n.Port.Name}." : "Need a boat?"; break;
                case NpcRole.Captain: line = "The Shattered Isles lie past the reef. Bring me the seal and we sail."; break;
                case NpcRole.Boatman: line = n.Landing != null ? $"Hop in. I can row you to {n.Landing.Name}." : "Hop in."; break;
                default:
                    line = n.Lines != null && n.Lines.Length > 0 ? n.Lines[n.LineIndex++ % n.Lines.Length] : "Good day to you.";
                    break;
            }
            return $"{n.Name}: \"{line}\"";
        }

        // ------------------------------------------------------------------ fighting (GamePlay.cs)

        /// <summary>You, in a fight. Null when nobody is playing (WorldShots): then blows land on nobody.</summary>
        public Fighter Me;
        /// <summary>Called when you fall, with what killed you.</summary>
        public System.Action<string> Slain;
        /// <summary>Called whenever a creature dies (for the quests).</summary>
        public System.Action<Enemy> Killed;
        /// <summary>Numbers and words floating up from where a blow landed (Unity position, text, colour, when).</summary>
        public readonly List<(Vector3 at, string text, Color colour, float born)> Floats = new List<(Vector3, string, Color, float)>();
        public float Time => time;
        public float YouHurtAt { get; private set; } = -10f;

        static readonly Color Grey = new Color(0.75f, 0.75f, 0.75f), Gold = new Color(1f, 0.82f, 0.3f), Hurt = new Color(1f, 0.35f, 0.3f);

        void Float(Vector2 game, float above, string text, Color c)
        {
            Floated?.Invoke(new Vector3(game.x, above, game.y), text, c);
            Floats.Add((GameSpace.ToUnity(game, shape.WalkHeight(game.x, game.y) + above), text, c, time));
            if (Floats.Count > 24) Floats.RemoveAt(0);
        }

        static float LabelHeight(Enemy e) => Mathf.Min(0.95f, e.Def.Size * 0.85f) + 0.25f;

        /// <summary>
        /// Your melee swing (Realtime.PrimaryAttack): everything within arm's reach and roughly in front of you; a
        /// warrior's blow cleaves through all of them, anyone else's lands on the nearest. Returns how many were in reach.
        /// </summary>
        public int Swing(Vector2 you, Vector2 facing, float bodyRadius)
        {
            if (Me == null || Me.Dead) return 0;
            var inReach = new List<(Foe f, float d)>();
            foreach (var f in foes)
            {
                if (!f.E.Live) continue;
                var d = V(f.E.To) - you;
                float len = d.magnitude, reach = 0.6f + f.E.Def.Size * 0.4f + bodyRadius;
                if (len <= reach && (len < 0.25f || Vector2.Dot(d / len, facing) > 0.3f)) inReach.Add((f, len));
            }
            inReach.Sort((a, b) => a.d.CompareTo(b.d));
            if (Me.Class == PartyClass.Warrior) foreach (var (f, _) in inReach) YouStrike(f);
            else if (inReach.Count > 0) YouStrike(inReach[0].f);
            return inReach.Count;
        }

        void YouStrike(Foe f)
        {
            var e = f.E;
            e.Awake = true;
            double miss = Mathf.Min(0.4f, 0.08f + Mathf.Max(0, e.Level - Me.Level) * 0.03f);
            if (rng.NextDouble() < miss) { Float(V(e.To), LabelHeight(e), "miss", Grey); return; }
            if (e.Def.Key == "banditlord" && e.Phase >= 1 && rng.NextDouble() < 0.25) { Float(V(e.To), LabelHeight(e), "parry", Grey); say("The Bandit Lord parries your blow!"); return; }
            int dmg = Fighter.Damage(Me.Attack, e.Armor, rng);
            bool crit = rng.NextDouble() < 0.1;
            if (crit) { dmg *= 2; Sounds.Play(Snd.Crit, 0.7f); }
            HurtFoe(f, dmg, crit ? Gold : Color.white, Sounds.MeleeHit(Me.Class));
        }

        /// <summary>A blow, arrow or spell lands (GamePlay.HurtEnemy).</summary>
        void HurtFoe(Foe f, int dmg, Color c, Snd impact = Snd.Hit)
        {
            var e = f.E;
            if (!foes.Contains(f)) return;
            if (Submerged(e)) { Tell("Old Gnasher is under the water, out of reach!"); return; }
            e.Awake = true;
            e.Hp -= dmg;
            e.Hurt = 0.3f;
            Float(V(e.To), LabelHeight(e), dmg.ToString(), c);
            Sounds.Play(impact, 0.8f);
            if (e.Hp > 0) BossHurt(e);
            if (e.Hp <= 0) Kill(f);
        }

        void Kill(Foe f)
        {
            var e = f.E;
            map.Enemies.Remove(e);
            foes.Remove(f);
            Fall(f);
            Me.Kills++;
            bool boss = e.Has(Trait.Boss);
            Sounds.Play(Sounds.Death(e), boss ? 1f : 0.85f, 0.08f, boss ? 0.75f : 1.2f - e.Def.Size * 0.3f);
            if (e.Def.Key == "oldgnasher") (e.X, e.Z) = GnasherShore(e);   // his treasure washes up on the shore
            int g = e.Def.GoldMax > 0 ? rng.Next(e.Def.GoldMin, e.Def.GoldMax + 1) : 0;
            if (g > 0)
            {
                var it = new Item { Kind = ItemKind.Gold, X = e.X, Z = e.Z, Amount = g };
                map.Items.Add(it);
                things.Add(new Thing { It = it, Go = ItemObject(it) });
            }
            int gain = Bestiary.XpFor(e, Me.Level);
            string level = Me.GainXp(gain);
            if (level != null) Sounds.Play(Snd.LevelUp, 1f, 0f);
            string told = $"The {e.Name} is slain! (+{gain} xp)";
            if (e.Has(Trait.Boss))
            {
                Me.Flags.Add("slain:" + e.Def.Key);   // saved the next time you rest
                Sounds.Play(Snd.Victory, 1f, 0f);
                if (!BossReward(e)) told += $" With the {e.Name} dead, {map.Place?.Name ?? "this place"} falls quiet.";
            }
            say(level != null ? told + " " + level : told);
            if (FoeGem(e) is string gem) say(gem);
            if (e.Def.Key == "firecrystal") BossReward(e);   // its own news, after the kill's
            Killed?.Invoke(e);
        }

        /// <summary>A creature's blow at you (GamePlay.EnemyAttack): it misses one time in ten.</summary>
        void StrikeYou(Enemy e, Vector2 you)
        {
            Sounds.Play(Sounds.Attack(e), 0.85f, 0.08f, 1.2f - e.Def.Size * 0.3f);
            BattleCry(e, you, false);
            if (rng.NextDouble() < 0.1) { Float(you, 1.05f, "miss", Grey); return; }
            int dmg = Fighter.Damage(e.Atk, Me.Defense, rng);
            if (e.Def.Key == "wraithlord" && e.Hp < e.MaxHp) e.Hp = Mathf.Min(e.MaxHp, e.Hp + Mathf.Max(1, dmg / 2));   // LifeDrain
            HurtYou(e, you, dmg);
        }

        // ------------------------------------------------------------------ things lying about

        void UpdateThings(Vector2 you)
        {
            foreach (var t in things)
            {
                if (t.Go == null) continue;
                var it = t.It;
                float g = shape.WalkHeight(it.X, it.Z);
                bool hover = it.Kind == ItemKind.Potion || it.Kind == ItemKind.FireScroll || it.Kind == ItemKind.Arrows || it.Kind == ItemKind.Seal;
                if (!hover) continue;
                float bob = 0.05f + Mathf.Sin(time * 2.5f + it.X) * 0.03f + (it.Kind == ItemKind.Seal ? 0.05f : 0f);
                float spin = (time * 1.2f + it.X * 1.7f + it.Z) * Mathf.Rad2Deg;
                t.Go.transform.SetPositionAndRotation(GameSpace.ToUnity(it.X, g + bob, it.Z), Quaternion.Euler(0f, spin, 0f));
            }
        }

        /// <summary>Picks up whatever lies on a square: gold, potions, arrows and scrolls are counted (gear and the bag aren't ported yet).</summary>
        /// <summary>For the player: a floating number over you (a meal's healing).</summary>
        public void FloatAt(Vector2 at, string text, Color c) => Float(at, 1.05f, text, c);

        /// <summary>A chest (GamePlay.OpenChest): gold, and now and then supplies, food, a gem or a piece of gear.</summary>
        string OpenChest()
        {
            int tier = Mathf.Max(1, map.Tier);
            var found = new List<string>();
            int g = rng.Next(10, 31) * tier;
            Me.Gold += g;
            found.Add($"{g} gold");
            void Stack(ref int have, string what)
            {
                if (Me.Fits(have)) { have++; found.Add(what); }
                else found.Add($"{what}, but your bag is full so you leave it");
            }
            if (rng.NextDouble() < 0.35) Stack(ref Me.Potions, "a healing potion");
            if (rng.NextDouble() < 0.2)
            {
                int took = Mathf.Min(8, Fighter.QuiverSize - Me.Arrows);
                Me.Arrows += took;
                found.Add(took == 8 ? "8 arrows" : took > 0 ? $"{took} arrows (your quiver is now full)" : "8 arrows, but your quiver is full so you leave them");
            }
            if (rng.NextDouble() < 0.15) Stack(ref Me.FireScrolls, "a fire scroll");
            if (rng.NextDouble() < 0.1) Stack(ref Me.ThunderScrolls, "a thunder scroll");
            if (rng.NextDouble() < 0.07) Stack(ref Me.Elixirs, "an elixir");
            if (rng.NextDouble() < 0.3) found.Add(Me.FindGood(Fighter.RandomFood(rng), rng.Next(1, 3)));
            if (rng.NextDouble() < 0.25) found.Add(Me.FindGood(Fighter.RandomGem(tier, rng)));
            if (rng.NextDouble() < 0.2 && map.Place != null)
            {
                var pool = Shops.Stock(BuildingKind.Weapons, map.Place).Concat(Shops.Stock(BuildingKind.Armor, map.Place))
                    .Concat(Shops.Stock(BuildingKind.Magic, map.Place).Where(s => s.Ware == Ware.Weapon)).ToList();
                if (pool.Count > 0)
                {
                    var gear = GearItem.From(pool[rng.Next(pool.Count)]);
                    if (Me.BagFree > 0) { Me.Bag.Add(gear); found.Add($"a {gear.Name} (in your bag)"); }
                    else found.Add($"a {gear.Name}, but your bag is full so you leave it");
                }
            }
            if (found.Count >= 3) Sounds.Play(Snd.Treasure, 0.6f, 0f);   // a good haul
            return $"You open the chest: {string.Join(", ", found)}.";
        }

        /// <summary>Now and then a fallen foe had a gem on it; a boss always does, and a good one (GameGoods.FoeGem).</summary>
        string FoeGem(Enemy e)
        {
            bool boss = e.Has(Trait.Boss);
            if (!boss && rng.NextDouble() >= 0.06) return null;
            var gem = Fighter.RandomGem(Mathf.Max(1, map.Tier) + (boss ? 2 : 0), rng);
            if (Me.Gain(gem) > 0) { Sounds.Play(Snd.Treasure, 0.5f, 0f); return $"The {e.Name} was carrying {Fighter.GoodPlural(gem, 1)}!"; }
            return $"The {e.Name} had {Fighter.GoodPlural(gem, 1)}, but your bag is full.";
        }

        /// <summary>Picks up whatever lies on this square.</summary>
        public void PickUp(int x, int z)
        {
            for (int i = things.Count - 1; i >= 0; i--)
            {
                var t = things[i];
                if (t.It.X != x || t.It.Z != z) continue;
                map.Items.Remove(t.It);
                if (t.It.Id >= 0) map.Delta.Taken.Add(t.It.Id);
                if (t.Go != null) { if (Application.isPlaying) Object.Destroy(t.Go); else Object.DestroyImmediate(t.Go); }
                things.RemoveAt(i);
                Sounds.Play(t.It.Kind switch { ItemKind.Potion => Snd.BottleClink, ItemKind.Gold => Snd.CoinJingle, ItemKind.Arrows => Snd.ArrowRattle, ItemKind.FireScroll => Snd.ScrollRustle, ItemKind.Chest => Snd.ChestOpen, _ => Snd.Treasure }, 1f, 0.04f);
                switch (t.It.Kind)
                {
                    case ItemKind.Potion: if (Me != null) Me.Potions++; say("You find a healing potion."); break;
                    case ItemKind.Gold: if (Me != null) Me.Gold += t.It.Amount; say($"You pick up {t.It.Amount} gold."); break;
                    case ItemKind.Arrows: if (Me != null) Me.Arrows += t.It.Amount; say($"You find {t.It.Amount} arrows."); break;
                    case ItemKind.FireScroll: if (Me != null) Me.FireScrolls++; say("You find a fire scroll."); break;
                    case ItemKind.Seal: say("You have the Captain's Seal!"); break;
                    case ItemKind.Chest:
                        if (Me != null) say(OpenChest());
                        break;
                }
            }
        }

        static Material[] itemMats;
        static readonly Dictionary<ItemKind, Mesh> itemMeshes = new Dictionary<ItemKind, Mesh>();
        const int IPotion = Surfaces.Count, IPaper = Surfaces.Count + 1, Count = Surfaces.Count + 2;

        GameObject ItemObject(Item it)
        {
            if (itemMats == null)
            {
                var basic = Surfaces.Make(map);
                itemMats = new Material[Count];
                System.Array.Copy(basic, itemMats, Surfaces.Count);
                var red = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Potion" };
                red.SetColor("_BaseColor", new Color(0.7f, 0.05f, 0.08f));
                red.SetFloat("_Smoothness", 0.95f);
                red.EnableKeyword("_EMISSION");
                red.SetColor("_EmissionColor", new Color(0.5f, 0.02f, 0.04f));
                itemMats[IPotion] = red;
                var paper = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Parchment" };
                paper.SetColor("_BaseColor", new Color(0.86f, 0.78f, 0.6f));
                paper.SetFloat("_Smoothness", 0.1f);
                itemMats[IPaper] = paper;
            }
            if (!itemMeshes.TryGetValue(it.Kind, out var mesh) || mesh == null) itemMeshes[it.Kind] = mesh = ItemMesh(it.Kind);
            var go = new GameObject(it.Kind.ToString());
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = itemMats;
            r.shadowCastingMode = ShadowCastingMode.On;
            float g = shape.WalkHeight(it.X, it.Z);
            float turn = Hashing.Rand01(it.X, it.Z, 72) * 360f;
            if (it.Kind == ItemKind.Chest)
            {
                // Square to the grid, the lock facing open floor rather than a wall.
                int first = (int)(Hashing.Rand01(it.X, it.Z, 71) * 4), d = first;
                for (int k = 0; k < 4; k++)
                {
                    d = (first + k) % 4;
                    if (!Tiles.IsBlock(map.Get(it.X + Dirs.DX[d], it.Z + Dirs.DZ[d]))) break;
                }
                turn = GameSpace.YawOf(new Vector2(Dirs.DX[d], Dirs.DZ[d]));
            }
            go.transform.SetPositionAndRotation(GameSpace.ToUnity(it.X, g, it.Z), Quaternion.Euler(0f, turn, 0f));
            return go;
        }

        /// <summary>The things, modelled facing +z (the lock of a chest) in Unity's own axes.</summary>
        static Mesh ItemMesh(ItemKind kind)
        {
            var mb = new MeshBuilder(Count);
            switch (kind)
            {
                case ItemKind.Potion:
                    LevelBuilder.Lathe(mb, Surfaces.Bottle, Vector3.zero, new[] { 0.05f, 0.075f, 0.08f, 0.07f, 0.03f, 0.022f, 0.022f }, new[] { 0f, 0.03f, 0.08f, 0.13f, 0.16f, 0.19f, 0.22f }, 14, false);
                    LevelBuilder.Lathe(mb, IPotion, Vector3.up * 0.004f, new[] { 0.045f, 0.069f, 0.074f, 0.064f }, new[] { 0f, 0.03f, 0.08f, 0.12f }, 14);
                    LevelBuilder.Lathe(mb, Surfaces.Planks, Vector3.up * 0.2f, new[] { 0.018f, 0.02f }, new[] { 0f, 0.05f }, 8);
                    break;
                case ItemKind.FireScroll:
                    mb.Tube(IPaper, new Vector3(-0.13f, 0.05f, 0), new Vector3(0.13f, 0.05f, 0), 0.04f, 0.04f, 12, 0f, 1);
                    mb.Tube(IPotion, new Vector3(-0.02f, 0.05f, 0), new Vector3(0.02f, 0.05f, 0), 0.043f, 0.043f, 12, 0f, 2);
                    mb.Tube(Surfaces.Beam, new Vector3(-0.16f, 0.05f, 0), new Vector3(-0.13f, 0.05f, 0), 0.015f, 0.015f, 6, 0f, 3);
                    mb.Tube(Surfaces.Beam, new Vector3(0.13f, 0.05f, 0), new Vector3(0.16f, 0.05f, 0), 0.015f, 0.015f, 6, 0f, 4);
                    break;
                case ItemKind.Arrows:
                    mb.Tube(Surfaces.DoorWood, new Vector3(0, 0, 0), new Vector3(0.02f, 0.3f, 0), 0.05f, 0.055f, 10, 0f, 1);
                    for (int i = 0; i < 5; i++)
                    {
                        var at = new Vector3(Mathf.Cos(i * 1.3f) * 0.025f + 0.02f, 0.28f, Mathf.Sin(i * 1.3f) * 0.025f);
                        mb.Tube(Surfaces.Beam, at, at + new Vector3(0.005f, 0.12f, 0), 0.005f, 0.005f, 4, 0f, i);
                        mb.Box(Surfaces.Linen, at + new Vector3(0.005f, 0.1f, 0), new Vector3(0.004f, 0.05f, 0.03f), i * 40f);
                    }
                    break;
                case ItemKind.Seal:
                    LevelBuilder.Lathe(mb, Surfaces.Brass, Vector3.zero, new[] { 0.1f, 0.1f, 0.085f, 0.0f }, new[] { 0f, 0.025f, 0.03f, 0.03f }, 20, false);
                    LevelBuilder.Lathe(mb, IPotion, Vector3.up * 0.03f, new[] { 0.05f, 0.04f, 0f }, new[] { 0f, 0.006f, 0.008f }, 16, false);
                    break;
                case ItemKind.Gold:
                    for (int i = 0; i < 9; i++)
                    {
                        float a = i * 2.4f, r = i == 0 ? 0f : 0.05f + (i % 3) * 0.025f;
                        var at = new Vector3(Mathf.Cos(a) * r, (i == 0 ? 0.02f : 0f) + (i % 2) * 0.006f, Mathf.Sin(a) * r);
                        LevelBuilder.Lathe(mb, Surfaces.Brass, at, new[] { 0.032f, 0.032f }, new[] { 0f, 0.008f }, 12);
                    }
                    LevelBuilder.Lathe(mb, Surfaces.Cloth, new Vector3(0.06f, 0f, -0.06f), new[] { 0.05f, 0.065f, 0.05f, 0.02f, 0.03f }, new[] { 0f, 0.04f, 0.09f, 0.11f, 0.13f }, 10);
                    break;
                case ItemKind.Chest:
                    mb.Box(Surfaces.DoorWood, new Vector3(0, 0.14f, 0), new Vector3(0.56f, 0.28f, 0.38f));
                    HalfDrum(mb, Surfaces.DoorWood, -0.28f, 0.28f, 0.28f, 0.19f, 10);
                    foreach (float x in new[] { -0.2f, 0.2f })
                    {
                        mb.Box(Surfaces.Iron, new Vector3(x, 0.14f, 0), new Vector3(0.04f, 0.285f, 0.39f));
                        HalfDrum(mb, Surfaces.Iron, x - 0.02f, x + 0.02f, 0.28f, 0.2f, 10);
                    }
                    mb.Box(Surfaces.Brass, new Vector3(0, 0.27f, 0.195f), new Vector3(0.07f, 0.09f, 0.02f));
                    break;
            }
            return mb.ToMesh(kind.ToString());
        }

        /// <summary>A smooth half-drum lying along x from x0 to x1, its flat side down at height y (a chest lid), with closed ends.</summary>
        static void HalfDrum(MeshBuilder mb, int sub, float x0, float x1, float y, float r, int sides)
        {
            Vector3 P(float x, int i) { float a = i * Mathf.PI / sides; return new Vector3(x, y + r * Mathf.Sin(a), r * Mathf.Cos(a)); }
            int start = mb.VertexCount;
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI / sides;
                var n = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a));
                mb.Vertex(P(x0, i), n, new Vector2(0f, i / (float)sides));
                mb.Vertex(P(x1, i), n, new Vector2(x1 - x0, i / (float)sides));
            }
            for (int i = 0; i < sides; i++)
            {
                int a = start + i * 2, b = a + 1, c = a + 2, d = a + 3;
                mb.Tri(sub, a, b, c); mb.Tri(sub, b, d, c);
            }
            foreach (float x in new[] { x0, x1 })
            {
                var n = new Vector3(Mathf.Sign(x - (x0 + x1) * 0.5f), 0f, 0f);
                int centre = mb.Vertex(new Vector3(x, y, 0f), n, new Vector2(0.5f, 0f));
                int ring = mb.VertexCount;
                for (int i = 0; i <= sides; i++) mb.Vertex(P(x, i), n, new Vector2(0.5f + 0.5f * Mathf.Cos(i * Mathf.PI / sides), Mathf.Sin(i * Mathf.PI / sides)));
                for (int i = 0; i < sides; i++)
                    if (n.x > 0) mb.Tri(sub, centre, ring + i + 1, ring + i);
                    else mb.Tri(sub, centre, ring + i, ring + i + 1);
            }
        }

        static GameObject CrystalObject(float size)
        {
            var mb = new MeshBuilder(Surfaces.Count);
            for (int i = 0; i < 6; i++)
            {
                float a = i * 1.05f;
                var dir = (Vector3.up * 1.6f + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (i == 0 ? 0f : 0.6f)).normalized;
                float len = size * (i == 0 ? 1f : 0.55f);
                mb.Tube(Surfaces.Fire, Vector3.zero, dir * len, size * 0.12f, 0.01f, 6, 0f, i);
            }
            var go = new GameObject("firecrystal");
            go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh("Fire crystal");
            var mats = Surfaces.Make(new GameMap { Style = MapStyle.Dungeon });
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            var l = new GameObject("Glow").AddComponent<Light>();
            l.transform.SetParent(go.transform, false);
            l.transform.localPosition = Vector3.up * size * 0.5f;
            l.type = LightType.Point;
            l.color = new Color(1f, 0.5f, 0.2f);
            l.intensity = 1.2f;
            l.range = 3f;
            return go;
        }
    }
}
