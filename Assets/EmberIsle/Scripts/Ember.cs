using UnityEngine;

namespace EmberIsle
{
    /// A lost ember: floats, glows, hums, and is gathered by walking close to it.
    public class Ember : MonoBehaviour
    {
        public float gatherRadius = 1.8f;
        public Transform core;
        public Light glow;

        float phase;
        Vector3 coreRest;

        public bool Gathered { get; private set; }

        void Awake() { coreRest = core.localPosition; phase = transform.position.x; }

        void Update()
        {
            var t = Time.time + phase;
            core.localPosition = coreRest + Vector3.up * (Mathf.Sin(t * 1.6f) * 0.18f);
            core.localRotation = Quaternion.Euler(20f, t * 50f, 12f);
            glow.intensity = 9f + Mathf.Sin(t * 3f) * 2f;

            var loop = GameLoop.Instance;
            if (loop.State != RunState.Running) return;
            if ((loop.player.position + Vector3.up - transform.position).sqrMagnitude > gatherRadius * gatherRadius) return;
            Gathered = true;
            loop.Collect(this);
            gameObject.SetActive(false);
        }
    }
}
