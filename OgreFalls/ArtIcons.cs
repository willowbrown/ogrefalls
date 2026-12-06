using Raylib_cs;

namespace OgreFalls;

/// <summary>
/// Pixel-art icons for the bag window (GameBag.cs): potions and scrolls in a colour for each kind,
/// weapons by type, and armor and shields tinted by what they're made of. Made once, on first use.
/// </summary>
public static unsafe partial class Art
{
    static readonly Dictionary<string, Texture2D> icons = new();

    static Texture2D Icon(string key, Func<Texture2D> make)
    {
        if (!icons.TryGetValue(key, out var t)) icons[key] = t = make();
        return t;
    }

    static Color Lighter(Color c, float f) => C(c.R + (int)((255 - c.R) * f), c.G + (int)((255 - c.G) * f), c.B + (int)((255 - c.B) * f));

    /// <summary>A round flask of coloured liquid.</summary>
    public static Texture2D PotionIcon(Color liquid) => Icon($"potion{liquid.R},{liquid.G},{liquid.B}", () => Sprite(new[]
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
    public static Texture2D ScrollIcon(Color seal) => Icon($"scroll{seal.R},{seal.G},{seal.B}", () => Sprite(new[]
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

    static Dictionary<char, Color> Metal(Color blade) => new()
    {
        ['w'] = Lighter(blade, 0.5f), ['s'] = blade, ['g'] = C(220, 180, 60), ['h'] = C(110, 70, 40), ['p'] = C(200, 160, 50),
        ['b'] = Mul(blade, 0.6f), ['B'] = blade, ['k'] = Mul(blade, 0.5f), ['K'] = blade,
    };

    public static Texture2D SwordIcon(Color blade) => Icon($"sword{blade.R},{blade.G},{blade.B}", () => Sprite(new[]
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

    public static Texture2D AxeIcon(Color head) => Icon($"axe{head.R},{head.G},{head.B}", () => Sprite(new[]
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

    public static Texture2D MaceIcon(Color head) => Icon($"mace{head.R},{head.G},{head.B}", () => Sprite(new[]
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

    public static Texture2D BowIcon(Color wood) => Icon($"bow{wood.R},{wood.G},{wood.B}", () => Sprite(new[]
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

    public static Texture2D StaffIcon(Color gem) => Icon($"staff{gem.R},{gem.G},{gem.B}", () => Sprite(new[]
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
    public static Texture2D ArmorIcon(Color c) => Icon($"armor{c.R},{c.G},{c.B}", () => Sprite(new[]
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
    public static Texture2D RobeIcon(Color c) => Icon($"robe{c.R},{c.G},{c.B}", () => Sprite(new[]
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
    public static Texture2D GemIcon(Color c) => Icon($"gem{c.R},{c.G},{c.B}", () => Sprite(new[]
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

    public static Texture2D ShieldIcon(Color face) => Icon($"shield{face.R},{face.G},{face.B}", () => Sprite(new[]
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
