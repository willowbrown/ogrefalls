using UnityEngine;
using UnityEngine.InputSystem;

namespace OgreFalls.World
{
    /// <summary>
    /// A free camera for looking around the world (F1 switches between it and the player).
    /// WASD move, Space / Ctrl up and down, Shift faster, hold the right mouse button to look.
    /// G walks on the ground at eye height, Tab jumps to the next town / cave / dungeon, Home goes back to the start,
    /// N builds a new world, F12 saves a screenshot. A gamepad works too (sticks, triggers up/down, A to walk).
    /// </summary>
    public sealed class FlyCamera : MonoBehaviour
    {
        public WorldBuilder world;
        public float speed = 6f;
        public float lookSpeed = 0.12f;
        public float eyeHeight = 0.85f;

        float yaw, pitch;
        bool walking;
        int placeIndex = -1;

        void Start()
        {
            if (world == null) world = FindAnyObjectByType<WorldBuilder>();
            if (FindAnyObjectByType<Player>() == null) GoToStart();
        }

        /// <summary>Switched on from the player (F1): carry on from where the player's camera is.</summary>
        void OnEnable()
        {
            var e = transform.eulerAngles;
            yaw = e.y;
            pitch = Mathf.DeltaAngle(0f, e.x);
            walking = false;
        }

        public void GoToStart()
        {
            if (world == null || world.Map == null) return;
            yaw = world.StartYaw;
            pitch = 8f;
            transform.position = world.StartPosition + Vector3.up * 2.2f - Quaternion.Euler(0, yaw, 0) * Vector3.forward * 3f;
            Apply();
        }

        void Update()
        {
            if (world == null || world.Map == null) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var pad = Gamepad.current;
            float dt = Time.unscaledDeltaTime;

            // Look.
            if (mouse != null && mouse.rightButton.isPressed)
            {
                var d = mouse.delta.ReadValue();
                yaw += d.x * lookSpeed;
                pitch -= d.y * lookSpeed;
            }
            if (pad != null)
            {
                var r = pad.rightStick.ReadValue();
                yaw += r.x * 120f * dt;
                pitch -= r.y * 90f * dt;
            }
            pitch = Mathf.Clamp(pitch, -89f, 89f);

            // Move.
            var move = Vector3.zero;
            if (kb != null)
            {
                if (kb.wKey.isPressed) move.z += 1;
                if (kb.sKey.isPressed) move.z -= 1;
                if (kb.dKey.isPressed) move.x += 1;
                if (kb.aKey.isPressed) move.x -= 1;
                if (kb.spaceKey.isPressed) move.y += 1;
                if (kb.leftCtrlKey.isPressed || kb.cKey.isPressed) move.y -= 1;
            }
            if (pad != null)
            {
                var l = pad.leftStick.ReadValue();
                move.x += l.x; move.z += l.y;
                move.y += pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
            }
            float fast = (kb != null && kb.leftShiftKey.isPressed) || (pad != null && pad.leftStickButton.isPressed) ? 4f : 1f;
            var flat = Quaternion.Euler(0, yaw, 0);
            var look = Quaternion.Euler(pitch, yaw, 0);
            var delta = walking
                ? flat * new Vector3(move.x, 0, move.z) * 2.2f * fast * dt
                : (look * new Vector3(move.x, 0, move.z) + Vector3.up * move.y) * speed * fast * dt;
            var p = transform.position + delta;

            float ground = world.CurrentShape.WalkHeight(p.x, -p.z);   // game z is Unity -z (GameSpace)
            if (walking) p.y = Mathf.Max(ground, 0f) + eyeHeight;
            else p.y = Mathf.Max(p.y, Mathf.Max(ground, 0.1f) + 0.25f);
            transform.position = p;

            // Keys.
            if ((kb != null && kb.gKey.wasPressedThisFrame) || (pad != null && pad.buttonSouth.wasPressedThisFrame)) walking = !walking;
            if (kb != null && kb.homeKey.wasPressedThisFrame) GoToStart();
            if (kb != null && kb.tabKey.wasPressedThisFrame) NextPlace();
            if (kb != null && kb.nKey.wasPressedThisFrame) { world.useSaveSeed = false; world.Build(world.BuiltSeed + 1); GoToStart(); }
            if (kb != null && kb.f12Key.wasPressedThisFrame)
            {
                string file = $"OgreFalls-{world.BuiltSeed}-{System.DateTime.Now:yyyyMMdd-HHmmss}.png";
                ScreenCapture.CaptureScreenshot(file);
                Debug.Log("Saved " + file);
            }
            Apply();
        }

        void NextPlace()
        {
            var places = world.Map.Places;
            if (places.Count == 0) return;
            placeIndex = (placeIndex + 1) % places.Count;
            var pl = places[placeIndex];
            var target = GameSpace.ToUnity(pl.X, world.Shape.HeightAt(pl.X, pl.Z), pl.Z);
            yaw = 20f;
            pitch = 22f;
            transform.position = target + Vector3.up * 1.4f - Quaternion.Euler(0, yaw, 0) * Vector3.forward * 2.6f;
            walking = false;
            Debug.Log($"{pl.Name} ({pl.Kind})");
        }

        void Apply() => transform.rotation = Quaternion.Euler(pitch, yaw, 0);
    }
}
