using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>The 3D view: tiles, water, mountains, roofs, billboards, lighting and fog.</summary>
partial class Game
{
    Dictionary<string, Texture2D> tex = null!, spr = null!;
    readonly Dictionary<BuildingKind, Texture2D> signs = new();
    RenderTexture2D rt;
    Camera3D cam;
    Vector3 camPos, camFwd, camFlat;
    float flicker, swampMist, desertHaze, coldHaze, jungleHaze, ashHaze;

    /// <summary>Warm rain falling in streaks over the jungle.</summary>
    void DrawRain()
    {
        if (map != world || jungleHaze < 0.1f) return;
        int count = (int)(450 * jungleHaze);
        var right = Vector3.Normalize(Vector3.Cross(camFlat, Vector3.UnitY)) * 0.004f;
        float Wrap(float v) => ((v % 12f) + 12f) % 12f - 6f;
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        Rlgl.SetTexture(Rlgl.GetTextureIdDefault());
        Rlgl.Begin(DrawMode.Quads);
        Rlgl.Color4ub(176, 198, 214, 255);
        for (int i = 0; i < count; i++)
        {
            float h1 = Hashing.Rand01(i, 1, 2800), h2 = Hashing.Rand01(i, 2, 2800), h3 = Hashing.Rand01(i, 3, 2800), h4 = Hashing.Rand01(i, 4, 2800);
            float y = 2.4f - ((time * (2.6f + h3) + h4 * 2.4f) % 2.4f) - 0.2f;
            var p = new Vector3(camPos.X + Wrap(h1 * 12f - camPos.X), y, camPos.Z + Wrap(h2 * 12f - camPos.Z));
            Rlgl.TexCoord2f(0, 0);
            Rlgl.Vertex3f(p.X - right.X, p.Y, p.Z - right.Z);
            Rlgl.Vertex3f(p.X + right.X, p.Y, p.Z + right.Z);
            Rlgl.Vertex3f(p.X + right.X + 0.01f, p.Y + 0.13f, p.Z + right.Z);
            Rlgl.Vertex3f(p.X - right.X + 0.01f, p.Y + 0.13f, p.Z - right.Z);
        }
        Rlgl.End();
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableBackfaceCulling();
    }

    void DrawSnowfall()
    {
        DrawFlakes(coldHaze, C(250, 252, 255), 2600);  // snow in the frozen north
        DrawFlakes(ashHaze, C(74, 70, 68), 2650);       // ash drifting down near a volcano
    }

    /// <summary>Flakes drifting down around you; heavier the further into the region you go.</summary>
    void DrawFlakes(float amount, Color col, int salt)
    {
        if (map != world || amount < 0.05f) return;
        int count = (int)(600 * amount);
        var right = Vector3.Normalize(Vector3.Cross(camFlat, Vector3.UnitY)) * 0.011f;
        var up = new Vector3(0, 0.011f, 0);
        float Wrap(float v) => ((v % 14f) + 14f) % 14f - 7f;
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        Rlgl.SetTexture(Rlgl.GetTextureIdDefault());
        Rlgl.Begin(DrawMode.Quads);
        Rlgl.Color4ub(col.R, col.G, col.B, 255);
        for (int i = 0; i < count; i++)
        {
            float h1 = Hashing.Rand01(i, 1, salt), h2 = Hashing.Rand01(i, 2, salt), h3 = Hashing.Rand01(i, 3, salt), h4 = Hashing.Rand01(i, 4, salt);
            float fallSpeed = 0.22f + h3 * 0.18f;
            float y = 2.4f - ((time * fallSpeed + h4 * 2.4f) % 2.4f);
            float sway = MathF.Sin(time * 1.3f + i) * 0.15f;
            // Flakes are fixed in the world and wrap around a box centred on you, so you walk through them.
            var p = new Vector3(camPos.X + Wrap(h1 * 14f - camPos.X) + sway, y - 0.2f, camPos.Z + Wrap(h2 * 14f - camPos.Z));
            Rlgl.TexCoord2f(0, 0);
            Rlgl.Vertex3f(p.X - right.X - up.X, p.Y - up.Y, p.Z - right.Z);
            Rlgl.Vertex3f(p.X + right.X - up.X, p.Y - up.Y, p.Z + right.Z);
            Rlgl.Vertex3f(p.X + right.X, p.Y + up.Y, p.Z + right.Z);
            Rlgl.Vertex3f(p.X - right.X, p.Y + up.Y, p.Z - right.Z);
        }
        Rlgl.End();
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableBackfaceCulling();
    }
    Shader fog;
    int locCam, locFogColor, locFogNear, locFogFar;

    static readonly Color SkyTop = C(70, 120, 190), Horizon = C(178, 204, 230);

    // Fog fades distant geometry into the sky outdoors and into darkness underground.
    // The alpha test also lets billboard sprites (trees!) sort correctly without depth problems.
    const string FogVs = @"#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec4 vertexColor;
uniform mat4 mvp;
out vec2 fragTexCoord;
out vec4 fragColor;
out vec3 fragPos;
void main()
{
    fragTexCoord = vertexTexCoord;
    fragColor = vertexColor;
    fragPos = vertexPosition;
    gl_Position = mvp * vec4(vertexPosition, 1.0);
}";

    const string FogFs = @"#version 330
in vec2 fragTexCoord;
in vec4 fragColor;
in vec3 fragPos;
uniform sampler2D texture0;
uniform vec4 colDiffuse;
uniform vec3 camPos;
uniform vec3 fogColor;
uniform float fogNear;
uniform float fogFar;
uniform float torchOn;
uniform float torchRadius;
uniform float torchFlicker;
uniform int lightCount;
uniform vec3 lightPos[8];
uniform float lightRadius[8];
uniform float lightStrength[8];
out vec4 finalColor;
void main()
{
    vec4 c = texture(texture0, fragTexCoord) * fragColor * colDiffuse;
    if (c.a < 0.5) discard;
    if (torchOn > 0.5)
    {
        // Underground meshes are lit by the player's torch, fading with distance like the walls,
        // plus warm light from wall torches, fireballs and flashes nearby.
        float k = clamp(1.0 - distance(fragPos, camPos) / torchRadius, 0.0, 1.0);
        k = k * k * 1.3 * torchFlicker;
        vec3 add = vec3(0.0);
        for (int i = 0; i < lightCount; i++)
        {
            float l = clamp(1.0 - distance(fragPos, lightPos[i]) / lightRadius[i], 0.0, 1.0);
            add += l * l * lightStrength[i] * vec3(1.0, 0.55, 0.15);
        }
        c.rgb = c.rgb * (vec3(k, k * 0.8, k * 0.58) + 0.06 + add);
    }
    float f = clamp((distance(fragPos, camPos) - fogNear) / (fogFar - fogNear), 0.0, 1.0);
    finalColor = vec4(mix(c.rgb, fogColor, f), 1.0);
}";

    void LoadGraphics()
    {
        tex = WorldTextures();
        spr = Sprites();
        foreach (var k in Enum.GetValues<BuildingKind>())
            if (k != BuildingKind.House) signs[k] = Sign(Shops.Sign(k));
        rt = Raylib.LoadRenderTexture(RtW, RtH);
        Raylib.SetTextureFilter(rt.Texture, TextureFilter.Point);
        fog = Raylib.LoadShaderFromMemory(FogVs, FogFs);
        locCam = Raylib.GetShaderLocation(fog, "camPos");
        locFogColor = Raylib.GetShaderLocation(fog, "fogColor");
        locFogNear = Raylib.GetShaderLocation(fog, "fogNear");
        locFogFar = Raylib.GetShaderLocation(fog, "fogFar");
        LoadTrees();
    }

    void UnloadGraphics()
    {
        foreach (var t in tex.Values.Concat(spr.Values).Concat(signs.Values)) Raylib.UnloadTexture(t);
        Raylib.UnloadRenderTexture(rt);
        Raylib.UnloadShader(fog);
        UnloadTrees();
    }

    int ViewRadius => map.Style == MapStyle.Outdoor ? 17 : 11;

    static float Ease(float t) => t * t * (3 - 2 * t);

    void UpdateCamera()
    {
        Vector2 p = posTo;
        float yawDeg = state == GameState.Title ? time * 7f : yaw;
        // camFlat is the level facing; camFwd also looks up or down (pitch) and is the centre of the view.
        camFlat = LookDir(yawDeg, 0f);
        camFwd = LookDir(yawDeg, state == GameState.Title ? 0f : pitch);
        // The title screen slowly turns on the spot; in play the camera follows behind you (Realtime.cs).
        camPos = state == GameState.Title ? new Vector3(p.X, 0.5f, p.Y) - camFlat * 0.2f : CameraEye(p, yawDeg, pitch);
        cam = new Camera3D { Position = camPos, Target = camPos + camFwd, Up = Vector3.UnitY, FovY = 70f, Projection = CameraProjection.Perspective };
        LineupCamera();   // testing aid (Lineup.cs)
        flicker = 1f + 0.06f * MathF.Sin(time * 13f) + 0.04f * MathF.Sin(time * 7.3f + 1.7f);

        lights.Clear();
        foreach (var pr in projectiles) if (pr.Glow) lights.Add(new Light(pr.Pos, 3.2f, 1.3f));
        foreach (var f in flashes) lights.Add(new Light(f.Pos, 4.5f, f.Life * 3f));
        foreach (var b in burns) lights.Add(new Light(b.Pos + new Vector3(0, 0.3f, 0), 2.2f, MathF.Min(1f, b.Life) * 0.9f * flicker));
        AddRoomLights();
        AddTorchLights();
        AddLavaLights();
    }

    float Torch(Vector3 p, float radius)
    {
        float f = Math.Clamp(1f - Vector3.Distance(p, camPos) / radius, 0f, 1f);
        return f * f * 1.3f * flicker;
    }

    /// <summary>Per-vertex light: sun outdoors, warm lamplight indoors, the player's torch underground.</summary>
    Color Shade(Vector3 p, float face)
    {
        float r, g, b;
        switch (map.Style)
        {
            case MapStyle.Outdoor:
                r = face; g = face * 0.97f; b = face * 0.92f;
                break;
            case MapStyle.Interior:
                float k = face * (0.72f + 0.3f * Torch(p, 8f));
                r = k; g = k * 0.86f; b = k * 0.7f;
                break;
            default:
                float f = Torch(p, 7f + SightBonus * 1.25f) * face;
                r = 0.05f + f; g = 0.05f + f * 0.8f; b = 0.08f + f * 0.58f;
                break;
        }
        foreach (var l in lights)
        {
            float k = Math.Clamp(1f - Vector3.Distance(p, l.Pos) / l.Radius, 0f, 1f);
            k = k * k * l.Strength;
            r += k; g += k * 0.55f; b += k * 0.15f;
        }
        return C((int)(255 * r), (int)(255 * g), (int)(255 * b));
    }

    void V(Vector3 p, Vector2 uv, float face)
    {
        var c = Shade(p, face);
        Rlgl.Color4ub(c.R, c.G, c.B, 255);
        Rlgl.TexCoord2f(uv.X, uv.Y);
        Rlgl.Vertex3f(p.X, p.Y, p.Z);
    }

    void Quad(uint t, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, float face)
    {
        Rlgl.CheckRenderBatchLimit(4);
        Rlgl.SetTexture(t);
        Rlgl.Begin(DrawMode.Quads);
        V(a, ua, face); V(b, ub, face); V(c, uc, face); V(d, ud, face);
        Rlgl.End();
    }

    void Flat(uint t, int x, int z, float y, float face, float du = 0, float dv = 0) =>
        Quad(t, new(x - 0.5f, y, z - 0.5f), new(x - 0.5f, y, z + 0.5f), new(x + 0.5f, y, z + 0.5f), new(x + 0.5f, y, z - 0.5f),
            new(du, dv), new(du, 1 + dv), new(1 + du, 1 + dv), new(1 + du, dv), face);

    void Upright(uint t, float ax, float az, float bx, float bz, float y0, float y1, float face) =>
        Quad(t, new(ax, y0, az), new(bx, y0, bz), new(bx, y1, bz), new(ax, y1, az),
            new(0, 1), new(1, 1), new(1, 0), new(0, 0), face);

    Texture2D FloorTex(Tile t) => t switch
    {
        Tile.Sand => tex["sand"],
        Tile.Swamp => tex["swamp"],
        Tile.Desert => tex["desert"],
        Tile.Snow => tex["snow"],
        Tile.Tundra => tex["tundra"],
        Tile.Jungle => tex["jungle"],
        Tile.Ash => tex["ash"],
        Tile.Lava => tex["lava"],
        Tile.Road => tex["road"],
        Tile.Bridge or Tile.Dock => tex["planks"],
        Tile.Cobble or Tile.TownGate => tex["cobble"],
        Tile.WoodFloor => tex["woodfloor"],
        Tile.CaveFloor => tex["cavefloor"],
        Tile.DungeonFloor or Tile.Door or Tile.DoorOpen or Tile.TrapHidden => tex["dfloor"],
        Tile.TrapShown => tex["trap"],
        Tile.StairsUp or Tile.StairsDown => tex["stairs"],
        _ => tex["grass"],
    };

    Texture2D WallTex(Tile t) => t switch
    {
        Tile.TownWall => tex["palisade"],
        Tile.HouseWall => tex["house"],
        Tile.HouseDoor => tex["housedoor"],
        Tile.Plaster => tex["plaster"],
        Tile.ExitDoor => tex["door"],
        Tile.CaveWall => tex["cavewall"],
        Tile.Secret => tex["secret"],
        _ => tex["brick"],
    };

    void DrawWorld()
    {
        int R = ViewRadius;
        bool outdoor = map.Style == MapStyle.Outdoor;
        var open = new List<(int x, int z, Tile t)>();
        var peaks = new List<(int x, int z)>();
        for (int z = pz - R; z <= pz + R; z++)
            for (int x = px - R; x <= px + R; x++)
            {
                if (!map.In(x, z)) continue;
                var t = map.T[x, z];
                if (t == Tile.Mountain) peaks.Add((x, z));
                else if (!Tiles.IsBlock(t)) open.Add((x, z, t));
            }

        Rlgl.DisableBackfaceCulling();

        // Stairs down are an open stairwell (Underground3D.cs), so they get no floor.
        // Cave floor, walls and roof are roughened rock meshes (CaveRock3D.cs), so they are skipped here.
        // Bridges and docks are open plank decks over the water where there is terrain (Ground3D.cs).
        bool decks = HasTerrain(map);
        bool Deck(Tile t) => decks && t is Tile.Bridge or Tile.Dock;
        // Beaches are a rippled, sloping sand surface too (Ground3D.cs).
        bool Beach(Tile t) => decks && t is Tile.Sand or Tile.Desert or Tile.Snow or Tile.Lava; // deserts, snowfields and lava are meshes too
        // Outdoors, ground beside open water curves down under the waves along a rounded shoreline.
        bool round = outdoor && decks;
        uint bank = (outdoor ? tex["sand"] : tex["cavefloor"]).Id;
        bool NearWater(int x, int z, bool wet)
        {
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (Tiles.IsWater(map.Get(x + dx, z + dz)) != wet) return true;
            return false;
        }
        bool Shore(int x, int z, Tile t) => round && NearWater(x, z, false);
        foreach (var (x, z, t) in open.Where(o => !Tiles.IsWater(o.t) && !Deck(o.t) && !Beach(o.t) && o.t is not (Tile.StairsDown or Tile.CaveFloor)).OrderBy(o => FloorTex(o.t).Id))
            if (!Shore(x, z, t)) Flat(FloorTex(t).Id, x, z, t is Tile.StairsUp or Tile.StairsDown or Tile.TrapShown ? 0.002f : 0f, 1f);
        if (round)
        {
            if (coastMap != map) { coastMap = map; coastCache.Clear(); }
            var quads = new List<CoastQuad>();
            foreach (var (x, z, t) in open)
            {
                bool wet = Tiles.IsWater(t);
                bool land = !wet && !Deck(t) && !Beach(t) && t is not (Tile.StairsDown or Tile.CaveFloor);
                if (!(land || wet) || !NearWater(x, z, wet)) continue;
                if (!coastCache.TryGetValue((x, z), out var cq)) coastCache[(x, z)] = cq = BuildCoastTile(map, x, z, bank);
                quads.AddRange(cq);
            }
            foreach (var q in quads.OrderBy(q => q.Tex))
                Quad(q.Tex, q.A, q.B, q.C, q.D, new(q.A.X + 0.5f, q.A.Z + 0.5f), new(q.B.X + 0.5f, q.B.Z + 0.5f),
                    new(q.C.X + 0.5f, q.C.Z + 0.5f), new(q.D.X + 0.5f, q.D.Z + 0.5f), q.Face);
        }

        // Water is a rolling-wave mesh where there is terrain (Terrain3D.cs); flat elsewhere.
        float flow = time * 0.06f;
        if (!HasTerrain(map))
            foreach (var (x, z, t) in open.Where(o => Tiles.IsWater(o.t)))
                Flat(tex["water"].Id, x, z, -0.12f, t == Tile.Ocean ? 0.78f : 1f, flow, flow * 0.5f);

        // River and shore banks: a little earth step down to the water, deep enough to hide the wave troughs.
        // (Outdoors, open water has the rounded shoreline above instead.)
        foreach (var (x, z, t) in open.Where(o => !Tiles.IsWater(o.t) && !Deck(o.t) && !Beach(o.t)))
            for (int d = 0; d < 4; d++)
            {
                var nt = map.Get(x + Dirs.DX[d], z + Dirs.DZ[d]);
                if (Tiles.IsWater(nt) && !round || Deck(nt) || decks && nt == Tile.Lava)
                    Face(t == Tile.Ash || nt == Tile.Lava ? tex["ash"].Id : bank, x, z, d, -0.3f, 0f, 0.8f);
            }

        if (!outdoor && map.Style != MapStyle.Cave)
        {
            uint ceil = (map.Style == MapStyle.Cave ? tex["cavewall"] : tex["ceiling"]).Id;
            foreach (var (x, z, _) in open) Flat(ceil, x, z, 1f, 0.75f);
        }

        var faces = new List<(uint tex, int x, int z, int d)>();
        foreach (var (x, z, _) in open)
            for (int d = 0; d < 4; d++)
            {
                var n = map.Get(x + Dirs.DX[d], z + Dirs.DZ[d]);
                if (Tiles.IsBlock(n) && n is not (Tile.Mountain or Tile.CaveWall)) faces.Add((WallTex(n).Id, x, z, d));
            }
        foreach (var f in faces.OrderBy(f => f.tex))
            Face(f.tex, f.x, f.z, f.d, 0f, 1f, outdoor ? (Dirs.DZ[f.d] != 0 ? 0.9f : 0.72f) : 1f);

        if (!HasTerrain(map)) foreach (var (x, z) in peaks) Peak(x, z); // otherwise mountain ranges come from Terrain3D.cs

        foreach (var (x, z, t) in open)
            if (t is Tile.Door or Tile.DoorOpen) DoorQuad(x, z, t == Tile.DoorOpen);

        foreach (var b in map.Buildings)
            if (Math.Abs(b.X - px) < R + 6 && Math.Abs(b.Z - pz) < R + 6)
            {
                Roof(b);
                if (b.Kind != BuildingKind.House) SignBoard(b);
            }

        Rlgl.SetTexture(0);
        // rlgl batches geometry: flush now, while culling is still off.
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableBackfaceCulling();
    }

    readonly record struct CoastQuad(uint Tex, Vector3 A, Vector3 B, Vector3 C, Vector3 D, float Face);
    GameMap? coastMap;
    readonly Dictionary<(int, int), CoastQuad[]> coastCache = new();

    /// <summary>
    /// The ground of one tile beside open water, finely cut and following the rounded coastline:
    /// its own floor up top, sloping into a sandy bank under the waves. On a water tile it is the
    /// bank, rising to fill the inside of a bend in the shore with the land beside it.
    /// </summary>
    CoastQuad[] BuildCoastTile(GameMap m, int x, int z, uint bank)
    {
        const int Sub = 6;
        var sun = Vector3.Normalize(new Vector3(-0.35f, 0.85f, 0.4f));
        bool wet = Tiles.IsWater(m.T[x, z]);
        uint own = FloorTex(m.T[x, z]).Id;
        Vector3 P(int i, int j)
        {
            float qx = x - 0.5f + i / (float)Sub, qz = z - 0.5f + j / (float)Sub;
            return new(qx, CoastHeight(m, qx, qz), qz);
        }
        var list = new CoastQuad[Sub * Sub];
        for (int j = 0; j < Sub; j++)
            for (int i = 0; i < Sub; i++)
            {
                var a = P(i, j); var b = P(i, j + 1); var c = P(i + 1, j + 1); var d = P(i + 1, j);
                var mid = (a + b + c + d) / 4f;
                var n = Vector3.Normalize(Vector3.Cross(c - a, b - a) + Vector3.Cross(d - a, c - a));
                if (n.Y < 0) n = -n;
                float face = Math.Clamp(1f + (Vector3.Dot(n, sun) - sun.Y) * 1.6f, 0.72f, 1.12f);
                uint t = bank;
                if (mid.Y > -0.06f)
                {
                    if (!wet) t = own;
                    else
                    {
                        // The inside of a bend: carry on the nearest land tile's ground.
                        float best = 9f;
                        for (int dz = -1; dz <= 1; dz++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                var nt = m.Get(x + dx, z + dz);
                                if (Tiles.IsWater(nt)) continue;
                                float dist = Vector2.DistanceSquared(new(mid.X, mid.Z), new(x + dx, z + dz));
                                if (dist < best) { best = dist; t = Tiles.IsBlock(nt) ? tex["grass"].Id : FloorTex(nt).Id; }
                            }
                    }
                }
                list[j * Sub + i] = new(t, a, b, c, d, face);
            }
        return list;
    }

    /// <summary>The face of tile (x, z) on side d, between heights y0 and y1.</summary>
    void Face(uint t, int x, int z, int d, float y0, float y1, float face)
    {
        float cx = x + Dirs.DX[d] * 0.5f, cz = z + Dirs.DZ[d] * 0.5f;
        float tx = -Dirs.DZ[d] * 0.5f, tz = Dirs.DX[d] * 0.5f;
        Upright(t, cx - tx, cz - tz, cx + tx, cz + tz, y0, y1, face);
    }

    /// <summary>Mountains are four-sided rocky peaks of varying height.</summary>
    void Peak(int x, int z)
    {
        float h = 1.0f + Hashing.Rand01(x, z, 3) * 1.2f;
        var apex = new Vector3(x + (Hashing.Rand01(x, z, 4) - 0.5f) * 0.3f, h, z + (Hashing.Rand01(x, z, 5) - 0.5f) * 0.3f);
        var nw = new Vector3(x - 0.5f, 0, z - 0.5f);
        var ne = new Vector3(x + 0.5f, 0, z - 0.5f);
        var se = new Vector3(x + 0.5f, 0, z + 0.5f);
        var sw = new Vector3(x - 0.5f, 0, z + 0.5f);
        uint r = tex["rock"].Id;
        Vector2 u0 = new(0, 1), u1 = new(1, 1), ua = new(0.5f, 0);
        Quad(r, nw, ne, apex, apex, u0, u1, ua, ua, 0.68f);
        Quad(r, ne, se, apex, apex, u0, u1, ua, ua, 0.85f);
        Quad(r, se, sw, apex, apex, u0, u1, ua, ua, 1.0f);
        Quad(r, sw, nw, apex, apex, u0, u1, ua, ua, 0.6f);
    }

    void DoorQuad(int x, int z, bool open)
    {
        bool northSouth = Tiles.IsBlock(map.Get(x - 1, z)) && Tiles.IsBlock(map.Get(x + 1, z));
        uint d = tex["door"].Id;
        if (!open)
        {
            if (northSouth) Upright(d, x - 0.5f, z, x + 0.5f, z, 0, 1, 1f);
            else Upright(d, x, z - 0.5f, x, z + 0.5f, 0, 1, 1f);
        }
        else if (northSouth) Upright(d, x - 0.44f, z - 0.5f, x - 0.44f, z + 0.5f, 0, 1, 1f);
        else Upright(d, x - 0.5f, z - 0.44f, x + 0.5f, z - 0.44f, 0, 1, 1f);
    }

    /// <summary>Gabled roof over a building's wall tiles, ridge along the longer side.</summary>
    void Roof(Building b)
    {
        const float o = 0.12f, eave = 1f, top = 1.65f;
        float wx0 = b.X - 0.5f, wx1 = b.X + b.W - 0.5f, wz0 = b.Z - 0.5f, wz1 = b.Z + b.H - 0.5f;
        float x0 = wx0 - o, x1 = wx1 + o, z0 = wz0 - o, z1 = wz1 + o;
        uint roof = tex["roof"].Id, wall = tex["house"].Id;
        if (b.W >= b.H)
        {
            float zm = (z0 + z1) / 2, len = x1 - x0;
            Quad(roof, new(x0, eave, z0), new(x1, eave, z0), new(x1, top, zm), new(x0, top, zm), new(0, 1), new(len, 1), new(len, 0), new(0, 0), 0.7f);
            Quad(roof, new(x1, eave, z1), new(x0, eave, z1), new(x0, top, zm), new(x1, top, zm), new(0, 1), new(len, 1), new(len, 0), new(0, 0), 1f);
            foreach (float gx in new[] { wx0, wx1 })
                Quad(wall, new(gx, eave, wz0), new(gx, eave, wz1), new(gx, top, zm), new(gx, top, zm), new(0, 1), new(1, 1), new(0.5f, 0), new(0.5f, 0), 0.8f);
        }
        else
        {
            float xm = (x0 + x1) / 2, len = z1 - z0;
            Quad(roof, new(x0, eave, z1), new(x0, eave, z0), new(xm, top, z0), new(xm, top, z1), new(0, 1), new(len, 1), new(len, 0), new(0, 0), 0.75f);
            Quad(roof, new(x1, eave, z0), new(x1, eave, z1), new(xm, top, z1), new(xm, top, z0), new(0, 1), new(len, 1), new(len, 0), new(0, 0), 0.9f);
            foreach (float gz in new[] { wz0, wz1 })
                Quad(wall, new(wx0, eave, gz), new(wx1, eave, gz), new(xm, top, gz), new(xm, top, gz), new(0, 1), new(1, 1), new(0.5f, 0), new(0.5f, 0), gz == wz1 ? 1f : 0.75f);
        }
    }

    /// <summary>
    /// A solid shop sign: a thick wooden board framed in darker wood, standing off the wall above the door
    /// on two iron pegs, with the painted name on its face.
    /// </summary>
    void SignBoard(Building b)
    {
        var s = signs[b.Kind];
        float h = 0.22f, w = h * s.Width / s.Height;
        float wall = b.DoorZ + 0.5f, back = wall + 0.05f, front = back + 0.045f;
        float x0 = b.DoorX - w / 2, x1 = b.DoorX + w / 2, y0 = 0.76f, y1 = y0 + h;
        uint wood = tex["planks"].Id, white = Rlgl.GetTextureIdDefault();
        Color frame = C(92, 58, 30), iron = C(55, 55, 62);

        // The iron pegs that hold it out from the wall.
        foreach (float px0 in new[] { x0 + 0.04f, x1 - 0.06f })
            Box(white, new(px0, y1 - 0.07f, wall), new(px0 + 0.02f, y1 - 0.05f, back), iron);
        // The board itself, then a raised frame around its edges.
        Box(wood, new(x0, y0, back), new(x1, y1, front), C(170, 130, 90));
        const float f = 0.022f, lip = 0.012f;
        Box(white, new(x0 - f, y1, back - 0.004f), new(x1 + f, y1 + f, front + lip), frame);
        Box(white, new(x0 - f, y0 - f, back - 0.004f), new(x1 + f, y0, front + lip), frame);
        Box(white, new(x0 - f, y0, back - 0.004f), new(x0, y1, front + lip), frame);
        Box(white, new(x1, y0, back - 0.004f), new(x1 + f, y1, front + lip), frame);
        // The painted face.
        Upright(s.Id, x0, front + 0.002f, x1, front + 0.002f, y0, y1, 1f);
    }

    /// <summary>An axis-aligned box from <paramref name="a"/> to <paramref name="b"/>, tinted, lit like the walls.</summary>
    void Box(uint t, Vector3 a, Vector3 b, Color tint)
    {
        void Q(Vector3 p, Vector3 q, Vector3 r, Vector3 s, float face)
        {
            Rlgl.CheckRenderBatchLimit(4);
            Rlgl.SetTexture(t);
            Rlgl.Begin(DrawMode.Quads);
            foreach (var (v, uv) in new[] { (p, new Vector2(0, 1)), (q, new Vector2(1, 1)), (r, new Vector2(1, 0)), (s, new Vector2(0, 0)) })
            {
                var c = Shade(v, face);
                Rlgl.Color4ub((byte)(c.R * tint.R / 255), (byte)(c.G * tint.G / 255), (byte)(c.B * tint.B / 255), 255);
                Rlgl.TexCoord2f(uv.X, uv.Y);
                Rlgl.Vertex3f(v.X, v.Y, v.Z);
            }
            Rlgl.End();
        }
        Q(new(a.X, a.Y, b.Z), new(b.X, a.Y, b.Z), new(b.X, b.Y, b.Z), new(a.X, b.Y, b.Z), 1f);     // front
        Q(new(b.X, a.Y, a.Z), new(a.X, a.Y, a.Z), new(a.X, b.Y, a.Z), new(b.X, b.Y, a.Z), 0.6f);   // back
        Q(new(a.X, b.Y, b.Z), new(b.X, b.Y, b.Z), new(b.X, b.Y, a.Z), new(a.X, b.Y, a.Z), 1.1f);   // top
        Q(new(a.X, a.Y, a.Z), new(b.X, a.Y, a.Z), new(b.X, a.Y, b.Z), new(a.X, a.Y, b.Z), 0.5f);   // bottom
        Q(new(a.X, a.Y, a.Z), new(a.X, a.Y, b.Z), new(a.X, b.Y, b.Z), new(a.X, b.Y, a.Z), 0.75f);  // left
        Q(new(b.X, a.Y, b.Z), new(b.X, a.Y, a.Z), new(b.X, b.Y, a.Z), new(b.X, b.Y, b.Z), 0.8f);   // right
    }

    // ------------------------------------------------------------------ billboards

    void DrawSprites()
    {
        int R = ViewRadius;
        var list = new List<(Vector3 pos, Texture2D tex, float size, Color tint)>();
        bool Near(float x, float z) => MathF.Abs(x - px) <= R && MathF.Abs(z - pz) <= R;
        void Add(string key, Vector3 pos, float size, float boost = 0f, Color? tint = null)
        {
            var t = Shade(pos, 1f);
            if (boost > 0) t = C(t.R + (int)(255 * boost), t.G + (int)(220 * boost), t.B + (int)(160 * boost));
            list.Add((pos, spr[key], size, tint ?? t));
        }

        // Towns, caves, towers, the falls and the ships are solid 3D models (Sites3D.cs); so are trees (Trees.cs).
        DrawTerrain3D();   // rolling water and mountain ranges (Terrain3D.cs)
        DrawGround3D();    // grass tufts, road stones and cobbles (Ground3D.cs)
        DrawSites3D();
        DrawBuildings3D(); // timber frames, windows, doors and chimneys on town buildings (Buildings3D.cs)
        DrawInterior3D();  // furniture and fittings inside buildings (Interior3D.cs)
        DrawTownWalls3D(); // log palisade and gatehouse (Walls3D.cs)
        DrawCaveRock();      // roughened cave walls, floor and roof (CaveRock3D.cs)
        DrawDungeonStone();  // raised bricks, flagstones and ceiling planks (DungeonStone3D.cs)
        DrawUnderground3D(); // cave rock, dungeon stonework, torches and stairs (Underground3D.cs)
        DrawTrees();
        // So are wells and chests (Props3D.cs).
        DrawProps3D();
        foreach (var p in map.Props)
            if (Near(p.X, p.Z) && p.Sprite is not ("oak" or "pine" or "well") && !FurnitureKinds.Contains(p.Sprite)) Add(p.Sprite, new Vector3(p.X, p.Y, p.Z), p.Size);

        foreach (var it in map.Items)
        {
            if (!Near(it.X, it.Z) || it.Kind is ItemKind.Chest or ItemKind.Potion or ItemKind.Gold or ItemKind.FireScroll or ItemKind.Arrows or ItemKind.Seal) continue; // 3D in Props3D.cs
            string key = it.Kind switch
            {
                ItemKind.Potion => "potion", ItemKind.Gold => "gold", ItemKind.Arrows => "quiver",
                ItemKind.FireScroll => "scroll", ItemKind.Seal => "seal", _ => "chest",
            };
            float size = it.Kind == ItemKind.Chest ? 0.5f : 0.36f;
            Add(key, new Vector3(it.X, size / 2 + (it.Kind == ItemKind.Chest ? 0f : MathF.Sin(time * 2.5f + it.X) * 0.03f), it.Z), size, 0.1f);
        }

        // People and monsters are solid 3D models (Voxel.cs), drawn before the see-through billboards.
        DrawCreatures();

        DrawSnowfall();
        DrawRain();
        DrawVolcanoSmoke();
        DrawArrows3D(); // arrows, fireballs, boulders, venom and dark bolts are 3D (Props3D.cs)
        var solid = new[] { "arrow", "fireball", "boulder", "web", "bolt" }.Select(k => spr[k].Id).ToHashSet();
        foreach (var pr in projectiles)
            if (!solid.Contains(pr.Tex.Id)) list.Add((pr.Pos, pr.Tex, pr.Size, pr.Glow ? White : Shade(pr.Pos, 1f)));

        foreach (var s in list.OrderByDescending(s => Vector3.DistanceSquared(s.pos, camPos)))
            Raylib.DrawBillboard(cam, s.tex, s.pos, s.size, s.tint);
    }

    void Draw()
    {
        UpdateCamera();
        bool outdoor = map.Style == MapStyle.Outdoor;

        // Mist rolls in while you're in a swamp: the fog closes in and turns grey-green.
        // In the desert a warm, pale heat haze hangs over the sand instead.
        float mistTarget = 0f, hazeTarget = 0f, coldTarget = 0f, jungleTarget = 0f, ashTarget = 0f;
        if (map == world)
        {
            int bog = 0, dunes = 0, steam = 0;
            float frost = 0;
            for (int dz = -3; dz <= 3; dz++)
                for (int dx = -3; dx <= 3; dx++)
                {
                    var wt = world.Get(px + dx, pz + dz);
                    if (wt == Tile.Swamp) bog++;
                    else if (wt == Tile.Desert) dunes++;
                    else if (wt == Tile.Snow) frost += 1f;
                    else if (wt == Tile.Tundra) frost += 0.5f;
                    else if (wt == Tile.Jungle) steam++;
                }
            jungleTarget = Math.Clamp(steam / 20f, 0f, 1f);
            int smoke = 0;
            for (int dz = -4; dz <= 4; dz++)
                for (int dx = -4; dx <= 4; dx++)
                    if (world.Get(px + dx, pz + dz) is Tile.Ash or Tile.Lava or Tile.Volcano) smoke++;
            ashTarget = Math.Clamp(smoke / 26f, 0f, 1f);
            mistTarget = Math.Clamp(bog / 20f, 0f, 1f);
            hazeTarget = Math.Clamp(dunes / 20f, 0f, 1f);
            coldTarget = Math.Clamp(frost / 20f, 0f, 1f);
        }
        float blend = MathF.Min(1f, Raylib.GetFrameTime() * 1.5f);
        swampMist += (mistTarget - swampMist) * blend;
        desertHaze += (hazeTarget - desertHaze) * blend;
        coldHaze += (coldTarget - coldHaze) * blend;
        jungleHaze += (jungleTarget - jungleHaze) * blend;
        ashHaze += (ashTarget - ashHaze) * blend;
        Color Lerp(Color a, Color b, float t) => C((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        var horizon = Lerp(Lerp(Lerp(Lerp(Lerp(Horizon, C(150, 165, 148), swampMist), C(238, 216, 176), desertHaze), C(214, 224, 238), coldHaze), C(150, 178, 142), jungleHaze), C(140, 98, 84), ashHaze);
        var skyTop = Lerp(Lerp(Lerp(Lerp(Lerp(SkyTop, C(120, 140, 130), swampMist), C(150, 180, 215), desertHaze), C(150, 168, 198), coldHaze), C(96, 124, 112), jungleHaze), C(80, 58, 56), ashHaze);

        Raylib.BeginTextureMode(rt);
        Raylib.ClearBackground(outdoor ? horizon : C(0, 0, 0));
        if (outdoor)
        {
            // The sky gradient follows the horizon as you look up or down.
            int hy = (int)HorizonRow();
            if (hy - RtH / 2 > 0) Raylib.DrawRectangle(0, 0, RtW, hy - RtH / 2, skyTop);
            Raylib.DrawRectangleGradientV(0, hy - RtH / 2, RtW, RtH / 2, skyTop, horizon);
        }
        Raylib.BeginMode3D(cam);
        Raylib.BeginShaderMode(fog);
        Raylib.SetShaderValue(fog, locCam, camPos, ShaderUniformDataType.Vec3);
        var fogColor = outdoor ? new Vector3(horizon.R / 255f, horizon.G / 255f, horizon.B / 255f) : Vector3.Zero;
        Raylib.SetShaderValue(fog, locFogColor, fogColor, ShaderUniformDataType.Vec3);
        var (near, far) = map.Style switch
        {
            MapStyle.Outdoor => (7f - 5f * swampMist - 2f * desertHaze - 2f * coldHaze - 3.5f * jungleHaze - 2f * ashHaze, ViewRadius - 0.5f - (ViewRadius - 9f) * swampMist - 3f * desertHaze - 4f * coldHaze - 5f * jungleHaze - 2f * ashHaze),
            MapStyle.Interior => (30f, 40f),
            _ => (2.5f, 8f + SightBonus),
        };
        Raylib.SetShaderValue(fog, locFogNear, near, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(fog, locFogFar, far, ShaderUniformDataType.Float);
        SetMeshFog(fogColor, near, far);
        SetWaterUniforms(fogColor, near, far);
        SetGrassUniforms(fogColor, near, far);
        SetLitFog(fogColor, near, far);
        DrawWorld();
        DrawSprites();
        Raylib.EndShaderMode();
        if (state == GameState.Playing && dialog == null) DrawHover3D();
        Raylib.EndMode3D();
        Raylib.EndTextureMode();

        // Everything is drawn into a fixed 1280x720 frame, then scaled to the window (GameWindow.cs).
        Raylib.BeginTextureMode(frame);
        Raylib.ClearBackground(C(0, 0, 0));
        Raylib.DrawTexturePro(rt.Texture, new Rectangle(0, 0, RtW, -RtH), new Rectangle(0, 0, ScreenW, ScreenH), Vector2.Zero, 0, White);
        if (lineupOut == null && !snapNoHud) DrawUi();
        if (fade > 0) Raylib.DrawRectangle(0, 0, ScreenW, ScreenH, C(0, 0, 0, (int)(Math.Min(1f, fade) * 255)));
        Raylib.EndTextureMode();
        PresentFrame();
    }
}
