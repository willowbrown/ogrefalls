using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>
    /// The shape of a building's inside, a cave or a dungeon: a flat floor at 0, walls that fill their whole square up
    /// to the roof, and a roof over everything. Cave walls are lumpy, so their squares count a little bigger for the
    /// camera.
    /// </summary>
    sealed class RoomShape : MapShape
    {
        /// <summary>How high the roof is drawn.</summary>
        public readonly float Height;
        readonly float ceiling, pad;

        public RoomShape(GameMap m)
        {
            Map = m;
            switch (m.Style)
            {
                case MapStyle.Interior: Height = 1.3f; ceiling = 1.3f; pad = 0.04f; break;
                case MapStyle.Dungeon: Height = 1.5f; ceiling = 1.5f; pad = 0.06f; break;
                default: Height = 1.7f; ceiling = 1.45f; pad = 0.24f; break;   // the rock sags and bulges by up to 0.22
            }
        }

        public static bool Open(Tile t) => !Tiles.IsBlock(t);

        public override float WalkHeight(float x, float z) => 0f;

        public override float SolidTop(float x, float z)
        {
            int x0 = Mathf.RoundToInt(x - pad), x1 = Mathf.RoundToInt(x + pad);
            int z0 = Mathf.RoundToInt(z - pad), z1 = Mathf.RoundToInt(z + pad);
            for (int i = x0; i <= x1; i++)
                for (int k = z0; k <= z1; k++)
                    if (!Open(Map.Get(i, k))) return Height + 2f;
            return float.MinValue;
        }

        public override float Ceiling(float x, float z)
        {
            var t = Map.Get(Mathf.RoundToInt(x), Mathf.RoundToInt(z));
            return t == Tile.StairsUp ? ceiling + 1.5f : ceiling;
        }
    }
}
