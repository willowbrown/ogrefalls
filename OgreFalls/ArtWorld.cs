using Raylib_cs;

namespace OgreFalls;

/// <summary>
/// Overworld/town textures and every creature, person and prop sprite. Most characters are
/// built from a few pixel templates (human, wizard, beast, ogre, spider...) with different palettes.
/// </summary>
public static unsafe partial class Art
{
    // ------------------------------------------------------------------ procedural textures

    static Texture2D Gen(int seed, Func<int, int, Random, Color> f)
    {
        var px = new Color[S * S];
        var r = new Random(seed);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
                px[y * S + x] = f(x, y, r);
        return Make(S, S, px);
    }

    static float N(Random r, float spread) => 1f - spread / 2 + (float)r.NextDouble() * spread;

    public static Dictionary<string, Texture2D> WorldTextures() => new()
    {
        ["grass"] = Gen(11, (x, y, r) =>
        {
            float n = N(r, 0.3f);
            if (r.Next(9) == 0) return Mul(C(70, 120, 45), n);
            if (r.Next(40) == 0) return C(200, 190, 90);
            return Mul(C(88, 148, 58), n * (0.9f + 0.1f * MathF.Sin(x * 0.4f + y * 0.7f)));
        }),
        ["sand"] = Gen(12, (x, y, r) => Mul(C(214, 196, 140), N(r, 0.18f) * (r.Next(25) == 0 ? 0.8f : 1f))),
        ["road"] = Gen(13, (x, y, r) =>
        {
            if (r.Next(14) == 0) return Mul(C(140, 130, 115), N(r, 0.3f));
            return Mul(C(150, 118, 78), N(r, 0.22f));
        }),
        ["planks"] = Gen(14, (x, y, r) =>
        {
            int plank = y / 8, ly = y % 8;
            if (ly == 7) return C(50, 34, 20);
            if ((x + plank * 11) % 32 == 0) return C(60, 40, 24);
            return Mul(C(140, 98, 58), (0.85f + Hash(plank + 7) * 0.25f) * N(r, 0.1f));
        }),
        ["water"] = Gen(15, (x, y, r) =>
        {
            float wave = MathF.Sin((x + y * 0.5f) * MathF.PI * 2 / 16f) + MathF.Sin((x * 0.5f - y) * MathF.PI * 2 / 32f);
            var c = Mul(C(60, 110, 170), 0.9f + wave * 0.06f + (float)r.NextDouble() * 0.04f);
            return wave > 1.6f ? C(150, 190, 225) : c;
        }),
        ["rock"] = Gen(16, (x, y, r) =>
        {
            float n = N(r, 0.25f) * (0.85f + 0.15f * MathF.Sin(x * 0.3f + y * 0.9f));
            if (r.Next(60) == 0) return C(60, 58, 56);
            return Mul(C(128, 122, 114), n);
        }),
        ["cobble"] = Gen(17, (x, y, r) =>
        {
            int cx = x / 8, cy = y / 8, lx = x % 8, ly = y % 8;
            int ox = (cy % 2) * 4;
            lx = (x + ox) % 8;
            float dx = lx - 3.5f, dy = ly - 3.5f;
            if (dx * dx + dy * dy > 13f) return C(70, 66, 60);
            return Mul(C(150, 144, 134), (0.8f + Hash((x + ox) / 8 + cy * 13) * 0.3f) * N(r, 0.1f) * (dy < -1 ? 1.1f : 1f));
        }),
        ["palisade"] = Gen(18, (x, y, r) =>
        {
            int log = x / 6, lx = x % 6;
            if (lx == 0) return C(45, 30, 18);
            float round = 1f - MathF.Abs(lx - 3f) * 0.08f;
            if (y < 3 && (lx == 1 || lx == 5)) return C(45, 30, 18);
            return Mul(C(120, 84, 50), round * (0.85f + Hash(log + 40) * 0.25f) * N(r, 0.12f));
        }),
        ["house"] = Gen(19, (x, y, r) =>
        {
            bool beam = x < 3 || x > 28 || y < 3 || y > 28 || (x >= 15 && x <= 16) || (y >= 15 && y <= 16 && x > 2 && x < 29);
            if (beam) return Mul(C(92, 60, 36), N(r, 0.15f));
            return Mul(C(226, 214, 186), N(r, 0.1f));
        }),
        ["housedoor"] = Gen(20, (x, y, r) =>
        {
            bool door = x >= 9 && x <= 22 && y >= 8;
            if (door)
            {
                if (x == 9 || x == 22 || y == 8) return C(60, 38, 22);
                if (x == 19 && y == 20) return C(220, 190, 80);
                return Mul(C(120, 72, 40), (x % 4 == 0 ? 0.8f : 1f) * N(r, 0.1f));
            }
            bool beam = x < 3 || x > 28 || y < 3;
            return beam ? Mul(C(92, 60, 36), N(r, 0.15f)) : Mul(C(226, 214, 186), N(r, 0.1f));
        }),
        ["roof"] = Gen(21, (x, y, r) =>
        {
            int row = y / 6, ly = y % 6;
            int ox = (row % 2) * 4;
            if (ly == 5 || (x + ox) % 8 == 0) return C(70, 28, 22);
            return Mul(C(160, 62, 44), (0.85f + Hash(row * 5 + (x + ox) / 8) * 0.25f) * N(r, 0.1f) * (ly == 0 ? 1.15f : 1f));
        }),
        ["plaster"] = Gen(22, (x, y, r) =>
        {
            if (y >= 22) return y == 22 ? C(70, 46, 28) : Mul(C(118, 80, 48), (x % 8 == 0 ? 0.75f : 1f) * N(r, 0.1f));
            return Mul(C(214, 196, 162), N(r, 0.08f));
        }),
        ["woodfloor"] = Gen(23, (x, y, r) =>
        {
            int plank = x / 8, lx = x % 8;
            if (lx == 7 || (y + plank * 13) % 32 == 0) return C(66, 42, 24);
            return Mul(C(150, 104, 64), (0.85f + Hash(plank + 70) * 0.25f) * N(r, 0.08f));
        }),
        ["cavewall"] = Gen(24, (x, y, r) =>
        {
            float n = N(r, 0.3f) * (0.8f + 0.2f * MathF.Sin(x * 0.45f + MathF.Sin(y * 0.3f) * 3f));
            return Mul(C(96, 82, 70), n);
        }),
        ["cavefloor"] = Gen(25, (x, y, r) => r.Next(18) == 0 ? C(70, 62, 54) : Mul(C(98, 86, 72), N(r, 0.25f))),
        // The Icewell Caverns (the Shattered Isles): walls of old blue ice with pale streaks, and a frosted floor.
        ["icewall"] = Gen(61, (x, y, r) =>
        {
            float n = N(r, 0.18f) * (0.85f + 0.15f * MathF.Sin(x * 0.25f + MathF.Sin(y * 0.5f) * 2.5f));
            if (r.Next(30) == 0) return C(190, 225, 255);
            return Mul(C(104, 160, 228), n);
        }),
        ["icefloor"] = Gen(62, (x, y, r) => r.Next(14) == 0 ? C(190, 222, 250) : Mul(C(140, 184, 232), N(r, 0.15f))),
        ["swamp"] = Gen(26, (x, y, r) =>
        {
            // Dark, wet mud with patches of slimy green and little pools of standing water.
            float n = N(r, 0.25f) * (0.85f + 0.15f * MathF.Sin(x * 0.35f + MathF.Sin(y * 0.4f) * 2f));
            if (r.Next(30) == 0) return C(52, 70, 62);
            if (r.Next(7) == 0) return Mul(C(78, 96, 48), n);
            return Mul(C(72, 70, 46), n);
        }),
        ["desert"] = Gen(27, (x, y, r) =>
        {
            // Warm, wind-blown sand: orange-gold with darker grains and faint streaks.
            float n = N(r, 0.18f) * (0.92f + 0.08f * MathF.Sin(x * 0.5f + y * 0.15f));
            if (r.Next(22) == 0) return Mul(C(176, 120, 70), n);
            return Mul(C(224, 176, 108), n);
        }),
        ["snow"] = Gen(28, (x, y, r) =>
        {
            // Bright snow with faint blue shadows and the odd sparkle.
            if (r.Next(40) == 0) return C(255, 255, 255);
            float n = N(r, 0.08f) * (0.95f + 0.05f * MathF.Sin(x * 0.3f + y * 0.45f));
            return r.Next(9) == 0 ? Mul(C(208, 220, 236), n) : Mul(C(236, 242, 250), n);
        }),
        ["tundra"] = Gen(29, (x, y, r) =>
        {
            // Cold, tussocky ground: olive and rust grasses, grey lichen, flecks of old snow.
            if (r.Next(26) == 0) return C(232, 238, 244);
            if (r.Next(8) == 0) return Mul(C(150, 150, 130), N(r, 0.2f));
            if (r.Next(5) == 0) return Mul(C(140, 100, 64), N(r, 0.2f));
            return Mul(C(116, 122, 78), N(r, 0.22f));
        }),
        ["jungle"] = Gen(30, (x, y, r) =>
        {
            // Dark, damp forest floor: rich soil, fallen leaves and moss.
            if (r.Next(10) == 0) return Mul(C(120, 84, 44), N(r, 0.2f));
            if (r.Next(4) == 0) return Mul(C(48, 96, 40), N(r, 0.25f));
            return Mul(C(58, 72, 36), N(r, 0.25f));
        }),
        ["ash"] = Gen(31, (x, y, r) =>
        {
            // Grey volcanic ash and cinders, with the odd ember still glowing.
            if (r.Next(70) == 0) return C(230, 110, 40);
            if (r.Next(8) == 0) return Mul(C(40, 36, 36), N(r, 0.2f));
            return Mul(C(86, 80, 78), N(r, 0.25f));
        }),
        ["lava"] = Gen(32, (x, y, r) =>
        {
            // Molten rock: bright yellow-orange veins between darker cooling crust.
            float v = MathF.Sin(x * 0.4f + MathF.Sin(y * 0.3f) * 2.5f) + MathF.Sin(y * 0.33f - x * 0.15f);
            if (v > 1.1f) return C(255, 230, 120);
            if (v > 0.2f) return Mul(C(255, 140, 30), N(r, 0.12f));
            if (v > -0.8f) return Mul(C(200, 60, 20), N(r, 0.15f));
            return Mul(C(70, 30, 20), N(r, 0.2f));
        }),
        ["brick"] = Wall(),
        ["dfloor"] = Floor(),
        ["ceiling"] = Ceiling(),
        ["door"] = Door(),
        ["secret"] = Wall(cracked: true),
        ["obsidian"] = Wall(obsidian: true),
        ["obsidiansecret"] = Wall(cracked: true, obsidian: true),
        ["obsidianfloor"] = Floor(obsidian: true),
        ["forgewall"] = Wall(obsidian: true, forge: true),
        ["forgesecret"] = Wall(cracked: true, obsidian: true, forge: true),
        ["trap"] = Floor(spikes: true),
        ["stairs"] = Stairs(),
    };

    // ------------------------------------------------------------------ shop signs (3x5 pixel font)

    static readonly Dictionary<char, string[]> Font = new()
    {
        ['A'] = new[] { ".x.", "x.x", "xxx", "x.x", "x.x" },
        ['C'] = new[] { "xxx", "x..", "x..", "x..", "xxx" },
        ['E'] = new[] { "xxx", "x..", "xx.", "x..", "xxx" },
        ['G'] = new[] { "xxx", "x..", "x.x", "x.x", "xxx" },
        ['I'] = new[] { "xxx", ".x.", ".x.", ".x.", "xxx" },
        ['L'] = new[] { "x..", "x..", "x..", "x..", "xxx" },
        ['M'] = new[] { "x.x", "xxx", "xxx", "x.x", "x.x" },
        ['N'] = new[] { "xx.", "x.x", "x.x", "x.x", "x.x" },
        ['O'] = new[] { "xxx", "x.x", "x.x", "x.x", "xxx" },
        ['P'] = new[] { "xxx", "x.x", "xxx", "x..", "x.." },
        ['R'] = new[] { "xx.", "x.x", "xx.", "x.x", "x.x" },
        ['S'] = new[] { "xxx", "x..", "xxx", "..x", "xxx" },
        ['T'] = new[] { "xxx", ".x.", ".x.", ".x.", ".x." },
    };

    public static Texture2D Sign(string text)
    {
        int w = text.Length * 4 + 3, h = 9;
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = x == 0 || y == 0 || x == w - 1 || y == h - 1 ? C(50, 32, 18) : C(110, 72, 40);
        for (int i = 0; i < text.Length; i++)
        {
            if (!Font.TryGetValue(text[i], out var g)) continue;
            for (int gy = 0; gy < 5; gy++)
                for (int gx = 0; gx < 3; gx++)
                    if (g[gy][gx] == 'x') px[(gy + 2) * w + 2 + i * 4 + gx] = C(245, 210, 90);
        }
        return Make(w, h, px);
    }

    // ------------------------------------------------------------------ sprite templates

    // People stand on long legs (rows 10-15) so the 3D figure has something to walk with (see SmoothFigure).
    static readonly string[] Human =
    {
        "......hhhh......",
        ".....hhhhhh.....",
        ".....hssssh.....",
        ".....sesses.....",
        "......ssss......",
        "....cccccccc....",
        "...cccccccccc...",
        "...sccccccccs...",
        "...s.cbbbbc.s...",
        ".....dddddd.....",
        ".....dd..dd.....",
        ".....dd..dd.....",
        ".....dd..dd.....",
        ".....dd..dd.....",
        ".....dd..dd.....",
        "....bbb..bbb....",
    };

    // A robe to the knee, with legs and boots below it.
    static readonly string[] Wizard =
    {
        ".......hh.......",
        "......hhhh......",
        "....hhhhhhhh....",
        ".....sssss......",
        ".....sesses.....",
        "......ssss......",
        "....cccccccc....",
        "...cccccccccc...",
        "...sccccccccs...",
        "...s.cbbbbc.s...",
        ".....cccccc.....",
        "....cccccccc....",
        ".....dd..dd.....",
        ".....dd..dd.....",
        ".....dd..dd.....",
        "....bbb..bbb....",
    };

    static readonly string[] Beast =
    {
        "................",
        "................",
        "................",
        "................",
        "..g.............",
        "..gg............",
        ".gggg...........",
        "gegggg......g...",
        "ggggggggggggg...",
        "kgggggggggggg...",
        "..gggggggggggg..",
        "...gggggggggg.g.",
        "...gg.gg..gg....",
        "...gg.gg..gg....",
        "...gg.gg..gg....",
        "...kk.kk..kk....",
    };

    static readonly string[] OgreRows =
    {
        "................",
        ".....oooooo.....",
        "....oooooooo....",
        "....orroorro....",
        "....oooooooo....",
        "....owoooowo....",
        "...oooooooooo...",
        "..oooobbbboooo..",
        ".ooo.obbbbo.ooo.",
        ".oo..obbbbo..oo.",
        ".oo..obbbbo..oo.",
        ".cc..bbbbbb..cc.",
        ".cc..bb..bb.....",
        ".....oo..oo.....",
        ".....oo..oo.....",
        "....ooo..ooo....",
    };

    static readonly string[] Spider =
    {
        "................",
        "................",
        "................",
        "................",
        "................",
        "..k..........k..",
        "...k..kkkk..k...",
        "k...kkkkkkkk...k",
        ".k.kkrkkkkrkk.k.",
        "..kkkkkkkkkkkk..",
        ".k.kkkkkkkkkk.k.",
        "k...kkkkkkkk...k",
        "...k..kkkk..k...",
        "..k..........k..",
        "................",
        "................",
    };

    /// <summary>A fire crystal of the Titan's Forge: a tall glowing shard on a black stone base.</summary>
    static readonly string[] Crystal =
    {
        ".......y........",
        "......yry.......",
        "......yrr.......",
        ".....yrrrd......",
        ".....yrrrd......",
        "....yyrrrdd.....",
        "....yrrrrrd.....",
        "....yrrrrrd.....",
        "...yrrrrrrdd....",
        "...yrrrrrrrd....",
        "...yrrrrrrrd....",
        "...yyrrrrrdd....",
        "....yrrrrrd.....",
        "...kkkkkkkkkk...",
        "..kkkkkkkkkkkk..",
        "................",
    };

    static readonly string[] Ghost =
    {
        "................",
        ".....wwwwww.....",
        "....wwwwwwww....",
        "...wwkwwwwkww...",
        "...wwkwwwwkww...",
        "...wwwwwwwwww...",
        "...wwwwkkwwww...",
        "..wwwwwwwwwwww..",
        "..wwwwwwwwwwww..",
        ".wwwwwwwwwwwwww.",
        ".wwwwwwwwwwwwww.",
        ".wwwwwwwwwwwwww.",
        ".www.wwwww.wwww.",
        "..w..www.w..ww..",
        "..........w.....",
        "................",
    };

    static readonly string[] Winged =
    {
        "................",
        "................",
        "w..............w",
        "ww....hhhh....ww",
        "www..hhhhhh..www",
        "wwww.hekkeh.wwww",
        "wwwwwhhhhhhwwwww",
        ".wwwwbbbbbbwwww.",
        "..wwwbbbbbbwww..",
        "...wwbbbbbbww...",
        ".....bbbbbb.....",
        ".....b.bb.b.....",
        "....tt....tt....",
        "...t..t..t..t...",
        "................",
        "................",
    };

    static readonly string[] Serpent =
    {
        "................",
        "................",
        "................",
        "..........ggg...",
        ".........gegg...",
        ".........ggggk..",
        "..........gg....",
        "..........gg....",
        "...ggg....gg....",
        "..gg.gg..gg.....",
        ".gg...gggg......",
        ".g.....gg.......",
        ".gg.............",
        "bbbbbbbbbbbbbbbb",
        ".bbbbbbbbbbbbbb.",
        "................",
    };

    static string[] Overlay(string[] rows, params (int x, int y, char c)[] pts)
    {
        var grid = rows.Select(r => r.PadRight(16, '.').ToCharArray()).ToArray();
        foreach (var (x, y, c) in pts)
            if (y >= 0 && y < grid.Length && x >= 0 && x < grid[y].Length) grid[y][x] = c;
        return grid.Select(g => new string(g)).ToArray();
    }

    static IEnumerable<(int, int, char)> Column(int x, int y0, int y1, char c)
    {
        for (int y = y0; y <= y1; y++) yield return (x, y, c);
    }

    // Held in the right hand (x 12, rows 7-8 on the Human template).
    static (int, int, char)[] SwordPts => Column(13, 0, 6, 'a').Append((12, 7, 'g')).Append((13, 7, 'g')).Append((14, 7, 'g')).Append((13, 8, 'w')).ToArray();
    static (int, int, char)[] StaffPts => Column(13, 2, 15, 'w').Append((13, 0, 'o')).Append((13, 1, 'o')).Append((12, 1, 'o')).Append((14, 1, 'o')).ToArray();
    static (int, int, char)[] BowPts => Column(14, 3, 9, 'w').Append((13, 2, 'w')).Append((13, 10, 'w')).Concat(Column(13, 3, 9, 'e')).ToArray();
    static (int, int, char)[] AxePts => Column(13, 3, 9, 'w').Concat(new[] { (12, 2, 'a'), (13, 2, 'a'), (14, 2, 'a'), (12, 3, 'a'), (14, 3, 'a'), (14, 4, 'a') }).ToArray();
    static (int, int, char)[] DaggerPts => Column(13, 4, 7, 'a').Append((13, 8, 'g')).ToArray();

    static Dictionary<char, Color> HumanPal(Color hair, Color skin, Color clothes, Color legs, Color belt, Color? eye = null) => new()
    {
        ['h'] = hair, ['s'] = skin, ['e'] = eye ?? C(30, 24, 20), ['c'] = clothes, ['d'] = legs, ['b'] = belt,
        ['a'] = C(200, 205, 215), ['g'] = C(210, 170, 60), ['w'] = C(120, 82, 46), ['o'] = C(120, 200, 255),
    };

    static readonly Color Skin = C(232, 188, 150), SkinDark = C(170, 120, 86);

    /// <summary>
    /// The back view of a person drawn on the Human or Wizard template (weapons and all): the same outline,
    /// but the back of the head is hair (no face), and the back of the tunic is a shade darker ('k').
    /// The 3D figure paints this on its far side (SmoothFigure), so from behind you see a back, not a face.
    /// </summary>
    static string[] BackOf(string[] front, params (int x, int y, char c)[] extra)
    {
        var g = front.Select(r => r.PadRight(16, '.').ToCharArray()).ToArray();
        // The head is everything above the shoulders (the first row of tunic).
        int shoulders = Array.FindIndex(g, r => Array.IndexOf(r, 'c') >= 0);
        if (shoulders < 0) shoulders = g.Length;
        for (int y = 0; y < g.Length; y++)
            for (int x = 0; x < g[y].Length; x++)
            {
                char c = g[y][x];
                if (y < shoulders && c is 's' or 'e') g[y][x] = 'h';                // the back of the head
                else if (y > shoulders && c == 'c' && x > 0 && x < 15
                         && g[y][x - 1] == 'c' && g[y][x + 1] == 'c') g[y][x] = 'k';   // the back of the tunic
            }
        foreach (var (x, y, c) in extra)
            if (y >= 0 && y < g.Length && x >= 0 && x < 16 && g[y][x] != '.') g[y][x] = c;
        return g.Select(r => new string(r)).ToArray();
    }

    /// <summary>A quiver slung across an archer's back, arrow fletchings poking out at the shoulder.</summary>
    static (int, int, char)[] QuiverPts => new[] { (6, 5, 'a'), (7, 5, 'a'), (6, 6, 'w'), (7, 6, 'w'), (6, 7, 'w'), (7, 7, 'w'), (7, 8, 'w') };

    public static Dictionary<string, Texture2D> Sprites()
    {
        var d = new Dictionary<string, Texture2D>();
        void Add(string key, string[] rows, Dictionary<char, Color> pal, int w = 16, int h = 16) => d[key] = Sprite(rows, pal, w, h);
        // A person also gets a back view ("key:back") with the same outline: hair instead of a face, a darker tunic.
        void Person(string key, string[] rows, Dictionary<char, Color> pal, params (int, int, char)[] backExtra)
        {
            Add(key, rows, pal);
            var c = pal['c'];
            var back = new Dictionary<char, Color>(pal) { ['k'] = C(c.R * 4 / 5, c.G * 4 / 5, c.B * 4 / 5) };
            d[key + ":back"] = Sprite(BackOf(rows, backExtra), back, 16, 16);
        }

        // People
        Person("villager", Human, HumanPal(C(110, 70, 40), Skin, C(80, 130, 70), C(100, 80, 60), C(60, 40, 25)));
        Person("villager2", Human, HumanPal(C(220, 190, 110), Skin, C(70, 100, 170), C(110, 110, 120), C(60, 40, 25)));
        Person("villager3", Human, HumanPal(C(190, 190, 190), SkinDark, C(150, 80, 60), C(120, 70, 50), C(70, 50, 30)));
        Person("innkeeper", Human, HumanPal(C(60, 40, 30), Skin, C(235, 225, 200), C(90, 60, 40), C(140, 40, 40)));
        Person("shopkeeper", Human, HumanPal(C(170, 70, 40), Skin, C(60, 140, 140), C(80, 70, 60), C(200, 170, 60)));
        Person("smith", Overlay(Human, AxePts), HumanPal(C(30, 30, 30), SkinDark, C(110, 75, 45), C(60, 50, 45), C(40, 30, 25)));
        Person("wizard", Overlay(Wizard, StaffPts), HumanPal(C(70, 50, 140), Skin, C(90, 60, 160), C(60, 40, 110), C(200, 170, 60)));
        Person("priest", Human, HumanPal(Skin, Skin, C(240, 240, 235), C(230, 230, 225), C(210, 170, 60)));
        Person("ferryman", Overlay(Human, StaffPts), HumanPal(C(150, 150, 150), SkinDark, C(40, 60, 100), C(70, 60, 50), C(30, 30, 30)));
        Person("captain", Human, HumanPal(C(70, 50, 35), SkinDark, C(30, 30, 45), C(150, 30, 30), C(30, 30, 30)));

        // Companions (and you)
        Person("warrior", Overlay(Human, SwordPts), HumanPal(C(120, 70, 30), Skin, C(150, 155, 165), C(80, 80, 90), C(110, 70, 30)));
        Person("archer", Overlay(Human, BowPts), HumanPal(C(50, 110, 50), Skin, C(60, 120, 60), C(100, 80, 50), C(80, 55, 30)), QuiverPts);
        Person("cleric", Overlay(Human, StaffPts), HumanPal(C(230, 200, 120), Skin, C(240, 240, 230), C(220, 220, 210), C(210, 170, 60)));
        Person("mage", Overlay(Wizard, StaffPts), HumanPal(C(170, 40, 40), Skin, C(170, 50, 50), C(110, 30, 30), C(240, 200, 80)));

        // Humanoid foes
        Person("bandit", Overlay(Human, DaggerPts), HumanPal(C(30, 30, 30), Skin, C(120, 40, 40), C(40, 35, 35), C(30, 25, 20)));
        Person("raider", Overlay(Human, SwordPts), HumanPal(C(40, 30, 30), Skin, C(150, 60, 20), C(45, 35, 30), C(70, 40, 25), C(255, 120, 30)));
        Person("banditlord", Overlay(Human, SwordPts), HumanPal(C(20, 20, 20), Skin, C(170, 30, 30), C(30, 30, 30), C(230, 190, 60), C(255, 60, 40)));
        Person("goblin", Overlay(Human, DaggerPts), HumanPal(C(70, 130, 50), C(90, 160, 70), C(110, 80, 50), C(80, 60, 40), C(50, 40, 25), C(220, 40, 30)));
        Person("hobgoblin", Overlay(Human, AxePts), HumanPal(C(150, 80, 40), C(200, 120, 60), C(90, 90, 100), C(70, 50, 40), C(50, 40, 25), C(255, 220, 60)));
        Person("orc", Overlay(Human, AxePts), HumanPal(C(30, 60, 30), C(70, 110, 60), C(110, 110, 120), C(60, 50, 40), C(130, 40, 30), C(230, 50, 30)));
        Person("zombie", Human, HumanPal(C(60, 70, 50), C(130, 160, 120), C(90, 80, 90), C(70, 70, 80), C(50, 50, 50), C(230, 230, 120)));
        d["skeleton"] = Skeleton();

        // Beasts
        var beastPal = (Color fur, Color eye, Color dark) => new Dictionary<char, Color> { ['g'] = fur, ['e'] = eye, ['k'] = dark };
        Add("rat", Beast, beastPal(C(120, 100, 85), C(240, 60, 60), C(220, 150, 150)));
        Add("wolf", Beast, beastPal(C(125, 125, 130), C(240, 220, 60), C(60, 60, 60)));
        Add("direwolf", Beast, beastPal(C(65, 60, 70), C(255, 60, 40), C(25, 25, 25)));
        Add("boar", Beast, beastPal(C(110, 75, 50), C(30, 20, 20), C(240, 240, 220)));
        d["slime"] = Slime();
        d["bat"] = Bat();

        var spiderPal = (Color body, Color eye) => new Dictionary<char, Color> { ['k'] = body, ['r'] = eye };
        Add("spider", Spider, spiderPal(C(45, 35, 45), C(230, 40, 40)));
        Add("spiderqueen", Overlay(Spider, (6, 4, 'y'), (7, 3, 'y'), (8, 4, 'y'), (9, 3, 'y'), (10, 4, 'y'), (6, 5, 'y'), (7, 5, 'y'), (8, 5, 'y'), (9, 5, 'y'), (10, 5, 'y')),
            new() { ['k'] = C(90, 40, 110), ['r'] = C(120, 255, 120), ['y'] = C(240, 200, 60) });
        Add("crab", Spider, spiderPal(C(200, 80, 50), C(30, 30, 30)));

        var ogrePal = (Color skin, Color cloth, Color club, Color eye) => new Dictionary<char, Color>
            { ['o'] = skin, ['r'] = eye, ['w'] = C(245, 240, 220), ['b'] = cloth, ['c'] = club, ['y'] = C(240, 200, 60) };
        Add("ogre", OgreRows, ogrePal(C(120, 140, 70), C(110, 70, 40), C(90, 60, 35), C(230, 40, 30)));
        Add("brute", OgreRows, ogrePal(C(150, 110, 80), C(60, 60, 70), C(120, 120, 130), C(255, 120, 30)));
        Add("shaman", Overlay(OgreRows, StaffPts.Select(p => (p.Item1 + 1, p.Item2, p.Item3 == 'o' ? 'y' : 'c')).ToArray()), ogrePal(C(110, 130, 90), C(100, 50, 130), C(120, 82, 46), C(255, 200, 60)));
        Add("troll", OgreRows, ogrePal(C(100, 120, 110), C(80, 60, 50), C(80, 70, 60), C(255, 230, 60)));
        Add("bear", OgreRows, ogrePal(C(100, 70, 45), C(85, 58, 38), C(100, 70, 45), C(20, 15, 10)));
        Add("golem", OgreRows, ogrePal(C(130, 125, 118), C(100, 96, 90), C(130, 125, 118), C(90, 200, 255)));
        Add("ogreking", Overlay(OgreRows, (5, 0, 'y'), (7, 0, 'y'), (8, 0, 'y'), (10, 0, 'y'), (5, 1, 'y'), (6, 1, 'y'), (7, 1, 'y'), (8, 1, 'y'), (9, 1, 'y'), (10, 1, 'y')),
            ogrePal(C(140, 120, 60), C(120, 30, 30), C(70, 60, 50), C(255, 80, 30)));

        Add("wraith", Ghost, new() { ['w'] = C(170, 190, 225), ['k'] = C(20, 20, 40) });
        Add("wraithlord", Ghost, new() { ['w'] = C(90, 50, 130), ['k'] = C(255, 210, 60) });
        Add("harpy", Winged, new() { ['w'] = C(150, 110, 80), ['h'] = Skin, ['e'] = C(200, 30, 30), ['k'] = C(60, 40, 30), ['b'] = C(170, 130, 90), ['t'] = C(230, 200, 60) });
        Add("wyvern", Winged, new() { ['w'] = C(60, 110, 70), ['h'] = C(80, 140, 80), ['e'] = C(255, 220, 40), ['k'] = C(240, 240, 220), ['b'] = C(70, 130, 80), ['t'] = C(40, 40, 40) });
        Add("seaserpent", Serpent, new() { ['g'] = C(50, 120, 130), ['e'] = C(255, 230, 60), ['k'] = C(220, 60, 60), ['b'] = C(60, 110, 170) });

        // Swamp dwellers
        Add("leech", Serpent, new() { ['g'] = C(58, 50, 40), ['e'] = C(220, 60, 50), ['k'] = C(160, 70, 70), ['b'] = C(95, 75, 55) });
        Add("lizardman", Overlay(Human, StaffPts), HumanPal(C(60, 110, 60), C(95, 150, 80), C(110, 80, 50), C(70, 110, 60), C(50, 80, 45), C(250, 220, 60)));
        Add("boglurker", OgreRows, ogrePal(C(70, 92, 60), C(60, 52, 40), C(92, 112, 70), C(255, 200, 60)));
        Add("swamphag", Overlay(Wizard, StaffPts), HumanPal(C(175, 175, 165), C(130, 160, 110), C(70, 62, 50), C(52, 46, 40), C(120, 140, 60)));
        // Creatures of the volcano
        Add("fireimp", Winged, new() { ['w'] = C(150, 40, 30), ['h'] = C(200, 60, 40), ['e'] = C(255, 230, 60), ['k'] = C(60, 20, 20), ['b'] = C(180, 50, 35), ['t'] = C(30, 20, 20) });
        Add("salamander", Serpent, new() { ['g'] = C(200, 70, 30), ['e'] = C(255, 230, 60), ['k'] = C(255, 200, 60), ['b'] = C(240, 140, 50) });
        Add("hellhound", Beast, beastPal(C(40, 30, 30), C(255, 100, 20), C(210, 60, 20)));
        Add("magmagolem", OgreRows, ogrePal(C(62, 52, 50), C(40, 34, 32), C(255, 120, 30), C(255, 200, 60)));
        Add("firewyrm", Winged, new() { ['w'] = C(170, 40, 30), ['h'] = C(200, 60, 30), ['e'] = C(255, 220, 60), ['k'] = C(250, 200, 120), ['b'] = C(190, 60, 30), ['t'] = C(60, 30, 20) });

        // Jungle dwellers
        Add("wasp", Winged, new() { ['w'] = C(225, 230, 210), ['h'] = C(40, 36, 28), ['e'] = C(220, 40, 30), ['k'] = C(40, 36, 28), ['b'] = C(232, 190, 40), ['t'] = C(40, 36, 28) });
        Add("panther", Beast, beastPal(C(36, 33, 42), C(250, 210, 60), C(20, 20, 26)));
        Add("python", Serpent, new() { ['g'] = C(92, 132, 50), ['e'] = C(250, 220, 60), ['k'] = C(200, 60, 60), ['b'] = C(202, 190, 92) });
        Add("ape", OgreRows, ogrePal(C(72, 54, 42), C(56, 42, 32), C(92, 72, 52), C(240, 200, 120)));
        Add("witchdoctor", Overlay(Wizard, StaffPts), HumanPal(C(200, 60, 40), SkinDark, C(60, 110, 50), C(90, 60, 40), C(230, 200, 60)));

        // Creatures of the frozen north
        Add("frostwolf", Beast, beastPal(C(225, 232, 240), C(90, 190, 255), C(70, 80, 100)));
        Add("polarbear", OgreRows, ogrePal(C(236, 236, 228), C(210, 212, 205), C(236, 236, 228), C(20, 20, 25)));
        Add("yeti", OgreRows, ogrePal(C(214, 222, 232), C(150, 170, 200), C(120, 140, 170), C(60, 140, 255)));
        Add("frostwraith", Ghost, new() { ['w'] = C(190, 225, 250), ['k'] = C(40, 120, 220) });
        Add("frostgiant", OgreRows, ogrePal(C(130, 170, 210), C(80, 100, 140), C(200, 230, 250), C(220, 250, 255)));
        // The Shattered Isles: Rimeholm
        Add("icewolf", Beast, beastPal(C(185, 215, 245), C(120, 230, 255), C(60, 90, 130)));
        Add("frostwisp", Ghost, new() { ['w'] = C(215, 245, 255), ['k'] = C(80, 200, 255) });
        Add("hrimfang", OgreRows, ogrePal(C(165, 195, 230), C(55, 65, 105), C(210, 235, 255), C(120, 220, 255)));
        Add("oldgnasher", Serpent, new() { ['g'] = C(40, 95, 105), ['e'] = C(255, 220, 60), ['k'] = C(230, 230, 210), ['b'] = C(70, 140, 150) });
        // The Shattered Isles: the Titan's Forge
        Person("forgeguardian", Overlay(Human, SwordPts), HumanPal(C(40, 36, 40), C(60, 55, 60), C(55, 50, 58), C(40, 36, 42), C(255, 120, 30), C(255, 140, 40)));
        Person("morvanna", Overlay(Wizard, StaffPts), HumanPal(C(25, 18, 18), C(230, 205, 195), C(130, 20, 30), C(70, 12, 18), C(240, 170, 50), C(255, 120, 30)));
        Add("firecrystal", Crystal, new() { ['r'] = C(255, 90, 30), ['y'] = C(255, 220, 90), ['d'] = C(160, 30, 20), ['k'] = C(40, 30, 30) });
        // The Shattered Isles: Cinderreach
        Add("ashimp", Winged, new() { ['w'] = C(70, 62, 60), ['h'] = C(95, 85, 80), ['e'] = C(255, 150, 40), ['k'] = C(30, 26, 26), ['b'] = C(85, 75, 70), ['t'] = C(255, 110, 30) });
        Add("lavahound", Beast, beastPal(C(30, 24, 24), C(255, 170, 40), C(255, 90, 20)));
        Add("cinderqueen", Serpent, new() { ['g'] = C(150, 40, 25), ['e'] = C(255, 240, 120), ['k'] = C(255, 170, 40), ['b'] = C(255, 120, 30) });

        // Desert dwellers
        Add("scorpion", Spider, spiderPal(C(176, 112, 52), C(40, 20, 10)));
        Add("sandviper", Serpent, new() { ['g'] = C(192, 160, 92), ['e'] = C(255, 60, 40), ['k'] = C(220, 80, 60), ['b'] = C(222, 200, 142) });
        Add("mummy", Human, HumanPal(C(214, 204, 170), C(214, 204, 170), C(204, 194, 160), C(194, 184, 150), C(160, 150, 120), C(60, 200, 255)));
        Add("dunedrake", Winged, new() { ['w'] = C(190, 140, 70), ['h'] = C(210, 162, 82), ['e'] = C(255, 80, 30), ['k'] = C(240, 230, 200), ['b'] = C(200, 150, 80), ['t'] = C(90, 60, 30) });
        Add("djinn", Ghost, new() { ['w'] = C(90, 150, 230), ['k'] = C(255, 220, 80) });
        Add("marshtroll", OgreRows, ogrePal(C(80, 112, 82), C(70, 90, 50), C(104, 82, 52), C(220, 255, 80)));

        // Props
        Add("oak", new[]
        {
            ".....gggggg.....",
            "...gggGggggggg..",
            "..ggGGgggggGggg.",
            ".gggGgggggGGgggg",
            ".ggggggggggggggg",
            "gggggggGgggggggg",
            "ggGgggggggggGggg",
            ".ggggggggggggggg",
            ".gggggGgggggggg.",
            "..ggggggggggggg.",
            "...gggggggggg...",
            ".....ggtgggg....",
            ".......tt.......",
            ".......tt.......",
            ".......tt.......",
            ".......tt.......",
            "......tttt......",
            ".....tt..tt.....",
        }, new() { ['g'] = C(60, 120, 50), ['G'] = C(100, 165, 70), ['t'] = C(100, 70, 40) }, 16, 18);
        Add("pine", new[]
        {
            ".......gg.......",
            "......gggg......",
            ".....gggggg.....",
            "......gggg......",
            ".....ggGggg.....",
            "....gggggggg....",
            ".....gggggg.....",
            "....ggggGggg....",
            "...gggggggggg...",
            "....gggggggg....",
            "...ggggggGggg...",
            "..gggggggggggg..",
            ".gggggGggggggggg",
            ".......tt.......",
            ".......tt.......",
            "......tttt......",
        }, new() { ['g'] = C(40, 95, 55), ['G'] = C(70, 130, 80), ['t'] = C(90, 60, 35) });
        Add("well", new[]
        {
            "................",
            "...rrrrrrrrrr...",
            "..rrrrrrrrrrrr..",
            "...t........t...",
            "...t...kk...t...",
            "...t...k....t...",
            "...t...b....t...",
            "..ssssssssssss..",
            "..sSsssSsssSss..",
            "..ssssssssssss..",
            "..sssSsssssSss..",
            "..ssssssssssss..",
        }, new() { ['r'] = C(160, 62, 44), ['t'] = C(110, 74, 40), ['k'] = C(60, 50, 40), ['b'] = C(140, 100, 60), ['s'] = C(140, 136, 128), ['S'] = C(180, 176, 168) }, 16, 12);
        Add("bed", new[]
        {
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "ww..............",
            "wwpp............",
            "wwppbbbbbbbbbb..",
            "wwbbbbbbbbbbbbww",
            "wwbbbbbbbbbbbbww",
            "ww............ww",
        }, new() { ['w'] = C(110, 74, 40), ['p'] = C(240, 240, 230), ['b'] = C(150, 50, 50) }, 16, 14);
        Add("table", new[]
        {
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "......yy........",
            "......yy..oo....",
            "..tttttttttttt..",
            ".tTTTTTTTTTTTTt.",
            "..t..........t..",
            "..t..........t..",
            "..t..........t..",
            "..t..........t..",
        }, new() { ['t'] = C(100, 66, 36), ['T'] = C(140, 96, 56), ['y'] = C(220, 200, 120), ['o'] = C(200, 200, 210) }, 16, 15);
        Add("barrel", new[]
        {
            "................",
            "................",
            "................",
            "................",
            ".....bbbbbb.....",
            "....bkkkkkkb....",
            "....bbbbbbbb....",
            "....bbbbbbbb....",
            "....kkkkkkkk....",
            "....bbbbbbbb....",
            "....bbbbbbbb....",
            "....bbbbbbbb....",
            "....kkkkkkkk....",
            "....bbbbbbbb....",
            ".....bbbbbb.....",
        }, new() { ['b'] = C(130, 88, 50), ['k'] = C(70, 70, 76) }, 16, 15);
        Add("weaponrack", new[]
        {
            "................",
            "................",
            "..s....s....s...",
            "..s....s....s...",
            "..s....s....s...",
            "..s....s....s...",
            "..s....s....s...",
            "..s....s....s...",
            ".ggg..ggg..ggg..",
            "..h....h....h...",
            "tttttttttttttttt",
            "t..............t",
            "t..............t",
            "tttttttttttttttt",
            "t..............t",
            "t..............t",
        }, new() { ['s'] = C(200, 205, 215), ['g'] = C(210, 170, 60), ['h'] = C(90, 55, 30), ['t'] = C(110, 74, 40) });
        Add("armorstand", new[]
        {
            "................",
            "................",
            "......kkkk......",
            "....aaaaaaaa....",
            "...aaaAaaaaaa...",
            "...aaAaaaaaaa...",
            "...aaaaaaaaaa...",
            "....aaaaaaaa....",
            "....aaaaaaaa....",
            ".....aaaaaa.....",
            ".......t........",
            ".......t........",
            ".......t........",
            ".......t........",
            ".....ttttt......",
        }, new() { ['k'] = C(60, 60, 66), ['a'] = C(150, 155, 165), ['A'] = C(220, 225, 235), ['t'] = C(110, 74, 40) }, 16, 15);
        Add("bookshelf", new[]
        {
            "tttttttttttttttt",
            "trbgybrrgbybrgbt",
            "trbgybrrgbybrgbt",
            "trbgybrrgbybrgbt",
            "tttttttttttttttt",
            "tgybrbgyrbgrybgt",
            "tgybrbgyrbgrybgt",
            "tgybrbgyrbgrybgt",
            "tttttttttttttttt",
            "tbrgybgrbyrgbrgt",
            "tbrgybgrbyrgbrgt",
            "tbrgybgrbyrgbrgt",
            "tttttttttttttttt",
            "t..............t",
            "t..............t",
            "tttttttttttttttt",
        }, new() { ['t'] = C(90, 58, 32), ['r'] = C(160, 40, 40), ['b'] = C(50, 70, 150), ['g'] = C(50, 120, 60), ['y'] = C(200, 170, 70) });
        Add("candles", new[]
        {
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "....f.....f.....",
            "....F.....F.....",
            "....w..f..w.....",
            "....w..F..w.....",
            "....w..w..w.....",
            "....w..w..w.....",
            "..gggggggggggg..",
            "...g........g...",
            "...g........g...",
        }, new() { ['f'] = C(255, 240, 150), ['F'] = C(255, 150, 40), ['w'] = C(240, 235, 220), ['g'] = C(210, 170, 60) }, 16, 15);
        Add("chest", new[]
        {
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "..kkkkkkkkkkkk..",
            ".kbbbbbbbbbbbbk.",
            ".kbbbbbbbbbbbbk.",
            ".kyyyyyyyyyyyyk.",
            ".kbbbbbyybbbbbk.",
            ".kbbbbbyybbbbbk.",
            ".kbbbbbbbbbbbbk.",
            ".kbbbbbbbbbbbbk.",
            ".kkkkkkkkkkkkkk.",
        }, new() { ['k'] = C(60, 40, 22), ['b'] = C(140, 90, 45), ['y'] = C(220, 180, 60) }, 16, 15);
        Add("ship", new[]
        {
            ".......w........",
            ".......wsss.....",
            ".......wssss....",
            ".......wsssss...",
            ".......wssssss..",
            ".......wsssss...",
            ".....s.wssss....",
            "....ss.w........",
            "...sss.w........",
            "..ssss.w........",
            ".......w........",
            "bbbbbbbbbbbbbbbb",
            ".bbbbbbbbbbbbbb.",
            "..bbbbbbbbbbbb..",
            "...bbbbbbbbbb...",
        }, new() { ['w'] = C(90, 60, 35), ['s'] = C(240, 232, 210), ['b'] = C(120, 76, 40) }, 16, 15);
        Add("site_town", new[]
        {
            "................",
            "..........r.....",
            ".........rrr....",
            "..r.....rrrrr...",
            ".rrr...rrrrrrr..",
            "rrrrr...wwwww...",
            ".www....wkwkw...",
            ".wkw....wwwww...",
            ".www....wwkww...",
            "........wwkww...",
            "pppppppppppppppp",
        }, new() { ['r'] = C(170, 64, 46), ['w'] = C(226, 214, 186), ['k'] = C(60, 40, 28), ['p'] = C(110, 80, 50) }, 16, 11);
        Add("site_cave", new[]
        {
            "................",
            "................",
            "................",
            "................",
            "......ssss......",
            "....ssssssss....",
            "...ssSsssssss...",
            "..sssssssSssss..",
            "..ssssskksssss..",
            ".sssssskkkksssss",
            ".ssssskkkkkkssss",
            "ssssskkkkkkkssss",
            "ssssskkkkkkksSss",
            "ssssskkkkkkkssss",
            "sssssskkkkksssss",
        }, new() { ['s'] = C(120, 114, 106), ['S'] = C(170, 164, 156), ['k'] = C(15, 12, 10) }, 16, 15);
        Add("site_tower", new[]
        {
            "....k.kk.kk.k...",
            "....kkkkkkkkk...",
            ".....sssssss....",
            ".....sSsssss....",
            ".....sssskss....",
            ".....sssssss....",
            ".....ssSssss....",
            ".....sssssss....",
            ".....sksssss....",
            ".....sssssss....",
            ".....sssSsss....",
            ".....sssssss....",
            ".....sssssss....",
            ".....ssskkss....",
            "....sssskksss...",
        }, new() { ['k'] = C(40, 36, 40), ['s'] = C(110, 106, 112), ['S'] = C(150, 146, 152) }, 16, 15);
        d["site_falls"] = FallsSite();

        // Items and projectiles
        d["potion"] = Potion();
        d["gold"] = Gold();
        d["quiver"] = Quiver();
        d["scroll"] = Scroll();
        d["seal"] = Amulet();
        d["arrow"] = ArrowShot();
        d["fireball"] = Fireball();
        d["boulder"] = Ball(C(120, 112, 100), C(70, 64, 58), 6);
        d["web"] = Ball(C(235, 235, 240), C(160, 160, 170), 4);
        d["bolt"] = Ball(C(200, 120, 255), C(90, 40, 160), 4);
        return d;
    }

    static Texture2D Ball(Color light, Color dark, int radius)
    {
        var px = new Color[16 * 16];
        var r = new Random(radius);
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                float dx = x - 7.5f, dy = y - 7.5f, dd = MathF.Sqrt(dx * dx + dy * dy);
                if (dd > radius + 0.5f) { px[y * 16 + x] = C(0, 0, 0, 0); continue; }
                float t = Math.Clamp((dx + dy) / (radius * 2.5f) + 0.5f, 0f, 1f);
                var c = C((int)(light.R + (dark.R - light.R) * t), (int)(light.G + (dark.G - light.G) * t), (int)(light.B + (dark.B - light.B) * t));
                px[y * 16 + x] = Mul(c, 0.9f + (float)r.NextDouble() * 0.15f);
            }
        return Make(16, 16, px);
    }

    static Texture2D FallsSite()
    {
        var px = new Color[16 * 16];
        var r = new Random(5);
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                bool water = x >= 6 && x <= 10;
                Color c;
                if (y < 2 && (x < 3 || x > 13)) c = C(0, 0, 0, 0);
                else if (water && y < 14) c = (x + y * 3 + r.Next(3)) % 5 == 0 ? C(230, 240, 255) : Mul(C(90, 150, 210), N(r, 0.2f));
                else if (y >= 13 && x >= 3 && x <= 13) c = r.Next(3) == 0 ? C(240, 245, 255) : C(110, 170, 220);
                else c = Mul(C(110, 104, 96), N(r, 0.3f));
                px[y * 16 + x] = c;
            }
        return Make(16, 16, px);
    }
}
