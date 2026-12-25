using UnityEngine;

namespace EmberIsle
{
    /// Keeps the sea under the camera, so it never runs out however far the boat goes.
    public class Sea : MonoBehaviour
    {
        const float WaveHeight = 0.11f, Cell = 3f; // same wave height as the Water material

        void LateUpdate()
        {
            var eye = Camera.main.transform.position;
            transform.position = new Vector3(Mathf.Round(eye.x / Cell) * Cell, 0f, Mathf.Round(eye.z / Cell) * Cell);
        }

        /// Height of the swell here. Mirrors the three waves in Water.shader.
        public static float Height(Vector3 p)
        {
            float Wave(float x, float z, float k, float speed, float size) => Mathf.Sin((x * p.x + z * p.z) * k + Time.time * speed) * size;
            return WaveHeight * (Wave(0.86f, 0.51f, 0.23f, 0.9f, 1f) + Wave(-0.42f, 0.91f, 0.31f, 1.1f, 0.7f) + Wave(0.3f, -0.95f, 0.52f, 1.5f, 0.35f));
        }
    }
}
