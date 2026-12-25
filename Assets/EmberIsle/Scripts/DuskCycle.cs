using UnityEngine;

namespace EmberIsle
{
    /// The clock you can see: the sun sinks and the sky darkens as daylight runs out.
    public class DuskCycle : MonoBehaviour
    {
        [System.Serializable]
        public struct Look
        {
            public Color top, horizon, sun, ambientSky, ambientGround;
            public float sunIntensity, stars;
        }

        public Light sun;
        public Material skyMaterial;
        public float azimuth = -60f, startElevation = 34f, endElevation = -5f;
        public Look golden, sunset, night;

        static readonly int Top = Shader.PropertyToID("_Top"), Horizon = Shader.PropertyToID("_Horizon"),
            Sun = Shader.PropertyToID("_Sun"), SunDir = Shader.PropertyToID("_SunDir"), Stars = Shader.PropertyToID("_Stars");
        Material sky;

        void Awake()
        {
            sky = new Material(skyMaterial);
            RenderSettings.skybox = sky;
        }

        void OnDestroy() => Destroy(sky);

        void Update()
        {
            var loop = GameLoop.Instance;
            Apply(sky, 1f - loop.Daylight / loop.daylightSeconds);
        }

        public void Apply(Material target, float p)
        {
            var a = p < 0.65f ? golden : sunset;
            var b = p < 0.65f ? sunset : night;
            var t = Mathf.SmoothStep(0f, 1f, p < 0.65f ? p / 0.65f : (p - 0.65f) / 0.35f);
            var horizon = Color.Lerp(a.horizon, b.horizon, t);
            var elevation = Mathf.Lerp(startElevation, endElevation, p);

            target.SetColor(Top, Color.Lerp(a.top, b.top, t));
            target.SetColor(Horizon, horizon);
            target.SetColor(Sun, Color.Lerp(a.sun, b.sun, t));
            target.SetVector(SunDir, Quaternion.Euler(elevation, azimuth, 0f) * Vector3.back);
            target.SetFloat(Stars, Mathf.Lerp(a.stars, b.stars, t));
            // The sea reflects the same sky.
            Shader.SetGlobalColor("_DuskTop", target.GetColor(Top).linear);
            Shader.SetGlobalColor("_DuskHorizon", target.GetColor(Horizon).linear);
            Shader.SetGlobalColor("_DuskSun", target.GetColor(Sun).linear);
            Shader.SetGlobalVector("_DuskSunDir", target.GetVector(SunDir));

            sun.transform.rotation = Quaternion.Euler(Mathf.Max(elevation, 8f), azimuth, 0f);
            sun.color = Color.Lerp(a.sun, b.sun, t);
            sun.intensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t);
            RenderSettings.ambientSkyColor = Color.Lerp(a.ambientSky, b.ambientSky, t);
            RenderSettings.ambientEquatorColor = Color.Lerp(horizon, RenderSettings.ambientSkyColor, 0.5f) * 0.6f;
            RenderSettings.ambientGroundColor = Color.Lerp(a.ambientGround, b.ambientGround, t);
            RenderSettings.fogColor = horizon;
        }
    }
}
