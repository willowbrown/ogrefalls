using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>Runs the streaks of the Ogre Falls water down its sheet.</summary>
    sealed class FallsFlow : MonoBehaviour
    {
        public Material Mat;
        void Update() { if (Mat != null) Mat.SetTextureOffset("_BaseMap", new Vector2(0f, Time.time * 1.6f)); }
    }
}
