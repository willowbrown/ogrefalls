using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>A door leaf on its hinge: swings open when its square becomes an open door.</summary>
    public sealed class DoorSwing : MonoBehaviour
    {
        public float closedYaw, openYaw;
        public bool open;

        public void Set(bool isOpen, bool instant)
        {
            open = isOpen;
            if (instant) transform.localRotation = Quaternion.Euler(0f, open ? openYaw : closedYaw, 0f);
        }

        void Update()
        {
            var target = Quaternion.Euler(0f, open ? openYaw : closedYaw, 0f);
            transform.localRotation = Quaternion.RotateTowards(transform.localRotation, target, 160f * Time.deltaTime);
        }
    }
}
