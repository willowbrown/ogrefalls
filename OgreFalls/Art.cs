using Raylib_cs;

namespace OgreFalls;

/// <summary>
/// All art is generated in code: procedural stone/wood textures and small pixel-art sprites
/// defined as text grids, so the game needs no asset files.
/// </summary>
public static unsafe partial class Art
{
    public static Color C(int r, int g, int b, int a = 255) =>
        new((byte)Math.Clamp(r, 0, 255), (byte)Math.Clamp(g, 0, 255), (byte)Math.Clamp(b, 0, 255), (byte)Math.Clamp(a, 0, 255));

    static Color Mul(Color c, float f) => C((int)(c.R * f), (int)(c.G * f), (int)(c.B * f), c.A);

    static float Hash(int i)
    {
        uint h = (uint)i * 2654435761u;
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        return (h & 0xFFFF) / 65535f;
    }

    static Texture2D Make(int w, int h, Color[] px)
    {
        fixed (Color* p = px)
        {
            var img = new Image { Data = p, Width = w, Height = h, Mipmaps = 1, Format = PixelFormat.UncompressedR8G8B8A8 };
            var tex = Raylib.LoadTextureFromImage(img);
            Raylib.SetTextureFilter(tex, TextureFilter.Point);
            return tex;
        }
    }

    const int S = 32;

    /// <summary>
    /// Stone bricks. The cracked variant marks a secret wall. Obsidian (the Obsidian Halls on the Shattered Isles):
    /// black glassy blocks with lava glowing in the seams between them.
    /// </summary>
    public static Texture2D Wall(bool cracked = false, bool obsidian = false, bool forge = false)
    {
        var px = new Color[S * S];
        var r = new Random(1337);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int row = y / 8, off = (row % 2) * 8;
                int bx = (x + off) % 16, by = y % 8;
                Color c;
                if (by == 7 || bx == 15) c = obsidian ? Mul(forge ? C(255, 150, 40) : C(230, 90, 25), 0.75f + (float)r.NextDouble() * 0.35f) : C(36, 31, 28);
                else
                {
                    int brick = ((x + off) / 16 % 2) + row * 2;
                    float n = 0.85f + (float)r.NextDouble() * 0.22f;
                    if (by == 0 || bx == 0) n += 0.15f;
                    if (by == 6 || bx == 14) n -= 0.18f;
                    c = Mul(forge ? C(78, 66, 58) : obsidian ? C(52, 44, 58) : C(118, 104, 92), (0.72f + Hash(brick) * 0.38f) * n);
                    if (forge && (x * 7 + y * 5 + brick) % 29 == 0) c = C(150, 90, 50);   // a rivet of old iron
                    else if (obsidian && !forge && (x + y * 3 + brick * 5) % 23 == 0) c = C(120, 110, 140);   // a glint of glassy stone
                    else if (!obsidian && r.Next(55) == 0) c = Mul(C(72, 98, 58), n); // flecks of moss
                }
                px[y * S + x] = c;
            }
        if (cracked)
        {
            var cr = new Random(99);
            int cx = 13;
            for (int y = 3; y < 29; y++)
            {
                cx = Math.Clamp(cx + cr.Next(-1, 2), 4, 26);
                px[y * S + cx] = C(14, 10, 9);
                px[y * S + cx + 1] = C(44, 37, 32);
                if (y % 7 == 0)
                    for (int k = 1; k < 5; k++)
                        px[(y + k / 2) * S + Math.Min(S - 1, cx + k)] = C(20, 16, 14);
            }
        }
        return Make(S, S, px);
    }

    /// <summary>Flagstones. The spiked variant is a revealed trap. Obsidian: black flags with glowing seams.</summary>
    public static Texture2D Floor(bool spikes = false, bool obsidian = false)
    {
        var px = new Color[S * S];
        var r = new Random(4242);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int lx = x % 16, ly = y % 16, stone = x / 16 + (y / 16) * 7 + 100;
                Color c;
                if (lx == 0 || ly == 0) c = obsidian ? Mul(C(200, 75, 20), 0.7f + (float)r.NextDouble() * 0.3f) : C(28, 25, 23);
                else
                {
                    float n = 0.86f + (float)r.NextDouble() * 0.2f;
                    if (lx == 1 || ly == 1) n += 0.12f;
                    if (lx == 15 || ly == 15) n -= 0.12f;
                    c = Mul(obsidian ? C(58, 52, 62) : C(92, 87, 80), (0.7f + Hash(stone) * 0.3f) * n);
                    if (r.Next(90) == 0) c = C(40, 36, 33);
                }
                px[y * S + x] = c;
            }
        if (spikes)
        {
            for (int y = 6; y < 26; y++)
                for (int x = 6; x < 26; x++)
                    px[y * S + x] = x == 6 || y == 6 || x == 25 || y == 25 ? C(28, 28, 32) : C(62, 60, 66);
            foreach (int sy in new[] { 10, 15, 20 })
                foreach (int sx in new[] { 10, 15, 20 })
                {
                    px[sy * S + sx] = C(225, 225, 235);
                    px[sy * S + sx + 1] = C(170, 170, 180);
                    px[(sy + 1) * S + sx] = C(120, 120, 130);
                    px[(sy + 1) * S + sx + 1] = C(80, 80, 90);
                }
        }
        return Make(S, S, px);
    }

    public static Texture2D Ceiling()
    {
        var px = new Color[S * S];
        var r = new Random(77);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int plank = y / 8, ly = y % 8;
                Color c;
                if (ly == 7) c = C(14, 11, 9);
                else
                {
                    float grain = 0.88f + 0.12f * MathF.Sin(x * 0.7f + plank * 3f + ly * 0.4f);
                    float n = 0.92f + (float)r.NextDouble() * 0.1f;
                    c = Mul(C(66, 47, 32), (0.78f + Hash(plank + 50) * 0.3f) * grain * n);
                }
                px[y * S + x] = c;
            }
        return Make(S, S, px);
    }

    public static Texture2D Stairs()
    {
        var px = new Color[S * S];
        var r = new Random(9);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int step = y / 8, ly = y % 8;
                Color c;
                if (x < 3 || x > 28) c = C(48, 42, 38);
                else
                {
                    float shade = (1f - step * 0.27f) * (0.9f + (float)r.NextDouble() * 0.15f);
                    if (ly == 0) shade *= 1.3f;
                    if (ly >= 6) shade *= 0.45f;
                    c = Mul(C(120, 108, 92), shade);
                }
                px[y * S + x] = c;
            }
        return Make(S, S, px);
    }

    static Texture2D Sprite(string[] rows, Dictionary<char, Color> pal, int w = 16, int h = 16)
    {
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char ch = y < rows.Length && x < rows[y].Length ? rows[y][x] : '.';
                px[y * w + x] = pal.TryGetValue(ch, out var col) ? col : C(0, 0, 0, 0);
            }
        return Make(w, h, px);
    }

    public static Texture2D Slime() => Sprite(new[]
    {
        "................",
        "................",
        "................",
        "................",
        "................",
        "......gggg......",
        "....gggggggg....",
        "...gllgggggggg..",
        "..gllgggggggggg.",
        "..ggwkggggwkggg.",
        ".gggkkggggkkgggg",
        ".gggggggggggggg.",
        ".ggggggddggggggg",
        ".gggggggggggggg.",
        "..dggggggggggdd.",
        "...dddddddddd...",
    }, new()
    {
        ['g'] = C(84, 186, 72), ['l'] = C(170, 240, 150), ['d'] = C(40, 110, 40),
        ['w'] = C(240, 240, 240), ['k'] = C(15, 20, 15),
    });

    public static Texture2D Bat() => Sprite(new[]
    {
        "................",
        "................",
        "................",
        "................",
        "k..............k",
        "kk....k..k....kk",
        "kpk...kkkk...kpk",
        "kppk.kkkkkk.kppk",
        "kpppkkrkkrkkpppk",
        "kppppkkkkkkppppk",
        "kpppkkkwwkkkpppk",
        ".kpk..kkkk..kpk.",
        "..k....kk....k..",
        "................",
        "................",
        "................",
    }, new()
    {
        ['k'] = C(35, 22, 45), ['p'] = C(110, 70, 140), ['r'] = C(255, 50, 40), ['w'] = C(240, 240, 230),
    });

    public static Texture2D Skeleton() => Sprite(new[]
    {
        ".....wwwwww.....",
        "....wwwwwwww....",
        "....wkkwwkkw....",
        "....wkrwwkrw....",
        "....wwwwwwww....",
        ".....wkwkww.....",
        "......wwww......",
        "...wwwwwwwwww...",
        "..w..w.ww.w..w..",
        "..w..wwwwww..w..",
        "..w..w.ww.w..s..",
        ".....wwwwww..s..",
        ".....w....w..s..",
        ".....w....w.....",
        ".....w....w.....",
        "....ww....ww....",
    }, new()
    {
        ['w'] = C(225, 218, 195), ['k'] = C(20, 15, 15), ['r'] = C(255, 120, 30), ['s'] = C(150, 150, 160),
    });

    public static Texture2D Ogre() => Sprite(new[]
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
    }, new()
    {
        ['o'] = C(120, 140, 70), ['r'] = C(230, 40, 30), ['w'] = C(245, 240, 220),
        ['b'] = C(110, 70, 40), ['c'] = C(90, 60, 35),
    });

    public static Texture2D Potion() => Sprite(new[]
    {
        "................",
        "................",
        "................",
        ".......cc.......",
        ".......cc.......",
        "......kkkk......",
        ".......gg.......",
        "......gggg......",
        ".....grrrrg.....",
        "....grrwrrrg....",
        "....grwrrrrg....",
        "....grrrrrrg....",
        "....grrrrrrg....",
        ".....grrrrg.....",
        "......gggg......",
        "................",
    }, new()
    {
        ['c'] = C(140, 95, 55), ['k'] = C(50, 40, 40), ['g'] = C(190, 210, 220),
        ['r'] = C(220, 30, 50), ['w'] = C(255, 220, 220),
    });

    public static Texture2D Gold() => Sprite(new[]
    {
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        ".......yy.......",
        ".....yyWyyy.....",
        "....yyWyyyoy....",
        "...yyWyyyyyoy...",
        "..yyyyyyyyyyoo..",
        "..oyyyyyyyyoo...",
        "...ooooooooo....",
        "................",
        "................",
    }, new()
    {
        ['y'] = C(240, 196, 50), ['W'] = C(255, 245, 180), ['o'] = C(170, 110, 20),
    });

    public static Texture2D Sword() => Sprite(new[]
    {
        "...............s",
        "..............sl",
        ".............sl.",
        "............sl..",
        "...........sl...",
        "..........sl....",
        ".........sl.....",
        "........sl......",
        "...b...sl.......",
        "...bb.sl........",
        "....bbl.........",
        ".....hb.........",
        "....h..bb.......",
        "...h............",
        "..h.............",
        ".g..............",
    }, new()
    {
        ['s'] = C(180, 190, 205), ['l'] = C(240, 245, 255), ['b'] = C(200, 160, 50),
        ['h'] = C(110, 70, 40), ['g'] = C(230, 190, 60),
    });

    public static Texture2D Shield() => Sprite(new[]
    {
        "................",
        "..kkkkkkkkkkkk..",
        "..kbbbbyybbbbk..",
        "..kbbbbyybbbbk..",
        "..kbbbbyybbbbk..",
        "..kyyyyyyyyyyk..",
        "..kyyyyyyyyyyk..",
        "..kbbbbyybbbbk..",
        "..kbbbbyybbbbk..",
        "...kbbbyybbbk...",
        "...kbbbyybbbk...",
        "....kbbyybbk....",
        ".....kbyybk.....",
        "......kyyk......",
        ".......kk.......",
        "................",
    }, new()
    {
        ['k'] = C(40, 35, 35), ['b'] = C(50, 80, 170), ['y'] = C(230, 190, 60),
    });

    public static Texture2D Amulet() => Sprite(new[]
    {
        "................",
        ".....y....y.....",
        "....y......y....",
        "...y........y...",
        "...y........y...",
        "....y......y....",
        ".....y....y.....",
        "......yyyy......",
        ".....yoooy......",
        "....yoOWooy.....",
        "....yoWOoooy....",
        "....yooooooy....",
        ".....yooooy.....",
        "......yyyy......",
        "................",
        "................",
    }, new()
    {
        ['y'] = C(240, 200, 70), ['o'] = C(255, 110, 20), ['O'] = C(255, 180, 60), ['W'] = C(255, 250, 220),
    });

    public static Texture2D Door()
    {
        var px = new Color[S * S];
        var r = new Random(31);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int plank = x / 8, lx = x % 8;
                Color c;
                if (x < 1 || x > 30 || y < 1) c = C(45, 30, 20);
                else if ((y >= 5 && y <= 7) || (y >= 24 && y <= 26))
                    c = lx == 3 && (y == 6 || y == 25) ? C(160, 160, 170) : C(68, 66, 74);
                else if (lx == 7) c = C(38, 24, 14);
                else
                {
                    float grain = 0.9f + 0.1f * MathF.Sin(y * 0.9f + plank * 2.3f);
                    c = Mul(C(112, 74, 42), (0.8f + Hash(plank + 300) * 0.3f) * grain * (0.93f + (float)r.NextDouble() * 0.1f));
                }
                float d = MathF.Sqrt((x - 24.5f) * (x - 24.5f) + (y - 16.5f) * (y - 16.5f));
                if (d > 1.6f && d < 3f) c = C(125, 122, 132);
                px[y * S + x] = c;
            }
        return Make(S, S, px);
    }

    public static Texture2D Warden() => Sprite(new[]
    {
        "...h........h...",
        "...hh..ff..hh...",
        "....hhhhhhhh....",
        "....kkkkkkkk....",
        "....kyykkyyk....",
        "....kkkkkkkk....",
        "...aakkkkkkaa...",
        "..aaaaaaaaaaaa..",
        ".aaa.arrrra.aaa.",
        ".aa..arffra..aa.",
        ".ff..arrrra..ff.",
        ".....aaaaaa.....",
        ".....aa..aa.....",
        ".....aa..aa.....",
        "....aaa..aaa....",
        "....kkk..kkk....",
    }, new()
    {
        ['h'] = C(205, 195, 165), ['f'] = C(255, 170, 40), ['k'] = C(45, 38, 45), ['y'] = C(255, 225, 70),
        ['a'] = C(125, 45, 35), ['r'] = C(235, 95, 20),
    });

    public static Texture2D Bow() => Sprite(new[]
    {
        "................",
        "......bb........",
        "......sbb.......",
        "......s.bb......",
        "......s..b......",
        "......s...b.....",
        "......s...bh....",
        "......s...hh....",
        "......s...hh....",
        "......s...bh....",
        "......s...b.....",
        "......s..b......",
        "......s.bb......",
        "......sbb.......",
        "......bb........",
        "................",
    }, new()
    {
        ['b'] = C(160, 108, 55), ['h'] = C(90, 50, 30), ['s'] = C(235, 235, 220),
    });

    public static Texture2D Quiver() => Sprite(new[]
    {
        "....r...r...r...",
        "....rr..rr..rr..",
        "....r...r...r...",
        "....s...s...s...",
        "....s...s...s...",
        "...qqqqqqqqqqq..",
        "...qQqqqqqqqqq..",
        "...qQqqqqqqqqq..",
        "...qqqqqqqqqqq..",
        "...qQqqqqqqqqq..",
        "...qqqqqqqqqqq..",
        "...qqqqqqqqqqq..",
        "...qQqqqqqqqqq..",
        "...qqqqqqqqqqq..",
        "....qqqqqqqqq...",
        "................",
    }, new()
    {
        ['r'] = C(205, 55, 40), ['s'] = C(175, 135, 85), ['q'] = C(120, 75, 40), ['Q'] = C(165, 110, 62),
    });

    public static Texture2D Scroll() => Sprite(new[]
    {
        "................",
        "................",
        "................",
        "..PPPPPPPPPPPP..",
        ".PPppppppppppPP.",
        "..pppppooppppp..",
        "..ppppoyyopppp..",
        "..pppoyrryoppp..",
        "..pppoyrryoppp..",
        "..ppppoyyopppp..",
        "..pppppooppppp..",
        ".PPppppppppppPP.",
        "..PPPPPPPPPPPP..",
        "................",
        "................",
        "................",
    }, new()
    {
        ['P'] = C(200, 170, 120), ['p'] = C(235, 215, 165), ['o'] = C(240, 120, 30),
        ['y'] = C(255, 210, 80), ['r'] = C(200, 40, 20),
    });

    public static Texture2D ArrowShot() => Sprite(new[]
    {
        "................",
        "................",
        "................",
        "................",
        "................",
        "................",
        "rr..........h...",
        ".rssssssssssshh.",
        "rr..........h...",
    }, new()
    {
        ['r'] = C(205, 55, 40), ['s'] = C(175, 135, 85), ['h'] = C(210, 210, 220),
    });

    public static Texture2D Fireball() => Sprite(new[]
    {
        "................",
        "................",
        "................",
        "......rrrr......",
        "....rroooorr....",
        "...rooyyyyoor...",
        "...royywwyyor...",
        "..rooywwwwyoor..",
        "..rooywwwwyoor..",
        "...royywwyyor...",
        "...rooyyyyoor...",
        "....rroooorr....",
        "......rrrr......",
    }, new()
    {
        ['r'] = C(205, 45, 10), ['o'] = C(255, 120, 20), ['y'] = C(255, 210, 60), ['w'] = C(255, 250, 220),
    });
}
