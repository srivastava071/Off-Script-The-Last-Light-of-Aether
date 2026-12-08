using System.Collections.Generic;
using OffScript.Core;
using OffScript.Environment;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace OffScript.EditorTools
{
    /// <summary>
    /// Phase 4: adds the living atmosphere to the dressed Island scene — procedural sky, the storm wall, the barrier
    /// shimmer, the lighthouse beam, rain, the crystal's pulse and the StormController that drives them.
    /// Menu: Off Script → Add Atmosphere (Storm). Run after the art pass.
    /// </summary>
    public static class IslandAtmosphereBuilder
    {
        const string MatDir = "Assets/_Project/Art/Materials/Environment";
        const string MeshDir = "Assets/_Project/Art/Models/Generated";
        static readonly Vector3 Centre = new Vector3(440, 0, 250);

        [MenuItem("Off Script/Add Atmosphere (Storm)")]
        public static string Run()
        {
            var old = GameObject.Find("Atmosphere");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("Atmosphere").transform;
            var log = new List<string>();

            // Sky.
            var sky = Mat("Sky_Procedural", Shader.Find("Skybox/Procedural"));
            sky.SetFloat("_SunDisk", 2);
            sky.SetFloat("_SunSize", 0.05f);
            sky.SetColor("_GroundColor", new Color(0.35f, 0.38f, 0.42f));
            RenderSettings.skybox = sky;

            // Storm wall: a 150° arc of cloud to the east, radius and opacity driven by the storm.
            var wall = new GameObject("StormWall", typeof(MeshFilter), typeof(MeshRenderer));
            wall.transform.SetParent(root);
            wall.GetComponent<MeshFilter>().sharedMesh = Arc("StormWallArc", -75, 75, 64);
            var wallMat = Mat("StormWall", Shader.Find("OffScript/StormWall"));
            wall.GetComponent<MeshRenderer>().sharedMaterial = wallMat;
            wall.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            wall.transform.position = new Vector3(Centre.x, -30, Centre.z);
            wall.transform.localScale = new Vector3(1150, 480, 1150);
            log.Add("storm wall");

            // Barrier: a faint shimmering curtain around the coast.
            var barrier = new GameObject("BarrierShimmer", typeof(MeshFilter), typeof(MeshRenderer));
            barrier.transform.SetParent(root);
            barrier.GetComponent<MeshFilter>().sharedMesh = Ring("BarrierRing", 96);
            var barrierMat = Mat("BarrierGlow", Shader.Find("OffScript/Glow"));
            barrierMat.SetColor("_Color", new Color(0.45f, 0.9f, 1f));
            barrierMat.SetFloat("_Intensity", 0.06f);
            barrierMat.SetFloat("_LengthFade", 1f);
            barrierMat.SetFloat("_EdgeSoftness", 0.4f);
            barrierMat.SetFloat("_NoiseScale", 6f);
            barrierMat.SetFloat("_NoiseSpeed", 0.15f);
            barrier.GetComponent<MeshRenderer>().sharedMaterial = barrierMat;
            barrier.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            barrier.transform.position = new Vector3(Centre.x, -5, Centre.z);
            barrier.transform.localScale = new Vector3(480, 140, 330);
            log.Add("barrier");

            // Lighthouse beam (off until the beacon is lit).
            var lhRoot = GameObject.Find("Art/Lighthouse").transform;
            var pivot = new GameObject("BeamPivot").transform;
            pivot.SetParent(lhRoot, false);
            pivot.localPosition = new Vector3(0, 30.3f, 0);
            var beamMat = Mat("BeamGlow", Shader.Find("OffScript/Glow"));
            beamMat.SetColor("_Color", new Color(1f, 0.88f, 0.6f));
            beamMat.SetFloat("_Intensity", 0.9f);
            beamMat.SetFloat("_LengthFade", 1f);
            beamMat.SetFloat("_EdgeSoftness", 2.5f);
            beamMat.SetFloat("_NoiseScale", 0f);
            var cone = Cone("BeamCone", 0.5f, 10f, 160f, 24);
            var beams = new List<Renderer>();
            foreach (float yaw in new[] { 0f, 180f })
            {
                var b = new GameObject("Beam", typeof(MeshFilter), typeof(MeshRenderer));
                b.transform.SetParent(pivot, false);
                b.transform.localRotation = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(92, 0, 0);
                b.GetComponent<MeshFilter>().sharedMesh = cone;
                var r = b.GetComponent<MeshRenderer>();
                r.sharedMaterial = beamMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.enabled = false;
                beams.Add(r);
            }
            var lampGo = new GameObject("LampLight");
            lampGo.transform.SetParent(pivot, false);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point; lamp.range = 70; lamp.color = new Color(1f, 0.85f, 0.6f); lamp.intensity = 0; lamp.enabled = false;
            var beam = pivot.gameObject.AddComponent<LighthouseBeam>();
            beam.beams = beams.ToArray();
            beam.lamp = lamp;
            var lampRoom = lhRoot.Find("LampRoom");
            if (lampRoom != null) beam.lampGlass = lampRoom.GetComponent<Renderer>();
            log.Add("lighthouse beam");

            // Crystal pulse.
            var crystal = GameObject.Find("Greybox/Area_Chamber/SunCrystal");
            var crystalLight = GameObject.Find("Greybox/Area_Chamber/CrystalLight");
            if (crystal != null && crystalLight != null)
            {
                var pulse = crystalLight.AddComponent<GlowPulse>();
                pulse.pulseLight = crystalLight.GetComponent<Light>();
                pulse.emissive = crystal.GetComponent<Renderer>();
                log.Add("crystal pulse");
            }

            // Rain.
            var weather = new GameObject("Weather").AddComponent<RainController>();
            weather.transform.SetParent(root);
            weather.rainMaterial = RainMaterial();
            log.Add("rain");

            // The controller.
            var storm = new GameObject("StormController").AddComponent<StormController>();
            storm.transform.SetParent(root);
            storm.sun = RenderSettings.sun != null ? RenderSettings.sun : GameObject.Find("Sun").GetComponent<Light>();
            storm.volume = Object.FindFirstObjectByType<Volume>();
            storm.sea = GameObject.Find("Sea").GetComponent<Renderer>();
            storm.stormWall = wall.GetComponent<Renderer>();
            storm.barrier = barrier.GetComponent<Renderer>();
            storm.beam = beam;
            storm.rain = weather;
            storm.skyboxTemplate = sky;
            storm.islandCentre = Centre;

            // Quality hook + a far enough camera for the storm wall.
            var tools = GameObject.Find("DebugTools");
            if (tools != null && tools.GetComponent<QualityApplierHook>() == null) tools.AddComponent<QualityApplierHook>();
            if (Camera.main != null) Camera.main.farClipPlane = 1700;
            var vcam = Object.FindFirstObjectByType<CinemachineCamera>();
            if (vcam != null) { var lens = vcam.Lens; lens.FarClipPlane = 1700; vcam.Lens = lens; }
            log.Add("storm controller");

            AssetDatabase.SaveAssets();
            return "atmosphere: " + string.Join(", ", log);
        }

        // ------------------------------------------------------------------ meshes

        /// <summary>Vertical band on a unit circle around Y between two angles (0° = +X, east). uv.x along, uv.y up.</summary>
        static Mesh Arc(string name, float fromDeg, float toDeg, int segments)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = Mathf.Deg2Rad * Mathf.Lerp(fromDeg, toDeg, i / (float)segments);
                var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v.Add(p); v.Add(p + Vector3.up);
                uv.Add(new Vector2(i / (float)segments, 0)); uv.Add(new Vector2(i / (float)segments, 1));
                if (i > 0) { int s = i * 2; t.AddRange(new[] { s - 2, s - 1, s, s - 1, s + 1, s }); }
            }
            return Save(Build(name, v, uv, t));
        }

        static Mesh Ring(string name, int segments) => Arc(name, 0, 360, segments);

        /// <summary>Cone along +Y from radius r0 at the apex end to r1 at length L. uv.y 0 at the lamp, 1 at the far end.</summary>
        static Mesh Cone(string name, float r0, float r1, float length, int sides)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2 / sides;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v.Add(d * r0); v.Add(d * r1 + Vector3.up * length);
                uv.Add(new Vector2(i / (float)sides, 0)); uv.Add(new Vector2(i / (float)sides, 1));
                if (i > 0) { int s = i * 2; t.AddRange(new[] { s - 2, s - 1, s, s - 1, s + 1, s }); }
            }
            return Save(Build(name, v, uv, t));
        }

        static Mesh Build(string name, List<Vector3> v, List<Vector2> uv, List<int> t)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static Mesh Save(Mesh m)
        {
            string path = $"{MeshDir}/{m.name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { EditorUtility.CopySerialized(m, existing); EditorUtility.SetDirty(existing); return existing; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // ------------------------------------------------------------------ materials

        static Material Mat(string name, Shader shader)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != shader) m.shader = shader;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material RainMaterial()
        {
            // A soft vertical streak, transparent, unlit.
            const int w = 8, h = 64;
            string texPath = "Assets/_Project/Art/Textures/Generated/RainStreak.asset";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            bool isNew = tex == null;
            if (isNew) tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "RainStreak" };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float across = 1 - Mathf.Abs((x + 0.5f) / w * 2 - 1);
                float along = Mathf.Sin((y + 0.5f) / h * Mathf.PI);
                tex.SetPixel(x, y, new Color(1, 1, 1, across * across * along));
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(true);
            if (isNew) AssetDatabase.CreateAsset(tex, texPath); else EditorUtility.SetDirty(tex);

            var m = Mat("Rain", Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", new Color(0.85f, 0.9f, 1f, 0.5f));
            m.SetFloat("_Surface", 1);
            m.SetFloat("_Blend", 0);
            m.SetFloat("_ZWrite", 0);
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetOverrideTag("RenderType", "Transparent");
            return m;
        }
    }
}
