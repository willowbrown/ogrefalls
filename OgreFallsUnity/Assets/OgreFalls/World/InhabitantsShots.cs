using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace OgreFalls.World
{
    /// <summary>
    /// Things that fly (Realtime.Fire, UpdateProjectiles): your arrows, fireballs and firebolts, and what creatures
    /// hurl at you. Each flies straight and stops at the first body or surface in its way. Also the scrolls that
    /// strike everything in sight (thunder and frost) and the bursts of light where things land. Positions are in
    /// Unity's world space; the rules are GamePlay.cs's.
    /// </summary>
    sealed partial class Inhabitants
    {
        sealed class Shot
        {
            public Vector3 Pos, Vel;
            public float Life;
            public bool Hostile;
            public Action<Foe> OnFoe;
            public Action OnYou;
            public Action<Companion> OnMate;
            public Action<Vector3> OnSurface;
            public GameObject Go;
        }

        readonly List<Shot> shots = new List<Shot>();
        readonly List<(Light light, float born, float life)> flashes = new List<(Light, float, float)>();
        static readonly Dictionary<string, Material> shotMats = new Dictionary<string, Material>();

        /// <summary>How many shots are in flight (for the tests).</summary>
        public int ShotsInFlight => shots.Count;

        static Material ShotMat(string kind)
        {
            if (shotMats.TryGetValue(kind, out var m) && m != null) return m;
            bool glow = kind is "fireball" or "bolt" or "web" or "core" or "boltcore";
            m = new Material(Shader.Find(glow ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit")) { name = "Shot " + kind };
            var c = kind switch
            {
                "fireball" => new Color(2.6f, 1.1f, 0.25f),
                "bolt" => new Color(1.2f, 0.5f, 2.4f),
                "web" => new Color(0.6f, 1.6f, 0.4f),
                "boulder" => new Color(0.42f, 0.4f, 0.38f),
                "core" => new Color(3.2f, 2.7f, 1.4f),            // a fireball's white-hot heart
                "boltcore" => new Color(2.6f, 2.2f, 3.4f),
                "arrowhead" => new Color(0.72f, 0.74f, 0.78f),
                "fletch" => new Color(0.92f, 0.9f, 0.82f),
                _ => new Color(0.45f, 0.32f, 0.2f),   // an arrow's shaft
            };
            m.SetColor("_BaseColor", c);
            if (kind == "arrowhead") { m.SetFloat("_Metallic", 0.8f); m.SetFloat("_Smoothness", 0.65f); }
            shotMats[kind] = m;
            return m;
        }

        Shot Launch(string kind, float size, Vector3 from, Vector3 toward, float speed, float range, bool hostile)
        {
            var d = toward - from;
            if (d.sqrMagnitude < 1e-4f) d = Vector3.forward;
            GameObject go;
            if (kind == "arrow") go = MakeArrow();
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.localScale = Vector3.one * size * 0.5f;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = ShotMat(kind);
                r.shadowCastingMode = kind == "boulder" ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            go.name = kind;
            go.transform.SetParent(root, false);
            if (kind is "fireball" or "bolt")
            {
                var l = new GameObject("Glow").AddComponent<Light>();
                l.transform.SetParent(go.transform, false);
                l.type = LightType.Point;
                l.color = kind == "fireball" ? new Color(1f, 0.55f, 0.2f) : new Color(0.7f, 0.4f, 1f);
                l.intensity = 2f;
                l.range = 3.5f;
            }
            var s = new Shot { Pos = from, Vel = d.normalized * speed, Life = range / speed, Hostile = hostile, Go = go };
            go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(s.Vel));
            if (kind is "fireball" or "bolt") AddFlame(go, kind, size);   // after it is in place, so the trail starts here
            shots.Add(s);
            return s;
        }

        // ------------------------------------------------------------------ how shots look

        /// <summary>One piece of a shot: a primitive (no collider) in the shot's material.</summary>
        static void Part(Transform parent, PrimitiveType type, string kind, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var p = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(p.GetComponent<Collider>());
            p.transform.SetParent(parent, false);
            p.transform.localPosition = pos;
            p.transform.localRotation = rot;
            p.transform.localScale = scale;
            var r = p.GetComponent<MeshRenderer>();
            r.sharedMaterial = ShotMat(kind);
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        static Mesh arrowHeadMesh;

        /// <summary>A four-sided steel point along +z: 0.12 long, 0.06 across at its base, which is at z = 0.</summary>
        static Mesh ArrowHead()
        {
            if (arrowHeadMesh != null) return arrowHeadMesh;
            const float w = 0.03f, l = 0.12f;
            var a = new Vector3(-w, -w, 0f); var b = new Vector3(w, -w, 0f);
            var c = new Vector3(w, w, 0f); var d = new Vector3(-w, w, 0f);
            var tip = new Vector3(0f, 0f, l);
            // Each triangle has its own vertices, so every face is lit flat; the winding puts every front face outward.
            var corners = new[] { a, b, tip, b, c, tip, c, d, tip, d, a, tip, a, d, c, a, c, b };
            var tris = new int[corners.Length];
            for (int i = 0; i < tris.Length; i++) tris[i] = i;
            var m = new Mesh { name = "Arrowhead", vertices = corners, triangles = tris };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return arrowHeadMesh = m;
        }

        /// <summary>An arrow along +z, about half a square long: a wooden shaft, a steel point and crossed fletching.</summary>
        static GameObject MakeArrow()
        {
            var go = new GameObject("arrow");
            // A cylinder primitive stands along y and is 2 tall, so turn it onto z and scale y to half the length.
            Part(go.transform, PrimitiveType.Cylinder, "arrow", new Vector3(0f, 0f, -0.06f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.022f, 0.18f, 0.022f));
            var head = new GameObject("Head");
            head.transform.SetParent(go.transform, false);
            head.transform.localPosition = new Vector3(0f, 0f, 0.12f);
            head.AddComponent<MeshFilter>().sharedMesh = ArrowHead();
            var hr = head.AddComponent<MeshRenderer>();
            hr.sharedMaterial = ShotMat("arrowhead");
            hr.shadowCastingMode = ShadowCastingMode.Off;
            Part(go.transform, PrimitiveType.Cube, "fletch", new Vector3(0f, 0f, -0.2f), Quaternion.identity, new Vector3(0.1f, 0.004f, 0.08f));
            Part(go.transform, PrimitiveType.Cube, "fletch", new Vector3(0f, 0f, -0.2f), Quaternion.identity, new Vector3(0.004f, 0.1f, 0.08f));
            return go;
        }

        /// <summary>A white-hot heart inside a fireball or bolt, and a tapering tail of flame behind it.</summary>
        static void AddFlame(GameObject go, string kind, float size)
        {
            var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(core.GetComponent<Collider>());
            core.name = "Core";
            core.transform.SetParent(go.transform, false);
            core.transform.localScale = Vector3.one * 0.55f;
            var cr = core.GetComponent<MeshRenderer>();
            cr.sharedMaterial = ShotMat(kind == "fireball" ? "core" : "boltcore");
            cr.shadowCastingMode = ShadowCastingMode.Off;

            var trail = go.AddComponent<TrailRenderer>();
            trail.sharedMaterial = ShotMat(kind);
            trail.time = 0.28f;
            trail.startWidth = size * 0.45f;
            trail.endWidth = 0f;
            trail.minVertexDistance = 0.05f;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.Clear();
        }

        /// <summary>A short burst of light where something lands.</summary>
        void Flash(Vector3 at, Color c, float life)
        {
            var l = new GameObject("Flash").AddComponent<Light>();
            l.transform.SetParent(root, false);
            l.transform.position = at;
            l.type = LightType.Point;
            l.color = c;
            l.range = 4f;
            l.intensity = 4f;
            flashes.Add((l, time, life));
        }

        bool Solid(Vector3 q)
        {
            var g = GameSpace.ToGame(q);
            return q.y < shape.WalkHeight(g.x, g.y) || q.y > shape.Ceiling(g.x, g.y) || q.y < shape.SolidTop(g.x, g.y);
        }

        Vector3 FootOf(Enemy e) => GameSpace.ToUnity(V(e.To), shape.WalkHeight(e.To.X, e.To.Y));

        /// <summary>Where a ray first meets an upright cylinder (a body), or -1.</summary>
        static float RayCylinder(Vector3 o, Vector3 dir, Vector3 foot, float radius, float height)
        {
            var oc = new Vector2(o.x - foot.x, o.z - foot.z);
            var d = new Vector2(dir.x, dir.z);
            float a = Vector2.Dot(d, d), b = 2f * Vector2.Dot(oc, d), c = Vector2.Dot(oc, oc) - radius * radius;
            float t;
            if (c <= 0f) t = 0f;   // starts inside
            else
            {
                if (a < 1e-8f) return -1f;
                float disc = b * b - 4f * a * c;
                if (disc < 0f) return -1f;
                t = (-b - Mathf.Sqrt(disc)) / (2f * a);
                if (t < 0f) return -1f;
            }
            float y = o.y + dir.y * t;
            return y >= foot.y && y <= foot.y + height ? t : -1f;
        }

        void UpdateShots(float dt, Vector2 you)
        {
            var youFoot = GameSpace.ToUnity(you, shape.WalkHeight(you.x, you.y));
            for (int i = shots.Count - 1; i >= 0; i--)
            {
                if (i >= shots.Count) continue;
                var s = shots[i];
                var start = s.Pos;
                var move = s.Vel * dt;
                float len = move.magnitude;
                s.Life -= dt;
                var dir = move / Mathf.Max(len, 1e-6f);

                float bodyT = float.MaxValue;
                Foe hitFoe = null;
                bool hitYou = false;
                if (!s.Hostile)
                    foreach (var f in foes)
                    {
                        if (!f.E.Live) continue;
                        float t = RayCylinder(start, dir, FootOf(f.E), Radius(f.E) + 0.05f, Mathf.Max(0.35f, f.E.Def.Size));
                        if (t >= 0f && t <= len && t < bodyT) { bodyT = t; hitFoe = f; }
                    }
                else if (Me != null && !Me.Dead)
                {
                    float t = RayCylinder(start, dir, youFoot, 0.3f, 0.85f);
                    if (t >= 0f && t <= len) { bodyT = t; hitYou = true; }
                }
                Companion hitMate = null;
                if (s.Hostile)
                    foreach (var m in mates)
                    {
                        float t = RayCylinder(start, dir, MateFoot(m), 0.3f, 0.85f);
                        if (t >= 0f && t <= len && t < bodyT) { bodyT = t; hitMate = m.C; hitYou = false; }
                    }
                float wallT = float.MaxValue;
                for (float t = 0f; t <= len; t += 0.04f)
                    if (Solid(start + dir * t)) { wallT = t; break; }

                if (bodyT < wallT && (hitFoe != null || hitYou || hitMate != null))
                {
                    Remove(s);
                    s.Pos = start + dir * bodyT;
                    if (hitFoe != null) s.OnFoe?.Invoke(hitFoe); else if (hitMate != null) s.OnMate?.Invoke(hitMate); else s.OnYou?.Invoke();
                    continue;
                }
                if (wallT < float.MaxValue || s.Life <= 0f)
                {
                    Remove(s);
                    s.Pos = wallT < float.MaxValue ? start + dir * Mathf.Max(0f, wallT - 0.05f) : start + move;
                    s.OnSurface?.Invoke(s.Pos);
                    continue;
                }
                s.Pos = start + move;
                s.Go.transform.SetPositionAndRotation(s.Pos, Quaternion.LookRotation(s.Vel));
            }
            for (int i = flashes.Count - 1; i >= 0; i--)
            {
                var (l, born, life) = flashes[i];
                float k = (time - born) / life;
                if (k >= 1f || l == null) { if (l != null) Gone(l.gameObject); flashes.RemoveAt(i); continue; }
                l.intensity = 4f * (1f - k);
            }
        }

        void Remove(Shot s)
        {
            shots.Remove(s);
            if (s.Go != null) Gone(s.Go);
        }

        static void Gone(GameObject g) { if (Application.isPlaying) Object.Destroy(g); else Object.DestroyImmediate(g); }

        // ------------------------------------------------------------------ aiming (GameAim.CastAim)

        /// <summary>
        /// Where a shot aimed along a ray (from the camera, through the crosshair) would land: the first creature or
        /// surface within <paramref name="range"/>, or the end of the range.
        /// </summary>
        public Vector3 AimPoint(Vector3 eye, Vector3 dir, float range)
        {
            dir.Normalize();
            float best = range;
            foreach (var f in foes)
            {
                if (!f.E.Live) continue;
                float t = RayCylinder(eye, dir, FootOf(f.E), Radius(f.E) + 0.1f, Mathf.Max(0.4f, f.E.Def.Size));
                if (t >= 0f && t < best) best = t;
            }
            for (float t = 0.3f; t < best; t += 0.05f)
                if (Solid(eye + dir * t)) { best = t; break; }
            return eye + dir * best;
        }

        /// <summary>
        /// The foe the crosshair is on (auto-aim): one the camera's ray passes through, or else the one whose body
        /// passes nearest the ray, within a little help that grows with distance (<paramref name="coneDeg"/> degrees,
        /// plus a quarter of a square so small creatures close by or at your feet aren't missed), that nothing solid
        /// hides. Every part of the body from feet to head counts, not only the chest.
        /// </summary>
        public Enemy AimedFoe(Vector3 eye, Vector3 dir, float range, float coneDeg = 5f)
        {
            dir.Normalize();
            float spread = Mathf.Tan(coneDeg * Mathf.Deg2Rad);
            Enemy best = null;
            float bestScore = float.MaxValue;
            foreach (var f in foes)
            {
                if (!f.E.Live) continue;
                var chest = ChestOf(f.E);
                var to = chest - eye;
                float d = to.magnitude;
                if (d > range || d < 0.3f) continue;

                // How near the body comes to the ray: five points from the feet to the head.
                var foot = FootOf(f.E);
                float height = Mathf.Max(0.4f, f.E.Def.Size);
                float miss = float.MaxValue;
                for (int k = 0; k <= 4; k++)
                {
                    var v = foot + Vector3.up * (height * k / 4f) - eye;
                    float along = Vector3.Dot(v, dir);
                    if (along < 0.3f) continue;   // behind you
                    miss = Mathf.Min(miss, (v - dir * along).magnitude);
                }
                if (miss == float.MaxValue) continue;
                float body = Radius(f.E) + 0.1f;
                if (miss > body + 0.25f + d * spread) continue;

                bool hidden = false;
                for (float t = 0.3f; t < d - 0.3f && !hidden; t += 0.1f) hidden = Solid(eye + to / d * t);
                if (hidden) continue;
                float score = Mathf.Max(0f, miss - body) * 4f + d * 0.05f;   // one the ray passes through always beats one it only passes near
                if (score < bestScore) { bestScore = score; best = f.E; }
            }
            return best;
        }

        /// <summary>A creature's chest: where the tests aim.</summary>
        public Vector3 ChestOf(Enemy e) => FootOf(e) + Vector3.up * Mathf.Max(0.2f, e.Def.Size * 0.5f);

        // ------------------------------------------------------------------ your shots and scrolls (GamePlay.cs)

        int Level => Me.Level;

        /// <summary>An arrow from <paramref name="from"/> at <paramref name="at"/> (Z, or an archer's left click). Returns what to tell you, or null.</summary>
        public string ShootArrow(Vector3 from, Vector3 at)
        {
            if (!Me.HasBow) return "You don't have a bow. General stores sell them.";
            if (Me.Arrows <= 0) return "You're out of arrows.";
            Sounds.Play(Snd.Bow);
            Me.Arrows--;
            var s = Launch("arrow", 0.3f, from, at, 16f, 14f, false);
            s.OnFoe = f =>
            {
                int dmg = Fighter.Damage(4 + Level + Me.Attack / 3 + (Me.Class == PartyClass.Archer ? 6 + Level + Me.MyGear.WeaponBonus : 0), f.E.Armor, rng);
                HurtFoe(f, dmg, Color.white, Snd.ArrowHit);
            };
            return null;
        }

        /// <summary>A fire scroll (X): a fireball that bursts on what it meets, scorching everyone near.</summary>
        public string CastFire(Vector3 from, Vector3 at)
        {
            if (Me.FireScrolls <= 0) return "You have no fire scrolls. Magic shops sell them.";
            Me.FireScrolls--;
            Sounds.Play(Snd.Fireball);
            var s = Launch("fireball", 0.4f, from, at, 9f, 12f, false);
            void Burst(Vector3 p, Foe struck)
            {
                Flash(p, new Color(1f, 0.55f, 0.2f), 0.5f);
                Sounds.Play(Snd.Boom);
                int dmg = 12 + Level * 3;
                foreach (var f in foes.ToArray())
                {
                    if (f == struck) { HurtFoe(f, dmg, Orange); continue; }
                    var foot = FootOf(f.E);
                    float y = Mathf.Clamp(p.y, foot.y, foot.y + f.E.Def.Size);
                    float side = Mathf.Max(0f, Vector2.Distance(new Vector2(p.x, p.z), new Vector2(foot.x, foot.z)) - Radius(f.E));
                    if (side * side + (p.y - y) * (p.y - y) <= 1.1f * 1.1f) HurtFoe(f, dmg / 2, Orange);
                }
            }
            s.OnFoe = f => Burst(s.Pos, f);
            s.OnSurface = p => Burst(p, null);
            return "You read the scroll. Fire roars from your hands!";
        }

        /// <summary>A mage's Firebolt (T): ignores armour, burns the first foe it meets.</summary>
        public void Firebolt(Vector3 from, Vector3 at)
        {
            Sounds.Play(Snd.Fireball);
            var s = Launch("fireball", 0.35f, from, at, 12f, 12f, false);
            s.OnFoe = f => { Flash(s.Pos, new Color(1f, 0.55f, 0.2f), 0.35f); HurtFoe(f, 8 + Level * 3 + (Me.Class == PartyClass.Mage ? Me.MyGear.WeaponBonus * 2 : 0) + rng.Next(0, 3), Orange, Snd.Sizzle); };
            s.OnSurface = p => Flash(p, new Color(1f, 0.55f, 0.2f), 0.3f);
        }

        /// <summary>Every creature within 7 squares that you can see.</summary>
        List<Foe> InSight(Vector2 you)
        {
            int px = Mathf.RoundToInt(you.x), pz = Mathf.RoundToInt(you.y);
            var list = new List<Foe>();
            foreach (var f in foes)
                if (f.E.Live && Mathf.Abs(f.E.X - px) + Mathf.Abs(f.E.Z - pz) <= 7 && map.LineOfSight(px, pz, f.E.X, f.E.Z)) list.Add(f);
            return list;
        }

        /// <summary>A thunder scroll (C): lightning on every foe in sight.</summary>
        public string CastThunder(Vector2 you)
        {
            if (Me.ThunderScrolls <= 0) return "You have no thunder scrolls. Magic shops sell them.";
            Me.ThunderScrolls--;
            Sounds.Play(Snd.Thunder);
            var victims = InSight(you);
            foreach (var f in victims)
            {
                Flash(ChestOf(f.E) + Vector3.up * 0.6f, new Color(0.75f, 0.6f, 1f), 0.45f);
                HurtFoe(f, 10 + Level * 3, Purple);
            }
            return victims.Count == 0 ? "Thunder rolls overhead, but strikes nothing." : $"Lightning lances down on {victims.Count} foe{(victims.Count > 1 ? "s" : "")}!";
        }

        /// <summary>A frost scroll (Q): every foe in sight frozen where it stands for a while (a boss only briefly).</summary>
        public string CastFrost(Vector2 you)
        {
            if (Me.FrostScrolls <= 0) return "You have no frost scrolls. The magic shops of the Shattered Isles sell them.";
            Me.FrostScrolls--;
            Sounds.Play(Snd.Secret);
            var victims = InSight(you);
            foreach (var f in victims)
            {
                f.E.FrozenUntil = time + (f.E.Has(Trait.Boss) ? 1.5f : 4f);
                Flash(ChestOf(f.E), new Color(0.6f, 0.85f, 1f), 0.4f);
                HurtFoe(f, 6 + Level, Frost);
            }
            return victims.Count == 0 ? "A bitter wind howls around you, but freezes nothing." : $"A bitter wind freezes {victims.Count} foe{(victims.Count > 1 ? "s" : "")} where they stand!";
        }

        static readonly Color Orange = new Color(1f, 0.6f, 0.2f), Purple = new Color(0.8f, 0.55f, 1f), Frost = new Color(0.6f, 0.82f, 1f);

        // ------------------------------------------------------------------ what creatures hurl (Realtime.EnemyRanged)

        void EnemyRanged(Enemy e, Vector2 you, Vector2? aim = null, bool quiet = false, Companion mate = null)
        {
            var (kind, what) = e.Def.Key switch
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
            if (!quiet) Tell($"The {e.Name} hurls {what}!");
            if (!quiet) Sounds.Play(kind == "arrow" ? Snd.Bow : kind == "boulder" ? Snd.Smash : Snd.Fireball, 0.6f);
            var from = FootOf(e) + Vector3.up * 0.6f;
            var at = aim ?? you;
            var to = GameSpace.ToUnity(at, shape.WalkHeight(at.x, at.y) + 0.45f);
            bool boulder = kind == "boulder";
            var s = Launch(kind, boulder ? 0.5f : 0.4f, from, to, boulder ? 7f : 9f, 11f, true);
            s.OnYou = () =>
            {
                if (Me == null || Me.Dead) return;
                Flash(s.Pos, new Color(1f, 0.6f, 0.3f), 0.35f);
                int dmg = Fighter.Damage(e.Atk - 2, Me.Defense / 2, rng);
                HurtYou(e, you, dmg);
                if (e.Def.Key == "frostwisp" || e.Def.Key == "hrimfang") Chill(you, 2.5f);
                if (e.Def.Key == "oldgnasher" && Me.Hp > 0) GnasherShove(e, you);
            };
            s.OnMate = c =>
            {
                Flash(s.Pos, new Color(1f, 0.6f, 0.3f), 0.35f);
                HurtMate(c, Fighter.Damage(e.Atk - 2, c.Defense / 2, rng));
            };
            if (!boulder) s.OnSurface = p => Flash(p, new Color(1f, 0.6f, 0.3f), 0.25f);
        }
    }
}
