using UnityEngine;
using UnityEngine.InputSystem;

namespace EmberIsle
{
    /// Follows and orbits the player during a run; slowly circles the beacon on the title and end screens.
    public class OrbitCamera : MonoBehaviour
    {
        public Transform target, beacon;
        public float distance = 6.5f, height = 1.7f, mouseSpeed = 0.11f, stickSpeed = 150f, showcaseSpeed = 5f;

        /// Trees use this layer: they fade instead of pushing the camera in. (Unity's built-in TransparentFX layer.)
        public const int SeeThroughLayer = 1;

        static readonly int PlayerFocus = Shader.PropertyToID("_PlayerFocus"); // foliage fades around this
        float yaw, pitch = 14f, showYaw = 200f, currentDistance;
        Vector3 focus;
        Boat boat;
        int skipLookFrames;

        void Start()
        {
            focus = target.position + Vector3.up * height;
            yaw = target.eulerAngles.y;
            currentDistance = distance;
            boat = FindAnyObjectByType<Boat>();
            target.GetComponent<PlayerController>().Returned += () => // jump there while the view is covered
            {
                focus = target.position + Vector3.up * height;
                currentDistance = distance;
            };
            GameLoop.Instance.StateChanged += OnState;
            OnState(GameLoop.Instance.State);
        }

        void OnState(RunState s)
        {
            var playing = s == RunState.Running;
            Cursor.lockState = playing ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !playing;
            skipLookFrames = 2; // ignore the jump in mouse position when the cursor locks
        }

        void LateUpdate()
        {
            var state = GameLoop.Instance.State;
            if (state == RunState.Paused) return;
            Shader.SetGlobalVector(PlayerFocus, Vector4.zero);
            if (state != RunState.Running) { Showcase(); return; }

            if (skipLookFrames > 0) skipLookFrames--;
            else
            {
                var look = (Mouse.current?.delta.ReadValue() ?? Vector2.zero) * mouseSpeed;
                look += (Gamepad.current?.rightStick.ReadValue() ?? Vector2.zero) * (stickSpeed * Time.deltaTime);
                yaw += look.x;
                pitch = Mathf.Clamp(pitch - look.y, -20f, 65f);
            }

            focus = Vector3.Lerp(focus, target.position + Vector3.up * height, 1f - Mathf.Exp(-14f * Time.deltaTime));
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            var back = rotation * Vector3.back;
            var reach = boat && boat.Aboard ? distance + 2.5f : distance; // stand back to show the whole boat
            var wanted = reach;
            if (Physics.SphereCast(focus, 0.3f, back, out var hit, reach, Physics.DefaultRaycastLayers & ~(1 << SeeThroughLayer), QueryTriggerInteraction.Ignore))
                wanted = Mathf.Max(1.2f, hit.distance);
            currentDistance = wanted < currentDistance ? wanted : Mathf.Lerp(currentDistance, wanted, 1f - Mathf.Exp(-5f * Time.deltaTime));

            var position = focus + back * currentDistance;
            position.y = Mathf.Max(position.y, 0.5f);
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(focus - position));
            var seen = target.position + Vector3.up;
            Shader.SetGlobalVector(PlayerFocus, new Vector4(seen.x, seen.y, seen.z, 1f));
        }

        void OnDestroy() => Shader.SetGlobalVector(PlayerFocus, Vector4.zero);

        void Showcase()
        {
            showYaw += showcaseSpeed * Time.unscaledDeltaTime;
            var offset = Quaternion.Euler(0f, showYaw, 0f) * new Vector3(0f, 9f, -30f);
            var look = beacon.position + Vector3.up * 3.5f;
            transform.position = beacon.position + offset;
            transform.rotation = Quaternion.LookRotation(look - transform.position);
        }
    }
}
