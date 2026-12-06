using System;
using System.Collections.Generic;
using UnityEngine;
using Num = System.Numerics;

namespace OgreFalls.World
{
    /// <summary>
    /// How bosses fight (BossBrain.cs) and what killing them gives you (GamePlay.Kill, GameCinder.EmberKey,
    /// GameIsles.SailOn, GameForge.PlayOn). Every boss speaks when it sees you, turns furious below two thirds of its
    /// health (faster) and desperate below a third (calls its helpers, once), and has its own move: the Spider Queen's
    /// fan of venom, the Bandit Lord's lunge and parry, the Wraith Lord's blink behind you, the Ogre King's and Jarl
    /// Hrimfang's slam. The Cinder Queen, Old Gnasher and Morvanna fight as plain bosses for now (their burning
    /// ground, diving and titan fists aren't ported).
    /// </summary>
    sealed partial class Inhabitants
    {
        /// <summary>Shows a box of text (the boss rewards). Set by the player.</summary>
        public Action<Dialog> ShowDialog;
        /// <summary>Writes the save now (after a victory, as the raylib game does). Set by the player.</summary>
        public Func<bool> SaveNow;
        /// <summary>The Ogre King or the Ember Witch has fallen: the player shows the victory screen.</summary>
        public Action<string> Won;
        /// <summary>Which way you face (game coordinates): "behind you" for the Wraith Lord.</summary>
        public Vector2 YouFacing = Vector2.up;

        readonly HashSet<Enemy> bossSpoke = new HashSet<Enemy>();

        string ClassLine(BossScript s) => Me != null ? s.ClassLines[(int)Me.Class] : "";

        /// <summary>A boss has just noticed you: its speech, tuned to who you are and what you've done.</summary>
        void BossSpiel(Enemy e)
        {
            if (!bossSpoke.Add(e) || !(BossScripts.Script(e.Def.Key) is BossScript s)) { Tell($"The {e.Name} turns to face you!"); return; }
            if (e.Def.Key == "oldgnasher") { say(s.Spiel[0]); return; }
            var lines = new List<string> { s.Spiel[0] };
            if (Me != null) foreach (var (boss, line) in s.Deeds) if (Me.Flags.Contains("slain:" + boss)) lines.Add(line);
            if (ClassLine(s) != "") lines.Add(ClassLine(s));
            for (int i = 1; i < s.Spiel.Length; i++) lines.Add(s.Spiel[i]);
            say($"{e.Name}: \"{string.Join(" ", lines)}\"");
            Voice.Speak(string.Join(" ", lines), e.Def.Key);
        }

        /// <summary>A boss is hurt: furious at two thirds, desperate at a third (and calls for help).</summary>
        void BossHurt(Enemy e)
        {
            if (!e.Has(Trait.Boss) || e.Hp <= 0 || !(BossScripts.Script(e.Def.Key) is BossScript s)) return;
            int phase = e.Hp <= e.MaxHp / 3 ? 2 : e.Hp <= e.MaxHp * 2 / 3 ? 1 : 0;
            if (phase <= e.Phase) return;
            e.Phase = phase;
            e.SpecialCd = Mathf.Min(e.SpecialCd, 1.5f);
            string line = phase == 1 ? s.Furious : s.Desperate;
            string said = e.Def.Key == "oldgnasher" ? line : $"{e.Name}: \"{line}\"";
            if (e.Def.Key != "oldgnasher") Voice.Speak(line, e.Def.Key);
            if (phase == 1) say(said + $" The {e.Name} is furious!");
            else { say(said); Summon(e, s.Minion, s.Minions); }
        }

        string Gloat(Enemy e) =>
            e.Has(Trait.Boss) && BossScripts.Script(e.Def.Key) is BossScript s ? (e.Def.Key == "oldgnasher" ? " " + s.Gloat : $" {e.Name}: \"{s.Gloat}\"") : "";

        /// <summary>Its helpers appear around it, already angry (BossBrain.SummonMinions).</summary>
        void Summon(Enemy boss, string key, int count)
        {
            if (!Bestiary.Defs.TryGetValue(key, out var def)) return;
            int made = 0;
            for (int tries = 0; tries < 40 && made < count; tries++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = 1.2f + (float)rng.NextDouble() * 1.6f;
                var at = V(boss.To) + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                int x = Mathf.RoundToInt(at.x), z = Mathf.RoundToInt(at.y);
                if (!map.In(x, z) || !map.Walkable(x, z) || HitsWall(at, 0.3f)) continue;
                bool crowded = false;
                foreach (var o in map.Enemies) if (Vector2.Distance(V(o.To), at) < 0.7f) { crowded = true; break; }
                if (crowded) continue;
                int tier = map.Place?.Continent == 2 ? map.Tier : 0;
                var m = Add(def, at, Math.Max(0, tier - def.Level));
                m.Awake = true; m.AtkCd = 1.2f; m.RangedCd = 2.5f;
                Flash(FootOf(m) + Vector3.up * 0.4f, new Color(1f, 0.5f, 0.4f), 0.4f);
                made++;
            }
            if (made > 0) say($"{made} {(made == 1 ? def.Name : def.Name.EndsWith("wolf") ? def.Name.Substring(0, def.Name.Length - 1) + "ves" : def.Name + "s")} answer{(made == 1 ? "s" : "")} the {boss.Name}'s call!");
        }

        Enemy Add(EnemyDef def, Vector2 at, int bonus)
        {
            int x = Mathf.RoundToInt(at.x), z = Mathf.RoundToInt(at.y);
            var m = Bestiary.Make(def, x, z, bonus);
            m.From = m.To = new Num.Vector2(at.x, at.y);
            m.Live = true; m.AtkCd = 1f; m.RangedCd = 2f;
            map.Enemies.Add(m);
            foes.Add(new Foe { E = m, Seed = map.Enemies.Count * 7 + x * 3 });
            return m;
        }

        // For the play test: a creature put down where you say, a blow from nowhere, and whether a boss has spoken.
        internal Enemy Bring(string key, Vector2 at) => Add(Bestiary.Defs[key], at, 0);
        internal void Wound(Enemy e, int dmg) { var f = foes.Find(o => o.E == e); if (f != null) HurtFoe(f, dmg, Color.white); }
        internal bool Spoke(Enemy e) => bossSpoke.Contains(e);
        internal Enemy SummonGnasher() { gnasherChecked = false; EnsureGnasher(); return map.Enemies.Find(e => e.Def.Key == "oldgnasher"); }
        internal bool IsSubmerged(Enemy e) => Submerged(e);
        internal void ChillAt(Vector2 you, float secs) => Chill(you, secs);

        /// <summary>How much faster a boss moves and strikes right now: furious, and lunging.</summary>
        float BossHaste(Enemy e) => (e.Phase >= 1 ? 1.2f : 1f) * (time < e.LungeUntil ? 2.3f : 1f);

        /// <summary>A boss's special move when it's ready. True while it's busy (a club held up): no walking or striking.</summary>
        bool BossThink(Enemy e, float dt, Vector2 you, float d, bool los)
        {
            e.SpecialCd -= dt;
            switch (e.Def.Key)
            {
                case "ogreking":
                case "hrimfang":
                    if (e.SlamAt >= 0)
                    {
                        if (time < e.SlamAt) return true;   // the club is up: last chance to back away
                        e.SlamAt = -1f;
                        Slam(e, you);
                        e.SpecialCd = e.Phase >= 2 ? 4.5f : 7f;
                        e.AtkCd = 1.2f;
                        return true;
                    }
                    if (e.SpecialCd <= 0 && d < 2.6f)
                    {
                        e.SlamAt = time + 0.9f;
                        say(e.Def.Key == "hrimfang" ? "Jarl Hrimfang raises his great axe, and frost gathers around him! Get back!" : "The Ogre King raises his club high! Get back!");
                        Float(V(e.To), LabelHeight(e) + 0.3f, "!!", Hurt);
                        return true;
                    }
                    break;
                case "spiderqueen":
                    if (e.SpecialCd <= 0 && los && d < 8f)
                    {
                        int shots = e.Phase >= 2 ? 5 : 3;
                        say("The Spider Queen sprays venom!");
                        var dir = you - V(e.To);
                        for (int i = 0; i < shots; i++)
                        {
                            float a = (i - (shots - 1) / 2f) * 0.3f;
                            var turned = new Vector2(dir.x * Mathf.Cos(a) - dir.y * Mathf.Sin(a), dir.x * Mathf.Sin(a) + dir.y * Mathf.Cos(a));
                            EnemyRanged(e, you, V(e.To) + turned, true);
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
                        e.AtkCd = Mathf.Min(e.AtkCd, 0.2f);
                        say("The Bandit Lord lunges at you!");
                        e.SpecialCd = e.Phase >= 1 ? 4f : 6f;
                    }
                    break;
                case "cinderqueen":
                    CinderSpit(e, you, d, los);
                    break;
                case "oldgnasher":
                    return GnasherThink(e, dt, you, d);
                case "morvanna":
                    return MorvannaThink(e, you);
                case "wraithlord":
                    if (e.SpecialCd <= 0 && e.Phase >= 1 && d < 9f && BlinkSpot(you) is Vector2 spot)
                    {
                        Flash(FootOf(e) + Vector3.up * 0.5f, new Color(0.7f, 0.5f, 1f), 0.4f);
                        e.From = e.To = new Num.Vector2(spot.x, spot.y);
                        e.X = Mathf.RoundToInt(spot.x); e.Z = Mathf.RoundToInt(spot.y);
                        Flash(FootOf(e) + Vector3.up * 0.5f, new Color(0.7f, 0.5f, 1f), 0.4f);
                        say("The Wraith Lord vanishes... and appears behind you!");
                        e.AtkCd = 0.35f;
                        e.SpecialCd = e.Phase >= 2 ? 5f : 7.5f;
                    }
                    break;
            }
            return false;
        }

        /// <summary>A clear spot just behind you (where you aren't looking).</summary>
        Vector2? BlinkSpot(Vector2 you)
        {
            var back = -YouFacing;
            if (back.sqrMagnitude < 1e-4f) return null;
            back.Normalize();
            int yx = Mathf.RoundToInt(you.x), yz = Mathf.RoundToInt(you.y);
            foreach (float turn in new[] { 0f, 0.6f, -0.6f, 1.2f, -1.2f, 1.7f, -1.7f })
                foreach (float dist in new[] { 1.1f, 0.9f, 1.5f })
                {
                    var dir = new Vector2(back.x * Mathf.Cos(turn) - back.y * Mathf.Sin(turn), back.x * Mathf.Sin(turn) + back.y * Mathf.Cos(turn));
                    var at = you + dir * dist;
                    int x = Mathf.RoundToInt(at.x), z = Mathf.RoundToInt(at.y);
                    if (map.In(x, z) && map.Walkable(x, z) && !HitsWall(at, 0.3f) && map.LineOfSight(x, z, yx, yz)) return at;
                }
            return null;
        }

        /// <summary>The club (or Hrimfang's axe) comes down: you're hit hard if you didn't step back.</summary>
        void Slam(Enemy e, Vector2 you)
        {
            bool frost = e.Def.Key == "hrimfang";
            float reach = frost ? 2.8f : 2.4f;
            e.AttackAt = time;
            Flash(FootOf(e) + Vector3.up * 0.2f, frost ? new Color(0.6f, 0.85f, 1f) : new Color(1f, 0.8f, 0.5f), 0.6f);
            if (Me == null || Me.Dead || Vector2.Distance(you, V(e.To)) >= reach)
            {
                say(frost ? "The frost cracks across the floor, but reaches no one!" : "The ground shakes, but the slam misses everyone!");
                return;
            }
            int dmg = Fighter.Damage(e.Atk + 6, Me.Defense, rng);
            say(frost ? $"The frost bites deep! ({dmg} damage)" : $"The slam knocks you off your feet! ({dmg} damage)");
            HurtYou(e, you, dmg);
        }

        /// <summary>Damage to you from a creature; at 0 health you fall (and a boss has a last word).</summary>
        void HurtYou(Enemy e, Vector2 you, int dmg, string by = null)
        {
            Me.Hp -= dmg;
            YouHurtAt = time;
            Sounds.Play(Snd.Hurt);
            Float(you, 1.05f, "-" + dmg, Hurt);
            if (Me.Hp > 0) return;
            Me.Hp = 0;
            Sounds.Play(Snd.Death, 1f, 0f);
            Slain?.Invoke(e == null ? by ?? "something" : (e.Has(Trait.Boss) ? $"the {e.Name}" : $"a {e.Name}") + "." + Gloat(e));
        }

        /// <summary>Hurt by something that isn't a creature (a spike trap).</summary>
        public void HurtBy(Vector2 you, int dmg, string by) { if (Me != null && !Me.Dead) HurtYou(null, you, dmg, by); }

        // ------------------------------------------------------------------ rewards

        int EmberKeys => (Me.Flags.Contains("emberkey:ice") ? 1 : 0) + (Me.Flags.Contains("emberkey:fire") ? 1 : 0) + (Me.Flags.Contains("emberkey:sea") ? 1 : 0);

        /// <summary>What a slain boss leaves you (GamePlay.Kill). Returns false if nothing special happens.</summary>
        bool BossReward(Enemy e)
        {
            switch (e.Def.Key)
            {
                case "banditlord":
                    Me.Flags.Add("seal");
                    Show("The Captain's Seal", "Among the Bandit Lord's plunder you find the Captain's Seal!",
                        "The ferryman at the port will now carry you east, to the land of the ogres.");
                    return true;
                case "hrimfang":
                case "cinderqueen":
                case "oldgnasher":
                {
                    bool fire = e.Def.Key == "cinderqueen", sea = e.Def.Key == "oldgnasher";
                    Me.Flags.Add(sea ? "emberkey:sea" : fire ? "emberkey:fire" : "emberkey:ice");
                    int n = EmberKeys;
                    string nth = n switch { 1 => "first", 2 => "second", _ => "third" };
                    Show($"The {nth} Ember Key",
                        sea ? "Old Gnasher rolls over in the surf and sinks for the last time. Along the shore, the fishermen of the Isles will cheer tonight."
                            : fire ? "The Cinder Queen sinks into the cooling stone with a last long hiss, and the Obsidian Halls go dark."
                            : "Jarl Hrimfang crashes to the ice, and the caverns fall silent.",
                        "You find a key of black iron with an ember glowing at its heart: an Ember Key, one of the three that seal the Titan's Forge.",
                        n switch
                        {
                            1 => "Two more keys remain, with the Ember Witch's other lieutenants.",
                            2 => "One key remains, with the last of the Ember Witch's lieutenants.",
                            _ => "All three are yours. The Titan's Forge on Mount Kharun awaits.",
                        });
                    return true;
                }
                case "ogreking":
                    Me.Flags.Add("chart");
                    bool saved = SaveNow?.Invoke() ?? false;
                    if (Won != null) { Won("ogreking"); return true; }
                    Show("Victory!", "The Ogre King is dead, and the ogres scatter into the hills. The land is safe at last.",
                        "Among his treasure you find a sea chart, drawn on sealskin. It shows islands far to the east, past reefs no ship has ever crossed: the Shattered Isles.",
                        "Scrawled in the corner, in a woman's hand: \"For the ogres' gold. The titan stirs. M.\"",
                        "Someone sent the Ogre King his orders. The captain at the docks of the eastern port might be able to read this chart.",
                        saved ? "Your game has been saved." : "");
                    return true;
                case "morvanna":
                {
                    bool ok = SaveNow?.Invoke() ?? false;
                    if (Won != null) { Won("morvanna"); return true; }
                    Show("The Isles are free",
                        "With the Ember Witch gone, the fire in the Titan's Forge burns low, and deep below Mount Kharun the titan sleeps on.",
                        "The boats are out on the water again, and every inn on the Isles will want to hear the story.",
                        "There's still plenty to do: any tasks left undone, and every land to explore." + (ok ? " Your game has been saved." : ""));
                    return true;
                }
                case "firecrystal":
                {
                    int left = 0;
                    Enemy witch = null;
                    foreach (var o in map.Enemies) { if (o.Def.Key == "firecrystal") left++; if (o.Def.Key == "morvanna") witch = o; }
                    if (left > 0) { say($"A fire crystal shatters! ({left} still burning)"); return true; }
                    if (witch == null) { say("The last fire crystal shatters, and the forge grows dim."); return true; }
                    witch.Armor /= 2;
                    say($"The last fire crystal shatters! The Ember Witch staggers, her power broken! {witch.Name}: \"No! NO! My crystals!\"");
                    return true;
                }
            }
            return false;
        }

        void Show(string title, params string[] lines)
        {
            var d = new Dialog { Title = title };
            foreach (var l in lines) if (!string.IsNullOrEmpty(l)) d.Lines.Add(l);
            d.Options.Add(("Onward", null));
            if (ShowDialog != null) ShowDialog(d); else say(string.Join(" ", d.Lines));
        }
    }
}
