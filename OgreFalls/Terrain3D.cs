using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Water with real rolling waves and white crests (moved on the graphics card every frame), and
/// mountains as connected, craggy ranges with ridges, rock strata and snowy summits instead of
/// separate pyramids.
/// </summary>
partial class Game
{
    sealed class Terrain
    {
        public List<Mesh> Water = new(), Mountains = new(), Caps = new(), Lava = new();
        public List<Vector3> Volcanoes = new(), LavaTiles = new();
        public IEnumerable<Mesh> All => Water.Concat(Mountains).Concat(Caps).Concat(Lava);
    }
    Material rockMat, lavaMat;
    Mesh volcanoRock, volcanoLava;
    const int VolcanoN = 40, VolcanoH = 34;
    const float VolcanoScale = 1.5f / 19.5f, VolcanoTall = 1.5f;
    static readonly float CraterY = 25.5f / 1f * (1.5f / 19.5f) * 1.5f; // crater height in the world

    /// <summary>
    /// A volcano cone in voxels: dark basalt slopes, a pale ash-dusted rim, a crater full of
    /// molten lava, and bright lava streaks running down its flanks. Returns the rock and the
    /// lava as separate grids so the lava can glow.
    /// </summary>
    static (Color?[,,] rock, Color?[,,] lava) VolcanoVoxels()
    {
        var rock = new Color?[VolcanoN, VolcanoH, VolcanoN];
        var lava = new Color?[VolcanoN, VolcanoH, VolcanoN];
        float c = VolcanoN / 2f;
        float[] streaks = { 0.4f, 2.3f, 4.4f };
        for (int y = 0; y < VolcanoH; y++)
        {
            float r = y <= 29 ? 4.5f + 15f * MathF.Pow(1f - y / 29f, 1.35f) : 0f;
            for (int z = 0; z < VolcanoN; z++)
                for (int x = 0; x < VolcanoN; x++)
                {
                    float dx = x + 0.5f - c, dz = z + 0.5f - c, d = MathF.Sqrt(dx * dx + dz * dz);
                    float n = TreeNoise(x, y, z, 3000);
                    float ang = MathF.Atan2(dz, dx) + MathF.PI;
                    float rough = TreeNoise(x / 2, y / 3, z / 2, 3001);
                    if (d > r + (rough - 0.5f) * 2.2f) continue;
                    // The crater: hollow above the lava lake, a rim around it.
                    if (y >= 25 && d < 3.6f)
                    {
                        if (y <= 26) lava[x, y, z] = n > 0.6f ? C(255, 230, 120) : C(255, 140, 30);
                        continue;
                    }
                    // Lava running down the slopes.
                    bool streak = false;
                    foreach (float s in streaks)
                    {
                        float da = MathF.Abs(MathF.IEEERemainder(ang - s - MathF.Sin(y * 0.4f) * 0.08f, MathF.Tau));
                        if (da < 0.09f + n * 0.05f && y > 4 && y < 27 && d > r - 2.2f) streak = true;
                    }
                    if (streak) { lava[x, y, z] = n > 0.7f ? C(255, 210, 90) : C(240, 100, 25); continue; }
                    rock[x, y, z] = y > 24 ? Vary(C(112, 106, 102), n)
                        : y < 4 ? Vary(C(84, 62, 52), n)
                        : n < 0.3f ? C(46, 40, 40) : Vary(C(70, 62, 60), n);
                }
        }
        return (rock, lava);
    }

    readonly Dictionary<GameMap, Terrain> terrain = new(ReferenceEqualityComparer.Instance);
    Shader waterShader;
    Material waterMat;
    int wTime, wCam, wFogColor, wFogNear, wFogFar, wTorchOn, wTorchRadius, wTorchFlicker, wLightCount, wLightPos, wLightRadius, wLightStrength;

    const string WaterVs = @"#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec4 vertexColor;
uniform mat4 mvp;
uniform float time;
out vec2 fragTexCoord;
out vec4 fragColor;
out vec3 fragPos;
float wave(vec2 p)
{
    return sin(p.x * 1.7 + time * 1.3) * 0.022
         + sin(p.y * 2.3 - time * 1.1) * 0.018
         + sin((p.x + p.y) * 3.7 + time * 2.1) * 0.01;
}
void main()
{
    vec3 p = vertexPosition;
    float h = wave(p.xz);
    p.y += h;
    float e = 0.05;
    vec3 n = normalize(vec3(-(wave(p.xz + vec2(e, 0.0)) - wave(p.xz - vec2(e, 0.0))) / (2.0 * e), 1.0,
                            -(wave(p.xz + vec2(0.0, e)) - wave(p.xz - vec2(0.0, e))) / (2.0 * e)));
    // Exaggerate the slope lighting so the swell reads clearly, and whiten the crests.
    float shade = clamp(1.0 + (-0.4 * n.x + 0.45 * n.z) * 7.0, 0.6, 1.45);
    float foam = smoothstep(0.03, 0.048, h) * 0.55;
    fragColor = vec4(vertexColor.rgb * shade + vec3(foam), 1.0);
    fragTexCoord = vertexTexCoord + vec2(time * 0.06, time * 0.03);
    fragPos = p;
    gl_Position = mvp * vec4(p, 1.0);
}";

    unsafe void LoadTerrain3D()
    {
        waterShader = Raylib.LoadShaderFromMemory(WaterVs, FogFs);
        int L(string n) => Raylib.GetShaderLocation(waterShader, n);
        wTime = L("time"); wCam = L("camPos"); wFogColor = L("fogColor"); wFogNear = L("fogNear"); wFogFar = L("fogFar");
        wTorchOn = L("torchOn"); wTorchRadius = L("torchRadius"); wTorchFlicker = L("torchFlicker");
        wLightCount = L("lightCount"); wLightPos = L("lightPos"); wLightRadius = L("lightRadius"); wLightStrength = L("lightStrength");
        Raylib.SetShaderValue(waterShader, wTorchOn, 0f, ShaderUniformDataType.Float);
        waterMat = Raylib.LoadMaterialDefault();
        waterMat.Shader = waterShader;
        waterMat.Maps[(int)MaterialMapIndex.Albedo].Texture = tex["water"];
        rockMat = Raylib.LoadMaterialDefault();
        rockMat.Shader = fogMesh;
        rockMat.Maps[(int)MaterialMapIndex.Albedo].Texture = tex["rock"];
        lavaMat = Raylib.LoadMaterialDefault();
        lavaMat.Shader = waterShader;
        lavaMat.Maps[(int)MaterialMapIndex.Albedo].Texture = tex["lava"];
        var (vr, vl) = VolcanoVoxels();
        volcanoRock = BuildMesh(vr);
        volcanoLava = BuildMesh(vl);    }

    void UnloadTerrain3D()
    {
        foreach (var t in terrain.Values) foreach (var m in t.All) Raylib.UnloadMesh(m);
        terrain.Clear();
        Raylib.UnloadMesh(volcanoRock);
        Raylib.UnloadMesh(volcanoLava);
        Raylib.UnloadShader(waterShader);
    }

    Terrain BuildTerrain(GameMap m)
    {
        var water = new TexMeshBuilder();
        var rocks = new TexMeshBuilder();
        var caps = new TexMeshBuilder();
        var lava = new TexMeshBuilder();
        var volcanoes = new List<Vector3>();
        var lavaTiles = new List<Vector3>();
        for (int z = 0; z < m.H; z++)
            for (int x = 0; x < m.W; x++)
            {
                if (m.T[x, z] == Tile.Lava)
                {
                    lavaTiles.Add(new(x, 0.05f, z));
                    // A slow-rolling molten surface, a little below the ground.
                    for (int j = 0; j < 4; j++)
                        for (int i = 0; i < 4; i++)
                        {
                            float x0 = x - 0.5f + i / 4f, x1 = x0 + 0.25f, z0 = z - 0.5f + j / 4f, z1 = z0 + 0.25f;
                            foreach (var (lx, lz) in new[] { (x0, z0), (x0, z1), (x1, z1), (x1, z0) })
                            { lava.P.Add(new(lx, -0.07f, lz)); lava.UV.Add(new(lx * 0.7f, lz * 0.7f)); lava.Col.Add(White); }
                        }
                }
                bool centre = m.T[x, z] == Tile.Volcano;
                for (int dz = -1; dz <= 1 && centre; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (m.Get(x + dx, z + dz) != Tile.Volcano) { centre = false; break; }
                if (centre) volcanoes.Add(new(x, 0, z));
            }
        const int WSub = 4, MSub = 4;

        // ---- water: a fine flat grid at the old water level; the shader makes the waves
        for (int z = 0; z < m.H; z++)
            for (int x = 0; x < m.W; x++)
            {
                var t = m.T[x, z];
                if (!Tiles.IsWater(t) && t is not (Tile.Bridge or Tile.Dock)) continue; // water runs under bridges and docks too
                float b = t == Tile.Ocean ? 0.78f : 1f;
                var col = C((int)(255 * b), (int)(255 * b), (int)(255 * b));
                for (int j = 0; j < WSub; j++)
                    for (int i = 0; i < WSub; i++)
                    {
                        float x0 = x - 0.5f + i / (float)WSub, x1 = x0 + 1f / WSub, z0 = z - 0.5f + j / (float)WSub, z1 = z0 + 1f / WSub;
                        foreach (var (px0, pz0) in new[] { (x0, z0), (x0, z1), (x1, z1), (x1, z0) })
                        {
                            water.P.Add(new(px0, -0.12f, pz0)); water.UV.Add(new(px0, pz0)); water.Col.Add(col);
                        }
                    }
            }

        // ---- mountains: height grows with distance from the foothills, roughened into ridges
        bool any = false;
        for (int z = 0; z < m.H && !any; z++) for (int x = 0; x < m.W; x++) if (m.T[x, z] == Tile.Mountain) { any = true; break; }
        if (any)
        {
            float Clearance(float px, float pz)
            {
                // Distance from a point to the nearest tile that isn't mountain.
                float best = 4f;
                int cx = (int)MathF.Round(px), cz = (int)MathF.Round(pz);
                for (int tz = cz - 4; tz <= cz + 4; tz++)
                    for (int tx = cx - 4; tx <= cx + 4; tx++)
                    {
                        if (m.Get(tx, tz) == Tile.Mountain) continue;
                        float dx = MathF.Max(0f, MathF.Abs(px - tx) - 0.5f), dz = MathF.Max(0f, MathF.Abs(pz - tz) - 0.5f);
                        best = MathF.Min(best, MathF.Sqrt(dx * dx + dz * dz));
                    }
                return best;
            }
            // Volcano centres: the mountains round a volcano slope down to become its flanks.
            var cones = new List<Vector2>();
            for (int z = 1; z < m.H - 1; z++)
                for (int x = 1; x < m.W - 1; x++)
                    if (m.T[x, z] == Tile.Volcano && m.T[x - 1, z] == Tile.Volcano && m.T[x + 1, z] == Tile.Volcano && m.T[x, z - 1] == Tile.Volcano && m.T[x, z + 1] == Tile.Volcano)
                        cones.Add(new(x, z));
            float Height(float px, float pz)
            {
                float flank = 1f;
                foreach (var cpos in cones)
                    flank = MathF.Min(flank, Math.Clamp((Vector2.Distance(cpos, new(px, pz)) - 1.4f) / 3.2f, 0.12f, 1f));
                return HeightRaw(px, pz) * flank;
            }
            float HeightRaw(float px, float pz)
            {
                float d = Clearance(px, pz);
                if (d <= 0f) return 0f;
                var q = new Vector3(px * 0.9f, 0, pz * 0.9f);
                float ridge = 1f - MathF.Abs(ValueNoise(q, 1700) * 2f - 1f);           // sharp ridgelines
                float fine = ValueNoise(q * 3.1f, 1701) - 0.5f;
                float baseH = 2.7f * MathF.Pow(MathF.Min(d, 2.2f), 0.6f) / MathF.Pow(2.2f, 0.6f);
                return baseH * (0.72f + 0.45f * ridge) + fine * 0.25f * MathF.Min(1f, d * 3f);
            }

            var sun = Vector3.Normalize(new Vector3(-0.35f, 0.85f, 0.4f));
            Color grassFoot = C(92, 140, 64), snow = C(240, 244, 250);
            var hgrid = new Dictionary<(int, int), float>();
            float H(int gx, int gz) // lattice points shared between tiles, so ranges join up
            {
                if (!hgrid.TryGetValue((gx, gz), out float h)) hgrid[(gx, gz)] = h = Height(gx / (float)MSub - 0.5f, gz / (float)MSub - 0.5f);
                return h;
            }
            for (int z = 0; z < m.H; z++)
                for (int x = 0; x < m.W; x++)
                {
                    if (m.T[x, z] != Tile.Mountain) continue;
                    for (int j = 0; j < MSub; j++)
                        for (int i = 0; i < MSub; i++)
                        {
                            int gx = x * MSub + i, gz = z * MSub + j;
                            Vector3 P(int ax, int az) => new(ax / (float)MSub - 0.5f, H(ax, az), az / (float)MSub - 0.5f);
                            var a = P(gx, gz); var b = P(gx, gz + 1); var c = P(gx + 1, gz + 1); var d = P(gx + 1, gz);
                            var nrm = Vector3.Normalize(Vector3.Cross(c - a, b - a) + Vector3.Cross(d - a, c - a));
                            if (nrm.Y < 0) nrm = -nrm;
                            float avgH = (a.Y + b.Y + c.Y + d.Y) / 4f, n = ValueNoise(a * 4f, 1702);
                            // Colour by height and steepness: grassy foot and snow on high gentle slopes are plain colour;
                            // the rock between carries the rock texture, tinted into bands of strata.
                            bool isSnow = avgH > 1.75f + n * 0.35f && nrm.Y > 0.45f, isGrass = avgH < 0.12f;
                            Color col = isGrass ? grassFoot : isSnow ? snow
                                : ((int)(avgH * 6f) % 3 == 0) ? C(255, 240, 215)
                                : n < 0.35f ? C(200, 196, 192) : C(240, 236, 232);
                            float l = 0.5f + 0.62f * MathF.Max(0f, Vector3.Dot(nrm, sun));
                            var lc = C((int)(col.R * l), (int)(col.G * l), (int)(col.B * l));
                            var target = isGrass || isSnow ? caps : rocks;
                            bool steep = MathF.Abs(nrm.Y) < 0.6f;
                            foreach (var p in new[] { a, b, c, d })
                            {
                                target.P.Add(p);
                                target.UV.Add(steep ? new Vector2(p.X + p.Z, -p.Y) : new Vector2(p.X, p.Z));
                                target.Col.Add(lc);
                            }
                        }
                }
        }
        return new Terrain
        {
            Water = UploadTexMeshes(water), Mountains = UploadTexMeshes(rocks), Caps = UploadTexMeshes(caps),
            Lava = UploadTexMeshes(lava), Volcanoes = volcanoes, LavaTiles = lavaTiles,
        };
    }

    void SetWaterUniforms(Vector3 fogColor, float near, float far)
    {
        Raylib.SetShaderValue(waterShader, wTime, time, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(waterShader, wCam, camPos, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(waterShader, wFogColor, fogColor, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(waterShader, wFogNear, near, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(waterShader, wFogFar, far, ShaderUniformDataType.Float);
        bool under = map.Style is MapStyle.Cave or MapStyle.Dungeon;
        Raylib.SetShaderValue(waterShader, wTorchOn, under ? 1f : 0f, ShaderUniformDataType.Float);
        if (!under) return;
        Raylib.SetShaderValue(waterShader, wTorchRadius, 7f + SightBonus * 1.25f, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(waterShader, wTorchFlicker, flicker, ShaderUniformDataType.Float);
        var near8 = lights.OrderBy(l => Vector3.DistanceSquared(l.Pos, camPos)).Take(8).ToArray();
        Raylib.SetShaderValue(waterShader, wLightCount, near8.Length, ShaderUniformDataType.Int);
        if (near8.Length == 0) return;
        Raylib.SetShaderValueV(waterShader, wLightPos, near8.Select(l => l.Pos).ToArray(), ShaderUniformDataType.Vec3, near8.Length);
        Raylib.SetShaderValueV(waterShader, wLightRadius, near8.Select(l => l.Radius).ToArray(), ShaderUniformDataType.Float, near8.Length);
        Raylib.SetShaderValueV(waterShader, wLightStrength, near8.Select(l => l.Strength).ToArray(), ShaderUniformDataType.Float, near8.Length);
    }

    /// <summary>Lava and craters near you cast a warm, flickering glow.</summary>
    void AddLavaLights()
    {
        if (map != world || !terrain.TryGetValue(world, out var t)) return;
        var me = new Vector3(px, 0.3f, pz);
        foreach (var l in t.LavaTiles.Where(l => Vector3.DistanceSquared(l, me) < 49f).OrderBy(l => Vector3.DistanceSquared(l, me)).Take(4))
            lights.Add(new Light(l + new Vector3(0, 0.15f, 0), 2.6f, 0.55f * flicker));
        foreach (var v in t.Volcanoes.Where(v => Vector3.DistanceSquared(v, me) < 144f))
            lights.Add(new Light(v + new Vector3(0, CraterY + 0.2f, 0), 5f, 0.8f * flicker));
    }

    /// <summary>
    /// A plume of smoke rising and drifting from each volcano's crater, with sparks of lava
    /// thrown up and falling back.
    /// </summary>
    void DrawVolcanoSmoke()
    {
        if (map != world || !terrain.TryGetValue(world, out var t) || t.Volcanoes.Count == 0) return;
        var right = Vector3.Normalize(Vector3.Cross(camFwd, Vector3.UnitY));
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        Rlgl.SetTexture(Rlgl.GetTextureIdDefault());
        void Quad(Vector3 p, float size, Color c)
        {
            var r = right * size; var u = new Vector3(0, size, 0);
            Rlgl.Color4ub(c.R, c.G, c.B, 255);
            Rlgl.TexCoord2f(0, 0);
            Rlgl.Vertex3f(p.X - r.X - u.X, p.Y - u.Y, p.Z - r.Z);
            Rlgl.Vertex3f(p.X + r.X - u.X, p.Y - u.Y, p.Z + r.Z);
            Rlgl.Vertex3f(p.X + r.X + u.X, p.Y + u.Y, p.Z + r.Z);
            Rlgl.Vertex3f(p.X - r.X + u.X, p.Y + u.Y, p.Z - r.Z);
        }
        foreach (var v in t.Volcanoes)
        {
            if (MathF.Abs(v.X - px) > ViewRadius + 14 || MathF.Abs(v.Z - pz) > ViewRadius + 14) continue;
            var crater = v + new Vector3(0, CraterY + 0.05f, 0);
            Rlgl.Begin(DrawMode.Quads);
            for (int i = 0; i < 36; i++)
            {
                float age = (time * 0.07f + i / 36f) % 1f;
                float drift = MathF.Sin(i * 2.3f) * 0.25f;
                var p = crater + new Vector3(age * 1.6f + drift, age * 3.6f, MathF.Cos(i * 1.7f) * 0.25f + age * 0.4f);
                int g = (int)(70 + age * 70 + (i % 3) * 8);
                Quad(p, 0.16f + age * 0.55f, C(g, g - 4, g - 6));
            }
            for (int i = 0; i < 18; i++)
            {
                float age = (time * 0.55f + i / 18f) % 1f;
                float a = i * 2.39996f;
                var p = crater + new Vector3(MathF.Cos(a) * age * 0.5f, age * 1.1f - age * age * 1.2f, MathF.Sin(a) * age * 0.5f);
                Quad(p, 0.025f, i % 2 == 0 ? C(255, 140, 30) : C(255, 220, 90));
            }
            Rlgl.End();
        }
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableBackfaceCulling();
    }

    bool HasTerrain(GameMap m) => m == world || m.Style == MapStyle.Cave;

    unsafe void DrawTerrain3D()
    {
        if (!HasTerrain(map)) return;
        if (!terrain.TryGetValue(map, out var t))
        {
            // A new world (new game or the title screen) replaces the old one's meshes.
            if (map == world)
                foreach (var old in terrain.Keys.Where(k => k.Style == MapStyle.Outdoor).ToList())
                {
                    foreach (var mesh in terrain[old].All) Raylib.UnloadMesh(mesh);
                    terrain.Remove(old);
                }
            terrain[map] = t = BuildTerrain(map);
        }
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        var lit = map.Style == MapStyle.Outdoor ? Shade(camPos, 1f) : White;
        waterMat.Maps[(int)MaterialMapIndex.Albedo].Color = lit;
        foreach (var mesh in t.Water) Raylib.DrawMesh(mesh, waterMat, Matrix4x4.Identity);
        rockMat.Maps[(int)MaterialMapIndex.Albedo].Color = lit;
        foreach (var mesh in t.Mountains) Raylib.DrawMesh(mesh, rockMat, Matrix4x4.Identity);
        treeMat.Maps[(int)MaterialMapIndex.Albedo].Color = lit;
        foreach (var mesh in t.Caps) Raylib.DrawMesh(mesh, treeMat, Matrix4x4.Identity);

        // Lava glows on its own, whatever the light.
        lavaMat.Maps[(int)MaterialMapIndex.Albedo].Color = White;
        foreach (var mesh in t.Lava) Raylib.DrawMesh(mesh, lavaMat, Matrix4x4.Identity);
        foreach (var v in t.Volcanoes)
        {
            if (MathF.Abs(v.X - px) > ViewRadius + 12 || MathF.Abs(v.Z - pz) > ViewRadius + 12) continue;
            var mtx = Raymath.MatrixMultiply(Raymath.MatrixScale(VolcanoScale, VolcanoScale * VolcanoTall, VolcanoScale), Raymath.MatrixTranslate(v.X, -0.05f, v.Z));
            treeMat.Maps[(int)MaterialMapIndex.Albedo].Color = lit;
            Raylib.DrawMesh(volcanoRock, treeMat, mtx);
            treeMat.Maps[(int)MaterialMapIndex.Albedo].Color = White;
            Raylib.DrawMesh(volcanoLava, treeMat, mtx);
        }
        Rlgl.EnableBackfaceCulling();
    }
}
