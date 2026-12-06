// Ported from the raylib version (OgreFalls/TownGen.cs). Pure game logic: no engine code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OgreFalls
{
    /// <summary>Walled towns with a plaza, an inn, a shop and houses; plus the rooms inside each building.</summary>
    static class TownGen
    {
        const int W = 34, H = 28;

        static readonly string[] Hints =
        {
            "Ogres came pouring out of the caverns behind Ogre Falls, far to the east.",
            "No captain will sail east without the Captain's Seal. The Bandit Lord stole it!",
            "The bandits hole up in the Old Keep. Mind the traps in there.",
            "Rest at the inn before you set out. The innkeeper keeps a record of your deeds.",
            "Wolves hunt the plains at dusk. Goblins prefer the forests.",
            "Cracked walls in old ruins sometimes hide treasure rooms.",
            "Trolls heal their wounds if you let them catch their breath. Finish them fast.",
            "The Ogre King hurls boulders. Keep potions handy if you face him.",
            "My cousin went into Whisperhollow and came back covered in spider silk.",
            "Folk say Deepcrag is haunted by wraiths. I'll not go near it.",
            "A good blade from the shop is worth more than a pocket of gold.",
            "Ferries leave from the docks at the port towns. Bring coin.",
            "Bows are handy against ogre shamans. Shoot before they cast!",
            "Rivers can only be crossed at bridges. Follow the roads.",
        };

        static readonly string[] VillagerSprites = { "villager", "villager2", "villager3" };
        static readonly string[] FirstNames = { "Ada", "Bram", "Corin", "Della", "Edric", "Fen", "Greta", "Hollis", "Ivo", "Jessa", "Kell", "Lio" };

        public static GameMap Town(Place p, int seed)
        {
            var rng = new Random(seed);
            var m = new GameMap { Key = p.Key, Name = p.Name, Style = MapStyle.Outdoor, Edge = Tile.TownWall, Place = p };
            m.Init(W, H, Tile.Grass);
            for (int x = 0; x < W; x++) { m.T[x, 0] = Tile.TownWall; m.T[x, H - 1] = Tile.TownWall; }
            for (int z = 0; z < H; z++) { m.T[0, z] = Tile.TownWall; m.T[W - 1, z] = Tile.TownWall; }

            int gx = W / 2;
            m.T[gx, H - 1] = Tile.TownGate;
            m.StartX = gx; m.StartZ = H - 2; m.StartDir = 0;

            int pcx = W / 2, pcz = H / 2 - 1;
            for (int z = pcz; z < H - 1; z++) m.T[gx, z] = Tile.Cobble;
            for (int x = pcx - 2; x <= pcx + 2; x++)
                for (int z = pcz - 2; z <= pcz + 1; z++)
                    m.T[x, z] = Tile.Cobble;
            m.Props.Add(new Prop { Sprite = "well", X = pcx, Z = pcz - 1, Y = 0.35f, Size = 0.7f });
            m.Blocked.Add((pcz - 1) * W + pcx);

            var kinds = new List<BuildingKind>
            {
                BuildingKind.Inn, BuildingKind.Weapons, BuildingKind.Armor, BuildingKind.Magic,
                BuildingKind.General, BuildingKind.Temple, BuildingKind.House, BuildingKind.House, BuildingKind.House,
            };
            foreach (var kind in kinds)
            {
                for (int attempt = 0; attempt < 600; attempt++)
                {
                    int bw = rng.Next(4, 7), bh = rng.Next(4, 6);
                    int bx = rng.Next(2, W - bw - 2), bz = rng.Next(2, H - bh - 3);
                    if (!AreaIs(m, bx - 1, bz - 1, bw + 2, bh + 2, Tile.Grass)) continue;
                    int dx = bx + bw / 2, dz = bz + bh - 1;
                    for (int x = bx; x < bx + bw; x++)
                        for (int z = bz; z < bz + bh; z++)
                            m.T[x, z] = Tile.HouseWall;
                    m.T[dx, dz] = Tile.HouseDoor;
                    m.Buildings.Add(new Building { Index = m.Buildings.Count, Kind = kind, X = bx, Z = bz, W = bw, H = bh, DoorX = dx, DoorZ = dz });
                    Path(m, dx, dz + 1);
                    break;
                }
            }

            for (int i = 0; i < 18; i++)
            {
                var (tx, tz) = m.RandomTile(rng, (x, z) => m.T[x, z] == Tile.Grass && !m.Blocked.Contains(z * W + x) &&
                    Enumerable.Range(0, 4).All(k => m.Get(x + Dirs.DX[k], z + Dirs.DZ[k]) is Tile.Grass or Tile.TownWall or Tile.TownTree));
                if (tx < 0) break;
                m.T[tx, tz] = Tile.TownTree;
                m.Props.Add(new Prop { Sprite = rng.Next(2) == 0 ? "oak" : "pine", X = tx, Z = tz, Y = 0.75f, Size = 1.5f });
            }

            int villagers = 3;
            for (int i = 0; i < villagers; i++)
            {
                var (vx, vz) = m.RandomTile(rng, (x, z) => m.T[x, z] == Tile.Cobble && !m.Blocked.Contains(z * W + x) && !(x == gx && z >= H - 3));
                if (vx < 0) break;
                m.Npcs.Add(new Npc
                {
                    Role = NpcRole.Villager, Name = FirstNames[rng.Next(FirstNames.Length)], Sprite = VillagerSprites[rng.Next(3)],
                    X = vx, Z = vz, From = new(vx, vz), To = new(vx, vz), Wanders = true,
                    Lines = PickLines(rng, p), Town = p,
                });
            }
            return m;
        }

        static string[] PickLines(Random rng, Place town)
        {
            var lines = new List<string>
            {
                town.Continent == 2 && town.IsPort ? $"Welcome to {town.Name}. Captain Brannoc's ship ties up at the docks just outside town, and the boats to the other islands leave from the east shore."
                    : town.IsPort ? $"Welcome to {town.Name}. The ferry leaves from the docks just outside town." : $"Welcome to {town.Name}, traveller.",
                Hints[rng.Next(Hints.Length)],
                Hints[rng.Next(Hints.Length)],
            };
            // The Shattered Isles (WorldIsles.cs): each town knows its own island.
            if (town.Continent == 2)
                lines.Add(town.Island switch
                {
                    WorldGen.Rimeholm => "Jarl Hrimfang's ice wolves hunt right up to our walls. Mind the cold out there, too.",
                    WorldGen.Cinderreach => "The mines are all but shut since the Cinder Queen took the Obsidian Halls. Her lava hounds set the very ground on fire. Step out of the flames, quick!",
                    _ => "Strangers from over the reefs! You're the first in a hundred years. Keep off the far shore, though: that's where Old Gnasher hunts.",
                });
            return lines.Distinct().ToArray();
        }

        static bool AreaIs(GameMap m, int x0, int z0, int w, int h, Tile t)
        {
            for (int x = x0; x < x0 + w; x++)
                for (int z = z0; z < z0 + h; z++)
                    if (!m.In(x, z) || m.T[x, z] != t || m.Blocked.Contains(z * m.W + x)) return false;
            return true;
        }

        /// <summary>Lays cobbles from (sx, sz) to the nearest existing cobble along the shortest grass path.</summary>
        static void Path(GameMap m, int sx, int sz)
        {
            var from = new Dictionary<(int, int), (int, int)>();
            var q = new Queue<(int, int)>();
            q.Enqueue((sx, sz));
            from[(sx, sz)] = (-1, -1);
            while (q.Count > 0)
            {
                var (x, z) = q.Dequeue();
                if (m.T[x, z] == Tile.Cobble)
                {
                    var at = (x, z);
                    while (at != (-1, -1)) { m.T[at.Item1, at.Item2] = Tile.Cobble; at = from[at]; }
                    return;
                }
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + Dirs.DX[k], nz = z + Dirs.DZ[k];
                    if (!m.In(nx, nz) || from.ContainsKey((nx, nz)) || m.Blocked.Contains(nz * m.W + nx)) continue;
                    if (m.T[nx, nz] is not (Tile.Grass or Tile.Cobble)) continue;
                    from[(nx, nz)] = (x, z);
                    q.Enqueue((nx, nz));
                }
            }
        }

        // ------------------------------------------------------------------ interiors

        public static GameMap Interior(Building b, Place town, string key, int seed)
        {
            var rng = new Random(seed);
            int w = b.Kind == BuildingKind.Inn ? 11 : 9, h = b.Kind == BuildingKind.Inn ? 8 : 7;
            string name = b.Kind switch
            {
                BuildingKind.Inn => $"The {InnNames[Hashing.Fnv(town.Name) % InnNames.Length]}",
                BuildingKind.House => "A cottage",
                _ => $"{town.Name} {Shops.Title(b.Kind)}",
            };
            var m = new GameMap { Key = key, Name = name, Style = MapStyle.Interior, Edge = Tile.Plaster, Place = town };
            m.Init(w, h, Tile.WoodFloor);
            for (int x = 0; x < w; x++) { m.T[x, 0] = Tile.Plaster; m.T[x, h - 1] = Tile.Plaster; }
            for (int z = 0; z < h; z++) { m.T[0, z] = Tile.Plaster; m.T[w - 1, z] = Tile.Plaster; }
            m.T[w / 2, h - 1] = Tile.ExitDoor;
            m.StartX = w / 2; m.StartZ = h - 2; m.StartDir = 0;

            void Furniture(string sprite, int x, int z, float y, float size)
            {
                m.Props.Add(new Prop { Sprite = sprite, X = x, Z = z, Y = y, Size = size });
                m.Blocked.Add(z * w + x);
            }

            switch (b.Kind)
            {
                case BuildingKind.Inn:
                    m.Npcs.Add(new Npc { Role = NpcRole.Innkeeper, Name = "Innkeeper", Sprite = "innkeeper", X = w / 2, Z = 1, From = new(w / 2, 1), To = new(w / 2, 1) });
                    Furniture("bed", 1, 1, 0.25f, 0.6f); Furniture("bed", 1, 3, 0.25f, 0.6f);
                    Furniture("bed", w - 2, 1, 0.25f, 0.6f); Furniture("bed", w - 2, 3, 0.25f, 0.6f);
                    Furniture("table", 3, 4, 0.25f, 0.55f); Furniture("table", w - 4, 4, 0.25f, 0.55f);
                    Furniture("barrel", 1, h - 2, 0.25f, 0.5f);
                    // Adventurers for hire sit by the tables.
                    var recruits = Party.RecruitsFor(town);
                    (int x, int z)[] seats = { (3, 3), (w - 4, 3) };
                    for (int i = 0; i < recruits.Count; i++)
                    {
                        var (who, price) = recruits[i];
                        var (sx, sz) = seats[i];
                        m.Npcs.Add(new Npc
                        {
                            Role = NpcRole.Recruit, Name = who.Title, Sprite = who.Sprite, Hire = who, HirePrice = price,
                            X = sx, Z = sz, From = new(sx, sz), To = new(sx, sz),
                        });
                    }
                    break;
                case BuildingKind.Weapons or BuildingKind.Armor or BuildingKind.Magic or BuildingKind.General or BuildingKind.Temple:
                    bool temple = b.Kind == BuildingKind.Temple;
                    m.Npcs.Add(new Npc
                    {
                        Role = temple ? NpcRole.Priest : NpcRole.Shopkeeper, Name = temple ? "Priest" : Shops.Title(b.Kind),
                        Sprite = Shops.Keeper(b.Kind), Shop = b.Kind, Town = town,
                        X = w / 2, Z = 1, From = new(w / 2, 1), To = new(w / 2, 1),
                    });
                    string deco = b.Kind switch
                    {
                        BuildingKind.Weapons => "weaponrack",
                        BuildingKind.Armor => "armorstand",
                        BuildingKind.Magic => "bookshelf",
                        BuildingKind.Temple => "candles",
                        _ => "barrel",
                    };
                    Furniture(deco, 1, 1, 0.3f, 0.65f); Furniture(deco, w - 2, 1, 0.3f, 0.65f);
                    Furniture("barrel", 1, h - 2, 0.25f, 0.5f); Furniture(temple ? "candles" : "table", w - 2, h - 2, 0.25f, 0.55f);
                    break;
                default:
                    Furniture("bed", 1, 1, 0.25f, 0.6f);
                    Furniture("table", w - 3, 2, 0.25f, 0.55f);
                    if (rng.Next(2) == 0) Furniture("barrel", w - 2, h - 2, 0.25f, 0.5f);
                    int vx = rng.Next(2, w - 2), vz = rng.Next(2, h - 3);
                    if (m.Blocked.Contains(vz * w + vx)) vx = w / 2;
                    m.Npcs.Add(new Npc
                    {
                        Role = NpcRole.Villager, Name = FirstNames[rng.Next(FirstNames.Length)], Sprite = VillagerSprites[rng.Next(3)],
                        X = vx, Z = vz, From = new(vx, vz), To = new(vx, vz), Lines = PickLines(rng, town), Town = town,
                    });
                    break;
            }
            return m;
        }

        static readonly string[] InnNames = { "Sleeping Ogre", "Rusty Lantern", "Drowned Rat", "Copper Kettle", "Weary Boot" };
    }
}
