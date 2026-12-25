using UnityEngine;

namespace EmberIsle
{
    /// Procedural walk, idle breathing, lean, landing squash, and the lantern that warms near embers.
    public class PlayerVisual : MonoBehaviour
    {
        public Transform model, head, leftLeg, rightLeg, freeArm, lanternArm, lantern;
        public Light lanternLight;
        public float strideRate = 0.85f, bobHeight = 0.07f, warmthRange = 26f;

        public event System.Action Stepped;

        PlayerController controller;
        Boat boat;
        Vector3 modelRest, headRest, lanternRest;
        float stride, gait, squash, flare, lean, sit;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            modelRest = model.localPosition;
            headRest = head.localPosition;
            lanternRest = lantern.localPosition;
            boat = FindAnyObjectByType<Boat>();
            controller.Landed += () => squash = 1f;
            controller.Jumped += () => squash = -0.7f;
        }

        void Start() => GameLoop.Instance.EmberFound += _ => flare = 1f;

        void Update()
        {
            var dt = Time.deltaTime;
            var v = controller.Velocity;
            v.y = 0f;
            var speed = Mathf.Clamp01(v.magnitude / controller.runSpeed);
            gait = Mathf.Lerp(gait, controller.Grounded ? speed : 0.15f, 1f - Mathf.Exp(-10f * dt));

            var before = Mathf.FloorToInt(stride * 2f);
            stride += dt * strideRate * (0.5f + speed) * (speed > 0.05f ? 1.4f : 0f);
            if (Mathf.FloorToInt(stride * 2f) != before && controller.Grounded && speed > 0.1f) Stepped?.Invoke();

            var wave = Mathf.Sin(stride * Mathf.PI * 2f);
            var breathe = Mathf.Sin(Time.time * 2.4f);
            squash = Mathf.MoveTowards(squash, 0f, dt * 6f);
            lean = Mathf.Lerp(lean, speed * 9f, 1f - Mathf.Exp(-8f * dt));

            model.localPosition = modelRest + Vector3.up * (Mathf.Abs(wave) * bobHeight * gait + breathe * 0.012f);
            model.localRotation = Quaternion.Euler(lean, 0f, wave * 2.5f * gait);
            model.localScale = new Vector3(1f + squash * 0.12f, 1f - squash * 0.18f, 1f + squash * 0.12f);
            head.localPosition = headRest + Vector3.up * (breathe * 0.015f);
            leftLeg.localRotation = Quaternion.Euler(wave * 42f * gait, 0f, 0f);
            rightLeg.localRotation = Quaternion.Euler(-wave * 42f * gait, 0f, 0f);
            freeArm.localRotation = Quaternion.Euler(-wave * 32f * gait, 0f, 8f);
            lanternArm.localRotation = Quaternion.Euler(-55f + wave * 6f * gait, 0f, -8f);
            lantern.rotation = transform.rotation * Quaternion.Euler(wave * 10f * gait, 0f, breathe * 3f);

            sit = Mathf.MoveTowards(sit, controller.Riding ? 1f : 0f, dt * 5f);
            lantern.localPosition = lanternRest;
            if (sit > 0f)
            {
                // Seated facing the bow: leaning in to push the grips away, then back to draw them in again.
                var reach = -Mathf.Cos(boat.Stroke * Mathf.PI * 2f) * boat.Effort;
                model.localRotation = Quaternion.Slerp(model.localRotation, Quaternion.Euler(-2f + reach * 13f, 0f, 0f), sit);
                leftLeg.localRotation = rightLeg.localRotation = Quaternion.Euler(-72f * sit, 0f, 0f);
                Reach(freeArm, boat.Handle(true));
                Reach(lanternArm, boat.Handle(false));
                if (controller.Riding) // the lantern hangs at the bow
                {
                    lantern.position = boat.transform.TransformPoint(Boat.LanternHook);
                    lantern.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, breathe * 4f);
                }
            }

            void Reach(Transform arm, Vector3 grip) => arm.rotation = Quaternion.Slerp(arm.rotation,
                Quaternion.FromToRotation(-transform.up, grip - arm.position) * transform.rotation, sit);

            var nearest = float.MaxValue;
            foreach (var e in GameLoop.Instance.Embers)
                if (!e.Gathered) nearest = Mathf.Min(nearest, Vector3.Distance(e.transform.position, transform.position));
            var warmth = Mathf.Clamp01(1f - nearest / warmthRange);
            flare = Mathf.MoveTowards(flare, 0f, dt * 1.2f);
            var flicker = Mathf.Sin(Time.time * Mathf.Lerp(3f, 14f, warmth)) * 0.25f * warmth;
            lanternLight.intensity = 3f + 8f * warmth * (1f + flicker) + flare * 30f;
        }
    }
}
