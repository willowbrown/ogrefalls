using System.Collections.Generic;
using UnityEngine;
using Num = System.Numerics;

namespace OgreFalls.World
{
    /// <summary>
    /// Your companions in the field (Realtime.UpdateCompanions, GamePlay.TryHeal, EnemyAttackCompanion, HurtCompanion):
    /// they follow a little behind you two abreast, go for any creature near them, strike (warriors and clerics) or
    /// shoot (archers' arrows, mages' fire bolts), and a cleric heals whoever is hurt worst. Creatures go for whichever
    /// of you is nearest. A companion at 0 health falls for good, as in the raylib game.
    /// </summary>
    sealed partial class Inhabitants
    {
        /// <summary>Your companions (your save's party). Set by the player.</summary>
        public List<Companion> Party;

        sealed class Mate { public Companion C; public CharacterFigure Fig; public GameObject Stand; public float Yaw; public bool Turned; public Vector2 Last; public bool Placed; }
        readonly List<Mate> mates = new List<Mate>();

        Vector3 MateFoot(Mate m) { var at = V(m.C.To); return GameSpace.ToUnity(at, shape.WalkHeight(at.x, at.y)); }

        /// <summary>For tests: where each companion stands (game coordinates).</summary>
        internal IEnumerable<(Companion c, Vector2 at)> MatesAt() { foreach (var m in mates) yield return (m.C, V(m.C.To)); }

        /// <summary>Keeps one figure per companion: new ones join, fallen or dismissed ones go.</summary>
        void SyncMates()
        {
            var party = Party ?? new List<Companion>();
            for (int i = mates.Count - 1; i >= 0; i--)
                if (!party.Contains(mates[i].C)) { DropFigure(mates[i]); mates.RemoveAt(i); }
            foreach (var c in party)
                if (mates.Find(m => m.C == c) == null) mates.Add(new Mate { C = c });
        }

        void DropFigure(Mate m)
        {
            m.Fig?.Destroy(); m.Fig = null;
            if (m.Stand != null) { if (Application.isPlaying) Object.Destroy(m.Stand); else Object.DestroyImmediate(m.Stand); }
            m.Stand = null;
        }

        /// <summary>Who a creature goes for: the nearest of you (you count as a little nearer). Bosses always want you.</summary>
        (Vector2 at, Companion who) Target(Enemy e, Vector2 you)
        {
            bool youUp = Me != null && !Me.Dead;
            if (mates.Count == 0 || (youUp && e.Has(Trait.Boss))) return (you, null);
            var pos = V(e.To);
            float best = youUp ? (you - pos).sqrMagnitude * 0.8f : float.MaxValue;
            (Vector2, Companion) pick = (you, null);
            foreach (var m in mates)
            {
                float d = (V(m.C.To) - pos).sqrMagnitude;
                if (d < best) { best = d; pick = (V(m.C.To), m.C); }
            }
            return pick;
        }

        void UpdateParty(float dt, Vector2 you)
        {
            SyncMates();
            var flat = YouFacing.sqrMagnitude > 1e-4f ? YouFacing.normalized : Vector2.up;
            int slot = 0;
            foreach (var m in mates.ToArray())
            {
                var c = m.C;
                if (!mates.Contains(m)) continue;
                if (c.Remote || Puppet)   // a co-op friend on the host, or anyone on the friend's screen: placed by the network
                {
                    c.From = c.To;
                    if (Puppet) c.To = N(Glide(V(c.To), V(c.NetGoal), dt));
                    c.X = Mathf.RoundToInt(c.To.X); c.Z = Mathf.RoundToInt(c.To.Y);
                    m.Placed = true;
                    ShowMate(m, you, dt);
                    continue;
                }
                c.From = c.To;
                c.ActCd -= dt;
                var pos = V(c.To);
                float toLeader = Vector2.Distance(pos, you);
                int cx = Mathf.RoundToInt(pos.x), cz = Mathf.RoundToInt(pos.y);

                // Just arrived, lost you, or stuck somewhere it can't reach you: regroup right behind you.
                if (!m.Placed || toLeader > 12f || (flow != null && map.In(cx, cz) && flow[cx, cz] < 0 && toLeader > 3f))
                {
                    var back = you - flat * 0.8f + new Vector2(-flat.y, flat.x) * ((slot % 2 == 0 ? 1f : -1f) * 0.4f * (slot > 0 ? 1 : 0));
                    var at = HitsWall(back, 0.22f) ? you : back;
                    c.To = c.From = N(at);
                    c.X = Mathf.RoundToInt(at.x); c.Z = Mathf.RoundToInt(at.y);
                    if (m.Placed) m.Last = at;
                    m.Placed = true;
                    ShowMate(m, you, dt);
                    slot++;
                    continue;
                }

                if (c.Class == PartyClass.Cleric && c.ActCd <= 0 && TryHeal(c, you)) c.ActCd = 5f;

                Foe foe = null;
                float near = float.MaxValue;
                foreach (var f in foes)
                {
                    var e = f.E;
                    if (!e.Awake || !e.Live || Submerged(e)) continue;
                    float df = Vector2.Distance(V(e.To), pos);
                    if (df < 6.5f && df < near && map.LineOfSight(cx, cz, e.X, e.Z)) { near = df; foe = f; }
                }
                Vector2? goal = null;
                float speed = 3.4f;
                if (foe != null && toLeader < 9f)
                {
                    var e = foe.E;
                    float reach = 0.42f + e.Def.Size * 0.38f + 0.22f;
                    bool ranged = c.Class == PartyClass.Archer || c.Class == PartyClass.Mage;
                    if (ranged && near > 1.4f)
                    {
                        if (c.ActCd <= 0)
                        {
                            c.AttackAt = time;
                            if (c.Class == PartyClass.Archer) { MateShot(m, foe, "arrow", Fighter.Damage(c.Attack + 2, e.Armor, rng)); c.ActCd = 1.5f; }
                            else { MateShot(m, foe, "fireball", c.Attack * 2 + 4 + rng.Next(0, 3)); c.ActCd = 2.4f; }
                        }
                        if (near > 5.5f) goal = V(e.To);
                    }
                    else if (near > reach) goal = V(e.To);
                    else if (c.ActCd <= 0)
                    {
                        c.ActCd = 1.1f;
                        c.AttackAt = time;
                        HurtFoe(foe, Fighter.Damage(c.Attack, e.Armor, rng), Color.white);
                    }
                }
                else
                {
                    // Follow a little behind you, two abreast.
                    var side = new Vector2(-flat.y, flat.x);
                    var spot = you - flat * (0.95f + 0.5f * (slot / 2)) + side * ((slot % 2 == 0 ? 1f : -1f) * 0.5f);
                    if (Vector2.Distance(pos, spot) > 0.3f) goal = spot;
                    if (toLeader > 4f) speed = 5f;
                }
                if (goal is Vector2 g)
                {
                    int gx = Mathf.RoundToInt(g.x), gz = Mathf.RoundToInt(g.y);
                    if (!map.In(gx, gz) || !map.LineOfSight(cx, cz, gx, gz) || !map.Walkable(gx, gz)) g = FlowStep(cx, cz) ?? g;
                    var dir = g - pos;
                    float len = dir.magnitude;
                    if (len > 0.02f)
                    {
                        var np = Slide(pos, dir / len * Mathf.Min(speed * dt, len), b => HitsWall(b, 0.22f));
                        c.To = N(np);
                    }
                }
                c.X = Mathf.RoundToInt(c.To.X); c.Z = Mathf.RoundToInt(c.To.Y);
                ShowMate(m, you, dt);
                slot++;
            }
        }

        void ShowMate(Mate m, Vector2 you, float dt)
        {
            var at = V(m.C.To);
            if (m.Fig == null && m.Stand == null) { MakeFigure(m.C.Sprite, 1f, out m.Fig, out m.Stand); m.Last = at; }
            float yaw = Facing(ref m.Yaw, ref m.Turned, V(m.C.From), at, at, you, false, dt);
            Place(m.Fig, m.Stand, GameSpace.ToUnity(at, shape.WalkHeight(at.x, at.y)), yaw, 1f);
            m.Fig?.Animate(Vector2.Distance(at, m.Last), dt, time - m.C.AttackAt);
            m.Last = at;
        }

        /// <summary>An archer's arrow or a mage's fire bolt, flying at the foe: it hurts whatever creature it hits.</summary>
        void MateShot(Mate m, Foe target, string kind, int dmg)
        {
            var from = MateFoot(m) + Vector3.up * 0.55f;
            bool arrow = kind == "arrow";
            var s = Launch(kind, arrow ? 0.3f : 0.35f, from, ChestOf(target.E), arrow ? 15f : 11f, 9f, false);
            s.OnFoe = f => { if (!arrow) Flash(s.Pos, new Color(1f, 0.55f, 0.2f), 0.3f); HurtFoe(f, dmg, arrow ? Color.white : Orange); };
            if (!arrow) s.OnSurface = p => Flash(p, new Color(1f, 0.55f, 0.2f), 0.25f);
        }

        /// <summary>A cleric heals whoever is hurt worst within 6 squares, below 55% health (GamePlay.TryHeal).</summary>
        bool TryHeal(Companion cleric, Vector2 you)
        {
            if (Me == null || Me.Dead) return false;
            var at = V(cleric.To);
            float worst = (float)Me.Hp / Me.MaxHp;
            Companion patient = null;
            foreach (var m in mates)
            {
                float r = (float)m.C.Hp / m.C.MaxHp;
                if (r < worst && Vector2.Distance(V(m.C.To), at) <= 6f) { worst = r; patient = m.C; }
            }
            if (worst >= 0.55f) return false;
            int amount = 8 + cleric.Attack * 2;
            if (patient == null)
            {
                if (Vector2.Distance(you, at) > 6f) return false;
                amount = Mathf.Min(amount, Me.MaxHp - Me.Hp);
                Me.Hp += amount;
                Float(you, 1.05f, "+" + amount, new Color(0.5f, 0.95f, 0.5f));
            }
            else
            {
                amount = Mathf.Min(amount, patient.MaxHp - patient.Hp);
                patient.Hp += amount;
                Float(V(patient.To), 0.95f, "+" + amount, new Color(0.5f, 0.95f, 0.5f));
            }
            cleric.AttackAt = time;
            return true;
        }

        /// <summary>A creature's blow at a companion: it misses a little more often than at you.</summary>
        void StrikeMate(Enemy e, Companion c)
        {
            Sounds.Play(Sounds.Attack(e), 0.5f, 0.08f, 1.2f - e.Def.Size * 0.3f);
            if (rng.NextDouble() < 0.12) { Float(V(c.To), 0.95f, "miss", Grey); return; }
            int dmg = Fighter.Damage(e.Atk, c.Defense, rng);
            HurtMate(c, dmg);
            if (e.Def.Key == "wraithlord" && e.Hp < e.MaxHp) e.Hp = Mathf.Min(e.MaxHp, e.Hp + Mathf.Max(1, dmg / 2));   // LifeDrain
        }

        void HurtMate(Companion c, int dmg)
        {
            c.Hp -= dmg;
            c.Hurt = 0.3f;
            Float(V(c.To), 0.95f, dmg.ToString(), Hurt);
            if (c.Hp > 0) return;
            Party?.Remove(c);
            var m = mates.Find(k => k.C == c);
            if (m != null) { DropFigure(m); mates.Remove(m); }
            say($"{c.Title} has fallen in battle!");
        }

        /// <summary>Someone leaves the street (a recruit you've hired joins you instead).</summary>
        public void RemovePerson(Npc n)
        {
            var p = people.Find(k => k.N == n);
            if (p == null) return;
            p.Fig?.Destroy();
            if (p.Stand != null) { if (Application.isPlaying) Object.Destroy(p.Stand); else Object.DestroyImmediate(p.Stand); }
            people.Remove(p);
        }
    }
}
