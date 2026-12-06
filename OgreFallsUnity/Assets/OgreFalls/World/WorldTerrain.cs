using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>Builds a Unity Terrain (heights, blended ground textures, grass) from a WorldShape.</summary>
    static class WorldTerrain
    {
        const int HeightRes = 1025, SplatRes = 1024, DetailRes = 1024;

        public static Terrain Build(WorldShape shape, Material terrainMaterial, Transform parent)
        {
            var map = shape.Map;
            // In Unity coordinates (game z is Unity -z, see GameSpace): every sample below turns Unity z back into game z.
            var origin = new Vector3(-0.5f - WorldShape.Margin, WorldShape.MinY, -(map.H - 0.5f + WorldShape.Margin));
            var size = new Vector3(map.W + 2 * WorldShape.Margin, WorldShape.MaxY - WorldShape.MinY, map.H + 2 * WorldShape.Margin);

            var td = new TerrainData { name = "WorldTerrain", heightmapResolution = HeightRes };
            td.size = size;
            td.alphamapResolution = SplatRes;
            td.baseMapResolution = 1024;
            td.terrainLayers = GroundTextures.Make();

            // Heights.
            var heights = new float[HeightRes, HeightRes];
            for (int iz = 0; iz < HeightRes; iz++)
                for (int ix = 0; ix < HeightRes; ix++)
                {
                    float x = origin.x + ix / (float)(HeightRes - 1) * size.x;
                    float z = -(origin.z + iz / (float)(HeightRes - 1) * size.z);
                    heights[iz, ix] = (shape.HeightAt(x, z) - WorldShape.MinY) / size.y;
                }
            td.SetHeights(0, 0, heights);

            // Ground textures: from the tiles, then rock on steep slopes and snow high on the mountains.
            var splat = new float[SplatRes, SplatRes, GroundTextures.Count];
            var w = new float[GroundTextures.Count];
            for (int iz = 0; iz < SplatRes; iz++)
                for (int ix = 0; ix < SplatRes; ix++)
                {
                    float u = (ix + 0.5f) / SplatRes, v = (iz + 0.5f) / SplatRes;
                    float x = origin.x + u * size.x, z = -(origin.z + v * size.z);
                    shape.WeightsAt(x, z, w);
                    float y = td.GetInterpolatedHeight(u, v) + WorldShape.MinY;
                    float steep = td.GetSteepness(u, v);
                    float n = Noise.Fbm(x * 0.4f, z * 0.4f, 901, 3);

                    float rock = Mathf.Clamp01((steep - 28f - n * 10f) / 14f);
                    float snow = y > 0 ? Mathf.Clamp01((y - 5.2f - n * 2f) / 1.2f) * (1f - Mathf.Clamp01((steep - 48f) / 10f)) : 0f;
                    if (y < -0.05f) rock *= 0.3f;   // sea bed: keep it sandy
                    float keep = (1f - rock) * (1f - snow);
                    for (int i = 0; i < w.Length; i++) w[i] *= keep;
                    w[GroundTextures.Rock] += rock * (1f - snow);
                    w[GroundTextures.Snow] += snow;

                    float sum = 0f;
                    for (int i = 0; i < w.Length; i++) sum += w[i];
                    for (int i = 0; i < w.Length; i++) splat[iz, ix, i] = sum > 0 ? w[i] / sum : (i == 0 ? 1 : 0);
                }
            td.SetAlphamaps(0, 0, splat);

            AddGrass(td, shape, origin, size);

            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "Terrain";
            go.transform.SetParent(parent, false);
            go.transform.position = origin;
            var terrain = go.GetComponent<Terrain>();
            terrain.materialTemplate = terrainMaterial;
            terrain.heightmapPixelError = 3f;
            terrain.basemapDistance = 120f;
            terrain.drawInstanced = false;   // instanced terrain draws nothing in a player build (fine in the editor)
            terrain.detailObjectDistance = 70f;
            terrain.detailObjectDensity = 1f;
            terrain.treeDistance = 400f;
            return terrain;
        }

        static void AddGrass(TerrainData td, WorldShape shape, Vector3 origin, Vector3 size)
        {
            var green = GrassTexture(new Color(0.45f, 0.6f, 0.22f), 77);
            var dry = GrassTexture(new Color(0.62f, 0.58f, 0.3f), 78);
            td.detailPrototypes = new[]
            {
                new DetailPrototype
                {
                    prototypeTexture = green, renderMode = DetailRenderMode.GrassBillboard, usePrototypeMesh = false,
                    healthyColor = new Color(0.55f, 0.7f, 0.3f), dryColor = new Color(0.7f, 0.68f, 0.38f),
                    minWidth = 0.25f, maxWidth = 0.45f, minHeight = 0.18f, maxHeight = 0.38f, noiseSpread = 0.3f,
                },
                new DetailPrototype
                {
                    prototypeTexture = dry, renderMode = DetailRenderMode.GrassBillboard, usePrototypeMesh = false,
                    healthyColor = new Color(0.68f, 0.64f, 0.36f), dryColor = new Color(0.55f, 0.5f, 0.32f),
                    minWidth = 0.2f, maxWidth = 0.35f, minHeight = 0.15f, maxHeight = 0.3f, noiseSpread = 0.4f,
                },
            };
            td.SetDetailResolution(DetailRes, 32);
            var lush = new int[DetailRes, DetailRes];
            var sparse = new int[DetailRes, DetailRes];
            var map = shape.Map;
            for (int iz = 0; iz < DetailRes; iz++)
                for (int ix = 0; ix < DetailRes; ix++)
                {
                    float x = origin.x + (ix + 0.5f) / DetailRes * size.x, z = -(origin.z + (iz + 0.5f) / DetailRes * size.z);
                    int tx = Mathf.RoundToInt(x), tz = Mathf.RoundToInt(z);
                    if (!map.In(tx, tz)) continue;
                    float n = Noise.Fbm(x * 0.3f, z * 0.3f, 777, 3);
                    switch (map.T[tx, tz])
                    {
                        case Tile.Grass: lush[iz, ix] = n > 0.35f ? 6 : 2; break;
                        case Tile.Forest: lush[iz, ix] = n > 0.5f ? 3 : 1; break;
                        case Tile.Jungle: lush[iz, ix] = 7; break;
                        case Tile.Swamp: lush[iz, ix] = 4; sparse[iz, ix] = 2; break;
                        case Tile.Tundra: sparse[iz, ix] = n > 0.45f ? 3 : 0; break;
                        case Tile.Desert: sparse[iz, ix] = n > 0.7f ? 1 : 0; break;
                        case Tile.Sand: sparse[iz, ix] = n > 0.65f ? 1 : 0; break;
                    }
                    if (shape.HeightAt(x, z) < 0.04f) { lush[iz, ix] = 0; sparse[iz, ix] = 0; }
                }
            td.SetDetailLayer(0, 0, 0, lush);
            td.SetDetailLayer(0, 0, 1, sparse);
        }

        /// <summary>A clump of grass blades on a clear background, for the terrain's grass billboards.</summary>
        static Texture2D GrassTexture(Color baseCol, int seed)
        {
            const int S = 128;
            var px = new Color32[S * S];
            for (int b = 0; b < 26; b++)
            {
                float root = 10 + Noise.Hash(b, 0, seed) * (S - 20);
                float lean = (Noise.Hash(b, 1, seed) - 0.5f) * 0.6f;
                float tall = 0.55f + Noise.Hash(b, 2, seed) * 0.45f;
                float shade = 0.75f + Noise.Hash(b, 3, seed) * 0.4f;
                int top = (int)(S * tall);
                for (int y = 0; y < top; y++)
                {
                    float t = y / (float)top;
                    float half = Mathf.Lerp(2.6f, 0.4f, t);
                    float cx = root + lean * y + lean * y * t * 0.6f;
                    for (int x = Mathf.FloorToInt(cx - half); x <= Mathf.CeilToInt(cx + half); x++)
                    {
                        if (x < 0 || x >= S) continue;
                        var c = baseCol * shade * Mathf.Lerp(0.55f, 1.15f, t);
                        c.a = 1f;
                        px[y * S + x] = c;
                    }
                }
            }
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "Grass", wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }
    }
}
