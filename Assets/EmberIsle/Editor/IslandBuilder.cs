using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace EmberIsle.EditorTools
{
    /// Builds the whole island scene from code. Re-running it replaces the scene and its generated assets.
    public static partial class IslandBuilder
    {
        const string Generated = "Assets/EmberIsle/Generated";
        const string ScenePath = "Assets/EmberIsle/EmberIsle.unity";

        static readonly Vector2 BeaconSpot = new(8, 14), Circle = new(-30, -14), Ridge = new(-28, 22), Arch = new(34, -12),
            Grove = new(24, 37), Wreck = new(49, 9), Steps = new(-7, -21), Spawn = new(0, -46);

        static readonly Dictionary<string, Material> materials = new();
        const int EmbersPerRun = 7; // matches the runes on the beacon

        static Transform world, spots;
        static Boat boat;
        static Color meadow, mossy; // ground colours of the island being built
        static string meshFile;
        static System.Random random;

        [MenuItem("Ember Isle/Rebuild Island Scene")]
        public static void Build()
        {
            random = new System.Random(7);
            wear = new System.Random(5);
            materials.Clear();
            AssetDatabase.DeleteAsset(Generated);
            AssetDatabase.CreateFolder("Assets/EmberIsle", "Generated");
            meshFile = null;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            world = new GameObject("World").transform;
            (meadow, mossy) = (Palette.Grass, Palette.Moss);
            BuildLand("Land", Vector2.zero, 86, HomeHeight);
            BuildSea();
            BuildLandmarks();
            ScatterNature();
            BuildIsles();
            var beacon = BuildBeacon();
            var player = BuildPlayer();
            boat.player = player;
            BuildSystems(player, beacon);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            PlayerSettings.productName = "Ember Isle";
            PlayerSettings.companyName = "Ember Isle";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, "com.emberisle.game");
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.shadowDistance = 90f;
                EditorUtility.SetDirty(urp);
            }
            AssetDatabase.SaveAssets();
        }

        // ---- terrain ----

        static float Coast(float angle) => 58f + 6f * Mathf.Sin(3f * angle + 1f) + 4f * Mathf.Sin(5f * angle + 2f);

        static float Height(float x, float z) => Isles.Aggregate(HomeHeight(x, z), (h, isle) => Mathf.Max(h, isle.Height(x, z)));

        static float HomeHeight(float x, float z)
        {
            var r = Mathf.Sqrt(x * x + z * z);
            var coast = Coast(Mathf.Atan2(z, x));
            if (r > coast) return -1.8f - (r - coast) * 0.2f;
            var inland = 1f - r / coast;
            var h = -1.8f + 3.6f * Mathf.SmoothStep(0f, 1f, inland / 0.28f);
            var hills = Mathf.SmoothStep(0f, 1f, (inland - 0.12f) / 0.3f);
            h += (Mathf.PerlinNoise(x * 0.055f + 40f, z * 0.055f + 90f) - 0.35f) * 4.5f * hills;
            h = Mathf.Max(h, 1f * hills + (1f - hills) * h);
            h += Mound(x, z, BeaconSpot, 9.5f, 5f, 9f) + Mound(x, z, Ridge, 7f, 2.5f, 7.5f);
            return h;
        }

        static float Mound(float x, float z, Vector2 at, float height, float flat, float spread)
        {
            var d = Mathf.Max(0f, Vector2.Distance(new Vector2(x, z), at) - flat);
            return height * Mathf.Exp(-d * d / (2f * spread * spread));
        }

        static Vector3 Ground(Vector2 p, float lift = 0f) => new(p.x, Height(p.x, p.y) + lift, p.y);

        static void BuildLand(string label, Vector2 middle, int half, System.Func<float, float, float> height)
        {
            var cells = half * 2;
            var points = new Vector3[(cells + 1) * (cells + 1)];
            for (var i = 0; i <= cells; i++)
                for (var j = 0; j <= cells; j++)
                    {
                        float x = middle.x + i - half, z = middle.y + j - half;
                        points[i * (cells + 1) + j] = new Vector3(x, height(x, z), z);
                    }
            var indices = new List<int>();
            for (var i = 0; i < cells; i++)
                for (var j = 0; j < cells; j++)
                {
                    int a = i * (cells + 1) + j, b = a + 1, d = a + cells + 1, c = d + 1;
                    indices.AddRange((i + j) % 2 == 0 ? new[] { a, b, c, a, c, d } : new[] { a, b, d, b, c, d });
                }
            var mesh = new Mesh { name = label };
            mesh.vertices = points;
            mesh.triangles = indices.ToArray();
            mesh.RecalculateNormals();
            mesh.colors = points.Zip(mesh.normals, GroundColour).ToArray();
            mesh.RecalculateBounds();
            var land = Instance(label, Save(mesh), Vector3.zero, Quaternion.identity, "Land");
            var grass = land.AddComponent<GrassField>();
            grass.land = land.AddComponent<MeshCollider>();
            grass.material = Mat("Grass Blades");
        }

        // Sand fades into grass, grass into moss, and steep ground into rock.
        static Color GroundColour(Vector3 p, Vector3 normal)
        {
            var ragged = Mathf.PerlinNoise(p.x * 0.3f + 50f, p.z * 0.3f + 50f) - 0.5f;
            var moss = Mathf.PerlinNoise(p.x * 0.07f, p.z * 0.07f) + ragged * 0.25f;
            var c = Color.Lerp(meadow, mossy, Mathf.SmoothStep(0f, 1f, (moss - 0.36f) / 0.3f));
            var rock = Mathf.SmoothStep(0f, 1f, (0.9f + ragged * 0.05f - normal.y) / 0.08f);
            c = Color.Lerp(c, Palette.Rock, rock);
            var sand = Color.Lerp(Palette.Sand * 0.62f, Palette.Sand, Mathf.InverseLerp(-0.1f, 0.35f, p.y)); // damp at the waterline
            var inland = Mathf.SmoothStep(0f, 1f, (p.y - 0.85f + ragged * 0.5f) / 0.5f);
            c = Color.Lerp(sand, c, inland).linear;
            c.a = inland * (1f - rock); // how grassy, read by GrassField
            return c;
        }

        static void BuildSea()
        {
            const int cells = 160;
            const float size = 3f;
            var points = new Vector3[(cells + 1) * (cells + 1)];
            var indices = new List<int>();
            for (var i = 0; i <= cells; i++)
                for (var j = 0; j <= cells; j++)
                {
                    var a = i * (cells + 1) + j;
                    points[a] = new Vector3((i - cells / 2) * size, 0, (j - cells / 2) * size);
                    if (i == cells || j == cells) continue;
                    indices.AddRange(new[] { a, a + 1, a + cells + 2, a, a + cells + 2, a + cells + 1 });
                }
            var mesh = new Mesh { name = "Sea", vertices = points, triangles = indices.ToArray() };
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(cells * size, 2f, cells * size)); // room for the waves
            var sea = Instance("Sea", Save(mesh), Vector3.zero, Quaternion.identity, "Water");
            sea.isStatic = false;
            sea.AddComponent<Sea>();
            sea.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---- landmarks, each hiding one ember ----

        // Quieter hiding places between the landmarks.
        static readonly (string name, Vector2 at)[] Nooks =
        {
            ("South-West Meadow", new(-24, -38)), ("South-East Cove", new(22.5f, -33)), ("West Shore", new(-39, 3)), ("North-West Shore", new(-38, 37)),
            ("North Woods", new(9, 42)), ("North-East Shore", new(38, 24)), ("Hollow", new(-12, 4)), ("Behind the Hill", new(25, 9)),
            ("South Trees", new(14, -24)), ("Northern Slope", new(-14, 34))
        };

        static void BuildLandmarks()
        {
            spots = new GameObject("Ember Spots").transform;
            spots.SetParent(world);
            foreach (var (name, at) in Nooks) MakeSpot(name, Ground(at, 1.4f));
            MakeSpot("Dock End", new Vector3(0, 2.2f, -65.5f));
            for (var i = 0; i < EmbersPerRun; i++) MakeEmber("Ember " + (i + 1), Ground(Spawn, 1.4f)); // moved to random spots when a run loads

            // South dock, where the player arrives.
            Jetty("Arrival Dock", new Vector3(0, 0.75f, -52), 180f, 16);
            boat = RowingBoat(new Vector3(2.9f, 0.05f, -61), Quaternion.Euler(0, 184, 0));

            // 1. Stone circle.
            for (var i = 0; i < 9; i++)
            {
                var angle = i * 40f;
                var at = Circle + (Vector2)(Quaternion.Euler(0, 0, angle) * Vector2.right * 5.5f);
                var fallen = i == 6;
                var stone = new Shape(1);
                var tall = Range(2.4f, 3.6f);
                stone.Lump(Vector3.up * tall * 0.45f, new Vector3(0.62f, tall * 0.6f, 0.36f), 4, 0.17f, 2.3f, i * 3.7f, 0, 0.5f);
                Solid(Place("Standing Stone", stone, Ground(at, fallen ? 0.3f : -0.3f),
                    Quaternion.Euler(fallen ? 84f : Range(-6f, 6f), -angle, Range(-6f, 6f)), "Stone"));
            }
            MakeSpot("Circle", Ground(Circle, 1.4f));

            // 2. Lone tree on the ridge.
            Tree(Ridge + new Vector2(-1.8f, 1.5f), 1.7f, Kind.Broadleaf);
            MakeSpot("Ridge", Ground(Ridge, 1.4f));

            // 3. Ruined arch.
            RuinedArch(Ground(Arch), Quaternion.Euler(0, 62, 0));
            MakeSpot("Arch", Ground(Arch, 1.4f));

            // 4. Dense pine grove.
            for (var i = 0; i < 17; i++)
            {
                var ring = i < 7 ? 4f : 7.4f;
                var angle = i < 7 ? i * 51.4f : (i - 7) * 36f + 18f;
                Tree(Grove + (Vector2)(Quaternion.Euler(0, 0, angle) * Vector2.right * (ring + Range(-0.5f, 0.5f))), Range(1.1f, 1.6f), Kind.Pine);
            }
            MakeSpot("Grove", Ground(Grove, 1.4f));

            // 5. Shipwreck on the east beach.
            // Rests along the slope of the beach, rolled a little onto one side.
            Vector2 keel = new(Mathf.Sin(25 * Mathf.Deg2Rad), Mathf.Cos(25 * Mathf.Deg2Rad)), abeam = new(keel.y, -keel.x);
            Vector3 stern = Ground(Wreck - keel * 4.5f), bow = Ground(Wreck + keel * 4.5f);
            var up = Vector3.Cross(bow - stern, Ground(Wreck + abeam * 2f) - Ground(Wreck - abeam * 2f)).normalized;
            Shipwreck((stern + bow) * 0.5f - up * 0.05f, Quaternion.LookRotation(bow - stern, up) * Quaternion.Euler(0, 0, 5));
            MakeSpot("Wreck", Ground(Wreck, 1.7f));

            // 6. End of the broken north jetty: two gaps to jump.
            Jetty("North Jetty", new Vector3(-3, 0.75f, 44), 0f, 20, 9, 10, 15, 16);
            MakeSpot("Jetty", new Vector3(-3, 2.2f, 62.6f), tricky: true);

            // 7. Climbing stones.
            var heights = new[] { 1.1f, 2.3f, 3.5f, 4.7f };
            for (var i = 0; i < heights.Length; i++)
            {
                var angle = i * 80f * Mathf.Deg2Rad;
                var at = Steps + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 2.7f;
                var baseY = Height(Steps.x, Steps.y);
                ClimbingStone(new Vector3(at.x, baseY, at.y), heights[i], i);
                if (i == heights.Length - 1) MakeSpot("Climb", new Vector3(at.x, baseY + heights[i] + 1.3f, at.y), tricky: true);
            }
        }

        static void MakeSpot(string label, Vector3 at, bool tricky = false, bool offshore = false)
        {
            var spot = new GameObject(label).AddComponent<EmberSpot>();
            spot.transform.SetParent(spots);
            spot.transform.position = at;
            spot.tricky = tricky;
            spot.offshore = offshore;
        }

        static void MakeEmber(string label, Vector3 at)
        {
            var go = new GameObject(label);
            go.transform.SetParent(world);
            go.transform.position = at;
            var ember = go.AddComponent<Ember>();

            var gem = new Shape(1);
            gem.Frustum(Vector3.zero, 0.26f, 0f, 0.45f, 5, 0);
            gem.Frustum(Vector3.down * 0.3f, 0f, 0.26f, 0.3f, 5, 0);
            var core = Place("Core", gem, Vector3.zero, Quaternion.identity, "EmberGlow");
            core.isStatic = false;
            core.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            core.transform.SetParent(go.transform, false);
            ember.core = core.transform;

            ember.glow = PointLight(go.transform, Vector3.zero, 9f, 9f);
            Beam(go.transform, 0.35f, 11f);
            Sparks(go.transform, 7f, 0.5f, 0.1f, 0.7f);
        }

        static Beacon BuildBeacon()
        {
            var root = new GameObject("Beacon");
            root.transform.SetParent(world);
            root.transform.position = Ground(BeaconSpot, -0.1f);
            var beacon = root.AddComponent<Beacon>();

            var tower = new Shape(3);
            tower.Frustum(new Vector3(0, -1f, 0), 3.4f, 3.1f, 1.35f, 24, 0);
            tower.Frustum(new Vector3(0, 0.35f, 0), 1.7f, 1.1f, 4.2f, 24, 0);
            tower.Frustum(new Vector3(0, 4.55f, 0), 1.0f, 1.9f, 0.9f, 24, 1);
            tower.Frustum(new Vector3(0, 5.45f, 0), 1.9f, 1.9f, 0.3f, 24, 0);
            for (var i = 0; i < 4; i++)
                {
                var log = Quaternion.Euler(12, i * 45, 0) * Vector3.forward * 1.2f;
                tower.Capsule(new Vector3(0, 5.85f, 0) - log, new Vector3(0, 5.85f, 0) + log, 0.14f, 0.12f, 2);
            }
            var body = Place("Tower", tower, Vector3.zero, Quaternion.identity, "Stone", "Rock", "Wood");
            body.transform.SetParent(root.transform, false);
            Solid(body);

            beacon.runes = new Renderer[EmbersPerRun];
            for (var i = 0; i < EmbersPerRun; i++)
            {
                var angle = i * 360f / EmbersPerRun;
                var rune = new Shape(1);
                rune.Slab(Vector3.zero, new Vector3(0.3f, 0.75f, 0.16f), Quaternion.identity, 0.06f, 0);
                var go = Place("Rune", rune, Vector3.zero, Quaternion.identity, "Dusk");
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = Quaternion.Euler(0, angle, 0) * new Vector3(0, 2.2f, 1.42f);
                go.transform.localRotation = Quaternion.Euler(-8, angle, 0);
                beacon.runes[i] = go.GetComponent<Renderer>();
            }
            beacon.runeLit = Mat("EmberGlow");

            var fire = new GameObject("Fire");
            fire.transform.SetParent(root.transform, false);
            fire.transform.localPosition = Vector3.up * 5.8f;
            Beam(fire.transform, 1.5f, 34f);
            Sparks(fire.transform, 90f, 1.3f, 0.8f, 3.4f);
            beacon.fire = fire;
            beacon.fireLight = PointLight(root.transform, Vector3.up * 7.5f, 0f, 70f);
            var ready = new GameObject("Ready Beam");
            ready.transform.SetParent(root.transform, false);
            ready.transform.localPosition = Vector3.up * 5.6f;
            Beam(ready.transform, 0.5f, 26f);
            beacon.readyBeam = ready;
            return beacon;
        }

        // ---- trees and rocks ----

        static void ScatterNature()
        {
            var keepClear = new[] { BeaconSpot, Circle, Ridge, Arch, Grove, Wreck, Steps, Spawn, new Vector2(-3, 45), new Vector2(0, -52) };
            var placed = new List<Vector2>();
            int trees = 0, rocks = 0, flowers = 0, bushes = 0;
            for (var attempt = 0; attempt < 9000 && trees + rocks + flowers + bushes < 400; attempt++)
            {
                var p = new Vector2(Range(-62, 62), Range(-62, 62));
                var h = Height(p.x, p.y);
                if (h < 0.5f || keepClear.Any(k => Vector2.Distance(k, p) < 8.5f) || Nooks.Any(n => Vector2.Distance(n.at, p) < 3.2f)) continue;
                if (placed.Any(q => Vector2.Distance(q, p) < 2.6f)) continue;
                var wooded = Mathf.PerlinNoise(p.x * 0.06f + 7f, p.y * 0.06f + 3f) > 0.47f;
                if (h > 1.4f && wooded && trees < 120) 
                {
                    // Pines keep to the north and high ground, broadleaf trees to the sheltered south.
                    var pine = random.NextDouble() < Mathf.InverseLerp(-35f, 30f, p.y) * 0.8f + 0.1f;
                    Tree(p, Range(0.8f, 1.35f), pine ? Kind.Pine : Kind.Broadleaf);
                    trees++;
                }
                else if (rocks < 60 && random.NextDouble() < 0.3) { Rock(p, Range(0.4f, 1.5f)); rocks++; }
                else if (h > 1.3f && bushes < 55 && random.NextDouble() < 0.35) { Bush(p); bushes++; }
                else if (h > 1.2f && flowers < 190) { Flowers(p, flowers % 3 == 0); flowers++; }
                else continue;
                placed.Add(p);
            }
            for (var i = 0; i < 11; i++) // sea stacks, for a horizon worth looking at
            {
                var angle = Range(0f, 360f) * Mathf.Deg2Rad;
                var far = Range(88f, 135f);
                var stack = new Shape(1);
                var h = Range(5f, 17f);
                var seed = Range(0f, 90f);
                stack.Lump(Vector3.up * h * 0.25f, new Vector3(h * 0.36f, h * 0.75f, h * 0.3f), 4, 0.2f, 2.6f, seed, 0, 0.6f);
                stack.Lump(new Vector3(h * 0.3f, 0, h * 0.12f), new Vector3(h * 0.3f, h * 0.42f, h * 0.26f), 3, 0.22f, 2.4f, seed + 7f, 0, 0.6f);
                var at = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * far;
                if (Isles.Any(k => Vector2.Distance(k.at, at) < k.radius * 1.2f + 14f)) continue; // leave room around the islands
                Solid(Place("Sea Stack", stack, new Vector3(at.x, 0, at.y), Quaternion.Euler(0, Range(0, 360), 0), "Rock"));
            }
        }

        enum Kind { Pine, Broadleaf }

        static readonly Dictionary<string, Mesh> shared = new();

        static Mesh Shared(string label, System.Func<Shape> make)
        {
            if (shared.TryGetValue(label, out var mesh) && mesh && AssetDatabase.Contains(mesh)) return mesh;
            return shared[label] = Save(make(), label);
        }

        static void Tree(Vector2 p, float scale, Kind kind, string leaves = null)
        {
            var variant = random.Next(4);
            var pick = random.NextDouble();
            var mesh = kind == Kind.Pine ? Shared("Pine " + variant, () => PineShape(variant)) : Shared("Broadleaf " + variant, () => BroadleafShape(variant));
            var foliage = leaves ?? (kind == Kind.Pine ? "Pine" : pick < 0.12 ? "Gold" : pick < 0.4 ? "Moss Leaf" : "Leaf");
            var go = Instance(kind.ToString(), mesh, Ground(p, -0.15f), Quaternion.Euler(Range(-3f, 3f), Range(0, 360), Range(-3f, 3f)), "Trunk", foliage);
            go.transform.localScale = new Vector3(scale, scale * Range(0.92f, 1.12f), scale);
            go.layer = OrbitCamera.SeeThroughLayer;
            var trunk = go.AddComponent<CapsuleCollider>();
            trunk.radius = 0.32f;
            trunk.height = 4f;
            trunk.center = Vector3.up * 1.8f;
        }

        // Drooping tiers of ragged branches, darker underneath and towards the trunk.
        static Shape PineShape(int variant)
        {
            var m = new Shape(2);
            m.Lathe(Vector3.down * 0.4f, new[] { new Vector2(0.34f, 0f), new Vector2(0.2f, 0.5f), new Vector2(0.13f, 2.2f), new Vector2(0.05f, 4f) }, 10, 0);
            const int tiers = 7;
            for (var i = 0; i < tiers; i++)
            {
                var t = i / (tiers - 1f);
                var radius = Mathf.Lerp(1.5f, 0.42f, Mathf.Pow(t, 0.85f)) * Range(0.92f, 1.08f);
                var y = Mathf.Lerp(0.85f, 3.75f, t);
                var rise = Mathf.Lerp(1.05f, 1.0f, t);
                float phase = Range(0f, 6f), phase2 = Range(0f, 6f);
                var center = new Vector3(Range(-0.05f, 0.05f), y, Range(-0.05f, 0.05f));
                m.Paint = v =>
                {
                    var outward = Mathf.Clamp01(new Vector2(v.x, v.z).magnitude / radius);
                    var light = Mathf.Lerp(0.55f, 1.25f, outward) * (v.y < y + 0.02f && outward < 0.6f ? 0.6f : 1f);
                    return new Color(light, light, light, 1f - outward * (0.35f + 0.4f * t));
                };
                m.Lathe(center, new[]
                {
                    new Vector2(0.05f, 0.22f), new Vector2(radius * 0.55f, 0.12f), new Vector2(radius, -0.12f), new Vector2(radius * 0.93f, 0.02f),
                    new Vector2(radius * 0.62f, rise * 0.34f), new Vector2(radius * 0.28f, rise * 0.72f), new Vector2(0f, rise)
                }, 26, 1, (ring, a) => ring is 0 or 6 ? 1f : 1f + (ring is 2 or 3 ? 0.15f : 0.06f) * (Mathf.Sin(a * 9f + phase) * 0.7f + Mathf.Sin(a * 5f + phase2) * 0.5f));
            }
            return m;
        }

        // Rounded clumps of leaves on a gently bent, forked trunk.
        static Shape BroadleafShape(int variant)
        {
            var m = new Shape(2);
            m.Lathe(Vector3.down * 0.4f, new[] { new Vector2(0.4f, 0f), new Vector2(0.23f, 0.55f), new Vector2(0.17f, 1.7f), new Vector2(0.12f, 3f) }, 12, 0);
            for (var i = 0; i < 3; i++)
                m.Frustum(new Vector3(0, 1.35f + i * 0.2f, 0), 0.1f, 0.05f, 1.3f, 8, 0, Quaternion.Euler(0, i * 120f + variant * 30f, 0) * Quaternion.Euler(42, 0, 0));
            LeafyClumps(m, 1, new Vector3(0, 3.15f, 0), new Vector3(1.2f, 0.95f, 1.2f), 7, 0.95f, 0.72f, variant * 11f, 0.55f);
            return m;
        }

        static void LeafyClumps(Shape m, int sub, Vector3 center, Vector3 core, int clumps, float ring, float size, float seed, float sway)
        {
            float bottom = center.y - core.y * 1.2f, top = center.y + core.y * 1.2f;
            m.Paint = v =>
            {
                var up = Mathf.InverseLerp(bottom, top, v.y);
                var light = Mathf.Lerp(0.5f, 1.22f, up);
                return new Color(light, light, light, 1f - sway * (0.4f + up * 0.6f));
            };
            m.Lump(center, core, 3, 0.16f, 3.2f, seed, sub);
            for (var i = 0; i < clumps; i++)
            {
                var angle = (i * 360f / clumps + Range(-14f, 14f)) * Mathf.Deg2Rad;
                var at = center + new Vector3(Mathf.Cos(angle) * ring, Range(-0.45f, 0.35f) * core.y, Mathf.Sin(angle) * ring);
                m.Lump(at, new Vector3(1f, 0.82f, 1f) * (size * Range(0.85f, 1.15f)), 2, 0.18f, 4f, seed + i * 5f, sub);
            }
            m.Paint = null;
        }

        static void Bush(Vector2 p)
        {
            var variant = random.Next(3);
            var mesh = Shared("Bush " + variant, () =>
            {
                var m = new Shape(1);
                LeafyClumps(m, 0, new Vector3(0, 0.3f, 0), new Vector3(0.5f, 0.42f, 0.5f), 4, 0.42f, 0.36f, 40f + variant * 9f, 0.3f);
                return m;
            });
            var go = Instance("Bush", mesh, Ground(p, -0.05f), Quaternion.Euler(0, Range(0, 360), 0), random.NextDouble() < 0.5 ? "Leaf" : "Moss Leaf");
            go.transform.localScale = Vector3.one * Range(0.8f, 1.5f);
        }

        static void Rock(Vector2 p, float scale)
        {
            var m = new Shape(1);
            m.Lump(Vector3.zero, new Vector3(1f, 0.72f, 0.88f) * scale * 0.9f, 3, 0.24f, 2.2f, Range(0f, 90f), 0, 0.68f);
            Solid(Place("Rock", m, Ground(p, scale * 0.15f), Quaternion.Euler(0, Range(0, 360), 0), "Rock"));
        }

        static void Flowers(Vector2 p, bool golden)
        {
            var mesh = Shared("Flowers", () =>
            {
                var m = new Shape(3) { Paint = v => new Color(1f, 1f, 1f, 1f - Mathf.Clamp01(v.y)) };
                for (var i = 0; i < 6; i++)
                {
                    var angle = i * 137.5f;
                    var foot = Quaternion.Euler(0, angle, 0) * Vector3.forward * (0.1f + 0.07f * i);
                    var tall = 0.34f + 0.05f * (i % 3);
                    m.Frustum(foot, 0.012f, 0.008f, tall, 5, 0);
                    var head = foot + Vector3.up * tall;
                    for (var k = 0; k < 6; k++)
                        m.Lump(head + Quaternion.Euler(0, k * 60f + angle, 0) * new Vector3(0, 0, 0.045f), new Vector3(0.027f, 0.012f, 0.027f), 1, 0f, 1f, 0f, 1);
                    m.Lump(head + Vector3.up * 0.01f, new Vector3(0.026f, 0.02f, 0.026f), 1, 0f, 1f, 0f, 2);
                }
                return m;
            });
            Instance("Flowers", mesh, Ground(p, -0.03f), Quaternion.Euler(0, Range(0, 360), 0), "Moss Leaf", golden ? "Gold" : "Petal", golden ? "Trunk" : "Gold")
                .transform.localScale = Vector3.one * Range(0.9f, 1.4f);
        }

        // ---- the traveller ----

        static PlayerController BuildPlayer()
        {
            var root = new GameObject("Traveller") { layer = 2, tag = "Player" };
            root.transform.position = Ground(Spawn, 0.3f);
            var body = root.AddComponent<CharacterController>();
            body.height = 1.7f;
            body.radius = 0.34f;
            body.center = Vector3.up * 0.88f;
            body.slopeLimit = 50f;
            body.stepOffset = 0.4f;
            var controller = root.AddComponent<PlayerController>();
            var look = root.AddComponent<PlayerVisual>();

            look.model = Joint("Model", root.transform, Vector3.zero);
            var cloak = new Shape(4);
            cloak.Paint = v => Shade(Mathf.Lerp(0.6f, 1.08f, Mathf.InverseLerp(0.3f, 0.9f, v.y)));
            float Folds(int ring, float a) => 1f + Mathf.Clamp01(1f - (ring - 1) / 4f) * 0.075f * Mathf.Sin(a * 8f);
            cloak.Lathe(Vector3.zero, new[]
            {
                new Vector2(0.12f, 0.45f), new Vector2(0.42f, 0.34f), new Vector2(0.45f, 0.36f), new Vector2(0.37f, 0.58f),
                new Vector2(0.29f, 0.84f), new Vector2(0.24f, 1.05f), new Vector2(0.19f, 1.2f), new Vector2(0.08f, 1.3f)
            }, 40, 0, Folds);
            cloak.Paint = null;
            cloak.Lathe(Vector3.zero, new[] // shoulder cape
            {
                new Vector2(0.24f, 1.0f), new Vector2(0.335f, 0.95f), new Vector2(0.34f, 0.975f), new Vector2(0.3f, 1.12f), new Vector2(0.2f, 1.24f), new Vector2(0.08f, 1.29f)
            }, 40, 0, (ring, a) => ring is 1 or 2 ? 1f + 0.035f * Mathf.Sin(a * 6f) : 1f);
            cloak.Torus(new Vector3(0, 1.265f, 0), new Vector2(0.15f, 0.15f), 0.062f, Quaternion.Euler(90, 0, 0), 1); // scarf
            cloak.Lump(new Vector3(0.1f, 1.07f, -0.3f), new Vector3(0.06f, 0.19f, 0.03f), 2, 0f, 1f, 0f, 1);
            cloak.Capsule(new Vector3(-0.27f, 0.86f, -0.37f), new Vector3(0.27f, 0.86f, -0.37f), 0.105f, 0.105f, 2); // bedroll
            foreach (var x in new[] { -0.14f, 0.14f }) cloak.Torus(new Vector3(x, 0.86f, -0.37f), new Vector2(0.106f, 0.106f), 0.016f, Quaternion.Euler(0, 90, 0), 3);
            Part("Cloak", cloak, look.model, "Cloak", "Cream", "Bedroll", "Leather");

            look.head = Joint("Head", look.model, new Vector3(0, 1.45f, 0));
            var head = new Shape(4);
            head.Lump(new Vector3(0, 0, 0.03f), Vector3.one * 0.19f, 3, 0f, 1f, 0f, 1);
            head.Lump(new Vector3(0, -0.04f, 0.218f), Vector3.one * 0.026f, 2, 0f, 1f, 0f, 1);
            foreach (var x in new[] { -0.068f, 0.068f }) head.Lump(new Vector3(x, 0.005f, 0.207f), new Vector3(0.021f, 0.033f, 0.013f), 2, 0f, 1f, 0f, 2);
            head.Lump(new Vector3(0.02f, 0.135f, 0.105f), new Vector3(0.165f, 0.07f, 0.11f), 3, 0.06f, 4f, 2f, 3);
            head.Hood(new Vector3(0, 0.02f, -0.02f), new Vector3(0.265f, 0.275f, 0.27f), 0);
            Part("Hood", head, look.head, "Cloak", "Skin", "Dusk", "Leather");

            look.leftLeg = Leg("Left Leg", look.model, -0.13f);
            look.rightLeg = Leg("Right Leg", look.model, 0.13f);
            look.freeArm = Arm("Free Arm", look.model, -0.25f);
            look.lanternArm = Arm("Lantern Arm", look.model, 0.25f);
            look.lantern = Joint("Lantern", look.lanternArm, new Vector3(0, -0.52f, 0));
            var lantern = new Shape(2);
            lantern.Torus(new Vector3(0, -0.03f, 0), new Vector2(0.05f, 0.06f), 0.009f, Quaternion.identity, 0);
            lantern.Frustum(new Vector3(0, -0.16f, 0), 0.115f, 0.03f, 0.08f, 16, 0);
            lantern.Lathe(new Vector3(0, -0.34f, 0), new[] { new Vector2(0f, 0f), new Vector2(0.065f, 0f), new Vector2(0.09f, 0.08f), new Vector2(0.07f, 0.18f), new Vector2(0f, 0.18f) }, 16, 1);
            lantern.Frustum(new Vector3(0, -0.38f, 0), 0.105f, 0.09f, 0.045f, 16, 0);
            for (var i = 0; i < 4; i++) lantern.Box(Quaternion.Euler(0, 45 + i * 90, 0) * new Vector3(0, 0, 0.095f) + Vector3.down * 0.25f, new Vector3(0.014f, 0.2f, 0.014f), Quaternion.Euler(0, 45 + i * 90, 0), 0);
            Part("Lamp", lantern, look.lantern, "Dusk", "EmberGlow");
            look.lanternLight = PointLight(look.lantern, new Vector3(0, -0.25f, 0.25f), 5f, 12f);

            foreach (var t in root.GetComponentsInChildren<Transform>()) t.gameObject.layer = 2;
            return controller;
        }

        static Transform Joint(string label, Transform parent, Vector3 at)
        {
            var t = new GameObject(label).transform;
            t.SetParent(parent, false);
            t.localPosition = at;
            return t;
        }

        static Color Shade(float v) => new(v, v, v, 1f);

        static Transform Leg(string label, Transform parent, float x)
        {
            var joint = Joint(label, parent, new Vector3(x, 0.55f, 0));
            var m = new Shape(2);
            m.Capsule(Vector3.zero, new Vector3(0, -0.42f, 0), 0.085f, 0.075f, 0);
            m.Capsule(new Vector3(0, -0.36f, 0), new Vector3(0, -0.47f, 0), 0.1f, 0.095f, 1);
            m.Lump(new Vector3(0, -0.485f, 0.055f), new Vector3(0.095f, 0.07f, 0.155f), 3, 0f, 1f, 0f, 1);
            Part("Leg", m, joint, "Dusk", "Leather");
            return joint;
        }

        static Transform Arm(string label, Transform parent, float x)
        {
            var joint = Joint(label, parent, new Vector3(x, 1.13f, 0));
            var m = new Shape(2);
            m.Capsule(Vector3.zero, new Vector3(0, -0.36f, 0), 0.08f, 0.1f, 0);
            m.Lump(new Vector3(0, -0.49f, 0), new Vector3(0.058f, 0.07f, 0.062f), 3, 0f, 1f, 0f, 1);
            Part("Arm", m, joint, "Cloak", "Skin");
            return joint;
        }

        static void Part(string label, Shape shape, Transform parent, params string[] mats)
        {
            var go = Place(label, shape, Vector3.zero, Quaternion.identity, mats);
            go.isStatic = false;
            go.transform.SetParent(parent, false);
        }

        // ---- camera, light, UI ----

        static void BuildSystems(PlayerController player, Beacon beacon)
        {
            var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" };
            var camera = cameraObject.GetComponent<Camera>();
            camera.fieldOfView = 55f;
            camera.nearClipPlane = 0.15f;
            camera.farClipPlane = 420f;
            cameraObject.transform.SetPositionAndRotation(player.transform.position + new Vector3(0, 4, -7), Quaternion.Euler(14, 0, 0));
            var data = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var orbit = cameraObject.AddComponent<OrbitCamera>();
            orbit.target = player.transform;
            orbit.beacon = beacon.transform;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0062f;

            var sky = new Material(Shader.Find("EmberIsle/Dusk Sky"));
            AssetDatabase.CreateAsset(sky, Generated + "/Dusk Sky.mat");
            RenderSettings.skybox = sky;

            var systems = new GameObject("Game");
            var loop = systems.AddComponent<GameLoop>();
            loop.player = player.transform;
            loop.beacon = beacon.transform;
            var dusk = systems.AddComponent<DuskCycle>();
            dusk.sun = sun;
            dusk.skyMaterial = sky;
            dusk.golden = new DuskCycle.Look
            {
                top = Palette.Hex("5B86AD"), horizon = Palette.Hex("F3C793"), sun = Palette.Hex("FFDDA8"), ambientSky = Palette.Hex("8E9CC4"),
                ambientGround = Palette.Hex("5A4436"), sunIntensity = 1.5f
            };
            dusk.sunset = new DuskCycle.Look
            {
                top = Palette.Hex("4A4A85"), horizon = Palette.Hex("F08A5D"), sun = Palette.Hex("FF8E4F"), ambientSky = Palette.Hex("7A76AE"),
                ambientGround = Palette.Hex("4A3038"), sunIntensity = 1.25f, stars = 0.15f
            };
            dusk.night = new DuskCycle.Look
            {
                top = Palette.Hex("14152E"), horizon = Palette.Hex("3A3560"), sun = Palette.Alpha(Palette.Hex("7C86C8"), 0.15f), ambientSky = Palette.Hex("454A80"),
                ambientGround = Palette.Hex("1E1C30"), sunIntensity = 0.3f, stars = 1f
            };
            dusk.Apply(sky, 0f);
            var sound = systems.AddComponent<SoundBoard>();
            sound.player = player;
            sound.playerVisual = player.GetComponent<PlayerVisual>();

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, Generated + "/Dusk Volume.asset");
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.value = TonemappingMode.ACES;
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.value = 0.45f;
            bloom.threshold.value = 1.1f;
            bloom.scatter.value = 0.65f;
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.value = 0.24f;
            vignette.color.value = Palette.Dusk;
            var grade = profile.Add<ColorAdjustments>(true);
            grade.postExposure.value = 0.35f;
            grade.saturation.value = 8f;
            grade.contrast.value = 5f;
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            var volume = new GameObject("Post Processing").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            var canvas = new GameObject("UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvas.AddComponent<GameUI>();
            new GameObject("Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        static Light PointLight(Transform parent, Vector3 at, float intensity, float range)
        {
            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.localPosition = at;
            light.type = LightType.Point;
            light.color = Palette.Ember;
            light.intensity = intensity;
            light.range = range;
            return light;
        }

        static void Beam(Transform parent, float radius, float height)
        {
            var m = new Shape(1);
            m.Beam(radius, height, 10);
            var go = Place("Beam", m, Vector3.zero, Quaternion.identity, "Beam");
            go.isStatic = false;
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            go.transform.SetParent(parent, false);
        }

        static void Sparks(Transform parent, float rate, float radius, float size, float speed)
        {
            var go = new GameObject("Sparks");
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var system = go.AddComponent<ParticleSystem>();
            var main = system.main;
            main.startColor = Palette.Ember;
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size * 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = system.emission;
            emission.rateOverTime = rate;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = radius;
            var fade = system.sizeOverLifetime;
            fade.enabled = true;
            fade.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 1, 1, 0));
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = Mat("Spark");
        }

        // ---- assets ----

        static float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

        static Material Mat(string key)
        {
            if (materials.TryGetValue(key, out var found)) return found;
            Material m;
            if (key is "Beam" or "Spark")
            {
                m = new Material(Shader.Find("EmberIsle/Glow"));
                m.SetColor("_Color", key == "Beam" ? Palette.Alpha(Palette.Ember * 1.2f, 0.32f) : Palette.Alpha(Palette.Ember * 3f, 1f));
                m.SetFloat("_Round", key == "Beam" ? 0f : 1f);
            }
            else if (key == "Water")
            {
                m = new Material(Shader.Find("EmberIsle/Water"));
                m.SetColor("_Shallow", Palette.Shallows);
                m.SetColor("_Deep", Palette.Water);
                m.SetColor("_Foam", Palette.Cream);
            }
            else if (key == "Grass Blades") m = new Material(Shader.Find("EmberIsle/Grass"));
            else
            {
                var soft = key != "EmberGlow";
                m = new Material(Shader.Find(soft ? "EmberIsle/Soft Lit" : "Universal Render Pipeline/Lit"));
                var color = key switch
                {
                    "EmberGlow" => Palette.Ember, "Land" => Color.white, "Moss Leaf" => Palette.Moss, "Leather" or "Trunk" => Palette.Wood, "Bedroll" => Palette.Moss, "Petal" => Palette.Cream,
                    _ => (Color)typeof(Palette).GetField(key).GetValue(null)
                };
                m.SetColor("_BaseColor", color);
                m.SetFloat("_Smoothness", 0.08f);
                if (soft)
                {
                    var leafy = key is "Pine" or "Leaf" or "Gold" or "Moss Leaf" or "Petal";
                    var worn = key is "Cloak" or "Cream" or "Skin" or "Dusk" or "Leather" or "Bedroll"; // the pattern is fixed in the world, so never on things that move
                    m.SetFloat("_Variation", worn ? 0f : leafy ? 0.3f : key == "Land" ? 0.16f : 0.2f);
                    m.SetFloat("_VariationScale", leafy ? 3.2f : key == "Land" ? 0.8f : 1.6f);
                    m.SetFloat("_Translucency", leafy ? 0.4f : 0f);
                    m.SetFloat("_Wind", leafy ? 0.09f : 0f);
                    m.SetFloat("_SeeThrough", leafy || key == "Trunk" ? 1f : 0f);
                }
                if (key == "EmberGlow")
                {
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    m.SetColor("_EmissionColor", Palette.Ember * 3.2f);
                }
            }
            m.enableInstancing = true;
            AssetDatabase.CreateAsset(m, $"{Generated}/{key}.mat");
            return materials[key] = m;
        }

        static Mesh Save(Shape shape, string label) => Save(shape.ToMesh(label));

        static Mesh Save(Mesh mesh)
        {
            if (meshFile == null) AssetDatabase.CreateAsset(mesh, meshFile = Generated + "/Meshes.asset");
            else AssetDatabase.AddObjectToAsset(mesh, meshFile);
            return mesh;
        }

        static GameObject Place(string label, Shape shape, Vector3 at, Quaternion rotation, params string[] mats) =>
            Instance(label, Save(shape, label), at, rotation, mats);

        static GameObject Instance(string label, Mesh mesh, Vector3 at, Quaternion rotation, params string[] mats)
        {
            var go = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer)) { isStatic = true };
            go.transform.SetParent(world);
            go.transform.SetPositionAndRotation(at, rotation);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterials = mats.Select(Mat).ToArray();
            return go;
        }

        static void Solid(GameObject go) => go.AddComponent<MeshCollider>();
    }

    /// Small mesh builder. Triangles are clockwise when seen from outside. Gentle angles are smoothed, sharp ones stay crisp.
    partial class Shape
    {
        readonly List<Vector3> vertices = new();
        readonly List<Vector2> uvs = new();
        readonly List<Color> colors = new();
        readonly List<int>[] triangles;

        /// Tint and sway for each new vertex. White, still, when null.
        public System.Func<Vector3, Color> Paint;

        public Shape(int subMeshes)
        {
            triangles = new List<int>[subMeshes];
            for (var i = 0; i < subMeshes; i++) triangles[i] = new List<int>();
        }

        public void Triangle(Vector3 a, Vector3 b, Vector3 c, int sub, float ua = 0, float ub = 0, float uc = 0)
        {
            if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-14f) return;
            foreach (var (p, v) in new[] { (a, ua), (b, ub), (c, uc) })
            {
                triangles[sub].Add(vertices.Count);
                vertices.Add(p);
                uvs.Add(new Vector2(0.5f, v));
                colors.Add(Paint?.Invoke(p) ?? Color.white);
            }
        }

        // Winds the triangle so it faces away from the given interior point.
        void Outward(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, int sub)
        {
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.sqrMagnitude < 1e-14f) return;
            if (Vector3.Dot(normal, a - inside) >= 0f) Triangle(a, b, c, sub);
            else Triangle(a, c, b, sub);
        }

        public void Box(Vector3 center, Vector3 size, Quaternion rotation, int sub)
        {
            var p = new Vector3[8];
            for (var i = 0; i < 8; i++)
                p[i] = center + rotation * Vector3.Scale(size * 0.5f, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1));
            int[,] faces = { { 0, 1, 3, 2 }, { 4, 5, 7, 6 }, { 0, 1, 5, 4 }, { 2, 3, 7, 6 }, { 0, 2, 6, 4 }, { 1, 3, 7, 5 } };
            for (var f = 0; f < 6; f++)
            {
                Outward(p[faces[f, 0]], p[faces[f, 1]], p[faces[f, 2]], center, sub);
                Outward(p[faces[f, 0]], p[faces[f, 2]], p[faces[f, 3]], center, sub);
            }
        }

        public void Frustum(Vector3 foot, float bottom, float top, float height, int sides, int sub, Quaternion? rotation = null)
        {
            var q = rotation ?? Quaternion.identity;
            Vector3 At(int i, float r, float y) => foot + q * new Vector3(Mathf.Cos(i * Mathf.PI * 2f / sides) * r, y, Mathf.Sin(i * Mathf.PI * 2f / sides) * r);
            Vector3 middle = foot + q * Vector3.up * (height * 0.5f), low = foot, high = foot + q * Vector3.up * height;
            for (var i = 0; i < sides; i++)
            {
                Vector3 a = At(i, bottom, 0), b = At(i + 1, bottom, 0), c = At(i + 1, top, height), d = At(i, top, height);
                Outward(a, b, c, middle, sub);
                Outward(a, c, d, middle, sub);
                Outward(low, a, b, middle, sub);
                Outward(high, c, d, middle, sub);
            }
        }

        public void Beam(float radius, float height, int sides)
        {
            Vector3 At(int i, float r, float y) => new(Mathf.Cos(i * Mathf.PI * 2f / sides) * r, y, Mathf.Sin(i * Mathf.PI * 2f / sides) * r);
            for (var i = 0; i < sides; i++)
            {
                Vector3 a = At(i, radius * 0.5f, 0), b = At(i + 1, radius * 0.5f, 0), c = At(i + 1, radius, height), d = At(i, radius, height);
                Triangle(a, b, c, 0, 0, 0, 1);
                Triangle(a, c, d, 0, 0, 1, 1);
            }
        }

        /// Surface of revolution. The profile holds (radius, height) and runs from the underside, up the outside, to the top.
        public void Lathe(Vector3 foot, Vector2[] profile, int sides, int sub, System.Func<int, float, float> scale = null)
        {
            Vector3 At(int ring, int i)
            {
                var a = i % sides * Mathf.PI * 2f / sides;
                var radius = profile[ring].x * (scale?.Invoke(ring, a) ?? 1f);
                return foot + new Vector3(Mathf.Cos(a) * radius, profile[ring].y, Mathf.Sin(a) * radius);
            }
            for (var ring = 0; ring < profile.Length - 1; ring++)
                for (var i = 0; i < sides; i++)
                {
                    Vector3 a = At(ring, i), b = At(ring, i + 1), c = At(ring + 1, i + 1), d = At(ring + 1, i);
                    Triangle(a, c, b, sub);
                    Triangle(a, d, c, sub);
                }
        }

        /// Ring lying in the rotated XY plane.
        public void Torus(Vector3 center, Vector2 radii, float tube, Quaternion rotation, int sub)
        {
            const int around = 28, across = 10;
            Vector3 Spine(int i) => new(Mathf.Cos(i % around * Mathf.PI * 2f / around) * radii.x, Mathf.Sin(i % around * Mathf.PI * 2f / around) * radii.y, 0);
            Vector3 At(int i, int j)
            {
                var s = Spine(i);
                var a = j % across * Mathf.PI * 2f / across;
                return center + rotation * (s + s.normalized * (Mathf.Cos(a) * tube) + Vector3.forward * (Mathf.Sin(a) * tube));
            }
            for (var i = 0; i < around; i++)
                for (var j = 0; j < across; j++)
                {
                    var inside = center + rotation * ((Spine(i) + Spine(i + 1)) * 0.5f);
                    Outward(At(i, j), At(i + 1, j), At(i + 1, j + 1), inside, sub);
                    Outward(At(i, j), At(i + 1, j + 1), At(i, j + 1), inside, sub);
                }
        }

        /// Round-ended, optionally tapered limb.
        public void Capsule(Vector3 from, Vector3 to, float r0, float r1, int sub)
        {
            const int sides = 14, cap = 5;
            var axis = (to - from).normalized;
            var turn = Quaternion.FromToRotation(Vector3.up, axis);
            var middle = (from + to) * 0.5f;
            var rings = new List<(Vector3 center, float radius)>();
            for (var i = 0; i <= cap; i++) { var a = i * Mathf.PI / 2f / cap; rings.Add((from - axis * (Mathf.Cos(a) * r0), Mathf.Sin(a) * r0)); }
            for (var i = 0; i <= cap; i++) { var a = i * Mathf.PI / 2f / cap; rings.Add((to + axis * (Mathf.Sin(a) * r1), Mathf.Cos(a) * r1)); }
            Vector3 At(int ring, int i)
            {
                var a = i % sides * Mathf.PI * 2f / sides;
                return rings[ring].center + turn * new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * rings[ring].radius;
            }
            for (var ring = 0; ring < rings.Count - 1; ring++)
                for (var i = 0; i < sides; i++)
                {
                    Outward(At(ring, i), At(ring, i + 1), At(ring + 1, i + 1), middle, sub);
                    Outward(At(ring, i), At(ring + 1, i + 1), At(ring + 1, i), middle, sub);
                }
        }

        /// Cloth hood open at the front, with a rolled rim and a soft trailing point at the back.
        public void Hood(Vector3 center, Vector3 radii, int sub)
        {
            const int around = 32, along = 14;
            const float opening = 62f * Mathf.Deg2Rad;
            Vector3 At(int i, int j)
            {
                var u = i % around * Mathf.PI * 2f / around;
                var t = j / (float)along;
                var v = Mathf.Lerp(opening, Mathf.PI, t);
                var p = new Vector3(Mathf.Cos(u) * Mathf.Sin(v) * radii.x, Mathf.Sin(u) * Mathf.Sin(v) * radii.y, Mathf.Cos(v) * radii.z);
                var tail = Mathf.Pow(Mathf.Clamp01((t - 0.5f) / 0.5f), 2f);
                return center + p + new Vector3(0, 0.1f * tail, -0.24f * tail);
            }
            for (var i = 0; i < around; i++)
                for (var j = 0; j < along; j++)
                {
                    Vector3 a = At(i, j), b = At(i + 1, j), c = At(i + 1, j + 1), d = At(i, j + 1);
                    Triangle(a, b, c, sub); Triangle(a, c, d, sub);
                    Triangle(a, c, b, sub); Triangle(a, d, c, sub); // lining
                }
            Torus(center + Vector3.forward * (Mathf.Cos(opening) * radii.z), new Vector2(Mathf.Sin(opening) * radii.x, Mathf.Sin(opening) * radii.y), 0.028f, Quaternion.identity, sub);
        }

        /// Rounded ellipsoid with smooth natural bumps.
        public void Lump(Vector3 center, Vector3 radii, int splits, float bumps, float frequency, float seed, int sub, float square = 1f)
        {
            var g = (1f + Mathf.Sqrt(5f)) / 2f;
            Vector3[] v =
            {
                new(-1, g, 0), new(1, g, 0), new(-1, -g, 0), new(1, -g, 0), new(0, -1, g), new(0, 1, g),
                new(0, -1, -g), new(0, 1, -g), new(g, 0, -1), new(g, 0, 1), new(-g, 0, -1), new(-g, 0, 1)
            };
            int[] t =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
            };
            Vector3 Point(Vector3 n)
            {
                // Powers below 1 push the ball towards a worn block.
                if (square < 1f) n = new Vector3(Mathf.Sign(n.x) * Mathf.Pow(Mathf.Abs(n.x), square), Mathf.Sign(n.y) * Mathf.Pow(Mathf.Abs(n.y), square), Mathf.Sign(n.z) * Mathf.Pow(Mathf.Abs(n.z), square));
                var q = n * frequency + Vector3.one * seed;
                var wave = Mathf.Sin(q.x + 1.7f * Mathf.Sin(q.y)) * 0.5f + Mathf.Sin(q.y * 1.3f + 1.4f * Mathf.Sin(q.z * 1.1f)) * 0.3f + Mathf.Sin(q.z * 1.7f + q.x) * 0.2f;
                return center + Vector3.Scale(n, radii) * (1f + wave * bumps);
            }
            void Split(Vector3 a, Vector3 b, Vector3 c, int depth)
            {
                if (depth == 0) { Outward(Point(a), Point(b), Point(c), center, sub); return; }
                Vector3 ab = (a + b).normalized, bc = (b + c).normalized, ca = (c + a).normalized;
                Split(a, ab, ca, depth - 1);
                Split(ab, b, bc, depth - 1);
                Split(ca, bc, c, depth - 1);
                Split(ab, bc, ca, depth - 1);
            }
            for (var i = 0; i < t.Length; i += 3) Split(v[t[i]].normalized, v[t[i + 1]].normalized, v[t[i + 2]].normalized, splits);
        }

        public Mesh ToMesh(string label, float smoothAngle = 48f)
        {
            // Average each corner's normal with neighbouring faces that meet it at a gentle angle.
            var corners = new Dictionary<Vector3Int, List<Vector3>>();
            var faces = new Vector3[vertices.Count];
            Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 5000f);
            for (var i = 0; i < vertices.Count; i += 3)
            {
                var normal = Vector3.Cross(vertices[i + 1] - vertices[i], vertices[i + 2] - vertices[i]) * 1e4f;
                for (var k = i; k < i + 3; k++)
                {
                    faces[k] = normal;
                    if (!corners.TryGetValue(Key(vertices[k]), out var list)) corners[Key(vertices[k])] = list = new List<Vector3>();
                    list.Add(normal);
                }
            }

            // Then share identical corners, which keeps the smooth meshes small.
            var welded = new Dictionary<(Vector3Int, Vector3Int, Vector2, Color), int>();
            var map = new int[vertices.Count];
            List<Vector3> outVertices = new(), outNormals = new();
            List<Vector2> outUvs = new();
            List<Color> outColors = new();
            var limit = Mathf.Cos(smoothAngle * Mathf.Deg2Rad);
            for (var i = 0; i < vertices.Count; i++)
            {
                var own = faces[i].normalized;
                var sum = Vector3.zero;
                foreach (var n in corners[Key(vertices[i])]) if (Vector3.Dot(n.normalized, own) >= limit) sum += n;
                var smooth = sum.normalized;
                var key = (Key(vertices[i]), Vector3Int.RoundToInt(smooth * 500f), uvs[i], colors[i]);
                if (!welded.TryGetValue(key, out var index))
                {
                    welded[key] = index = outVertices.Count;
                    outVertices.Add(vertices[i]);
                    outNormals.Add(smooth);
                    outUvs.Add(uvs[i]);
                    outColors.Add(colors[i]);
                }
                map[i] = index;
            }

            var mesh = new Mesh { name = label };
            if (outVertices.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(outVertices);
            mesh.SetNormals(outNormals);
            mesh.SetUVs(0, outUvs);
            mesh.SetColors(outColors);
            mesh.subMeshCount = triangles.Length;
            for (var i = 0; i < triangles.Length; i++) mesh.SetTriangles(triangles[i].Select(k => map[k]).ToList(), i);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
