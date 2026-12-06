using System.Numerics;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// The Shattered Isles' special goods (step 4), sold in the Isles' magic shops (Shops.cs):
///   Frost Scroll (Q): every foe in sight is frozen solid for a few seconds (a boss shakes it off sooner);
///   Fireproof Cloak: lava and burning ground can't hurt you (Realtime.BurnOnLava, GameCinder.UpdateBurns);
///   Ring of the Isles: +20 max health, like the Ring of Vigor.
/// </summary>
partial class Game
{
    void CastFrost()
    {
        if (frostScrolls <= 0) { Log("You have no frost scrolls. The magic shops of the Shattered Isles sell them.", Gray); return; }
        frostScrolls--;
        Sfx.Play(Snd.Thunder, 0.6f, 0f, 1.6f);
        Sfx.Play(Snd.Wail, 0.5f);
        var victims = map.Enemies.Where(e => Dist(e.X, e.Z, px, pz) <= 7 && map.LineOfSight(px, pz, e.X, e.Z) && !Submerged(e)).ToList();
        if (victims.Count == 0) { Log("A bitter wind howls around you, but freezes nothing.", Gray); return; }
        Log($"A bitter wind freezes {victims.Count} foe{(victims.Count > 1 ? "s" : "")} where they stand!", C(150, 210, 255));
        foreach (var v in victims)
        {
            v.FrozenUntil = time + (v.Has(Trait.Boss) ? 1.5f : 4f);
            flashes.Add(new Flash { Pos = new Vector3(v.To.X, 0.5f, v.To.Y), Life = 0.4f });
            HurtEnemy(v, 6 + level, "The frost bites", C(150, 210, 255), false);
        }
    }
}
