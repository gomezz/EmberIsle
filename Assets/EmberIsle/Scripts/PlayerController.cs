using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EmberIsle
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        public float walkSpeed = 5.5f;
        public float runSpeed = 8.5f;
        public float acceleration = 32f;
        public float jumpHeight = 1.7f;
        public float gravity = -24f;
        public float drownHeight = -0.7f;

        public Vector3 Velocity { get; private set; }
        public bool Grounded { get; private set; }
        public event System.Action Landed, Jumped, Splashed, Returned;

        /// True while sitting in the boat, which then does the moving.
        public bool Riding { get; private set; }
        /// How far under we are after falling in: 0 dry, 1 fully under (screen covered, about to be back on land).
        public float Submerged { get; private set; }
        /// How much of the view the water covers.
        public float Veil { get => Mathf.Max(veil, Submerged); private set => veil = value; }
        public bool Hurrying => run.IsPressed();
        public Vector3 Facing => Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;

        CharacterController body;
        InputAction move, jump, run;
        Transform view;
        Vector3 planar, safePoint, olderSafePoint;
        float veil, vertical, lastGrounded = -1f, lastJumpPress = -1f, nextSafe;

        void Awake()
        {
            body = GetComponent<CharacterController>();
            view = Camera.main.transform;
            safePoint = olderSafePoint = transform.position;

            move = new InputAction("Move", InputActionType.Value);
            move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            move.AddBinding("<Gamepad>/leftStick").WithProcessor("stickDeadzone");
            jump = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
            jump.AddBinding("<Gamepad>/buttonSouth");
            run = new InputAction("Run", InputActionType.Button, "<Keyboard>/leftShift");
            run.AddBinding("<Gamepad>/rightTrigger");
        }

        void OnEnable() { move.Enable(); jump.Enable(); run.Enable(); }
        void OnDisable() { move.Disable(); jump.Disable(); run.Disable(); }
        void OnDestroy() { move.Dispose(); jump.Dispose(); run.Dispose(); }

        void Update()
        {
            if (Time.deltaTime <= 0f) return;
            var playing = GameLoop.Instance.State == RunState.Running;
            if (Riding || Submerged > 0f) { Velocity = Vector3.zero; return; }
            var target = playing ? Steer() * (run.IsPressed() ? runSpeed : walkSpeed) : Vector3.zero;
            planar = Vector3.MoveTowards(planar, target, acceleration * (Grounded ? 1f : 0.5f) * Time.deltaTime);

            if (playing && jump.WasPressedThisFrame()) lastJumpPress = Time.time;
            if (Time.time - lastJumpPress < 0.12f && lastJumpPress > 0f && Time.time - lastGrounded < 0.12f && lastGrounded > 0f)
            {
                vertical = Mathf.Sqrt(-2f * gravity * jumpHeight);
                lastJumpPress = lastGrounded = -1f;
                Jumped?.Invoke();
            }
            else if (Grounded && vertical < 0f) vertical = -4f; // stay glued to slopes

            vertical += gravity * Time.deltaTime;
            var falling = vertical;
            Velocity = planar + Vector3.up * vertical;
            var hit = body.Move(Velocity * Time.deltaTime);
            if ((hit & CollisionFlags.Above) != 0 && vertical > 0f) vertical = 0f;

            var was = Grounded;
            Grounded = body.isGrounded;
            if (Grounded)
            {
                if (vertical < 0f) lastGrounded = Time.time;
                if (!was && falling < -6f) Landed?.Invoke();
                if (Time.time > nextSafe && transform.position.y > 0.3f && OnFirmGround())
                {
                    nextSafe = Time.time + 0.6f;
                    olderSafePoint = safePoint;
                    safePoint = transform.position;
                }
            }

            if (planar.sqrMagnitude > 0.2f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(planar), 1f - Mathf.Exp(-12f * Time.deltaTime));

            // Wading in is allowed up to the waist; jumping or dropping in is not.
            if (transform.position.y < (Grounded ? drownHeight : -0.25f)) StartCoroutine(WashAshore());
        }

        /// Where the keys or stick point, relative to the camera.
        public Vector3 Steer()
        {
            var input = Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1f);
            var forward = Facing;
            return forward * input.y + Vector3.Cross(Vector3.up, forward) * input.x;
        }

        // The boat does not count: it may have gone by the time we need somewhere to return to.
        bool OnFirmGround() => Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, 0.9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        // Sink slowly while the view closes over, then open it again on dry land.
        IEnumerator WashAshore()
        {
            Submerged = 0.001f;
            Splashed?.Invoke();
            var drift = Vector3.ClampMagnitude(planar, 3f);
            for (var t = 0f; t < 1f; t += Time.deltaTime / 0.75f)
            {
                Submerged = Mathf.Max(0.001f, Mathf.SmoothStep(0f, 1f, t));
                body.Move((drift * (1f - t) + Vector3.down * 0.7f) * Time.deltaTime);
                yield return null;
            }
            Submerged = 1f;
            Teleport(olderSafePoint + Vector3.up * 0.1f);
            Returned?.Invoke();
            yield return new WaitForSeconds(0.3f);
            for (var t = 0f; t < 1f; t += Time.deltaTime / 0.9f)
            {
                Submerged = Mathf.Max(0.001f, 1f - Mathf.SmoothStep(0f, 1f, t));
                if (t > 0.35f) break; // hand back control early; the last of the veil fades below
                yield return null;
            }
            var left = Submerged;
            Submerged = 0f;
            for (var t = 0f; t < 1f; t += Time.deltaTime / 0.6f)
            {
                Veil = left * (1f - t);
                yield return null;
            }
            Veil = 0f;
        }

        public void Ride(bool riding)
        {
            Riding = riding;
            body.enabled = !riding;
            Velocity = planar = Vector3.zero;
            vertical = 0f;
            Grounded = true;
        }

        /// Arrive somewhere new, which also becomes the place to return to after a fall.
        public void LandAt(Vector3 position, Vector3 facing)
        {
            Teleport(position);
            safePoint = olderSafePoint = position;
            nextSafe = Time.time + 0.6f;
            facing.y = 0f;
            if (facing.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(facing);
        }

        public void Teleport(Vector3 position)
        {
            body.enabled = false;
            transform.position = position;
            body.enabled = true;
            planar = Vector3.zero;
            vertical = 0f;
        }
    }
}
