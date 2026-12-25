using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace EmberIsle.EditorTools
{
    /// The smaller islands across the water, each reached by boat.
    public static partial class IslandBuilder
    {
        class Isle
        {
            public string name;
            public Vector2 at, peak; // peak is an offset from the middle
            public float radius, seed, peakHeight, peakFlat, peakSpread;
            public Color grass, moss;
            public (string name, Vector2 offset)[] spots;

            public float Coast(float angle) => radius * (1f + 0.1f * Mathf.Sin(2f * angle + seed) + 0.07f * Mathf.Sin(3f * angle + seed * 2f) + 0.04f * Mathf.Sin(5f * angle + seed * 3f));

            public float Height(float x, float z)
            {
                float dx = x - at.x, dz = z - at.y, r = Mathf.Sqrt(dx * dx + dz * dz), coast = Coast(Mathf.Atan2(dz, dx));
                if (r > coast) return -1.8f - (r - coast) * 0.2f;
                var inland = coast - r;
                var hills = Mathf.SmoothStep(0f, 1f, (inland - 6f) / 7f);
                return -1.8f + 3.6f * Mathf.SmoothStep(0f, 1f, inland / 11f) + Mathf.PerlinNoise(x * 0.07f + 40f, z * 0.07f + 90f) * 1.6f * hills
                    + Mound(x, z, at + peak, peakHeight, peakFlat, peakSpread) * Mathf.SmoothStep(0f, 1f, (inland - 2f) / 8f);
            }
        }

        static readonly Isle[] Isles =
        {
            new()
            {
                name = "Pine Isle", at = new(-118, -14), radius = 27, seed = 1.3f, peak = new(-10, 8), peakHeight = 3.5f, peakFlat = 2f, peakSpread = 5f,
                grass = Palette.Moss, moss = Color.Lerp(Palette.Moss, Palette.Pine, 0.6f),
                spots = new[] { ("Campsite", new Vector2(3, 0)), ("Pine Knoll", new Vector2(-10, 8)), ("Quiet Cove", new Vector2(-6, -15)) }
            },
            new()
            {
                name = "Golden Isle", at = new(98, -68), radius = 25, seed = 4.1f, peak = new(3, -2), peakHeight = 3f, peakFlat = 3f, peakSpread = 5.5f,
                grass = Color.Lerp(Palette.Grass, Palette.Gold, 0.45f), moss = Palette.Grass,
                spots = new[] { ("Great Tree", new Vector2(0.5f, 1.5f)), ("Golden Meadow", new Vector2(-6, -13)), ("Sunny Shore", new Vector2(14.5f, 6)) }
            },
            new()
            {
                name = "Watch Isle", at = new(50, 118), radius = 23, seed = 2.6f, peak = new(1, 4), peakHeight = 5f, peakFlat = 4.5f, peakSpread = 4.5f,
                grass = Palette.Grass, moss = Color.Lerp(Palette.Grass, Palette.Stone, 0.35f),
                spots = new[] { ("Watchtower", new Vector2(1, 4)), ("Fallen Stones", new Vector2(-11, -5)), ("Far Shingle", new Vector2(12, 8)) }
            }
        };

        static void BuildIsles()
        {
            // Their own dice, so the first island stays exactly as it was.
            var before = random;
            foreach (var isle in Isles)
            {
                random = new System.Random((int)(isle.seed * 100f));
                (meadow, mossy) = (isle.grass, isle.moss);
                BuildLand(isle.name, isle.at, Mathf.CeilToInt(isle.radius * 1.2f) + 14, isle.Height);

                // A pier on the side facing home.
                var toHome = -isle.at.normalized;
                var shore = 0f;
                while (isle.Height(isle.at.x + toHome.x * shore, isle.at.y + toHome.y * shore) > 0.68f || shore < isle.radius * 0.5f) shore += 0.25f;
                var pier = isle.at + toHome * (shore - 0.6f);
                Jetty(isle.name + " Pier", new Vector3(pier.x, 0.75f, pier.y), Mathf.Atan2(toHome.x, toHome.y) * Mathf.Rad2Deg, 9);

                foreach (var (name, offset) in isle.spots) MakeSpot(name, Ground(isle.at + offset, 1.4f), offshore: true);
                var landmark = isle.at + isle.spots[0].offset;
                switch (isle.name)
                {
                    case "Pine Isle": Campsite(landmark); break;
                    case "Golden Isle": Tree(isle.at + isle.peak, 2.7f, Kind.Broadleaf, "Gold"); break;
                    default: Watchtower(landmark, Mathf.Atan2(toHome.x, toHome.y) * Mathf.Rad2Deg); break;
                }
                Plant(isle, landmark, pier);
            }
            random = before;
            (meadow, mossy) = (Palette.Grass, Palette.Moss);
        }

        static void Plant(Isle isle, Vector2 landmark, Vector2 pier)
        {
            var placed = new List<Vector2>();
            int trees = 0, rocks = 0, bushes = 0, flowers = 0;
            var (maxTrees, maxRocks, maxBushes, maxFlowers) = isle.name switch { "Pine Isle" => (46, 9, 7, 8), "Golden Isle" => (18, 7, 9, 40), _ => (9, 22, 9, 18) };
            for (var attempt = 0; attempt < 3000; attempt++)
            {
                var p = isle.at + new Vector2(Range(-1.2f, 1.2f), Range(-1.2f, 1.2f)) * isle.radius;
                var h = Height(p.x, p.y);
                if (h < 0.5f || Vector2.Distance(p, landmark) < 6.5f || Vector2.Distance(p, pier) < 5f) continue;
                if (isle.spots.Any(s => Vector2.Distance(isle.at + s.offset, p) < 3.2f) || placed.Any(q => Vector2.Distance(q, p) < 2.5f)) continue;
                var pick = random.NextDouble();
                if (h > 1.4f && trees < maxTrees && pick < 0.55)
                {
                    if (isle.name == "Golden Isle") Tree(p, Range(0.85f, 1.35f), Kind.Broadleaf, random.NextDouble() < 0.75 ? "Gold" : "Leaf");
                    else Tree(p, Range(0.85f, 1.5f), Kind.Pine);
                    trees++;
                }
                else if (rocks < maxRocks && pick < 0.7) { Rock(p, Range(0.4f, 1.3f)); rocks++; }
                else if (h > 1.3f && bushes < maxBushes && pick < 0.82) { Bush(p); bushes++; }
                else if (h > 1.2f && flowers < maxFlowers) { Flowers(p, flowers % 2 == 0); flowers++; }
                else continue;
                placed.Add(p);
            }
        }

        // Someone stopped here once: a tent, a cold fire and logs to sit on.
        static void Campsite(Vector2 fire)
        {
            var m = new Shape(3);
            for (var i = 0; i < 9; i++)
            {
                m.Paint = Weathered();
                m.Lump(Quaternion.Euler(0, i * 40f, 0) * Vector3.forward * 0.75f + Vector3.up * 0.06f, new Vector3(0.2f, 0.15f, 0.18f) * Worn(0.85f, 1.15f), 2, 0.2f, 3f, i * 3f, 1);
            }
            m.Paint = _ => Shade(0.35f); // charred
            for (var i = 0; i < 4; i++)
            {
                var log = Quaternion.Euler(-16, i * 90 + 20, 0) * Vector3.forward * 0.5f;
                m.Capsule(log + Vector3.up * 0.14f, -log * 0.4f + Vector3.up * 0.14f, 0.07f, 0.06f, 0);
            }
            foreach (var (from, to) in new[] { (new Vector3(-1.2f, 0.2f, 1.9f), new Vector3(0.9f, 0.2f, 2.2f)), (new Vector3(2.1f, 0.2f, 0.9f), new Vector3(2.2f, 0.2f, -1.1f)) })
            {
                m.Paint = Weathered();
                m.Tube(new[] { from, (from + to) * 0.5f + Vector3.up * 0.02f, to }, _ => 0.24f, 12, 0);
            }
            var camp = Place("Campsite", m, Ground(fire, 0.02f), Quaternion.identity, "Wood", "Rock", "Moss");
            Solid(camp);

            var spot = fire + new Vector2(-3.6f, -1.8f);
            var tent = new Shape(2);
            const float half = 1.25f, tall = 1.65f, length = 1.5f;
            const int folds = 10;
            Vector3 Cloth(float side, float along, float down) // sags a little between the poles
            {
                var sag = 0.12f * Mathf.Sin(along * Mathf.PI) * Mathf.Sin(down * Mathf.PI * 0.9f) + 0.09f * Mathf.Sin(along * Mathf.PI) * (1f - down);
                return new Vector3(side * down * half * (1f - 0.1f * Mathf.Sin(down * Mathf.PI)), tall * (1f - down) - sag, Mathf.Lerp(-length, length, along));
            }
            tent.Paint = v => Shade(Mathf.Lerp(0.72f, 1.05f, v.y / tall));
            foreach (var side in new[] { -1f, 1f })
                for (var i = 0; i < folds; i++)
                    for (var j = 0; j < folds; j++)
                    {
                        float a = i / (float)folds, b = (i + 1f) / folds, c = j / (float)folds, d = (j + 1f) / folds;
                        foreach (var flip in new[] { false, true })
                            tent.Quad(Cloth(side, a, c), Cloth(side, b, c), Cloth(side, b, d), Cloth(side, a, d), new Vector3(0, 0.3f, 0), flip, 0);
                    }
            for (var i = 0; i < 2; i++) // closed at the back
                tent.Quad(new Vector3(0, tall, -length), new Vector3(-half, 0, -length), new Vector3(0, 0, -length), new Vector3(half, 0, -length), Vector3.zero, i == 1, 0);
            tent.Paint = null;
            foreach (var z in new[] { -length, length }) tent.Tube(new[] { new Vector3(0, -0.3f, z), new Vector3(0, tall + 0.18f, z) }, _ => 0.035f, 8, 1);
            Solid(Place("Tent", tent, Ground(spot, -0.05f), Quaternion.Euler(0, 65, 0), "Cream", "Wood"));
        }

        // A round tower, broken open, with a doorway facing the pier.
        static void Watchtower(Vector2 at, float doorway)
        {
            var m = new Shape(3);
            const int around = 14;
            const float radius = 3f;
            var seed = 0f;
            for (var course = 0; course < 9; course++)
                for (var i = 0; i < around; i++)
                {
                    var angle = (i + (course % 2) * 0.5f) * 360f / around;
                    var fromDoor = Mathf.Abs(Mathf.DeltaAngle(angle, 0f));
                    if (course < 5 && fromDoor < 30f) continue;
                    // The wall has fallen away on one side.
                    var stands = 6.4f + 2.6f * Mathf.Sin((angle - 60f) * Mathf.Deg2Rad) + Mathf.Sin(angle * 0.17f) * 0.6f;
                    if (course > stands) continue;
                    var turn = Quaternion.Euler(0, angle, 0);
                    m.Paint = Weathered(0.8f, 1.1f);
                    m.Slab(turn * Vector3.forward * radius + Vector3.up * (-0.35f + course * 0.62f), new Vector3(2f * Mathf.PI * radius / around + 0.12f, 0.64f, Worn(0.72f, 0.82f)),
                        turn * Quaternion.Euler(Worn(-1.5f, 1.5f), Worn(-2f, 2f), Worn(-1.5f, 1.5f)), 0.09f, 0, 0.03f, seed += 3.1f);
                }
            m.Paint = Weathered(0.85f, 0.95f);
            m.Slab(Quaternion.identity * new Vector3(0, 2.76f, radius), new Vector3(3.5f, 0.42f, 0.95f), Quaternion.Euler(0, 0, 1.5f), 0.1f, 1, 0.03f, 9f); // lintel
            for (var i = 0; i < 9; i++) // rubble below the broken side
            {
                m.Paint = Weathered(0.8f, 1.05f);
                var p = Quaternion.Euler(0, 235f + i * 13f, 0) * Vector3.forward * Worn(4.6f, 6.8f);
                p.y = LocalGround(at, doorway, p) + 0.12f;
                m.Slab(p, new Vector3(Worn(0.6f, 1.2f), Worn(0.5f, 0.7f), Worn(0.6f, 0.9f)), Quaternion.Euler(Worn(-18, 18), Worn(0, 180), Worn(-18, 18)), 0.12f, 0, 0.03f, i * 5f);
            }
            m.Paint = null;
            for (var i = 0; i < 6; i++) m.Lump(Quaternion.Euler(0, 150f + i * 33f, 0) * Vector3.forward * 3.38f + Vector3.up * (0.3f + 0.35f * (i % 3)), new Vector3(0.42f, 0.4f, 0.1f), 2, 0.2f, 4f, i * 5f, 2);
            Solid(Place("Watchtower", m, Ground(at), Quaternion.Euler(0, doorway, 0), "Stone", "Rock", "Moss"));
        }

        static float LocalGround(Vector2 at, float yaw, Vector3 local)
        {
            var p = Quaternion.Euler(0, yaw, 0) * local;
            return Height(at.x + p.x, at.y + p.z) - Height(at.x, at.y);
        }
    }
}
