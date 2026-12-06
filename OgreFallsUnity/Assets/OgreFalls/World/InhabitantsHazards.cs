using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Num = System.Numerics;

namespace OgreFalls.World
{
    /// <summary>
    /// The Isles' bosses' own moves, and what they leave behind:
    /// burning ground (GameCinder.cs: lava hounds' trails and the Cinder Queen's spit of liquid fire),
    /// Old Gnasher (GameGnasher.cs: lurking in his stretch of sea, rising to bite and spit, diving out of reach),
    /// Morvanna (GameForge.cs: stepping out beside her fire crystals, and the titan's fists once she's desperate),
    /// and the chill of frost wisps and Jarl Hrimfang (you walk slowly for a moment).
    /// </summary>
    sealed partial class Inhabitants
    {
        // ------------------------------------------------------------------ burning ground

        sealed class Burn { public Vector2 At; public float Life; public GameObject Go; }
        readonly List<Burn> burns = new List<Burn>();
        float burnTick;
        const float BurnRadius = 0.5f;

        /// <summary>Until when you're chilled (walking slowly): frost wisps' and Hrimfang's ice.</summary>
        public float ChilledUntil { get; private set; } = -10f;
        public bool Chilled => time < ChilledUntil;

        /// <summary>Set by the player: pushes you along the ground (Old Gnasher's spout knocks you back).</summary>
        public System.Action<Vector2> Shove;

        void Chill(Vector2 you, float secs)
        {
            if (!Chilled) { say("You are chilled to the bone! You move slowly."); Float(you, 1.1f, "chilled", Frost); }
            ChilledUntil = Mathf.Max(ChilledUntil, time + secs);
        }

        /// <summary>Sets the ground alight for a few seconds, unless it's a wall or water.</summary>
        void Ignite(Vector2 at, float secs)
        {
            int x = Mathf.RoundToInt(at.x), z = Mathf.RoundToInt(at.y);
            if (!map.In(x, z) || !map.Walkable(x, z)) return;
            var old = burns.Find(b => Vector2.Distance(b.At, at) < 0.35f);
            if (old != null) { old.Life = Mathf.Max(old.Life, secs); return; }
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = "Burning ground";
            go.transform.SetParent(root, false);
            go.transform.position = GameSpace.ToUnity(at, shape.WalkHeight(at.x, at.y) + 0.02f);
            go.transform.localScale = new Vector3(BurnRadius * 2f, 0.01f, BurnRadius * 2f);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = ShotMat("fireball");
            r.shadowCastingMode = ShadowCastingMode.Off;
            var l = new GameObject("Glow").AddComponent<Light>();
            l.transform.SetParent(go.transform, false);
            l.transform.localPosition = Vector3.up * 20f;   // 0.2 above the ground (the disc is squashed to 0.01)
            l.type = LightType.Point;
            l.color = new Color(1f, 0.45f, 0.15f);
            l.intensity = 1.5f;
            l.range = 2f;
            burns.Add(new Burn { At = at, Life = secs, Go = go });
        }

        internal int Burning => burns.Count;
        internal int FistsCalled;

        bool InFire(Vector2 p) => burns.Exists(b => Vector2.Distance(b.At, p) < BurnRadius);

        /// <summary>Burns out old patches and, twice a second, hurts whoever stands in one.</summary>
        void UpdateBurns(float dt, Vector2 you)
        {
            for (int i = burns.Count - 1; i >= 0; i--)
            {
                var b = burns[i];
                b.Life -= dt;
                if (b.Go != null) b.Go.transform.localScale = new Vector3(BurnRadius * 2f, 0.01f, BurnRadius * 2f) * Mathf.Clamp01(b.Life * 2f + 0.3f);
                if (b.Life > 0) continue;
                if (b.Go != null) { if (Application.isPlaying) Object.Destroy(b.Go); else Object.DestroyImmediate(b.Go); }
                burns.RemoveAt(i);
            }
            if (burns.Count == 0 || (burnTick -= dt) > 0) return;
            burnTick = 0.5f;
            int heat = Mathf.Max(4, (map.Tier > 0 ? map.Tier : Me?.Level ?? 1) / 2);
            if (Me != null && !Me.Dead && InFire(you) && !Me.Flags.Contains("cloak"))   // the Fireproof Cloak keeps it off you
            {
                int dmg = Mathf.Max(2, heat + rng.Next(3) - Me.Defense / 6);
                Tell($"The ground burns you! ({dmg} damage)");
                HurtYou(null, you, dmg, "the burning ground");
            }
            foreach (var m in mates.ToArray())
                if (InFire(V(m.C.To))) HurtMate(m.C, Mathf.Max(2, heat - m.C.Defense / 6));
        }

        /// <summary>A lava hound leaves fire where it runs.</summary>
        void HoundTrail(Enemy e)
        {
            if (e.Def.Key != "lavahound" || !e.Awake || time < e.TrailAt) return;
            e.TrailAt = time + 0.45f;
            Ignite(V(e.To), 2.6f);
        }

        /// <summary>The Cinder Queen rears up and spits liquid fire: at you, and a ring of the ground around you catches.</summary>
        void CinderSpit(Enemy e, Vector2 at, float d, bool los)
        {
            if (e.SpecialCd > 0 || !los || d > 7.5f) return;
            e.SpecialCd = e.Phase >= 1 ? 4.5f : 6f;
            e.AttackAt = time;
            e.RangedCd = Mathf.Max(e.RangedCd, 2f);
            say("The Cinder Queen rears up and spits liquid fire at you!");
            EnemyRanged(e, at, at, true);
            Ignite(at, 5f);
            int ring = e.Phase >= 1 ? 8 : 6;
            float r = e.Phase >= 1 ? 1.5f : 1.1f, turn = (float)rng.NextDouble() * Mathf.PI * 2f;
            for (int i = 0; i < ring; i++)
            {
                float a = turn + i * Mathf.PI * 2f / ring;
                Ignite(at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, 5f);
            }
            Flash(GameSpace.ToUnity(at, shape.WalkHeight(at.x, at.y) + 0.3f), new Color(1f, 0.5f, 0.2f), 0.6f);
        }

        // ------------------------------------------------------------------ Morvanna and the titan's fists

        readonly List<(Vector2 at, float when, int power)> fists = new List<(Vector2, float, int)>();

        /// <summary>Morvanna's turn: once furious she steps out beside a fire crystal; once desperate the titan's fists come.</summary>
        bool MorvannaThink(Enemy e, Vector2 you)
        {
            var crystals = map.Enemies.Where(c => c.Def.Key == "firecrystal").ToList();
            if (e.Phase >= 2 && crystals.Count > 0 && time >= e.TrailAt)
            {
                if (e.TrailAt == 0) say("The floor shudders. Far below, something vast is waking...");
                e.TrailAt = time + 5f;
                TitanFists(e, crystals.Count, you);
            }
            if (e.Phase < 1 || crystals.Count == 0 || e.SpecialCd > 0) return false;
            e.SpecialCd = e.Phase >= 2 ? 5f : 7f;
            var c = crystals.OrderByDescending(k => (V(k.To) - V(e.To)).sqrMagnitude).First();
            var toward = you - V(c.To);
            toward = toward.sqrMagnitude > 1e-4f ? toward.normalized : Vector2.right;
            foreach (float turn in new[] { 0f, 1f, -1f, 2f, -2f, 3f })
            {
                var dir = new Vector2(toward.x * Mathf.Cos(turn) - toward.y * Mathf.Sin(turn), toward.x * Mathf.Sin(turn) + toward.y * Mathf.Cos(turn));
                var spot = V(c.To) + dir * 1.1f;
                int x = Mathf.RoundToInt(spot.x), z = Mathf.RoundToInt(spot.y);
                if (!map.In(x, z) || !map.Walkable(x, z) || HitsWall(spot, 0.3f)) continue;
                Flash(FootOf(e) + Vector3.up * 0.5f, new Color(1f, 0.5f, 0.2f), 0.5f);
                e.From = e.To = N(spot);
                e.X = x; e.Z = z;
                Flash(FootOf(e) + Vector3.up * 0.5f, new Color(1f, 0.5f, 0.2f), 0.5f);
                Ignite(spot, 1.5f);
                say("The Ember Witch vanishes in a burst of flame, and steps out beside a fire crystal!");
                e.RangedCd = Mathf.Min(e.RangedCd, 0.5f);
                return true;
            }
            return false;
        }

        /// <summary>One fist for every crystal still burning: under you first, then under your companions.</summary>
        void TitanFists(Enemy e, int count, Vector2 you)
        {
            var bodies = new List<Vector2>();
            if (Me != null && !Me.Dead) bodies.Add(you);
            foreach (var m in mates) bodies.Add(V(m.C.To));
            FistsCalled += count;
            if (bodies.Count == 0) return;
            say(count == 1 ? "The stone glows red beneath you! A titan's fist is coming!" : $"The stone glows red in {count} places! The titan's fists are coming!");
            for (int i = 0; i < count; i++)
            {
                var at = bodies[i % bodies.Count] + new Vector2((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * (i < bodies.Count ? 0.3f : 2f);
                fists.Add((at, time + 1.4f, e.Atk + 10));
                Ignite(at, 1.4f);   // the glow before the blow
                Float(at, 0.6f, "!!", Hurt);
            }
        }

        void UpdateFists(Vector2 you)
        {
            for (int i = fists.Count - 1; i >= 0; i--)
            {
                var (at, when, power) = fists[i];
                if (time < when) continue;
                fists.RemoveAt(i);
                Flash(GameSpace.ToUnity(at, shape.WalkHeight(at.x, at.y) + 0.3f), new Color(1f, 0.45f, 0.15f), 0.5f);
                bool hit = false;
                if (Me != null && !Me.Dead && Vector2.Distance(you, at) < 1.2f)
                {
                    int dmg = Fighter.Damage(power, Me.Defense, rng);
                    say($"A titan's fist of molten stone bursts up beneath you! ({dmg} damage)");
                    HurtYou(null, you, dmg, "the titan's fist");
                    hit = true;
                }
                foreach (var m in mates.ToArray())
                    if (Vector2.Distance(V(m.C.To), at) < 1.2f) { HurtMate(m.C, Fighter.Damage(power, m.C.Defense, rng)); hit = true; }
                if (!hit) say("A titan's fist smashes up through the floor, and catches no one!");
            }
        }

        // ------------------------------------------------------------------ Old Gnasher

        bool gnasherChecked;

        /// <summary>Puts Old Gnasher in his sea, lurking, once you have the chart (and until he's slain).</summary>
        void EnsureGnasher()
        {
            if (gnasherChecked || Me == null || map.Key != "world") return;
            gnasherChecked = true;
            if (Me.Flags.Contains("slain:oldgnasher") || !Me.Flags.Contains("chart") || map.Enemies.Exists(e => e.Def.Key == "oldgnasher")) return;
            var sea = GnasherSea.For(map);
            var home = sea.Water.OrderBy(w => System.Math.Abs(w.x - sea.Reach.X) + System.Math.Abs(w.z - sea.Reach.Z)).ThenBy(w => w.x).ThenBy(w => w.z)
                .DefaultIfEmpty((x: sea.Reach.X, z: sea.Reach.Z)).First();
            var g = Add(Bestiary.Defs["oldgnasher"], new Vector2(home.x, home.z), 0);
            g.Sink = 1f;
        }

        bool Submerged(Enemy e) => e.Def.Key == "oldgnasher" && (e.Sink > 0.5f || !e.Awake);

        /// <summary>The water square by the shore nearest you, a little way out: where he rises to strike.</summary>
        Vector2 RiseSpot(GnasherSea sea, Vector2 target)
        {
            var shore = sea.Water
                .Where(w => Enumerable.Range(0, 4).Any(k => map.Walkable(w.x + Dirs.DX[k], w.z + Dirs.DZ[k])))
                .OrderBy(w => (new Vector2(w.x, w.z) - target).sqrMagnitude)
                .DefaultIfEmpty((x: sea.Reach.X, z: sea.Reach.Z)).First();
            var away = Vector2.zero;
            for (int k = 0; k < 4; k++)
                if (map.Walkable(shore.x + Dirs.DX[k], shore.z + Dirs.DZ[k])) away -= new Vector2(Dirs.DX[k], Dirs.DZ[k]);
            if (away.sqrMagnitude < 1e-4f) return new Vector2(shore.x, shore.z);
            away.Normalize();
            foreach (float o in new[] { 0.8f, 0.6f, 0.4f })
            {
                var at = new Vector2(shore.x, shore.z) + away * o;
                if (sea.InWater(at)) return at;
            }
            return new Vector2(shore.x, shore.z);
        }

        Vector2 SwimToward(GnasherSea sea, Vector2 from, Vector2 to, float step)
        {
            var dir = to - from;
            float len = dir.magnitude;
            if (len < 1e-4f) return from;
            var next = from + dir / len * Mathf.Min(step, len);
            if (sea.InWater(next)) return next;
            foreach (float turn in new[] { 0.7f, -0.7f, 1.4f, -1.4f })
            {
                var t = new Vector2(dir.x * Mathf.Cos(turn) - dir.y * Mathf.Sin(turn), dir.x * Mathf.Sin(turn) + dir.y * Mathf.Cos(turn)) / len;
                var n = from + t * step;
                if (sea.InWater(n)) return n;
            }
            return from;
        }

        /// <summary>Old Gnasher's turn. Always true: he never walks or strikes the ordinary way.</summary>
        bool GnasherThink(Enemy e, float dt, Vector2 you, float d)
        {
            var sea = GnasherSea.For(map);
            bool under = time < e.DiveUntil;
            e.Sink = Mathf.Clamp01(e.Sink + (under ? dt * 1.4f : -dt * 1.8f));
            if (under)
            {
                e.To = N(SwimToward(sea, V(e.To), RiseSpot(sea, you), 3.4f * dt));
                if (e.DiveUntil - time < dt * 1.5f)
                {
                    e.SurfaceUntil = time + (e.Phase >= 1 ? 4.5f : 6.5f);
                    say("Old Gnasher bursts out of the sea!");
                    Flash(FootOf(e) + Vector3.up * 0.3f, new Color(0.6f, 0.8f, 1f), 0.4f);
                    e.AtkCd = Mathf.Max(e.AtkCd, 0.6f);
                }
                return true;
            }
            if (e.SurfaceUntil <= 0) e.SurfaceUntil = time + 6.5f;   // just woke up
            if (time >= e.SurfaceUntil)
            {
                e.DiveUntil = time + (e.Phase >= 2 ? 1.8f : 2.5f);
                say("Old Gnasher dives beneath the waves. Watch the water!");
                return true;
            }
            if (e.Sink > 0.35f) return true;   // still rising

            var spot = RiseSpot(sea, you);
            if (Vector2.Distance(V(e.To), spot) > 0.3f) e.To = N(SwimToward(sea, V(e.To), spot, 1.3f * dt));
            if (d < 2.3f)   // a long neck: he strikes from the water at whoever's on the water's edge
            {
                if (e.AtkCd > 0) return true;
                e.AtkCd = e.Phase >= 1 ? 1.1f : 1.5f;
                e.AttackAt = time;
                if (Me != null && !Me.Dead) StrikeYou(e, you);
                return true;
            }
            if (d < 9f && e.RangedCd <= 0 && Me != null && !Me.Dead)
            {
                e.RangedCd = e.Phase >= 1 ? 2f : 3f;
                e.AttackAt = time;
                EnemyRanged(e, you);
                if (e.Phase >= 1)
                {
                    var side = you - V(e.To);
                    side = new Vector2(-side.y, side.x) * 0.12f;
                    EnemyRanged(e, you, you + side, true);
                }
            }
            return true;
        }

        /// <summary>His spout of sea water knocks you back from the shore.</summary>
        void GnasherShove(Enemy e, Vector2 you)
        {
            var away = you - V(e.To);
            if (away.sqrMagnitude < 1e-4f) return;
            Shove?.Invoke(away.normalized * 1.4f);
            say("The water knocks you off your feet!");
        }

        /// <summary>Where his treasure washes up: the nearest dry land.</summary>
        (int x, int z) GnasherShore(Enemy e)
        {
            var sea = GnasherSea.For(map);
            return sea.Shore.OrderBy(s => (new Vector2(s.x, s.z) - V(e.To)).sqrMagnitude).DefaultIfEmpty((x: sea.Reach.X, z: sea.Reach.Z)).First();
        }
    }

    /// <summary>
    /// Gnasher's Reach (GameGnasher.GnasherReach): the stretch of Saltspray's shore facing Mount Kharun where Old Gnasher
    /// swims, the sea there, and the shore beside it. Worked out from the world the same way every time.
    /// </summary>
    sealed class GnasherSea
    {
        public Place Reach;
        public readonly List<(int x, int z)> Water = new List<(int, int)>(), Shore = new List<(int, int)>();
        readonly HashSet<(int, int)> water = new HashSet<(int, int)>();

        public bool InWater(Vector2 p) => water.Contains((Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y)));

        static GnasherSea cached;
        static GameMap cachedFor;

        public static GnasherSea For(GameMap world)
        {
            if (cached != null && cachedFor == world) return cached;
            var gull = world.Places.First(p => p.Continent == 2 && p.IsPort);
            var jetty = world.Landings[WorldGen.Saltspray];
            var kharun = world.Places.First(p => p.Continent == 2 && p.Island == WorldGen.Kharun);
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
            bool Sea(int x, int z) => world.In(x, z) && (world.Get(x, z) == Tile.Ocean || world.Get(x, z) == Tile.Water);
            int OpenSea(int x, int z) { int n = 0; for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (Sea(x + dx, z + dz)) n++; return n; }
            int Dist(int x, int z, int ax, int az) => System.Math.Abs(x - ax) + System.Math.Abs(z - az);
            (int x, int z) best = (-1, -1);
            double bestScore = double.MaxValue;
            foreach (var (x, z) in land)
            {
                bool coast = Enumerable.Range(0, 4).Any(k => Sea(x + Dirs.DX[k], z + Dirs.DZ[k]) && OpenSea(x + Dirs.DX[k], z + Dirs.DZ[k]) >= 6);
                if (!coast || Dist(x, z, jetty.DockX, jetty.DockZ) < 9 || Dist(x, z, gull.X, gull.Z) < 8) continue;
                if (gull.IsPort && Dist(x, z, gull.DockX, gull.DockZ) < 8) continue;
                double score = System.Math.Sqrt((x - kharun.X) * (x - kharun.X) + (z - kharun.Z) * (z - kharun.Z));
                if (score < bestScore) { bestScore = score; best = (x, z); }
            }
            if (best.x < 0) best = (jetty.LandX, jetty.LandZ);
            var s = new GnasherSea
            {
                Reach = new Place { Index = 900, Name = "Gnasher's Reach", Kind = PlaceKind.Cave, X = best.x, Z = best.z, Continent = 2, Island = WorldGen.Saltspray, Tier = 23 },
            };
            for (int x = best.x - 6; x <= best.x + 6; x++)
                for (int z = best.z - 6; z <= best.z + 6; z++)
                {
                    if (Sea(x, z)) { s.Water.Add((x, z)); s.water.Add((x, z)); }
                    else if (land.Contains((x, z)) && Enumerable.Range(0, 4).Any(k => Sea(x + Dirs.DX[k], z + Dirs.DZ[k]))) s.Shore.Add((x, z));
                }
            cached = s; cachedFor = world;
            return s;
        }
    }
}
