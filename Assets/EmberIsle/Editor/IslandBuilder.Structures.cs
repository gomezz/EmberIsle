using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace EmberIsle.EditorTools
{
    /// Everything people built on the island: docks, the boat, the wreck and the ruin.
    public static partial class IslandBuilder
    {
        // Wear and tear has its own dice, so changing it never moves the trees.
        static System.Random wear;

        static float Worn(float a, float b) => a + (float)wear.NextDouble() * (b - a);

        static System.Func<Vector3, Color> Weathered(float dark = 0.8f, float light = 1.14f)
        {
            var tone = Shade(Worn(dark, light));
            return _ => tone;
        }

        static void Jetty(string label, Vector3 start, float yaw, int planks, params int[] missing)
        {
            var m = new Shape(2);
            for (var i = 0; i < planks; i++)
            {
                if (missing.Contains(i)) continue;
                m.Paint = Weathered();
                m.Slab(new Vector3(Range(-0.08f, 0.08f), 0, i), new Vector3(2.6f, 0.18f, 0.92f), Quaternion.Euler(0, Range(-3f, 3f), 0), 0.05f, 0, 0.012f, i * 2.3f);

                // Beams underneath, running on a little past the last plank wherever the jetty has broken.
                float before = i == 0 || missing.Contains(i - 1) ? Worn(0.5f, 0.7f) : 0.5f, after = i == planks - 1 || missing.Contains(i + 1) ? Worn(0.55f, 0.8f) : 0.5f;
                foreach (var x in new[] { -0.8f, 0.8f })
                    m.Tube(new[] { new Vector3(x, -0.17f, i - before), new Vector3(x, -0.17f, i + after) }, _ => 0.085f, 8, 0);

                if (i % 4 != 0) continue;
                foreach (var x in new[] { -1.2f, 1.2f })
                {
                    var tall = Worn(0.5f, 0.68f);
                    m.Paint = v => Shade(Mathf.Lerp(0.5f, 1.05f, Mathf.InverseLerp(-0.9f, -0.2f, v.y))); // darker where the tide reaches
                    m.Lathe(new Vector3(x, 0, i), new[]
                    {
                        new Vector2(0f, -2.8f), new Vector2(0.15f, -2.8f), new Vector2(0.145f, -0.6f), new Vector2(0.135f, tall - 0.08f),
                        new Vector2(0.105f, tall - 0.02f), new Vector2(0f, tall)
                    }, 14, 0, (_, a) => 1f + 0.04f * Mathf.Sin(a * 3f + i));
                    m.Paint = Weathered(0.75f, 0.95f);
                    for (var k = 0; k < 3; k++) m.Torus(new Vector3(x, 0.25f + k * 0.055f, i), Vector2.one * 0.145f, 0.03f, Quaternion.Euler(90, 0, 0), 1);
                }
            }
            Solid(Place(label, m, start, Quaternion.Euler(0, yaw, 0), "Wood", "Sand"));
        }

        static Boat RowingBoat(Vector3 at, Quaternion rotation)
        {
            const float length = 2.2f, beam = 0.86f, floor = 0.3f;
            const int along = 26, across = 18;
            var m = new Shape(2);

            // t runs stern to bow (-1..1), s from one rim under the keel to the other (-1..1).
            Vector3 Hull(float t, float s, float inset)
            {
                var width = Mathf.Max(0f, beam * Mathf.Pow(1f - Mathf.Pow(Mathf.Abs(t), 2.6f), 0.7f) - inset);
                var rim = 0.66f + 0.24f * t * t;
                var keel = -0.16f + 0.3f * Mathf.Pow(Mathf.Abs(t), 4f) + inset;
                var a = s * Mathf.PI / 2f;
                return new Vector3(width * Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(Mathf.Sin(a)), 0.75f), Mathf.Lerp(keel, rim, 1f - Mathf.Cos(a)), t * (length - inset));
            }
            Vector3 Inside(float t, float s)
            {
                var p = Hull(t, s, 0.06f);
                p.y = Mathf.Max(p.y, floor); // a flat floor, above the waterline
                return p;
            }

            for (var i = 0; i < along; i++)
                for (var j = 0; j < across; j++)
                {
                    float t0 = i * 2f / along - 1f, t1 = (i + 1) * 2f / along - 1f, s0 = j * 2f / across - 1f, s1 = (j + 1) * 2f / across - 1f;
                    var middle = new Vector3(0, 0.75f, (t0 + t1) * 0.5f * length * 0.8f);
                    m.Paint = v => Shade(Mathf.Lerp(0.55f, 1.05f, Mathf.InverseLerp(-0.1f, 0.5f, v.y)));
                    m.Quad(Hull(t0, s0, 0), Hull(t1, s0, 0), Hull(t1, s1, 0), Hull(t0, s1, 0), middle, false, 0);
                    m.Paint = _ => Shade(0.95f);
                    m.Quad(Inside(t0, s0), Inside(t1, s0), Inside(t1, s1), Inside(t0, s1), middle, true, 0);
                }
            m.Paint = _ => Shade(1.15f);
            foreach (var side in new[] { -1f, 1f })
                m.Tube(Enumerable.Range(0, along + 1).Select(i => Hull(i * 2f / along - 1f, side, 0.03f)).ToArray(), _ => 0.055f, 8, 0);
            foreach (var z in new[] { -0.75f, 0.55f })
                m.Slab(new Vector3(0, 0.52f, z), new Vector3(1.5f, 0.07f, 0.34f), Quaternion.identity, 0.03f, 1, 0.006f, z);
            m.Paint = _ => Shade(1f); // curled bow post, where the lantern hangs
            m.Tube(new[] { new Vector3(0, 0.6f, 2.1f), new Vector3(0, 1f, 2.24f), new Vector3(0, 1.35f, 2.24f), new Vector3(0, 1.5f, 2.13f), new Vector3(0, 1.47f, 2.02f) }, t => Mathf.Lerp(0.065f, 0.025f, t), 8, 0);
            foreach (var side in new[] { -1f, 1f }) m.Slab(new Vector3(side * 0.84f, 0.75f, -0.32f), new Vector3(0.09f, 0.12f, 0.16f), Quaternion.identity, 0.03f, 0); // oar rests

            // Not the "Wood" material: its grain is fixed in the world and would swim as the boat moves.
            var go = Place("Rowing Boat", m, at, rotation, "Leather", "Cream");
            Solid(go);
            go.AddComponent<Rigidbody>().isKinematic = true;
            var row = go.AddComponent<Boat>();
            foreach (var side in new[] { -1f, 1f })
            {
                var pivot = Joint(side < 0 ? "Left Oar" : "Right Oar", go.transform, new Vector3(side * 0.84f, 0.84f, -0.32f));
                var oar = new Shape(2) { Paint = _ => Shade(1.1f) };
                oar.Tube(new[] { new Vector3(side * -0.68f, 0, 0), new Vector3(side * 1.8f, 0, 0) }, _ => 0.028f, 8, 0);
                oar.Lump(new Vector3(side * Boat.BladeReach, 0, 0), new Vector3(0.33f, 0.02f, 0.12f), 2, 0f, 1f, 0f, 1);
                Part("Oar", oar, pivot, "Leather", "Cream");
                if (side < 0) row.leftOar = pivot; else row.rightOar = pivot;
            }
            foreach (var t in go.GetComponentsInChildren<Transform>()) { t.gameObject.layer = 2; t.gameObject.isStatic = false; }
            return row;
        }

        static void Shipwreck(Vector3 at, Quaternion rotation)
        {
            const int ribs = 8;
            var m = new Shape(2);
            float Z(float i) => -4.5f + i * 1.35f;

            // A point on the old hull: a runs from the keel (0) up to the rail (1).
            Vector3 Hull(float i, float side, float a)
            {
                var reach = 0.75f + 1.75f * Mathf.Sin((i + 0.8f) / (ribs + 0.8f) * Mathf.PI);
                return new Vector3(side * reach * Mathf.Sin(Mathf.Min(1f, a * 1.2f) * Mathf.PI / 2f), 0.15f + 2.5f * Mathf.Pow(a, 1.6f), Z(i));
            }

            m.Paint = Weathered(0.75f, 0.85f);
            m.Tube(new[] { new Vector3(0, 0.75f, -5.9f), new Vector3(0, 0.25f, -5f), new Vector3(0, 0.08f, -3f), new Vector3(0, 0.05f, 1f), new Vector3(0, 0.25f, 4.4f), new Vector3(0, 1.1f, 5.7f), new Vector3(0, 2.5f, 6.3f) }, t => Mathf.Lerp(0.27f, 0.17f, t), 10, 0);
            for (var i = 0; i < ribs; i++)
                foreach (var side in new[] { -1f, 1f })
                {
                    if (i == 5 || i == 2 && side > 0) { Rib(i, side, 0.38f); continue; } // snapped short: the ways in
                    Rib(i, side, Worn(0.8f, 1.05f));
                }

            void Rib(int i, float side, float top)
            {
                m.Paint = Weathered();
                m.Tube(Enumerable.Range(0, 9).Select(k => Hull(i, side, top * k / 8f)).ToArray(), t => Mathf.Lerp(0.16f, 0.09f, t), 8, 0);
            }

            // Planking still clinging to one side of the stern.
            for (var row = 0; row < 5; row++)
                for (var i = 0; i < 4; i++)
                {
                    if (row == 4 && i > 1 || row == 3 && i == 2 || row == 1 && i == 3) continue;
                    var a = 0.24f + row * 0.145f;
                    Vector3 from = Hull(i, -1, a), to = Hull(i + 1, -1, a);
                    var outward = (Hull(i + 0.5f, -1, a) - new Vector3(0, 1.9f, Z(i + 0.5f))).normalized;
                    m.Paint = Weathered(0.7f, 1.05f);
                    m.Slab((from + to) * 0.5f + outward * 0.13f, new Vector3(0.4f, 0.07f, Vector3.Distance(from, to) + Worn(0f, 0.25f)),
                        Quaternion.LookRotation(to - from, outward) * Quaternion.Euler(0, Worn(-3f, 3f), 0), 0.028f, 0, 0.012f, row * 7f + i);
                }

            // The leaning mast, its yard and a scrap of sail.
            var lean = Quaternion.Euler(16, 0, -15);
            Vector3 foot = new(0.3f, 0f, 0.6f), yard = foot + lean * Vector3.up * 5f;
            m.Paint = Weathered(0.9f, 1f);
            m.Tube(new[] { foot, foot + lean * Vector3.up * 3f, foot + lean * new Vector3(0.05f, 6.4f, 0) }, t => Mathf.Lerp(0.2f, 0.11f, t), 12, 0);
            var across = lean * Quaternion.Euler(0, 20, 9) * Vector3.right;
            m.Tube(new[] { yard - across * 1.9f, yard, yard + across * 1.5f }, t => 0.1f - 0.06f * Mathf.Abs(t - 0.5f), 8, 0);
            m.Paint = Weathered(0.8f, 0.9f);
            foreach (var k in new[] { -1f, 0f, 1f }) m.Torus(yard + lean * Vector3.up * (k * 0.07f), Vector2.one * 0.15f, 0.035f, lean * Quaternion.Euler(90, 0, 0), 1);
            Solid(Place("Shipwreck", m, at, rotation, "Wood", "Sand"));

            var sail = new Shape(1);
            const int wide = 14, down = 10;
            sail.Paint = v => new Color(1f, 1f, 1f, 1f - Mathf.Clamp01((yard.y - v.y) / 2f)); // the hem sways most
            var billow = Vector3.Cross(across, Vector3.up).normalized;
            Vector3 Cloth(int i, int j)
            {
                float u = i / (float)wide, v = j / (float)down;
                var drop = 1.5f + 0.35f * Mathf.Sin(u * 11f) + 0.22f * Mathf.Sin(u * 23f + 1f) - 0.7f * u;
                return yard + across * Mathf.Lerp(-1.75f, 1.2f, u) + Vector3.down * (0.06f + v * drop) + billow * (Mathf.Sin(v * Mathf.PI * 0.8f) * 0.35f + 0.06f * Mathf.Sin(u * 16f) * v);
            }
            for (var i = 0; i < wide; i++)
                for (var j = 0; j < down; j++)
                    foreach (var side in new[] { 1f, -1f })
                        sail.Quad(Cloth(i, j), Cloth(i + 1, j), Cloth(i + 1, j + 1), Cloth(i, j + 1), Cloth(i, j) + billow * side, false, 0);
            var cloth = Place("Torn Sail", sail, at, rotation, "Petal");
            cloth.isStatic = false;
        }

        static void RuinedArch(Vector3 at, Quaternion rotation)
        {
            var m = new Shape(3);
            var seed = 0f;
            void Block(Vector3 center, Vector3 size, Quaternion turn, int sub = 0, float round = 0.1f)
            {
                m.Paint = Weathered(0.82f, 1.1f);
                m.Slab(center, size, turn, round, sub, 0.035f, seed += 3.1f);
            }
            Quaternion Skew(float by) => Quaternion.Euler(Worn(-by, by), Worn(-by, by) * 1.5f, Worn(-by, by));

            foreach (var side in new[] { -1f, 1f })
            {
                for (var k = 0; k < 6; k++)
                    Block(new Vector3(side * 2.2f + Worn(-0.05f, 0.05f), -0.64f + k * 0.72f, Worn(-0.05f, 0.05f)), new Vector3(Worn(1.15f, 1.3f), 0.73f, Worn(1.3f, 1.48f)), Skew(1.4f));
                Block(new Vector3(side * 2.2f, 3.47f, 0), new Vector3(1.6f, 0.3f, 1.72f), Skew(0.8f), 1, 0.08f);
            }
            const int stones = 9;
            for (var i = 0; i < stones; i++) // wedge stones of the arch, the keystone standing proud
            {
                var angle = Mathf.Lerp(9f, 171f, i / (stones - 1f));
                var key = i == stones / 2;
                var turn = Quaternion.Euler(0, 0, angle);
                Block(new Vector3(0, 3.6f, 0) + turn * Vector3.right * (key ? 2.22f : 2.12f + Worn(-0.05f, 0.05f)), new Vector3(key ? 1.25f : 1f, 0.8f, key ? 1.6f : Worn(1.25f, 1.4f)), turn * Skew(1.2f), key ? 1 : 0);
            }

            // Side walls, crumbling away in steps.
            void Wall(float side, float reach, int courses, float yaw)
            {
                var swing = Quaternion.Euler(0, yaw, 0);
                for (var k = 0; k < courses; k++)
                    for (var x = 2.9f + (k % 2) * 0.35f; x < reach - k * 1.05f;)
                    {
                        var wide = Worn(0.85f, 1.25f);
                        Block(swing * new Vector3(side * (x + wide / 2f), -0.65f + k * 0.68f, Worn(-0.05f, 0.05f)), new Vector3(wide, 0.69f, Worn(0.95f, 1.1f)), swing * Skew(1.8f));
                        x += wide;
                    }
            }
            Wall(1f, 7.4f, 4, -4f);
            Wall(-1f, 7f, 3, 6f);
            foreach (var (p, size) in new[]
            {
                (new Vector3(-3.6f, 0.15f, 2.7f), new Vector3(1.2f, 0.75f, 1f)), (new Vector3(3.5f, 0.1f, -2.9f), new Vector3(1f, 0.7f, 1.2f)),
                (new Vector3(5.3f, 0.05f, 2.4f), new Vector3(1.1f, 0.7f, 0.9f)), (new Vector3(-5.4f, 0f, -2.6f), new Vector3(0.9f, 0.65f, 1f)), (new Vector3(-4.7f, 0f, 3.8f), new Vector3(0.7f, 0.5f, 0.6f))
            }) Block(p, size, Quaternion.Euler(Worn(-16, 16), Worn(0, 180), Worn(-16, 16)), Worn(0, 1) < 0.4f ? 1 : 0, 0.14f);

            m.Paint = null; // moss cushions
            foreach (var (p, r) in new[]
            {
                (new Vector3(-0.4f, 6.4f, 0.1f), new Vector3(0.65f, 0.12f, 0.5f)), (new Vector3(1.45f, 5.72f, -0.1f), new Vector3(0.5f, 0.1f, 0.45f)), (new Vector3(3.6f, 1.73f, -0.05f), new Vector3(0.36f, 0.09f, 0.34f)),
                (new Vector3(-3.75f, 1.05f, 0.35f), new Vector3(0.42f, 0.09f, 0.32f)), (new Vector3(-3.6f, 0.53f, 2.7f), new Vector3(0.45f, 0.1f, 0.38f)), (new Vector3(5.6f, 0.4f, 0.4f), new Vector3(0.7f, 0.1f, 0.4f))
            }) m.Lump(p, r, 3, 0.2f, 3f, p.x * 5f, 2);
            Solid(Place("Ruined Arch", m, at, rotation, "Stone", "Rock", "Moss"));

            var ivy = new Shape(1) { Paint = v => { var c = Shade(Mathf.Lerp(0.65f, 1.15f, Mathf.InverseLerp(0f, 4.5f, v.y))); c.a = 0.85f; return c; } };
            for (var i = 0; i < 16; i++) // climbing one pillar
            {
                var up = i / 15f;
                ivy.Lump(new Vector3(2.55f + 0.3f * Mathf.Sin(i * 2.1f) - up * 0.25f, up * 4.3f, 0.68f + 0.05f * Mathf.Sin(i * 1.3f)), new Vector3(0.36f, 0.33f, 0.14f) * Mathf.Lerp(1.15f, 0.65f, up), 2, 0.2f, 5f, i * 4f, 0);
            }
            Place("Ivy", ivy, at, rotation, "Moss Leaf");
        }

        // Weathered column with a grassy, gently rounded top. Its height matters: players jump between these.
        static GameObject ClimbingStone(Vector3 at, float height, int index)
        {
            var m = new Shape(2);
            float Lumpy(int ring, float a) => 1f + 0.035f * Mathf.Sin(a * 3f + index * 2f + ring * 0.3f) + 0.02f * Mathf.Sin(a * 7f + index);
            m.Paint = v => Shade(Mathf.Lerp(0.72f, 1.08f, Mathf.InverseLerp(0f, height, v.y)));
            m.Lathe(Vector3.zero, new[]
            {
                new Vector2(0f, -1f), new Vector2(1.66f, -1f), new Vector2(1.6f, 0f), new Vector2(1.46f, height * 0.35f), new Vector2(1.5f, height * 0.6f), new Vector2(1.38f, height - 0.3f), new Vector2(1.2f, height - 0.12f)
            }, 40, 0, Lumpy);
            m.Paint = null;
            m.Lathe(Vector3.zero, new[]
            {
                new Vector2(1.2f, height - 0.3f), new Vector2(1.46f, height - 0.26f), new Vector2(1.52f, height - 0.15f), new Vector2(1.45f, height - 0.05f), new Vector2(1.28f, height), new Vector2(0f, height)
            }, 40, 1, (ring, a) => Lumpy(4, a) + (ring is 1 or 2 ? 0.03f * Mathf.Sin(a * 11f) : 0f));
            var go = Place("Climbing Stone", m, at, Quaternion.Euler(0, index * 23, 0), "Rock", "Moss");
            Solid(go);
            return go;
        }
    }

    partial class Shape
    {
        /// Four corners, faced away from (or, flipped, towards) an interior point.
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, bool flip, int sub)
        {
            void Half(Vector3 p, Vector3 q, Vector3 r)
            {
                var away = Vector3.Dot(Vector3.Cross(q - p, r - p), (p + q + r) / 3f - inside) >= 0f;
                if (away != flip) Triangle(p, q, r, sub);
                else Triangle(p, r, q, sub);
            }
            Half(a, b, c);
            Half(a, c, d);
        }

        /// Box with rounded edges and, optionally, a slightly uneven worn surface.
        public void Slab(Vector3 center, Vector3 size, Quaternion rotation, float round, int sub, float wear = 0f, float seed = 0f)
        {
            var half = size * 0.5f;
            round = Mathf.Min(round, 0.9f * Mathf.Min(half.x, Mathf.Min(half.y, half.z)));
            var core = half - Vector3.one * round;

            List<float> Ticks(float h, float inner)
            {
                var list = new List<float> { -h, -h + round * 0.45f, -inner };
                var middles = Mathf.Clamp(Mathf.RoundToInt(inner * 2f / 0.45f), 1, 5);
                for (var i = 1; i < middles; i++) list.Add(Mathf.Lerp(-inner, inner, i / (float)middles));
                list.AddRange(new[] { inner, h - round * 0.45f, h });
                return list;
            }

            Vector3 Point(Vector3 p)
            {
                var inner = new Vector3(Mathf.Clamp(p.x, -core.x, core.x), Mathf.Clamp(p.y, -core.y, core.y), Mathf.Clamp(p.z, -core.z, core.z));
                var n = (p - inner).normalized;
                var q = inner + n * round;
                if (wear > 0f)
                {
                    var w = q * 4f + Vector3.one * seed;
                    q += n * (wear * (Mathf.Sin(w.x + 1.6f * Mathf.Sin(w.z * 1.2f)) * 0.6f + Mathf.Sin(w.y * 1.5f + w.z) * 0.4f));
                }
                return center + rotation * q;
            }

            for (var axis = 0; axis < 3; axis++)
            {
                int u = (axis + 1) % 3, v = (axis + 2) % 3;
                List<float> us = Ticks(half[u], core[u]), vs = Ticks(half[v], core[v]);
                foreach (var side in new[] { -1f, 1f })
                    for (var i = 0; i < us.Count - 1; i++)
                        for (var j = 0; j < vs.Count - 1; j++)
                        {
                            Vector3 At(int a, int b) { var p = Vector3.zero; p[axis] = side * half[axis]; p[u] = us[a]; p[v] = vs[b]; return Point(p); }
                            Quad(At(i, j), At(i + 1, j), At(i + 1, j + 1), At(i, j + 1), center, false, sub);
                        }
            }
        }

        /// Round beam, rope or timber following a path.
        public void Tube(IList<Vector3> path, System.Func<float, float> radius, int sides, int sub)
        {
            var rings = new Vector3[path.Count][];
            var across = Vector3.zero;
            for (var i = 0; i < path.Count; i++)
            {
                var along = (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                across = i == 0 ? Vector3.Cross(along, Mathf.Abs(along.y) < 0.9f ? Vector3.up : Vector3.right) : across - along * Vector3.Dot(across, along);
                across.Normalize();
                var other = Vector3.Cross(along, across);
                var r = radius(i / (path.Count - 1f));
                rings[i] = new Vector3[sides];
                for (var k = 0; k < sides; k++)
                {
                    var a = k * Mathf.PI * 2f / sides;
                    rings[i][k] = path[i] + (across * Mathf.Cos(a) + other * Mathf.Sin(a)) * r;
                }
            }
            for (var i = 0; i < path.Count - 1; i++)
            {
                var middle = (path[i] + path[i + 1]) * 0.5f;
                for (var k = 0; k < sides; k++)
                {
                    var next = (k + 1) % sides;
                    Quad(rings[i][k], rings[i][next], rings[i + 1][next], rings[i + 1][k], middle, false, sub);
                    if (i == 0) Outward(path[0], rings[0][k], rings[0][next], middle, sub);
                    if (i == path.Count - 2) Outward(path[^1], rings[^1][k], rings[^1][next], middle, sub);
                }
            }
        }
    }
}
