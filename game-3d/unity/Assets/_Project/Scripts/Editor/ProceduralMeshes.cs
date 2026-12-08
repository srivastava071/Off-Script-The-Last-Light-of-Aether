using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace OffScript.EditorTools
{
    /// <summary>Small mesh generators for the hero pieces (saved as assets so scenes and builds keep them).</summary>
    public static class ProceduralMeshes
    {
        const string Dir = "Assets/_Project/Art/Models/Generated";

        /// <summary>
        /// Surface of revolution around Y. <paramref name="profile"/> is (radius, height) from bottom to top.
        /// Each profile segment can go to its own submesh (for painted bands): bandOf(segmentIndex) → submesh.
        /// </summary>
        public static Mesh Lathe(string name, IList<Vector2> profile, int sides, int submeshes = 1, System.Func<int, int> bandOf = null)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>[submeshes];
            for (int s = 0; s < submeshes; s++) tris[s] = new List<int>();

            for (int seg = 0; seg < profile.Count - 1; seg++)
            {
                Vector2 a = profile[seg], b = profile[seg + 1];
                // Flat-shaded rings: duplicate vertices per segment for crisp stylized edges between bands.
                var slope = new Vector2(b.y - a.y, -(b.x - a.x)).normalized; // outward normal in (r, y)
                int start = verts.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float ang = i * Mathf.PI * 2 / sides;
                    var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                    verts.Add(dir * a.x + Vector3.up * a.y);
                    verts.Add(dir * b.x + Vector3.up * b.y);
                    var n = (dir * slope.x + Vector3.up * slope.y).normalized;
                    normals.Add(n); normals.Add(n);
                    uvs.Add(new Vector2(i / (float)sides * 4, a.y * 0.25f));
                    uvs.Add(new Vector2(i / (float)sides * 4, b.y * 0.25f));
                }
                int sub = bandOf != null ? Mathf.Clamp(bandOf(seg), 0, submeshes - 1) : 0;
                for (int i = 0; i < sides; i++)
                {
                    int v = start + i * 2;
                    tris[sub].AddRange(new[] { v, v + 1, v + 3, v, v + 3, v + 2 });
                }
            }
            var m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetNormals(normals);
            m.SetUVs(0, uvs);
            m.subMeshCount = submeshes;
            for (int s = 0; s < submeshes; s++) m.SetTriangles(tris[s], s);
            m.RecalculateBounds();
            return Save(m);
        }

        /// <summary>A flat gear: disc with square teeth, thickness along Y.</summary>
        public static Mesh Gear(string name, float radius, int teeth, float toothDepth, float thickness)
        {
            var outline = new List<Vector2>();
            int steps = teeth * 4;
            for (int i = 0; i < steps; i++)
            {
                float ang = i * Mathf.PI * 2 / steps;
                float r = (i % 4 == 0 || i % 4 == 1) ? radius + toothDepth : radius;
                outline.Add(new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r);
            }
            var verts = new List<Vector3>();
            var tris = new List<int>();
            float h = thickness / 2;
            // caps
            foreach (float y in new[] { h, -h })
            {
                int c = verts.Count;
                verts.Add(new Vector3(0, y, 0));
                foreach (var p in outline) verts.Add(new Vector3(p.x, y, p.y));
                for (int i = 0; i < outline.Count; i++)
                {
                    int a = c + 1 + i, b = c + 1 + (i + 1) % outline.Count;
                    if (y > 0) tris.AddRange(new[] { c, b, a }); else tris.AddRange(new[] { c, a, b });
                }
            }
            // rim
            for (int i = 0; i < outline.Count; i++)
            {
                var p0 = outline[i]; var p1 = outline[(i + 1) % outline.Count];
                int s = verts.Count;
                verts.Add(new Vector3(p0.x, h, p0.y)); verts.Add(new Vector3(p1.x, h, p1.y));
                verts.Add(new Vector3(p0.x, -h, p0.y)); verts.Add(new Vector3(p1.x, -h, p1.y));
                tris.AddRange(new[] { s, s + 1, s + 2, s + 1, s + 3, s + 2 });
            }
            var m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return Save(m);
        }

        /// <summary>Points along a hanging rope between a and b, sagging by <paramref name="sag"/> metres at the middle.</summary>
        public static Vector3[] Catenary(Vector3 a, Vector3 b, float sag, int segments)
        {
            var pts = new Vector3[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                pts[i] = Vector3.Lerp(a, b, t) + Vector3.down * sag * 4 * t * (1 - t);
            }
            return pts;
        }

        static Mesh Save(Mesh m)
        {
            Ensure(Dir);
            string path = $"{Dir}/{m.name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { EditorUtility.CopySerialized(m, existing); EditorUtility.SetDirty(existing); return existing; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static void Ensure(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int i = path.LastIndexOf('/');
            Ensure(path.Substring(0, i));
            AssetDatabase.CreateFolder(path.Substring(0, i), path.Substring(i + 1));
        }
    }
}
