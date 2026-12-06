using System.Collections.Generic;
using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>
    /// One chunk of trees and bushes that can leave some tiles out. As in the raylib game (Trees.cs), the trees on your
    /// tile and between you and the camera aren't drawn, so the camera never ends up inside a crown. Leaving a tile out
    /// only rebuilds this chunk's triangle lists from the full ones kept here.
    /// </summary>
    sealed class FoliageChunk : MonoBehaviour
    {
        Mesh mesh;
        int[][] all;                                         // every triangle, per submesh
        List<(int key, int sub, int start, int count)> groups;
        readonly HashSet<int> keys = new HashSet<int>();     // the tiles this chunk has groups for
        readonly HashSet<int> hidden = new HashSet<int>();
        readonly List<int> scratch = new List<int>();

        public void Init(Mesh m, int[][] indices, List<(int, int, int, int)> tileGroups)
        {
            mesh = m;
            all = indices;
            groups = tileGroups;
            foreach (var g in groups) keys.Add(g.key);
        }

        /// <summary>Leaves out the tiles in want (those of them in this chunk) and puts back any others.</summary>
        public void Hide(HashSet<int> want)
        {
            bool same = true;
            foreach (var k in hidden) if (!want.Contains(k)) { same = false; break; }
            if (same) foreach (var k in want) if (keys.Contains(k) && !hidden.Contains(k)) { same = false; break; }
            if (same) return;

            hidden.Clear();
            foreach (var k in want) if (keys.Contains(k)) hidden.Add(k);
            for (int sub = 0; sub < all.Length; sub++)
            {
                scratch.Clear();
                int at = 0;
                foreach (var g in groups)   // in the order they were made, so starts rise
                {
                    if (g.sub != sub || !hidden.Contains(g.key)) continue;
                    for (int i = at; i < g.start; i++) scratch.Add(all[sub][i]);
                    at = g.start + g.count;
                }
                for (int i = at; i < all[sub].Length; i++) scratch.Add(all[sub][i]);
                mesh.SetTriangles(scratch, sub, false);
            }
        }
    }
}
