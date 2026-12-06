using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>
    /// Converts between the game's coordinates and Unity's. The raylib game is right-handed: tile (x, z) sits at (x, z),
    /// north is -z, east is +x, and a yaw of 0 faces north, 90 east. Unity is left-handed, so drawn as-is the world
    /// would come out mirror-image. Here game z is Unity -z: north is Unity forward (+z), and a game yaw is the same
    /// Unity yaw (Quaternion.Euler(0, yaw, 0)). Game logic keeps the raylib numbers; only drawing converts.
    /// </summary>
    public static class GameSpace
    {
        public static Vector3 ToUnity(float x, float y, float z) => new Vector3(x, y, -z);
        public static Vector3 ToUnity(Vector2 p, float y) => new Vector3(p.x, y, -p.y);
        public static Vector2 ToGame(Vector3 u) => new Vector2(u.x, -u.z);

        /// <summary>The level direction a yaw faces, in game coordinates (as LookDir in the raylib game).</summary>
        public static Vector2 YawDir(float yawDeg)
        {
            float y = yawDeg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(y), -Mathf.Cos(y));
        }

        /// <summary>The yaw that faces along a game-space direction.</summary>
        public static float YawOf(Vector2 dir) => Mathf.Atan2(dir.x, -dir.y) * Mathf.Rad2Deg;
    }
}
