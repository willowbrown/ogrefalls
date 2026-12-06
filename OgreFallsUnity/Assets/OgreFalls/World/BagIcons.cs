using System;
using System.Collections.Generic;
using UnityEngine;


namespace OgreFalls.World
{

/// <summary>
/// Pixel-art icons for the bag window (GameBag.cs): potions and scrolls in a colour for each kind,
/// weapons by type, and armor and shields tinted by what they're made of. Made once, on first use.
/// </summary>
static partial class BagIcons
{
    static readonly Dictionary<string, Texture2D> icons = new();

    static Texture2D Icon(string key, Func<Texture2D> make)
    {
        if (!icons.TryGetValue(key, out var t)) icons[key] = t = make();
        return t;
    }

    static Color32 Lighter(Color32 c, float f) => C(c.r + (int)((255 - c.r) * f), c.g + (int)((255 - c.g) * f), c.b + (int)((255 - c.b) * f));

    /// <summary>A round flask of coloured liquid.</summary>
    public static Texture2D PotionIcon(Color32 liquid) => Icon($"potion{liquid.r},{liquid.g},{liquid.b}", () => Sprite(new[]
    {
        "................",
        "................",
        "......cccc......",
        "......kkkk......",
        ".......gg.......",
        ".......gg.......",
        "......gggg......",
        ".....grrrrg.....",
        "....grrwrrrg....",
        "...grrwrrrrrg...",
        "...grwrrrrrrg...",
        "...grrrrrrrrg...",
        "...gRrrrrrrRg...",
        "....gRRrrRRg....",
        ".....gggggg.....",
        "................",
    }, new()
    {
        ['c'] = C(140, 95, 55), ['k'] = C(50, 40, 40), ['g'] = C(190, 210, 220),
        ['r'] = liquid, ['R'] = Mul(liquid, 0.7f), ['w'] = Lighter(liquid, 0.75f),
    }));

    /// <summary>A parchment scroll with a wax seal in the scroll's colour.</summary>
    public static Texture2D ScrollIcon(Color32 seal) => Icon($"scroll{seal.r},{seal.g},{seal.b}", () => Sprite(new[]
    {
        "................",
        "................",
        "..PPPPPPPPPPPP..",
        ".PPppppppppppPP.",
        "..pppppppppppp..",
        "..p.lllllllll.p.",
        "..pppppppppppp..",
        "..p.lllll.ooo...",
        "..ppppppppoyyo..",
        "..p.lllll.oyyo..",
        "..ppppppppoooo..",
        "..pppppppppppp..",
        ".PPppppppppppPP.",
        "..PPPPPPPPPPPP..",
        "................",
        "................",
    }, new()
    {
        ['P'] = C(200, 170, 120), ['p'] = C(235, 215, 165), ['l'] = C(150, 120, 90),
        ['o'] = Mul(seal, 0.75f), ['y'] = seal,
    }));

    static Dictionary<char, Color32> Metal(Color32 blade) => new()
    {
        ['w'] = Lighter(blade, 0.5f), ['s'] = blade, ['g'] = C(220, 180, 60), ['h'] = C(110, 70, 40), ['p'] = C(200, 160, 50),
        ['b'] = Mul(blade, 0.6f), ['B'] = blade, ['k'] = Mul(blade, 0.5f), ['K'] = blade,
    };

    public static Texture2D SwordIcon(Color32 blade) => Icon($"sword{blade.r},{blade.g},{blade.b}", () => Sprite(new[]
    {
        "..............ww",
        ".............wsw",
        "............wsw.",
        "...........wsw..",
        "..........wsw...",
        ".........wsw....",
        "........wsw.....",
        ".......wsw......",
        "..g...wsw.......",
        "..gg.wsw........",
        "...ggsw.........",
        "....gg..........",
        "...hggg.........",
        "..hh..gg........",
        ".hh.............",
        "pp..............",
    }, Metal(blade)));

    public static Texture2D AxeIcon(Color32 head) => Icon($"axe{head.r},{head.g},{head.b}", () => Sprite(new[]
    {
        "..........bb....",
        ".........bBBb...",
        "........bBBBBb..",
        ".......bBBBhBBb.",
        "........bBhhBBb.",
        ".........hhbBb..",
        "........hh..b...",
        ".......hh.......",
        "......hh........",
        ".....hh.........",
        "....hh..........",
        "...hh...........",
        "..hh............",
        ".hh.............",
        "hh..............",
        "................",
    }, Metal(head)));

    public static Texture2D MaceIcon(Color32 head) => Icon($"mace{head.r},{head.g},{head.b}", () => Sprite(new[]
    {
        "..........k.k...",
        ".........kKKKk..",
        "........kKKKKKk.",
        ".........KKKKK..",
        "........kKKKKKk.",
        ".........kKKKk..",
        "........hh.k....",
        ".......hh.......",
        "......hh........",
        ".....hh.........",
        "....hh..........",
        "...hh...........",
        "..hh............",
        ".hh.............",
        "hh..............",
        "................",
    }, Metal(head)));

    public static Texture2D BowIcon(Color32 wood) => Icon($"bow{wood.r},{wood.g},{wood.b}", () => Sprite(new[]
    {
        "......bb........",
        "......sbb.......",
        "......s..bb.....",
        "......s...bb....",
        "......s....bb...",
        "......s.....b...",
        "......s.....bb..",
        "......s......g..",
        "......s......g..",
        "......s.....bb..",
        "......s.....b...",
        "......s....bb...",
        "......s...bb....",
        "......s..bb.....",
        "......sbb.......",
        "......bb........",
    }, new() { ['b'] = wood, ['s'] = C(230, 230, 220), ['g'] = C(90, 50, 30) }));

    public static Texture2D StaffIcon(Color32 gem) => Icon($"staff{gem.r},{gem.g},{gem.b}", () => Sprite(new[]
    {
        "............gg..",
        "...........gGWg.",
        "...........gGGg.",
        "............gg..",
        "..........hh....",
        ".........hh.....",
        "........hh......",
        ".......hh.......",
        "......hh........",
        ".....hh.........",
        "....hh..........",
        "...hh...........",
        "..hh............",
        ".hh.............",
        "hh..............",
        "................",
    }, new() { ['g'] = Mul(gem, 0.7f), ['G'] = gem, ['W'] = Lighter(gem, 0.8f), ['h'] = C(125, 85, 45) }));

    /// <summary>A body piece: a shirt of leather or mail.</summary>
    public static Texture2D ArmorIcon(Color32 c) => Icon($"armor{c.r},{c.g},{c.b}", () => Sprite(new[]
    {
        "................",
        "..AAA......AAA..",
        ".AaaaA....AaaaA.",
        ".AaaaaAAAAaaaaA.",
        ".AaaaaaaaaaaaaA.",
        "..AAaaaLaaaaAA..",
        "....AaaLaaaaA...",
        "....AaaaaaaaA...",
        "....AaaaaaaaA...",
        "....AaaaaaaaA...",
        "....AbbbbbbbA...",
        "....AaaaaaaaA...",
        "....AaaaaaaaA...",
        "....AaaaaaaaA...",
        ".....AAAAAAA....",
        "................",
    }, new() { ['a'] = c, ['A'] = Mul(c, 0.55f), ['L'] = Lighter(c, 0.4f), ['b'] = C(90, 60, 35) }));

    /// <summary>A long robe, for mages and clerics.</summary>
    public static Texture2D RobeIcon(Color32 c) => Icon($"robe{c.r},{c.g},{c.b}", () => Sprite(new[]
    {
        "................",
        "......kkkk......",
        ".....rkrrkr.....",
        "....rrrkkrrr....",
        "...rrrrrrrrrr...",
        "..rr.rrrrrr.rr..",
        "..r..rrrrrr..r..",
        ".....rrggrr.....",
        ".....rrrrrr.....",
        "....rrrrrrrr....",
        "....rrrrrrrr....",
        "...rrrrrrrrrr...",
        "...rrrrrrrrrr...",
        "..rrrrrrrrrrrr..",
        "..RRRRRRRRRRRR..",
        "................",
    }, new() { ['r'] = c, ['R'] = Mul(c, 0.6f), ['k'] = Mul(c, 0.45f), ['g'] = C(220, 180, 60) }));

    public static Texture2D AppleIcon() => Icon("apple", () => Sprite(new[]
    {
        "................",
        "........h.......",
        "........hll.....",
        ".......hlll.....",
        "....rrrhrrr.....",
        "...rrwrrrrrr....",
        "..rrwrrrrrrrr...",
        "..rwrrrrrrrrr...",
        "..rrrrrrrrrrr...",
        "..rrrrrrrrrrR...",
        "..rrrrrrrrrRR...",
        "...rrrrrrrRR....",
        "...RrrrrrRRR....",
        "....RRR.RRR.....",
        "................",
        "................",
    }, new() { ['r'] = C(215, 35, 40), ['R'] = C(150, 20, 30), ['w'] = C(255, 170, 170), ['h'] = C(100, 65, 35), ['l'] = C(80, 170, 60) }));

    public static Texture2D BreadIcon() => Icon("bread", () => Sprite(new[]
    {
        "................",
        "................",
        "................",
        "................",
        ".....bbbbbb.....",
        "...bbBBbBBbbb...",
        "..bBBcBBcBBcBb..",
        ".bBBBBcBBcBBcBb.",
        ".bBBBBBBBBBBBBb.",
        ".bBBBBBBBBBBBBb.",
        ".bbBBBBBBBBBBbb.",
        "..dbbbbbbbbbbd..",
        "...dddddddddd...",
        "................",
        "................",
        "................",
    }, new() { ['b'] = C(170, 105, 45), ['B'] = C(215, 155, 75), ['c'] = C(245, 215, 150), ['d'] = C(115, 70, 30) }));

    public static Texture2D MeatIcon() => Icon("meat", () => Sprite(new[]
    {
        "................",
        "................",
        "........mmmm....",
        "......mmMMMMm...",
        ".....mMMMMMMMm..",
        "....mMMMwMMMMm..",
        "....mMMwMMMMMm..",
        "....mMMMMMMMMm..",
        ".....mMMMMMMm...",
        ".....bmMMMMm....",
        "....bb.mmmm.....",
        "...bb...........",
        ".bbbb...........",
        "bb.bb...........",
        "....b...........",
        "................",
    }, new() { ['m'] = C(120, 55, 30), ['M'] = C(170, 85, 45), ['w'] = C(225, 150, 110), ['b'] = C(240, 235, 215) }));

    /// <summary>A cut gemstone with light catching its facets.</summary>
    public static Texture2D GemIcon(Color32 c) => Icon($"gem{c.r},{c.g},{c.b}", () => Sprite(new[]
    {
        "................",
        "................",
        "................",
        "....dLLLLLLd....",
        "...dLWLggLLgd...",
        "..dLWggggggggd..",
        ".dgggggggggggGd.",
        ".dGGgggggggGGGd.",
        "..dGGgggggGGGd..",
        "...dGGgggGGGd...",
        "....dGGgGGGd....",
        ".....dGGGGd.....",
        "......dGGd......",
        ".......dd.......",
        "................",
        "................",
    }, new() { ['g'] = c, ['G'] = Mul(c, 0.65f), ['L'] = Lighter(c, 0.45f), ['W'] = C(255, 255, 255), ['d'] = Mul(c, 0.35f) }));

    public static Texture2D ShieldIcon(Color32 face) => Icon($"shield{face.r},{face.g},{face.b}", () => Sprite(new[]
    {
        "................",
        "..oooooooooooo..",
        "..oSSSSSSSSSSo..",
        "..oSSSSHHSSSSo..",
        "..oSSSSHHSSSSo..",
        "..oSSHHHHHHSSo..",
        "..oSSHHHHHHSSo..",
        "..oSSSSHHSSSSo..",
        "..oSSSSHHSSSSo..",
        "...oSSSHHSSSo...",
        "...oSSSSSSSSo...",
        "....oSSSSSSo....",
        ".....oSSSSo.....",
        "......oSSo......",
        ".......oo.......",
        "................",
    }, new() { ['o'] = C(70, 60, 55), ['S'] = face, ['H'] = C(220, 180, 60) }));
}

    static partial class BagIcons
    {
        public static Color32 C(int r, int g, int b, int a = 255) =>
            new Color32((byte)Mathf.Clamp(r, 0, 255), (byte)Mathf.Clamp(g, 0, 255), (byte)Mathf.Clamp(b, 0, 255), (byte)Mathf.Clamp(a, 0, 255));

        static Color32 Mul(Color32 c, float f) => C((int)(c.r * f), (int)(c.g * f), (int)(c.b * f), c.a);

        /// <summary>A 16x16 picture from rows of letters, each letter a colour (Art.Sprite). Row 0 is the top.</summary>
        static Texture2D Sprite(string[] rows, Dictionary<char, Color32> pal, int w = 16, int h = 16)
        {
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    char ch = y < rows.Length && x < rows[y].Length ? rows[y][x] : '.';
                    px[(h - 1 - y) * w + x] = pal.TryGetValue(ch, out var col) ? col : new Color32(0, 0, 0, 0);
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}
