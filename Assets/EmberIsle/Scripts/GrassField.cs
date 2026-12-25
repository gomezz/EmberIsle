using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace EmberIsle
{
    /// Grows grass over the land when the game starts and draws it in patches. Visible in Play mode only.
    public class GrassField : MonoBehaviour
    {
        public MeshCollider land;
        public Material material;
        [Tooltip("Tufts per square metre. Lower this if the game runs slowly.")]
        public float density = 11f;
        public float drawDistance = 70f;

        const float PatchSize = 12f;
        const int BatchSize = 400;
        static readonly int Tint = Shader.PropertyToID("_Tint");

        class Batch
        {
            public Matrix4x4[] tufts;
            public RenderParams look;
        }

        readonly List<Batch> batches = new();
        Mesh tuft;
        Transform view;

        public int Count { get; private set; }

        void Start()
        {
            view = Camera.main.transform;
            tuft = MakeTuft();
            Grow();
        }

        void OnDestroy() => Destroy(tuft);

        void Update()
        {
            foreach (var b in batches)
                if (b.look.worldBounds.SqrDistance(view.position) < drawDistance * drawDistance)
                    Graphics.RenderMeshInstanced(b.look, tuft, 0, b.tufts);
        }

        void Grow()
        {
            var mesh = land.sharedMesh;
            var colours = mesh.colors; // alpha holds how grassy the ground is
            var triangles = mesh.triangles;
            var bounds = land.bounds;
            var random = new System.Random(11);
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

            for (var x = bounds.min.x; x < bounds.max.x; x += PatchSize)
                for (var z = bounds.min.z; z < bounds.max.z; z += PatchSize)
                {
                    var matrices = new List<Matrix4x4>();
                    var tints = new List<Vector4>();
                    for (var i = 0; i < PatchSize * PatchSize * density; i++)
                    {
                        var from = new Vector3(x + Range(0, PatchSize), 60f, z + Range(0, PatchSize));
                        // Whatever is highest here must be bare land: not a dock, rock or tree trunk.
                        if (!Physics.Raycast(from, Vector3.down, out var hit, 100f, Physics.AllLayers, QueryTriggerInteraction.Ignore) || hit.collider != land) continue;
                        int a = triangles[hit.triangleIndex * 3], b = triangles[hit.triangleIndex * 3 + 1], c = triangles[hit.triangleIndex * 3 + 2];
                        var w = hit.barycentricCoordinate;
                        var ground = colours[a] * w.x + colours[b] * w.y + colours[c] * w.z;
                        if (ground.a < Range(0.25f, 0.9f)) continue;

                        var lush = Mathf.PerlinNoise(hit.point.x * 0.12f + 20f, hit.point.z * 0.12f + 20f);
                        var size = Mathf.Lerp(0.7f, 1.6f, lush) * Range(0.75f, 1.25f) * Mathf.Lerp(0.55f, 1f, ground.a);
                        matrices.Add(Matrix4x4.TRS(hit.point - Vector3.up * 0.02f,
                            Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, hit.normal, 0.6f)) * Quaternion.Euler(0, Range(0, 360), 0),
                            new Vector3(1.1f, size, 1.1f)));
                        tints.Add(ground * Range(0.9f, 1.12f));
                    }
                    Count += matrices.Count;
                    for (var i = 0; i < matrices.Count; i += BatchSize) batches.Add(MakeBatch(matrices, tints, i, Mathf.Min(BatchSize, matrices.Count - i)));
                }
        }

        Batch MakeBatch(List<Matrix4x4> matrices, List<Vector4> tints, int from, int count)
        {
            var tufts = matrices.GetRange(from, count).ToArray();
            var bounds = new Bounds(tufts[0].GetPosition(), Vector3.zero);
            foreach (var t in tufts) bounds.Encapsulate(t.GetPosition());
            bounds.Expand(2f);
            var block = new MaterialPropertyBlock();
            block.SetVectorArray(Tint, tints.GetRange(from, count));
            return new Batch
            {
                tufts = tufts,
                look = new RenderParams(material) { worldBounds = bounds, matProps = block, receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off }
            };
        }

        // A handful of curved, tapering blades.
        static Mesh MakeTuft()
        {
            const int blades = 6;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            for (var i = 0; i < blades; i++)
            {
                var turn = Quaternion.Euler(0, i * 137.5f, 0);
                var foot = turn * Vector3.forward * (0.05f + 0.04f * i);
                var height = 0.27f + 0.05f * (i % 3);
                var side = turn * Quaternion.Euler(0, 70, 0) * Vector3.right;
                var curve = turn * Vector3.forward * (0.08f + 0.02f * (i % 2));
                var start = vertices.Count;
                foreach (var (t, width) in new[] { (0f, 0.03f), (0.5f, 0.023f), (1f, 0f) })
                {
                    var spine = foot + Vector3.up * (height * t) + curve * (t * t);
                    vertices.Add(spine - side * width);
                    uvs.Add(new Vector2(0, t));
                    if (width <= 0f) continue;
                    vertices.Add(spine + side * width);
                    uvs.Add(new Vector2(1, t));
                }
                triangles.AddRange(new[] { start, start + 2, start + 1, start + 1, start + 2, start + 3, start + 2, start + 4, start + 3 });
            }
            var mesh = new Mesh { name = "Grass Tuft" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
