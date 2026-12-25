using UnityEngine;

namespace EmberIsle
{
    /// Beacon on the hill: a rune wakes for each ember found, and the fire roars when they come home.
    public class Beacon : MonoBehaviour
    {
        public Renderer[] runes;
        public Material runeLit;
        public GameObject fire, readyBeam;
        public Light fireLight;

        float power;

        void Start()
        {
            fire.SetActive(false);
            readyBeam.SetActive(false);
            fireLight.intensity = 0f;
            var loop = GameLoop.Instance;
            loop.EmberFound += _ =>
            {
                for (var i = 0; i < runes.Length && i < loop.Found; i++) runes[i].sharedMaterial = runeLit;
                readyBeam.SetActive(loop.AllFound);
            };
            loop.StateChanged += s => { if (s == RunState.Won) fire.SetActive(true); };
        }

        void Update()
        {
            if (!fire.activeSelf) return;
            power = Mathf.MoveTowards(power, 1f, Time.deltaTime * 0.8f);
            fireLight.intensity = power * (420f + Mathf.PerlinNoise(Time.time * 5f, 0f) * 160f);
            fire.transform.localScale = Vector3.one * Mathf.SmoothStep(0.2f, 1f, power);
        }
    }
}
