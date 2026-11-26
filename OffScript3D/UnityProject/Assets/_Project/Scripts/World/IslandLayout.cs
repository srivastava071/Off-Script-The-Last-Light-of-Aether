using System.Collections.Generic;
using UnityEngine;

namespace OffScript.World
{
    /// <summary>
    /// The island's layout in metres, shared by the greybox builder, the route timer and the benchmark.
    /// Island coordinates: x = east, z = north, y = height above sea level (sea is at y = 0).
    /// Positions come from DESIGN.md §4 (2D map pixels × 0.8, north up).
    /// </summary>
    public static class IslandLayout
    {
        public readonly struct Place
        {
            public readonly string Id;
            public readonly string Name;
            public readonly Vector2 XZ;
            public readonly float Radius;   // "you are here" radius used by the route timer

            public Place(string id, string name, float x, float z, float radius)
            {
                Id = id; Name = name; XZ = new Vector2(x, z); Radius = radius;
            }
        }

        public readonly struct Path
        {
            public readonly string Id;
            public readonly string Name;
            public readonly Vector2[] Points;  // sampled polyline
            public readonly float HalfWidth;

            public Path(string id, string name, Vector2[] points, float halfWidth)
            {
                Id = id; Name = name; Points = points; HalfWidth = halfWidth;
            }
        }

        public const string Harbour = "harbour", Lighthouse = "lighthouse", Bridge = "bridge",
            Forest = "forest", Temple = "temple", Chamber = "chamber";

        public static readonly Place[] Places =
        {
            new Place(Harbour, "Abandoned Harbour", 152, 96, 30),
            new Place(Lighthouse, "Lighthouse", 104, 424, 22),
            new Place(Bridge, "Broken Bridge", 380, 144, 18),
            new Place(Forest, "Whispering Forest", 360, 392, 30),
            new Place(Temple, "Temple Entrance", 592, 256, 22),
            new Place(Chamber, "Flooded Chamber", 704, 424, 28),
        };

        // Coastline polygon (counter-clockwise doesn't matter; we use unsigned distance + inside test).
        // A small bay at the harbour so the piers reach the water.
        public static readonly Vector2[] Coast =
        {
            new Vector2(40, 80), new Vector2(60, 220), new Vector2(40, 400), new Vector2(90, 480),
            new Vector2(250, 500), new Vector2(450, 480), new Vector2(650, 500), new Vector2(800, 460),
            new Vector2(845, 320), new Vector2(805, 160), new Vector2(700, 50), new Vector2(520, 8),
            new Vector2(300, 18), new Vector2(225, 30), new Vector2(170, 62), new Vector2(110, 48),
        };

        // Heights (m) the land is pulled toward around each control point (inverse-distance weighted).
        public static readonly (Vector2 xz, float h)[] HeightControls =
        {
            (new Vector2(152, 96), 2f),     // harbour
            (new Vector2(104, 424), 55f),   // lighthouse cliff
            (new Vector2(150, 460), 50f),
            (new Vector2(60, 330), 45f),
            (new Vector2(380, 144), 25f),   // bridge, west side
            (new Vector2(430, 144), 25f),   // bridge, east side
            (new Vector2(360, 392), 20f),   // forest
            (new Vector2(260, 300), 16f),
            (new Vector2(280, 70), 10f),
            (new Vector2(70, 220), 14f),
            (new Vector2(592, 256), 30f),   // temple plateau
            (new Vector2(704, 424), 32f),   // chamber plateau
            (new Vector2(760, 250), 30f),
            (new Vector2(600, 440), 28f),
            (new Vector2(520, 120), 26f),
            (new Vector2(640, 110), 24f),
        };

        public const float RavineHalfWidth = 9f;      // 18 m wide at the top
        public const float RavineFloorAtBridge = 3f;  // ~22 m below the bridge deck (deeper looking with walls)
        public const float ChamberFloor = 4f;         // sunken hall floor, ~28 m below the plateau
        public const float ChamberRadius = 30f;
        public const float BridgeDeckHeight = 25.5f;

        public static readonly Vector2[] Ravine = Join(
            Bezier(new Vector2(440, -45), new Vector2(436, 10), new Vector2(420, 70), new Vector2(404, 144), 24),
            Bezier(new Vector2(404, 144), new Vector2(398, 200), new Vector2(418, 270), new Vector2(440, 325), 24));

        // The thorn wall closes the gap between the ravine head and the north coast.
        // The hidden forest trail is the only way through it.
        public static readonly Vector2 ThornWallStart = new Vector2(436, 300);
        public static readonly Vector2 ThornWallEnd = new Vector2(452, 520);

        public static readonly Path[] Paths =
        {
            new Path("cliff_stairs", "Cliff Stairs",
                Bezier(new Vector2(152, 96), new Vector2(120, 190), new Vector2(150, 300), new Vector2(104, 424), 40), 2.5f),
            new Path("coast_road", "Coast Road",
                Bezier(new Vector2(152, 96), new Vector2(230, 60), new Vector2(320, 100), new Vector2(388, 144), 30), 3f),
            new Path("forest_path", "Forest Path",
                Bezier(new Vector2(152, 96), new Vector2(220, 190), new Vector2(300, 300), new Vector2(360, 392), 36), 2.5f),
            new Path("bridge_east", "East Approach",
                Bezier(new Vector2(420, 144), new Vector2(500, 180), new Vector2(550, 220), new Vector2(592, 256), 24), 2.5f),
            new Path("forest_trail", "Hidden Forest Trail", Join(
                Bezier(new Vector2(360, 392), new Vector2(420, 410), new Vector2(470, 380), new Vector2(470, 330), 20),
                Bezier(new Vector2(470, 330), new Vector2(480, 290), new Vector2(540, 270), new Vector2(592, 256), 20)), 1.5f),
            new Path("temple_gate", "Temple Gate Tunnel",
                Bezier(new Vector2(592, 256), new Vector2(640, 320), new Vector2(670, 380), new Vector2(704, 424), 30), 3.5f),
        };

        public static Place GetPlace(string id)
        {
            foreach (var p in Places) if (p.Id == id) return p;
            throw new KeyNotFoundException(id);
        }

        public static Path GetPath(string id)
        {
            foreach (var p in Paths) if (p.Id == id) return p;
            throw new KeyNotFoundException(id);
        }

        // ---- geometry helpers ------------------------------------------------------------------------

        public static Vector2[] Bezier(Vector2 a, Vector2 b, Vector2 c, Vector2 d, int segments)
        {
            var pts = new Vector2[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments, u = 1 - t;
                pts[i] = u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d;
            }
            return pts;
        }

        public static Vector2[] Join(Vector2[] a, Vector2[] b)
        {
            var r = new Vector2[a.Length + b.Length - 1];
            a.CopyTo(r, 0);
            for (int i = 1; i < b.Length; i++) r[a.Length + i - 1] = b[i];
            return r;
        }

        /// <summary>Distance from p to a polyline; also returns the fraction (0..1) along it of the nearest point.</summary>
        public static float DistanceToPolyline(Vector2 p, Vector2[] line, out float along)
        {
            float best = float.MaxValue, total = 0, bestAt = 0;
            var lengths = new float[line.Length];
            for (int i = 1; i < line.Length; i++) { total += Vector2.Distance(line[i - 1], line[i]); lengths[i] = total; }
            for (int i = 1; i < line.Length; i++)
            {
                Vector2 a = line[i - 1], b = line[i], ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                float d = Vector2.Distance(p, a + ab * t);
                if (d < best) { best = d; bestAt = lengths[i - 1] + ab.magnitude * t; }
            }
            along = total > 0 ? bestAt / total : 0;
            return best;
        }

        public static float DistanceToPolyline(Vector2 p, Vector2[] line) => DistanceToPolyline(p, line, out _);

        public static bool InsidePolygon(Vector2 p, Vector2[] poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
                    p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            }
            return inside;
        }

        /// <summary>Positive inside the island, negative at sea, in metres from the coastline.</summary>
        public static float SignedCoastDistance(Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0, j = Coast.Length - 1; i < Coast.Length; j = i++)
            {
                Vector2 a = Coast[j], b = Coast[i], ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
            }
            return InsidePolygon(p, Coast) ? best : -best;
        }

        public static float PolylineLength(Vector2[] line)
        {
            float total = 0;
            for (int i = 1; i < line.Length; i++) total += Vector2.Distance(line[i - 1], line[i]);
            return total;
        }

        public static Vector3 ToWorld(Vector2 xz, float y) => new Vector3(xz.x, y, xz.y);
    }
}
