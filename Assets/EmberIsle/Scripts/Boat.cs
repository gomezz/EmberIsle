using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EmberIsle
{
    /// The rowing boat: climb in, row where the camera looks, step out wherever there is somewhere to stand.
    public class Boat : MonoBehaviour
    {
        public PlayerController player;
        public Transform leftOar, rightOar;
        public float rowSpeed = 8.5f, hardRowSpeed = 11.5f, acceleration = 5f, turnRate = 100f;
        [Tooltip("How close the traveller must be to climb in.")]
        public float boardRange = 5.5f;
        [Tooltip("The current turns the boat back beyond this distance from the middle of the map.")]
        public float seaLimit = 185f;

        /// Where the traveller sits, and where the lantern hangs, in the boat's own space.
        public static readonly Vector3 Seat = new(0f, 0.16f, -0.75f), LanternHook = new(0f, 1.42f, 2.02f);
        /// Distance along the oar from its rest to the middle of the blade, and to the grip.
        public const float BladeReach = 2f, HandleReach = 0.6f;
        const float HullHalf = 2.1f, HullRadius = 0.72f;
        const int Solids = ~(1 << 2); // everything but the boat and the traveller

        public bool Aboard { get; private set; }
        /// What the action key would do right now, or empty.
        public string Hint { get; private set; } = "";
        /// Position in the rowing stroke; whole numbers are the moment the oars bite.
        public float Stroke { get; private set; }
        /// 0 when resting, 1 when pulling hard.
        public float Effort { get; private set; }
        public event Action OarsDipped, Boarded, SteppedOut;

        static readonly int BoatPlace = Shader.PropertyToID("_BoatPlace"), BoatWake = Shader.PropertyToID("_BoatWake"), OarRipples = Shader.PropertyToID("_OarRipples");
        readonly Vector4[] ripples = new Vector4[8]; // x, z, age in seconds, strength
        readonly int[] trailing = { -1, -1 };
        int nextRipple;
        readonly Collider[] touching = new Collider[16];
        InputAction use;
        Collider[] lands;
        CapsuleCollider probe;
        Vector3 place, landing;
        float yaw, turning, speed, nextLook;
        bool canLand;

        void Awake()
        {
            place = transform.position;
            place.y = 0f;
            yaw = transform.eulerAngles.y;
            use = new InputAction("Use", InputActionType.Button, "<Keyboard>/e");
            use.AddBinding("<Gamepad>/buttonWest");

            // A simple hull shape, used only to ask "what am I touching?".
            probe = new GameObject("Hull Probe") { layer = 2 }.AddComponent<CapsuleCollider>();
            probe.transform.SetParent(transform, false);
            probe.isTrigger = true;
            probe.direction = 2;
            probe.radius = HullRadius;
            probe.height = HullHalf * 2f;
            probe.center = Vector3.up * 0.35f;
        }

        void Start() => lands = FindObjectsByType<GrassField>().Select(g => (Collider)g.land).ToArray();
        void OnEnable() => use.Enable();
        void OnDisable()
        {
            use.Disable();
            Shader.SetGlobalFloat(BoatWake, 0f);
            Shader.SetGlobalVectorArray(OarRipples, new Vector4[ripples.Length]);
        }
        void OnDestroy() => use.Dispose();

        void Update()
        {
            var dt = Time.deltaTime;
            if (dt <= 0f) return;
            var playing = GameLoop.Instance.State == RunState.Running;
            Row(Aboard && playing ? player.Steer() : Vector3.zero, dt);
            Settle();
            AnimateOars(dt);
            if (Aboard) player.transform.SetPositionAndRotation(transform.TransformPoint(Seat), transform.rotation);

            LookAround();
            Hint = !playing ? "" : Aboard ? canLand ? "Step out" : "" : CanBoard() ? "Row the boat" : "";
            if (Hint == "" || !use.WasPressedThisFrame()) return;
            if (Aboard) StepOut();
            else Board();
        }

        // ---- moving ----

        void Row(Vector3 steer, float dt)
        {
            var wish = Vector3.ClampMagnitude(steer, 1f);
            var heading = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            var pull = 0f;
            var turn = 0f;
            if (wish.sqrMagnitude > 0.02f)
            {
                turn = Mathf.Clamp(Vector3.SignedAngle(heading, wish, Vector3.up) * 2.5f, -turnRate, turnRate);
                pull = Mathf.Clamp01(Vector3.Dot(heading, wish));
            }
            Effort = Mathf.MoveTowards(Effort, Mathf.Max(pull, Mathf.Abs(turn) / turnRate * 0.6f), 3f * dt);
            turning = Mathf.Lerp(turning, turn, 1f - Mathf.Exp(-4f * dt));
            var target = pull * (player.Hurrying ? hardRowSpeed : rowSpeed);
            speed = Mathf.MoveTowards(speed, target, (target > speed ? acceleration : 3f) * dt);
            if (speed < 0.01f && Mathf.Abs(turning) < 0.1f) return;

            var before = (place, yaw);
            yaw += turning * dt;
            place += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (speed * dt);
            if (new Vector2(place.x, place.z).magnitude > seaLimit)
            {
                var edge = Vector2.ClampMagnitude(new Vector2(place.x, place.z), seaLimit);
                place = new Vector3(edge.x, 0f, edge.y);
            }
            for (var i = 0; i < 4; i++)
            {
                if (!Shove(out var push))
                {
                    // Held back by a beach or a pier: lose the speed we are not actually making.
                    var made = Vector3.Distance(place, before.place) / dt;
                    if (i > 0) speed = Mathf.Lerp(speed, Mathf.Min(speed, made), 1f - Mathf.Exp(-8f * dt));
                    return;
                }
                place += push;
            }
            if (!Shove(out _)) return;
            (place, yaw) = before; // wedged: stay where we last fitted
            speed = turning = 0f;
        }

        /// True if the hull is touching something, with the sideways push that would free it.
        bool Shove(out Vector3 push)
        {
            push = Vector3.zero;
            var turned = Quaternion.Euler(0f, yaw, 0f);
            foreach (var point in new[] { new Vector3(0, 0, HullHalf), new Vector3(0, 0, -HullHalf), new Vector3(0.6f, 0, 0.8f), new Vector3(-0.6f, 0, 0.8f), new Vector3(0.6f, 0, -0.8f), new Vector3(-0.6f, 0, -0.8f) })
            {
                if (!Bed(place + turned * point, out var bed)) continue;
                var above = bed.point.y + 0.15f; // the keel sits just under the surface
                if (above <= 0f) continue;
                var down = new Vector3(bed.normal.x, 0f, bed.normal.z);
                if (down.sqrMagnitude < 0.0001f) down = -(turned * point);
                var slope = Mathf.Max(0.12f, down.magnitude / Mathf.Max(0.1f, bed.normal.y));
                push += down.normalized * Mathf.Min(above / slope + 0.005f, 0.4f);
            }

            var middle = place + Vector3.up * 0.35f;
            var along = turned * Vector3.forward * (HullHalf - HullRadius);
            var count = Physics.OverlapCapsuleNonAlloc(middle - along, middle + along, HullRadius, touching, Solids, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var other = touching[i];
                if (lands.Contains(other)) continue;
                if (!Physics.ComputePenetration(probe, place, turned, other, other.transform.position, other.transform.rotation, out var way, out var deep)) continue;
                way.y = 0f;
                if (way.magnitude < 0.2f) way = place - other.bounds.center;
                way.y = 0f;
                push += way.normalized * (deep + 0.01f);
            }
            return push != Vector3.zero;
        }

        bool Bed(Vector3 at, out RaycastHit hit)
        {
            var ray = new Ray(new Vector3(at.x, 40f, at.z), Vector3.down);
            foreach (var land in lands)
                if (land.Raycast(ray, out hit, 42f)) return true;
            hit = default;
            return false;
        }

        void Settle()
        {
            var turned = Quaternion.Euler(0f, yaw, 0f);
            float bow = Sea.Height(place + turned * Vector3.forward * 2f), stern = Sea.Height(place - turned * Vector3.forward * 2f);
            float port = Sea.Height(place - turned * Vector3.right), starboard = Sea.Height(place + turned * Vector3.right);
            var lift = Mathf.Sin(Stroke * Mathf.PI * 2f) * 0.8f * Effort;
            var pitch = Mathf.Atan2(stern - bow, 4f) * Mathf.Rad2Deg - speed * 0.22f + lift;
            var roll = Mathf.Atan2(starboard - port, 2f) * Mathf.Rad2Deg - turning * 0.05f;
            transform.SetPositionAndRotation(place + Vector3.up * ((bow + stern) * 0.5f - 0.02f), turned * Quaternion.Euler(pitch, 0f, roll));
            Shader.SetGlobalVector(BoatPlace, new Vector4(place.x, place.z, Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad)));
            Shader.SetGlobalFloat(BoatWake, Mathf.Clamp01(speed / hardRowSpeed));
        }

        void AnimateOars(float dt)
        {
            var before = Mathf.FloorToInt(Stroke);
            if (Effort > 0.05f) Stroke += dt * Mathf.Lerp(0.45f, player.Hurrying ? 0.85f : 0.65f, Effort);
            if (Mathf.FloorToInt(Stroke) != before) OarsDipped?.Invoke();

            // First half of the stroke pulls through the water, second half swings back above it.
            var turn = Stroke * Mathf.PI * 2f;
            var sweep = Mathf.Cos(turn) * 25f * Effort;
            var pull = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.2f, 0.4f, Mathf.Sin(turn))) * Mathf.Clamp01(Effort * 2.5f);
            var ease = 1f - Mathf.Exp(-22f * dt);
            MoveOar(leftOar, -1f, sweep, pull, ease, 0);
            MoveOar(rightOar, 1f, sweep, pull, ease, 1);

            for (var i = 0; i < ripples.Length; i++)
                if (i != trailing[0] && i != trailing[1]) ripples[i].z += dt;
            Shader.SetGlobalVectorArray(OarRipples, ripples);
        }

        void MoveOar(Transform oar, float side, float sweep, float pull, float ease, int which)
        {
            // Aim the blade at the real surface here: just under it while pulling, clear of it otherwise.
            var blade = oar.TransformPoint(side * BladeReach, 0f, 0f);
            var surface = transform.InverseTransformPoint(new Vector3(blade.x, Sea.Height(blade), blade.z)).y;
            var height = Aboard ? surface + Mathf.Lerp(0.34f, -0.13f, pull) : 1.02f;
            var lower = Mathf.Asin(Mathf.Clamp((oar.localPosition.y - height) / BladeReach, -0.7f, 0.7f)) * Mathf.Rad2Deg;
            var folded = Aboard ? 0f : 78f; // laid along the boat when nobody is rowing
            var feather = Aboard ? pull * 82f : 0f; // blade upright to push the water, flat to slip through the air
            var pose = Quaternion.Euler(0f, side * (folded - sweep), 0f) * Quaternion.Euler(0f, 0f, -side * lower) * Quaternion.Euler(feather, 0f, 0f);
            oar.localRotation = Quaternion.Slerp(oar.localRotation, pose, ease);

            // Each pull stirs up a ripple that follows the blade, then is left behind to spread and fade.
            blade = oar.TransformPoint(side * BladeReach, 0f, 0f);
            var wet = Aboard && Effort > 0.1f && blade.y < Sea.Height(blade) + 0.04f;
            if (!wet) { trailing[which] = -1; return; }
            if (trailing[which] < 0)
            {
                trailing[which] = nextRipple;
                nextRipple = (nextRipple + 1) % ripples.Length;
            }
            ripples[trailing[which]] = new Vector4(blade.x, blade.z, 0f, Effort);
        }

        /// Where this oar's handle is, for the hands to follow.
        public Vector3 Handle(bool left) => (left ? leftOar : rightOar).TransformPoint((left ? 1f : -1f) * HandleReach, 0f, 0f);

        // ---- getting in and out ----

        bool CanBoard()
        {
            var ahead = transform.forward * HullHalf;
            var from = player.transform.position;
            var t = Mathf.Clamp01(Vector3.Dot(from - (place - ahead), ahead * 2f) / (ahead * 2f).sqrMagnitude);
            var gap = from - Vector3.Lerp(place - ahead, place + ahead, t);
            return Mathf.Abs(gap.y) < 3f && new Vector2(gap.x, gap.z).magnitude < boardRange && player.Submerged <= 0f;
        }

        void LookAround()
        {
            if (!Aboard) { canLand = false; return; }
            if (Time.time < nextLook) return;
            nextLook = Time.time + 0.15f;
            canLand = FindLanding(out landing);
        }

        /// The nearest dry, level place with room to stand.
        bool FindLanding(out Vector3 best)
        {
            best = default;
            var nearest = float.MaxValue;
            for (var reach = 1.4f; reach <= 5f && nearest == float.MaxValue; reach += 0.4f)
                for (var i = 0; i < 24; i++)
                {
                    var from = place + Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward * reach + Vector3.up * 3.2f;
                    if (!Physics.Raycast(from, Vector3.down, out var hit, 3.2f, Solids, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.point.y < 0.3f || hit.normal.y < 0.8f) continue;
                    var feet = hit.point + Vector3.up * 0.45f;
                    if (Physics.CheckCapsule(feet, feet + Vector3.up, 0.32f, Solids, QueryTriggerInteraction.Ignore)) continue;
                    var away = Mathf.Abs(Vector3.SignedAngle(player.Facing, hit.point - place, Vector3.up)); // prefer the way we are looking
                    if (away >= nearest) continue;
                    nearest = away;
                    best = hit.point;
                }
            return nearest < float.MaxValue;
        }

        void Board()
        {
            Aboard = true;
            speed = 0f;
            player.Ride(true);
            Boarded?.Invoke();
        }

        void StepOut()
        {
            if (!FindLanding(out landing)) return;
            Aboard = false;
            speed = turning = 0f;
            player.Ride(false);
            player.LandAt(landing + Vector3.up * 0.05f, landing - place);
            SteppedOut?.Invoke();
        }
    }
}
