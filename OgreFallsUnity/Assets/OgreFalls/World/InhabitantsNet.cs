using System.Collections.Generic;
using UnityEngine;
using Num = System.Numerics;

namespace OgreFalls.World
{
    /// <summary>
    /// Co-op (GameNet.cs). On the host, a friend who has joined is one of your companions (Remote): they walk where
    /// their own game says, and their swings, shots and spells are worked out here. On the friend's screen everything
    /// is the host's: creatures and companions are puppets that glide to where the host says they are.
    /// </summary>
    sealed partial class Inhabitants
    {
        /// <summary>The friend's side of co-op: no creature thinks for itself here, the host's snapshots move them.</summary>
        public bool Puppet;

        /// <summary>Every floating number and word, for the host to pass on to its friend (game x, height above ground, game z).</summary>
        public System.Action<Vector3, string, Color> Floated;

        static Vector2 Glide(Vector2 cur, Vector2 goal, float dt) => (cur - goal).sqrMagnitude > 9f ? goal : Vector2.Lerp(cur, goal, Mathf.Min(1f, dt * 14f));

        /// <summary>The friend's frame: creatures glide towards the host's latest word on them.</summary>
        void UpdatePuppetFoes(float dt, Vector2 you)
        {
            foreach (var f in foes)
            {
                var e = f.E;
                e.From = e.To;
                e.To = N(Glide(V(e.To), V(e.NetGoal), dt));
                e.X = Mathf.RoundToInt(e.To.X); e.Z = Mathf.RoundToInt(e.To.Y);
                Show(f, you, dt);
            }
        }

        /// <summary>The friend's side: takes in the host's creatures, matched by id; the ones gone from near you fall.</summary>
        internal void NetFoes(List<NetEnemy> list, Vector2 you)
        {
            var seen = new HashSet<int>();
            foreach (var ne in list)
            {
                if (!Bestiary.Defs.TryGetValue(ne.Key, out var def)) continue;
                seen.Add(ne.Id);
                var at = new Num.Vector2(ne.X, ne.Z);
                var f = foes.Find(o => o.E.NetId == ne.Id);
                if (f == null)
                {
                    var e = new Enemy { Def = def, NetId = ne.Id, From = at, To = at, Live = true, X = Mathf.RoundToInt(ne.X), Z = Mathf.RoundToInt(ne.Z) };
                    map.Enemies.Add(e);
                    f = new Foe { E = e, Seed = ne.Id };
                    foes.Add(f);
                }
                var en = f.E;
                en.NetGoal = at;
                en.Level = ne.Level; en.Hp = ne.Hp; en.MaxHp = ne.MaxHp; en.Awake = ne.Awake; en.Sink = ne.Sink;
                if (ne.Hurt > en.Hurt + 0.05f) en.Hurt = ne.Hurt;
            }
            for (int i = foes.Count - 1; i >= 0; i--)
            {
                var f = foes[i];
                if (seen.Contains(f.E.NetId)) continue;
                bool slain = f.E.Awake && Vector2.Distance(V(f.E.To), you) < 14f;   // gone from close by: the host's party killed it
                if (slain) { Fall(f); Sounds.Play(Sounds.Death(f.E), 0.8f, 0.08f, 1.2f - f.E.Def.Size * 0.3f); }
                else
                {
                    f.Fig?.Destroy();
                    if (f.Stand != null) Object.Destroy(f.Stand);
                }
                map.Enemies.Remove(f.E);
                foes.RemoveAt(i);
            }
        }

        /// <summary>The friend's side: whatever the host's party has picked up near you is gone here too, and what
        /// fell near you (a foe's drop) appears. The host sends what lies within <paramref name="reach"/> of you.</summary>
        internal void NetItems(List<NetItem> list, Vector2 you, float reach)
        {
            bool Near(int x, int z) => Mathf.Max(Mathf.Abs(x - you.x), Mathf.Abs(z - you.y)) <= reach - 2f;
            var have = new HashSet<(ItemKind, int, int)>();
            foreach (var it in list) have.Add((it.Kind, it.X, it.Z));
            var here = new HashSet<(ItemKind, int, int)>();
            for (int i = things.Count - 1; i >= 0; i--)
            {
                var it = things[i].It;
                if (have.Contains((it.Kind, it.X, it.Z)) || !Near(it.X, it.Z)) { here.Add((it.Kind, it.X, it.Z)); continue; }
                if (things[i].Go != null) Object.Destroy(things[i].Go);
                map.Items.Remove(it);
                things.RemoveAt(i);
            }
            foreach (var n in list)
            {
                if (here.Contains((n.Kind, n.X, n.Z))) continue;
                var it = new Item { Kind = n.Kind, X = n.X, Z = n.Z };
                map.Items.Add(it);
                things.Add(new Thing { It = it, Go = ItemObject(it) });
                here.Add((n.Kind, n.X, n.Z));
            }
        }

        internal void NoteYouHurt() => YouHurtAt = time;
        internal int FoeCount => foes.Count;

        /// <summary>The friend's side: a number or word the host floated (game x, height above ground, game z).</summary>
        internal void NetFloat(Vector3 p, string text, Color c) => Float(new Vector2(p.x, p.z), p.y, text, c);

        // ------------------------------------------------------------------ the host: the friend's actions

        Mate MateOf(Companion c) => mates.Find(m => m.C == c);

        /// <summary>A swing by the friend, facing (game x, z): a warrior hits everything in reach, anyone else the nearest.</summary>
        internal int RemoteMelee(Companion g, Vector2 facing)
        {
            var at = V(g.To);
            var inReach = new List<(Foe f, float d)>();
            foreach (var f in foes)
            {
                if (!f.E.Live || Submerged(f.E)) continue;
                var d = V(f.E.To) - at;
                float len = d.magnitude, reach = 0.6f + f.E.Def.Size * 0.4f + 0.3f;
                if (len <= reach && (len < 0.25f || Vector2.Dot(d / len, facing) > 0.3f)) inReach.Add((f, len));
            }
            inReach.Sort((a, b) => a.d.CompareTo(b.d));
            g.AttackAt = time;
            int n = 0;
            foreach (var (f, _) in inReach)
            {
                if (g.Class != PartyClass.Warrior && n > 0) break;
                n++;
                var e = f.E;
                e.Awake = true;
                if (rng.NextDouble() < 0.1) { Float(V(e.To), LabelHeight(e), "miss", Grey); continue; }
                int dmg = Fighter.Damage(g.Attack, e.Armor, rng);
                bool crit = rng.NextDouble() < 0.1;
                if (crit) { dmg *= 2; Sounds.Play(Snd.Crit, 0.7f); }
                HurtFoe(f, dmg, crit ? Gold : Color.white);
            }
            return inReach.Count;
        }

        /// <summary>An arrow or Firebolt by the friend, along their aim (game x, height, z): it flies at the creature
        /// nearest that line.</summary>
        internal bool RemoteShot(Companion g, Vector3 aim, bool firebolt)
        {
            var m = MateOf(g);
            if (m == null) return false;
            var from = V(g.To);
            var dir = new Vector2(aim.x, aim.z);
            if (dir.sqrMagnitude < 1e-4f) return false;
            dir.Normalize();
            Foe best = null; float bestScore = float.MaxValue;
            foreach (var f in foes)
            {
                if (!f.E.Live || Submerged(f.E)) continue;
                var d = V(f.E.To) - from;
                float along = Vector2.Dot(d, dir);
                if (along <= 0f || along > 30f) continue;
                float off = Mathf.Abs(d.x * dir.y - d.y * dir.x);
                if (off > 0.6f + f.E.Def.Size * 0.5f + along * 0.08f) continue;
                if (!map.LineOfSight(g.X, g.Z, f.E.X, f.E.Z)) continue;
                float score = along + off * 4f;
                if (score < bestScore) { bestScore = score; best = f; }
            }
            g.AttackAt = time;
            if (best == null) return true;   // a shot into nothing: the friend saw it fly on their own screen
            int dmg = firebolt ? g.Attack * 2 + 4 + rng.Next(0, 3) : Fighter.Damage(g.Attack * 3 / 2 + 3, best.E.Armor, rng);
            Sounds.Play(firebolt ? Snd.Fireball : Snd.Bow, 0.7f);
            MateShot(m, best, firebolt ? "fireball" : "arrow", dmg);
            return true;
        }

        /// <summary>The friend's Heal (a cleric): everyone hurt within 6 squares of them. Returns how many it healed.</summary>
        internal int RemoteHeal(Companion g, Vector2 you)
        {
            int amount = 8 + g.Attack * 2, healed = 0;
            var at = V(g.To);
            if (Me != null && !Me.Dead && Me.Hp < Me.MaxHp && Vector2.Distance(you, at) <= 6f)
            {
                int h = Mathf.Min(amount, Me.MaxHp - Me.Hp);
                Me.Hp += h; healed++;
                Float(you, 1.05f, "+" + h, new Color(0.5f, 0.95f, 0.5f));
            }
            foreach (var m in mates)
            {
                var c = m.C;
                if (c.Hp >= c.MaxHp || Vector2.Distance(V(c.To), at) > 6f) continue;
                int h = Mathf.Min(amount, c.MaxHp - c.Hp);
                c.Hp += h; healed++;
                Float(V(c.To), 0.95f, "+" + h, new Color(0.5f, 0.95f, 0.5f));
            }
            g.AttackAt = time;
            return healed;
        }

        internal void FloatOver(Companion c, string text, Color col) => Float(V(c.To), 0.95f, text, col);
    }
}
