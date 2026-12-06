using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Solid 3D furniture and fittings inside buildings: beds, tables, barrels, weapon racks, armour
/// stands, bookshelves and altars, plus ceiling beams, wall rails, lanterns, rugs, counters,
/// shop shelves and a fireplace that lights the room.
/// </summary>
partial class Game
{
    readonly Dictionary<string, Mesh> furniture = new();
    readonly Dictionary<GameMap, (Mesh mesh, Vector3? fire)> roomDecor = new(ReferenceEqualityComparer.Instance);

    static readonly string[] FurnitureKinds = { "bed", "table", "barrel", "weaponrack", "armorstand", "bookshelf", "candles" };

    void LoadInterior3D()
    {
        furniture["bed"] = SmoothBed();
        furniture["table"] = SmoothTable();
        furniture["weaponrack"] = SmoothWeaponRack();
        furniture["armorstand"] = SmoothArmorStand();
        furniture["bookshelf"] = SmoothBookshelf();
        furniture["candles"] = SmoothAltar();
        furniture["barrel"] = SmoothBarrel();
    }

    void UnloadInterior3D()
    {
        foreach (var m in furniture.Values) Raylib.UnloadMesh(m);
        foreach (var d in roomDecor.Values) Raylib.UnloadMesh(d.mesh);
        furniture.Clear(); roomDecor.Clear();
    }

    static readonly Color Wood = C(130, 88, 50), WoodDark = C(82, 52, 30), Steel = C(185, 190, 200), Brass = C(205, 165, 65), Flame = C(255, 215, 110);

    /// <summary>The fixed fittings of one room, in world coordinates, as one smooth mesh, and where its fire is.</summary>
    (Mesh mesh, Vector3? fire) RoomDecor(GameMap m)
    {
        var sb = new SmoothBuilder();
        int seed = Hashing.Fnv(m.Key);
        Vector3? fire = null;
        var kind = m.Key.Contains("/b") && m.Place != null ? BuildingKindOf(m) : BuildingKind.House;
        SmoothRoomFrame(sb, m, seed);
        SmoothFittings(sb, m, kind, m.W, 0.5f, seed, ref fire);
        return (sb.Upload(), fire);
    }

    BuildingKind BuildingKindOf(GameMap m)
    {
        var parts = m.Key.Split('/');
        if (parts.Length < 2 || !parts[1].StartsWith("b")) return BuildingKind.House;
        var town = GetMap(parts[0]);
        int i = int.Parse(parts[1][1..]);
        return i < town.Buildings.Count ? town.Buildings[i].Kind : BuildingKind.House;
    }

    float FurnitureFacing(GameMap m, float x, float z, string kind)
    {
        // Beds put their headboard to the nearest side wall; everything else backs onto the back wall if it can.
        if (kind == "bed") return x < m.W / 2f ? MathF.PI / 2 : -MathF.PI / 2;
        if (z <= 1) return 0f;
        if (x <= 1) return MathF.PI / 2;
        if (x >= m.W - 2) return -MathF.PI / 2;
        return MathF.PI;
    }

    unsafe void DrawInterior3D()
    {
        if (map.Style != MapStyle.Interior) return;
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableBackfaceCulling();
        if (!roomDecor.TryGetValue(map, out var decor))
        {
            roomDecor[map] = decor = RoomDecor(map);
        }
        DrawLit(decor.mesh, Matrix4x4.Identity, Shade(new Vector3(map.W / 2f, 0.5f, map.H / 2f), 1f));
        foreach (var p in map.Props)
        {
            if (!furniture.TryGetValue(p.Sprite, out var mesh)) continue;
            DrawSmoothProp(mesh, new Vector3(p.X, 0, p.Z), FurnitureFacing(map, p.X, p.Z, p.Sprite), new Vector3(p.X, 0.4f, p.Z));
        }
        Rlgl.EnableBackfaceCulling();
    }

    /// <summary>The fireplace lights the room it is in, flickering.</summary>
    void AddRoomLights()
    {
        if (map.Style == MapStyle.Interior && roomDecor.TryGetValue(map, out var d) && d.fire is Vector3 f)
            lights.Add(new Light(f, 3.5f, 0.45f * flicker));
    }
}
