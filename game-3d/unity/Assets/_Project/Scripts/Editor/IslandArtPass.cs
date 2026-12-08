using System.Collections.Generic;
using System.Linq;
using OffScript.Characters;
using OffScript.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OffScript.EditorTools
{
    /// <summary>
    /// Phase 3 environment art. Runs after the greybox builder on the open Island scene and dresses it:
    /// stylized terrain textures and grass, water, real trees (with cheap LOD stand-ins), rocks, bushes,
    /// the harbour, the lighthouse, the rope bridge, the temple and the chamber.
    /// Gameplay geometry is untouched: greybox blocks keep their colliders and only lose their renderers,
    /// so routes, barriers and the route report stay valid.
    /// Menu: Off Script → Dress Island (Art Pass).
    /// </summary>
    public static class IslandArtPass
    {
        const string Nature = "Assets/ThirdParty/Quaternius/Nature";
        const string Pirate = "Assets/ThirdParty/Quaternius/Pirate";
        const string Haven = "Assets/ThirdParty/PolyHaven/Textures";
        const string MatDir = "Assets/_Project/Art/Materials/Environment";
        const string TexDir = "Assets/_Project/Art/Textures/Generated";
        const string PrefabDir = "Assets/_Project/Prefabs/Environment";

        static System.Random _rng;
        static readonly Dictionary<string, Material> _mats = new Dictionary<string, Material>();
        static Transform _art;

        [MenuItem("Off Script/Dress Island (Art Pass)")]
        public static string Run()
        {
            if (Object.FindFirstObjectByType<GreyboxToggles>() == null) return "Open the Island scene first.";
            Ensure(MatDir); Ensure(TexDir); Ensure(PrefabDir);
            _rng = new System.Random(11);
            _mats.Clear();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var log = new List<string>();

            EnableDepthTexture();
            RemapModelMaterials();
            var old = GameObject.Find("Art");
            if (old != null) Object.DestroyImmediate(old);
            _art = new GameObject("Art") { isStatic = true }.transform;

            log.Add(DressTerrain());
            log.Add(DressWater());
            log.Add(DressTrees());
            log.Add(DressRocksAndPlants());
            log.Add(DressThornWall());
            log.Add(DressHarbour());
            log.Add(DressLighthouse());
            log.Add(DressBridge());
            log.Add(DressTemple());
            log.Add(DressChamber());
            TuneAtmosphere();

            AssetDatabase.SaveAssets();
            log.Add($"art pass {sw.ElapsedMilliseconds} ms");
            return string.Join("\n", log);
        }

        // ================================================================ materials

        static void EnableDepthTexture()
        {
            // The water shader reads scene depth for shoreline foam and depth colour.
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                asset.supportsCameraDepthTexture = true;
                EditorUtility.SetDirty(asset);
            }
        }

        static Material Lit(string name, Texture2D tex, Color tint, float smooth = 0.1f, Texture2D normal = null, float normalScale = 1f)
        {
            string key = "lit:" + name;
            if (_mats.TryGetValue(key, out var cached)) return cached;
            var m = LoadOrCreate(name, GraphicsSettings.currentRenderPipeline.defaultMaterial.shader);
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", smooth);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", normalScale); m.EnableKeyword("_NORMALMAP"); }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return _mats[key] = m;
        }

        /// <summary>Two-sided alpha-cutout material for leaves, grass and flowers.</summary>
        static Material Foliage(string name, Texture2D tex, Color tint)
        {
            string key = "fol:" + name;
            if (_mats.TryGetValue(key, out var cached)) return cached;
            // OffScript/Foliage: cutout, two-sided, soft lighting, and wind sway from the storm controller.
            var m = LoadOrCreate(name, Shader.Find("OffScript/Foliage"));
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Cutoff", 0.45f);
            float wind = name == "Grass" ? 1f : name == "Flowers" ? 0.8f : name == "Leaves" ? 0.45f : 0.22f;
            m.SetFloat("_WindAmount", wind);
            m.SetFloat("_Translucency", name.StartsWith("Leaves") ? 0.35f : 0.2f);
            m.doubleSidedGI = true;
            m.renderQueue = (int)RenderQueue.AlphaTest;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return _mats[key] = m;
        }

        static Material Emissive(string name, Color baseColor, Color emission)
        {
            var m = Lit(name, null, baseColor, 0.6f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Water(string name, Color shallow, Color deep, float depthRange, float waveHeight, float foam, Vector4 flow)
        {
            var m = LoadOrCreate(name, Shader.Find("OffScript/StylizedWater"));
            m.SetColor("_ShallowColor", shallow);
            m.SetColor("_DeepColor", deep);
            m.SetFloat("_DepthRange", depthRange);
            m.SetFloat("_WaveHeight", waveHeight);
            m.SetFloat("_FoamDistance", foam);
            m.SetVector("_FlowDir", flow);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material LoadOrCreate(string name, Shader shader)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != shader) m.shader = shader;
            return m;
        }

        static Texture2D T(string dir, string name) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{name}.png") ??
            AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{name}.jpg");

        /// <summary>Point every Quaternius model's embedded materials at our URP materials (persisted in the .meta).</summary>
        static void RemapModelMaterials()
        {
            var nature = new Dictionary<string, Material>
            {
                ["Bark_NormalTree"] = Lit("Bark_NormalTree", T(Nature + "/Textures", "Bark_NormalTree"), Color.white, 0.05f, T(Nature + "/Textures", "Bark_NormalTree_Normal")),
                ["Bark_DeadTree"] = Lit("Bark_DeadTree", T(Nature + "/Textures", "Bark_DeadTree"), Color.white, 0.05f, T(Nature + "/Textures", "Bark_DeadTree_Normal")),
                ["Bark_TwistedTree"] = Lit("Bark_TwistedTree", T(Nature + "/Textures", "Bark_TwistedTree"), Color.white, 0.05f, T(Nature + "/Textures", "Bark_TwistedTree_Normal")),
                // The plain leaf textures are greyscale (the "_C" ones are the autumn colourway): tint them green.
                ["Leaves_NormalTree"] = Foliage("Leaves_NormalTree", T(Nature + "/Textures", "Leaves_NormalTree"), new Color(0.50f, 0.74f, 0.27f)),
                ["Leaves_TwistedTree"] = Foliage("Leaves_TwistedTree", T(Nature + "/Textures", "Leaves_TwistedTree"), new Color(0.56f, 0.78f, 0.30f)),
                ["Leaves_Pine"] = Foliage("Leaves_Pine", T(Nature + "/Textures", "Leaf_Pine"), new Color(0.26f, 0.48f, 0.27f)),
                ["Leaves"] = Foliage("Leaves", T(Nature + "/Textures", "Leaves"), new Color(0.42f, 0.66f, 0.24f)),
                ["Grass"] = Foliage("Grass", T(Nature + "/Textures", "Grass"), Color.white),
                ["Flowers"] = Foliage("Flowers", T(Nature + "/Textures", "Flowers"), Color.white),
                ["Mushrooms"] = Lit("Mushrooms", T(Nature + "/Textures", "Mushrooms"), Color.white),
                ["PathRocks"] = Lit("PathRocks", T(Nature + "/Textures", "PathRocks_Diffuse"), Color.white),
                ["Rocks"] = Lit("Rocks", T(Nature + "/Textures", "Rocks_Diffuse"), Color.white, 0.1f),
            };
            Remap(Nature + "/Models", nature);
            var pirate = new Dictionary<string, Material>
            {
                ["Atlas"] = Lit("PirateAtlas", T(Pirate, "Atlas_Pirate"), Color.white, 0.1f),
                ["Window"] = Emissive("PirateWindow", new Color(0.25f, 0.22f, 0.15f), new Color(0.9f, 0.6f, 0.25f) * 0.6f),
            };
            Remap(Pirate, pirate);
        }

        static void Remap(string folder, Dictionary<string, Material> map)
        {
            foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(g);
                var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                bool changed = false;
                foreach (var src in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name).ToList())
                {
                    if (!map.TryGetValue(src, out var target)) continue;
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), src);
                    var existing = mi.GetExternalObjectMap();
                    if (existing.TryGetValue(id, out var cur) && cur == target) continue;
                    mi.AddRemap(id, target);
                    changed = true;
                }
                if (changed) mi.SaveAndReimport();
            }
        }

        static GameObject Model(string folder, string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{folder}/{name}.fbx");

        // ================================================================ terrain

        static string DressTerrain()
        {
            var terrain = Terrain.activeTerrain;
            var td = terrain.terrainData;

            var grass = Stylize("Art_Grass", T(Haven, "leafy_grass_diff_1k"), new Color(0.33f, 0.52f, 0.18f), new Color(0.58f, 0.74f, 0.30f));
            var rock = Stylize("Art_Rock", T(Haven, "rock_face_03_diff_1k"), new Color(0.38f, 0.37f, 0.38f), new Color(0.66f, 0.64f, 0.60f));
            var sand = Stylize("Art_Sand", T(Haven, "coast_sand_01_diff_1k"), new Color(0.80f, 0.72f, 0.54f), new Color(0.95f, 0.89f, 0.72f));
            var path = Stylize("Art_Path", T(Haven, "dirt_floor_diff_1k"), new Color(0.50f, 0.40f, 0.27f), new Color(0.70f, 0.58f, 0.40f));
            var layers = new[]
            {
                Layer("Art_Grass", grass, T(Haven, "leafy_grass_nor_gl_1k"), 7f),
                Layer("Art_Rock", rock, T(Haven, "rock_face_03_nor_gl_1k"), 9f),
                Layer("Art_Sand", sand, T(Haven, "coast_sand_01_nor_gl_1k"), 6f),
                Layer("Art_Path", path, T(Haven, "dirt_floor_nor_gl_1k"), 3.5f),
            };
            td.terrainLayers = layers;   // same order as the greybox layers: the painted weights carry over

            // Grass and flowers as instanced terrain details (cheap, drawn only near the camera).
            var protos = new[]
            {
                DetailProto("Grass_Common_Short", 0.9f, 1.3f),
                DetailProto("Grass_Wispy_Short", 0.8f, 1.2f),
                DetailProto("Flower_3_Group", 0.6f, 0.9f),
                DetailProto("Clover_1", 0.7f, 1.0f),
            };
            td.detailPrototypes = protos;
            const int res = 512;
            // Instance-count mode: each cell's value is the number of tufts (the default coverage mode reads 0–255 as a fraction).
            td.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
            td.SetDetailResolution(res, 16);
            var maps = new int[protos.Length][,];
            for (int k = 0; k < protos.Length; k++) maps[k] = new int[res, res];
            var alpha = td.GetAlphamaps(0, 0, td.alphamapWidth, td.alphamapHeight);
            var origin = terrain.transform.position;
            int placed = 0;
            for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                float nx = (x + 0.5f) / res, nz = (z + 0.5f) / res;
                int ax = Mathf.Min((int)(nx * td.alphamapWidth), td.alphamapWidth - 1), az = Mathf.Min((int)(nz * td.alphamapHeight), td.alphamapHeight - 1);
                if (alpha[az, ax, 0] < 0.7f) continue;                    // grass layer only
                float h = td.GetInterpolatedHeight(nx, nz) + origin.y;
                if (h < 2.5f || td.GetSteepness(nx, nz) > 24f) continue;
                var p = new Vector2(origin.x + nx * td.size.x, origin.z + nz * td.size.z);
                if (Vector2.Distance(p, IslandLayout.GetPlace(IslandLayout.Chamber).XZ) < IslandLayout.ChamberRadius + 4) continue;
                double r = _rng.NextDouble();
                float meadow = Mathf.PerlinNoise(p.x * 0.02f, p.y * 0.02f);   // patches of thick and thin grass
                if (r < 0.35 + 0.4 * meadow) { maps[0][z, x] = meadow > 0.5f ? 2 : 1; placed++; }
                else if (r < 0.48 + 0.4 * meadow) { maps[1][z, x] = 1; placed++; }
                else if (r < 0.50 + 0.4 * meadow && meadow > 0.55f) { maps[2][z, x] = 1; placed++; }
                else if (r < 0.53 + 0.4 * meadow) { maps[3][z, x] = 1; placed++; }
            }
            for (int k = 0; k < protos.Length; k++) td.SetDetailLayer(0, 0, k, maps[k]);
            terrain.detailObjectDistance = 45f;
            terrain.detailObjectDensity = 1f;
            terrain.basemapDistance = 400f;
            EditorUtility.SetDirty(td);
            return $"terrain: 4 stylized layers, {placed} grass/flower cells";
        }

        /// <summary>
        /// A photo texture made painterly: downsampled and blurred, then its light/dark pattern is re-coloured between
        /// two palette colours. Keeps the natural variation, loses the photographic look.
        /// </summary>
        static Texture2D Stylize(string name, Texture2D src, Color dark, Color light)
        {
            const int n = 512;
            var rt = RenderTexture.GetTemporary(n, n, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(src, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var read = new Texture2D(n, n, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, n, n), 0, 0);
            read.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);

            var px = read.GetPixels();
            Object.DestroyImmediate(read);
            var lum = new float[n * n];
            for (int i = 0; i < px.Length; i++) lum[i] = px[i].r * 0.3f + px[i].g * 0.59f + px[i].b * 0.11f;
            lum = Blur(Blur(lum, n, 2), n, 2);
            float mean = lum.Average();
            float sd = Mathf.Sqrt(lum.Select(l => (l - mean) * (l - mean)).Average()) + 1e-4f;
            var outPx = new Color[n * n];
            for (int i = 0; i < lum.Length; i++)
            {
                float t = Mathf.SmoothStep(0, 1, Mathf.Clamp01(0.5f + (lum[i] - mean) / sd * 0.28f));
                var c = Color.Lerp(dark, light, t);
                c.a = 0.08f;   // URP terrain: diffuse alpha = smoothness (matte)
                outPx[i] = c;
            }

            string path = $"{TexDir}/{name}.asset";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            bool isNew = tex == null;
            if (isNew) tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = name };
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            tex.SetPixels(outPx);
            tex.Apply(true);
            if (isNew) AssetDatabase.CreateAsset(tex, path); else EditorUtility.SetDirty(tex);
            return tex;
        }

        static float[] Blur(float[] src, int n, int radius)
        {
            var tmp = new float[src.Length];
            var dst = new float[src.Length];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float s = 0;
                for (int k = -radius; k <= radius; k++) s += src[y * n + (x + k + n) % n];
                tmp[y * n + x] = s / (2 * radius + 1);
            }
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float s = 0;
                for (int k = -radius; k <= radius; k++) s += tmp[((y + k + n) % n) * n + x];
                dst[y * n + x] = s / (2 * radius + 1);
            }
            return dst;
        }

        static TerrainLayer Layer(string name, Texture2D diffuse, Texture2D normal, float tile)
        {
            string path = $"{TexDir}/{name}.terrainlayer";
            var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            bool isNew = l == null;
            if (isNew) l = new TerrainLayer();
            l.diffuseTexture = diffuse;
            l.normalMapTexture = normal;
            l.normalScale = 0.6f;
            l.tileSize = new Vector2(tile, tile);
            l.smoothness = 0;
            if (isNew) AssetDatabase.CreateAsset(l, path); else EditorUtility.SetDirty(l);
            return l;
        }

        static DetailPrototype DetailProto(string model, float min, float max)
        {
            // Terrain details need the mesh on the prefab's root object.
            string path = $"{PrefabDir}/Detail_{model}.prefab";
            var src = Model(Nature + "/Models", model);
            var mf = src.GetComponentInChildren<MeshFilter>();
            var mr = src.GetComponentInChildren<MeshRenderer>();
            var go = new GameObject("Detail_" + model);
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return new DetailPrototype
            {
                prototype = prefab,
                usePrototypeMesh = true,
                renderMode = DetailRenderMode.VertexLit,
                useInstancing = true,
                minWidth = min, maxWidth = max, minHeight = min, maxHeight = max,
                healthyColor = Color.white, dryColor = new Color(0.9f, 0.9f, 0.75f),
                noiseSpread = 0.3f,
            };
        }

        // ================================================================ water

        static string DressWater()
        {
            var sea = GameObject.Find("Sea");
            sea.GetComponent<Renderer>().sharedMaterial = Water("Water_Sea",
                new Color(0.32f, 0.80f, 0.78f, 0.55f), new Color(0.05f, 0.30f, 0.48f, 0.96f), 7f, 0.22f, 1.2f, Vector4.zero);
            sea.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            // A stream along the ravine floor, from the sea inlet up to below the climb faces.
            var stream = new GameObject("RavineStream", typeof(MeshFilter), typeof(MeshRenderer));
            stream.transform.SetParent(_art);
            var line = IslandLayout.Ravine;
            var verts = new List<Vector3>(); var tris = new List<int>();
            float total = IslandLayout.PolylineLength(line), acc = 0;
            for (int i = 0; i < line.Length; i++)
            {
                if (i > 0) acc += Vector2.Distance(line[i - 1], line[i]);
                float t = acc / total;
                if (t < 0.12f || t > 0.82f) continue;
                var dir = (line[Mathf.Min(i + 1, line.Length - 1)] - line[Mathf.Max(i - 1, 0)]).normalized;
                var perp = new Vector2(-dir.y, dir.x);
                float y = CharacterBody.GroundHeight(IslandLayout.ToWorld(line[i], 0)) + 0.18f;
                int s = verts.Count;
                verts.Add(IslandLayout.ToWorld(line[i] - perp * 2.2f, y));
                verts.Add(IslandLayout.ToWorld(line[i] + perp * 2.2f, y));
                if (s >= 2) tris.AddRange(new[] { s - 2, s, s - 1, s - 1, s, s + 1 });
            }
            var mesh = new Mesh { name = "RavineStream" };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            mesh = SaveMesh(mesh);
            stream.GetComponent<MeshFilter>().sharedMesh = mesh;
            stream.GetComponent<MeshRenderer>().sharedMaterial = Water("Water_Stream",
                new Color(0.42f, 0.82f, 0.82f, 0.6f), new Color(0.12f, 0.42f, 0.50f, 0.9f), 1.2f, 0.03f, 0.35f, new Vector4(0, -1, 0.8f, 0));
            stream.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            return $"water: sea + ravine stream ({verts.Count / 2} sections)";
        }

        static Mesh SaveMesh(Mesh m)
        {
            Ensure("Assets/_Project/Art/Models/Generated");
            string path = $"Assets/_Project/Art/Models/Generated/{m.name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { EditorUtility.CopySerialized(m, existing); EditorUtility.SetDirty(existing); return existing; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // ================================================================ trees

        static string DressTrees()
        {
            var treesRoot = GameObject.Find("Greybox/Trees");
            var lodLeaves = Lit("LOD_Leaves", null, new Color(0.36f, 0.56f, 0.22f), 0.02f);
            var lodLeavesDark = Lit("LOD_LeavesDark", null, new Color(0.26f, 0.44f, 0.18f), 0.02f);
            var lodBark = Lit("LOD_Bark", null, new Color(0.38f, 0.29f, 0.21f), 0.02f);
            string[] forest = { "CommonTree_1", "CommonTree_2", "CommonTree_3", "CommonTree_4", "CommonTree_5", "Pine_1", "Pine_2", "Pine_3", "Pine_4", "Pine_5" };
            string[] open = { "CommonTree_1", "CommonTree_3", "CommonTree_5", "Pine_2", "Pine_4", "Pine_5" };
            int n = 0, twisted = 0, dead = 0;
            foreach (Transform tree in treesRoot.transform)
            {
                var canopy = tree.Find("Canopy");
                var trunk = tree.Find("Trunk");
                bool inForest = canopy.GetComponent<Renderer>().sharedMaterial.name.Contains("Dark");
                var xz = new Vector2(tree.position.x, tree.position.z);
                double r = Hash(xz);
                string pick;
                if (inForest && r < 0.035 && FarFromPaths(xz, 10f)) { pick = "TwistedTree_" + (1 + (int)(r * 1000) % 3); twisted++; }
                else if (r > 0.95) { pick = "DeadTree_" + (1 + (int)(r * 1000) % 3); dead++; }
                else { var list = inForest ? forest : open; pick = list[(int)(r * 7919) % list.Length]; }

                var model = (GameObject)PrefabUtility.InstantiatePrefab(Model(Nature + "/Models", pick), tree);
                model.name = "LOD0_" + pick;
                model.transform.position = tree.position;
                model.transform.rotation = Quaternion.Euler(0, (float)(r * 3600 % 360), 0);
                float s = pick.StartsWith("Twisted") ? 0.75f : 0.95f + (float)(r * 37 % 1) * 0.35f;
                model.transform.localScale = Vector3.one * s;
                SetStatic(model);

                canopy.GetComponent<Renderer>().sharedMaterial = inForest ? lodLeavesDark : lodLeaves;
                trunk.GetComponent<Renderer>().sharedMaterial = lodBark;
                if (pick.StartsWith("Dead")) canopy.gameObject.SetActive(false);
                foreach (var rr in new[] { canopy, trunk }) rr.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

                var lod = tree.gameObject.GetComponent<LODGroup>();
                if (lod == null) lod = tree.gameObject.AddComponent<LODGroup>();
                lod.SetLODs(new[]
                {
                    new LOD(0.10f, model.GetComponentsInChildren<Renderer>()),
                    new LOD(0.012f, new[] { canopy.GetComponent<Renderer>(), trunk.GetComponent<Renderer>() }.Where(x => x.gameObject.activeSelf).ToArray()),
                });
                lod.fadeMode = LODFadeMode.None;
                n++;
            }
            return $"trees: {n} ({twisted} twisted, {dead} dead), each with a LOD stand-in";
        }

        static bool FarFromPaths(Vector2 p, float d)
        {
            foreach (var path in IslandLayout.Paths)
                if (IslandLayout.DistanceToPolyline(p, path.Points) < d) return false;
            return true;
        }

        static double Hash(Vector2 p) => (Mathf.Sin(p.x * 12.9898f + p.y * 78.233f) * 43758.5453f % 1 + 1) % 1;

        // ================================================================ rocks, bushes, plants

        static string DressRocksAndPlants()
        {
            var root = Group("RocksAndPlants");
            int rocks = 0, plants = 0;
            string[] rockModels = { "Rock_Medium_1", "Rock_Medium_2", "Rock_Medium_3" };

            // Ravine walls: big boulders along both rims hide the coarse terrain steps.
            var line = IslandLayout.Ravine;
            float total = IslandLayout.PolylineLength(line), acc = 0;
            for (int i = 1; i < line.Length; i++)
            {
                acc += Vector2.Distance(line[i - 1], line[i]);
                float t = acc / total;
                if (t < 0.1f || t > 0.9f) continue;
                var dir = (line[i] - line[i - 1]).normalized;
                var perp = new Vector2(-dir.y, dir.x);
                for (int k = 0; k < 2; k++)
                {
                    var mid = Vector2.Lerp(line[i - 1], line[i], k * 0.5f);
                    if (Mathf.Abs(mid.y - 144) < 16 || Mathf.Abs(mid.y - 176) < 6) continue;   // keep the bridge view and climb faces clear
                    foreach (float side in new[] { -1f, 1f })
                    {
                        // Seated in the wall below the rim: they break up the terrain steps without filling the ravine.
                        var p = mid + perp * side * (IslandLayout.RavineHalfWidth * 0.8f + (float)_rng.NextDouble() * 0.8f);
                        float y = CharacterBody.GroundHeight(IslandLayout.ToWorld(p, 0));
                        Place(root, Nature + "/Models", rockModels[_rng.Next(3)], IslandLayout.ToWorld(p, y - 3.5f),
                            _rng.Next(360), new Vector3(3f, 3f + (float)_rng.NextDouble() * 1.5f, 3f), collider: false, cull: 0.015f);
                        rocks++;
                    }
                }
            }

            // Coast: boulders on the shore, a dramatic cluster at the lighthouse cliff.
            var coast = IslandLayout.Coast;
            for (int i = 0; i < coast.Length; i++)
            {
                Vector2 a = coast[i], b = coast[(i + 1) % coast.Length];
                float len = Vector2.Distance(a, b);
                for (float d = 0; d < len; d += 14f)
                {
                    var p = Vector2.Lerp(a, b, d / len);
                    if (Vector2.Distance(p, IslandLayout.GetPlace(IslandLayout.Harbour).XZ) < 60) continue;
                    if (_rng.NextDouble() < 0.45) continue;
                    bool cliff = Vector2.Distance(p, IslandLayout.GetPlace(IslandLayout.Lighthouse).XZ) < 140;
                    float sc = cliff ? 4f + (float)_rng.NextDouble() * 3f : 1.5f + (float)_rng.NextDouble() * 2f;
                    float y = CharacterBody.GroundHeight(IslandLayout.ToWorld(p, 0));
                    Place(root, Nature + "/Models", rockModels[_rng.Next(3)], IslandLayout.ToWorld(p, y - sc * 0.3f), _rng.Next(360),
                        Vector3.one * sc, collider: true, cull: 0.01f);
                    rocks++;
                }
            }

            // Bushes, ferns, flowers and mushrooms: forest floor and path edges.
            var forestC = IslandLayout.GetPlace(IslandLayout.Forest).XZ;
            for (int i = 0; i < 520; i++)
            {
                var p = new Vector2(-20 + (float)_rng.NextDouble() * 860, 10 + (float)_rng.NextDouble() * 490);
                if (IslandLayout.SignedCoastDistance(p) < 15) continue;
                if (!FarFromPaths(p, 3.5f)) continue;
                if (IslandLayout.DistanceToPolyline(p, IslandLayout.Ravine) < IslandLayout.RavineHalfWidth + 3) continue;
                if (Vector2.Distance(p, IslandLayout.GetPlace(IslandLayout.Chamber).XZ) < IslandLayout.ChamberRadius + 6) continue;
                bool near = false;
                foreach (var pl in IslandLayout.Places) if (Vector2.Distance(p, pl.XZ) < pl.Radius * 0.7f) near = true;
                if (near) continue;
                var e = new Vector2((p.x - forestC.x) / 150f, (p.y - forestC.y) / 95f);
                bool inForest = e.magnitude < 1.1f;
                float y = CharacterBody.GroundHeight(IslandLayout.ToWorld(p, 0));
                if (y < 2.5f) continue;
                double r = _rng.NextDouble();
                string m; float sc;
                if (inForest) { if (r < 0.4) { m = "Fern_1"; sc = 0.5f; } else if (r < 0.75) { m = "Bush_Common"; sc = 1.2f; } else if (r < 0.88) { m = "Mushroom_Common"; sc = 1f; } else { m = "Plant_1_Big"; sc = 0.8f; } }
                else { if (r < 0.45) { m = "Bush_Common"; sc = 1.1f; } else if (r < 0.75) { m = "Bush_Common_Flowers"; sc = 1.1f; } else { m = "Flower_4_Group"; sc = 1f; } }
                Place(root, Nature + "/Models", m, IslandLayout.ToWorld(p, y), _rng.Next(360), Vector3.one * sc * (0.8f + (float)_rng.NextDouble() * 0.5f),
                    collider: false, cull: 0.025f, shadows: false);
                plants++;
            }
            return $"rocks: {rocks}, plants: {plants}";
        }

        // ================================================================ thorn wall

        static string DressThornWall()
        {
            int n = 0;
            var barriers = GameObject.Find("Greybox/Barriers").transform;
            foreach (Transform b in barriers)
            {
                bool overgrowth = b.name == "HiddenTrailOvergrowth";
                if (b.name != "ThornWall" && !overgrowth) continue;
                b.GetComponent<Renderer>().enabled = false;   // collider stays: still impassable
                // The overgrowth's bushes are its children, so they vanish when the trail is discovered.
                Transform parent = overgrowth ? b : Group("ThornWall");
                int count = overgrowth ? 4 : 2;
                for (int i = 0; i < count; i++)
                {
                    var off = b.rotation * new Vector3(((float)_rng.NextDouble() - 0.5f) * 3f, 0, ((float)_rng.NextDouble() - 0.5f) * (overgrowth ? 8f : 4f));
                    var p = b.position + off;
                    p.y = CharacterBody.GroundHeight(p) - 0.3f;
                    var go = Place(parent, Nature + "/Models", _rng.NextDouble() < 0.8 ? "Bush_Common" : "Bush_Common_Flowers", p, _rng.Next(360),
                        new Vector3(2.4f, 2.6f, 2.4f) * (0.9f + (float)_rng.NextDouble() * 0.4f), collider: false, cull: 0.01f);
                    if (overgrowth) go.transform.localScale = new Vector3(2.4f / b.lossyScale.x, 2.6f / b.lossyScale.y, 2.4f / b.lossyScale.z);
                    n++;
                }
                if (!overgrowth && _rng.NextDouble() < 0.25)
                {
                    var p = b.position; p.y = CharacterBody.GroundHeight(p);
                    Place(parent, Nature + "/Models", "DeadTree_" + (1 + _rng.Next(3)), p, _rng.Next(360), Vector3.one * 0.8f, collider: false, cull: 0.01f);
                }
            }
            return $"thorn wall: {n} bushes";
        }

        // ================================================================ harbour

        static string DressHarbour()
        {
            var area = GameObject.Find("Greybox/Area_Harbour").transform;
            var root = Group("Harbour");
            int n = 0;
            foreach (Transform t in area)
            {
                var r = t.GetComponent<Renderer>();
                switch (t.name)
                {
                    case "Pier":
                    {
                        r.enabled = false;
                        float top = t.position.y + t.localScale.y / 2;
                        float z0 = t.position.z - t.localScale.z / 2, z1 = t.position.z + t.localScale.z / 2;
                        for (float z = z0 + 1.35f; z < z1; z += 2.6f)
                        {
                            string m = _rng.NextDouble() < 0.15 ? "Environment_Dock_Broken" : "Environment_Dock";
                            var go = Place(root, Pirate, m, new Vector3(t.position.x, 0, z), 0, new Vector3(1.6f, 1f, 1f), collider: false, cull: 0.008f);
                            AlignTop(go, top);
                            n++;
                        }
                        break;
                    }
                    case "Wreck":
                    {
                        r.enabled = false;
                        var go = Place(root, Pirate, "Ship_Large", t.position + Vector3.down * 2.5f, 0, Vector3.one * 2f, collider: false, cull: 0.005f);
                        go.transform.rotation = Quaternion.Euler(6, 125, 22);
                        n++;
                        break;
                    }
                    case "Shed":
                    {
                        r.enabled = false;
                        var go = Place(root, Pirate, "Environment_House1", new Vector3(t.position.x, t.position.y - t.localScale.y / 2, t.position.z), 90,
                            Vector3.one * 0.95f, collider: false, cull: 0.008f);
                        n++;
                        break;
                    }
                    case "Crate":
                        r.enabled = false;
                        Place(root, Pirate, _rng.NextDouble() < 0.6 ? "Prop_Barrel" : "Prop_Chest_Closed",
                            new Vector3(t.position.x, t.position.y - t.localScale.y / 2, t.position.z), _rng.Next(360), Vector3.one * 1.6f,
                            collider: false, cull: 0.02f);
                        n++;
                        break;
                    case "TimberPlanks":
                        r.enabled = false;   // keeps its collider for now; Phase 6 makes it a pick-up
                        Place(root, Pirate, "UI_Wood", t.position + Vector3.down * 0.25f, 90, Vector3.one * 3.2f, collider: false, cull: 0.02f);
                        n++;
                        break;
                    case "BrassGear":
                    {
                        r.enabled = false;
                        var gear = new GameObject("GearModel", typeof(MeshFilter), typeof(MeshRenderer));
                        gear.transform.SetParent(t, false);
                        gear.transform.localScale = new Vector3(1 / t.localScale.x, 1 / t.localScale.y, 1 / t.localScale.z) * 1f;
                        gear.GetComponent<MeshFilter>().sharedMesh = ProceduralMeshes.Gear("Gear_Small", 0.38f, 12, 0.08f, 0.1f);
                        gear.GetComponent<MeshRenderer>().sharedMaterial = Lit("Brass", null, new Color(0.85f, 0.64f, 0.26f), 0.75f);
                        n++;
                        break;
                    }
                }
            }
            // Life on the dock: barrels, buckets, an anchor, a small boat moored at the middle pier.
            Place(root, Pirate, "Prop_Anchor", new Vector3(147, 1.7f, 70), 30, Vector3.one * 2f, collider: false, cull: 0.02f);
            Place(root, Pirate, "Prop_Bucket", new Vector3(158, 1.7f, 66), 0, Vector3.one * 1.4f, collider: false, cull: 0.02f);
            Place(root, Pirate, "Prop_Barrel", new Vector3(186, 1.7f, 48), 0, Vector3.one * 1.6f, collider: false, cull: 0.02f);
            Place(root, Pirate, "Ship_Small", new Vector3(167, -0.4f, 42), 0, Vector3.one * 1.4f, collider: false, cull: 0.01f);

            // The landing plaza: a second house, stacked cargo, fence posts and stones, so it reads as an abandoned port.
            Vector3 G(float x, float z) => new Vector3(x, CharacterBody.GroundHeight(new Vector3(x, 0, z)), z);
            Place(root, Pirate, "Environment_House3", G(186, 128), 200, Vector3.one * 0.9f, collider: true, cull: 0.008f);
            foreach (var (x, z) in new[] { (172f, 118f), (174f, 119.5f), (171f, 120.5f), (133f, 128f), (135f, 127f) })
                Place(root, Pirate, "Prop_Barrel", G(x, z), _rng.Next(360), Vector3.one * 1.6f, collider: true, cull: 0.02f);
            foreach (var (x, z) in new[] { (137f, 130f), (178f, 116f) })
                Place(root, Pirate, "Prop_Chest_Closed", G(x, z), _rng.Next(360), Vector3.one * 1.5f, collider: true, cull: 0.02f);
            for (int i = 0; i < 9; i++)
                Place(root, Pirate, "Environment_Dock_Pole", G(140 + i * 3.2f, 140 + Mathf.Sin(i) * 0.8f), 0, new Vector3(1.2f, 0.7f, 1.2f), collider: false, cull: 0.02f);
            for (int i = 0; i < 14; i++)
            {
                float ang = (float)_rng.NextDouble() * Mathf.PI * 2, rad = 25 + (float)_rng.NextDouble() * 30;
                var p = IslandLayout.GetPlace(IslandLayout.Harbour).XZ + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rad;
                if (IslandLayout.SignedCoastDistance(p) < 4 || !FarFromPaths(p, 3f)) continue;
                Place(root, Pirate, "Environment_Rock_" + (1 + _rng.Next(5)), G(p.x, p.y), _rng.Next(360), Vector3.one * (1.5f + (float)_rng.NextDouble() * 2f),
                    collider: false, cull: 0.02f);
            }
            return $"harbour: {n} pieces + plaza props";
        }

        static void AlignTop(GameObject go, float topY)
        {
            var b = Bounds(go);
            go.transform.position += Vector3.up * (topY - b.max.y);
        }

        // ================================================================ lighthouse

        static string DressLighthouse()
        {
            var area = GameObject.Find("Greybox/Area_Lighthouse").transform;
            var tower = area.Find("Tower");
            foreach (Transform t in area) { var r = t.GetComponent<Renderer>(); if (r) r.enabled = false; }
            float baseY = tower.position.y - tower.localScale.y;   // cylinder: half height = scale.y
            var basePos = new Vector3(tower.position.x, baseY, tower.position.z);
            var root = Group("Lighthouse");
            root.position = basePos;

            var white = Lit("LH_White", null, new Color(0.93f, 0.91f, 0.86f), 0.15f);
            var red = Lit("LH_Red", null, new Color(0.72f, 0.18f, 0.15f), 0.15f);
            var metal = Lit("LH_Metal", null, new Color(0.18f, 0.2f, 0.22f), 0.5f);
            var glass = Emissive("LH_Glass", new Color(0.35f, 0.45f, 0.5f), new Color(0.05f, 0.07f, 0.08f));
            var stone = Lit("LH_Stone", null, new Color(0.55f, 0.53f, 0.5f), 0.05f);

            // Tower: tapered, six painted bands.
            var prof = new List<Vector2>();
            int bands = 6;
            for (int i = 0; i <= bands; i++) prof.Add(new Vector2(Mathf.Lerp(5.0f, 3.9f, i / (float)bands), i * 28f / bands));
            var towerMesh = ProceduralMeshes.Lathe("LH_Tower", prof, 28, 2, seg => seg % 2);
            Mesh(root, "Tower", towerMesh, new[] { white, red }, Vector3.zero);
            Mesh(root, "Plinth", ProceduralMeshes.Lathe("LH_Plinth", new[] { new Vector2(6.4f, -1.5f), new Vector2(6.4f, 0.6f), new Vector2(5.0f, 0.6f) }, 28), new[] { stone }, Vector3.zero);
            Mesh(root, "Gallery", ProceduralMeshes.Lathe("LH_Gallery", new[] { new Vector2(3.9f, 27.6f), new Vector2(5.4f, 28f), new Vector2(5.4f, 28.5f), new Vector2(0.1f, 28.5f) }, 28), new[] { metal }, Vector3.zero);
            Mesh(root, "LampRoom", ProceduralMeshes.Lathe("LH_LampRoom", new[] { new Vector2(2.9f, 28.5f), new Vector2(2.9f, 32f) }, 16), new[] { glass }, Vector3.zero);
            Mesh(root, "Roof", ProceduralMeshes.Lathe("LH_Roof", new[] { new Vector2(3.6f, 32f), new Vector2(3.6f, 32.4f), new Vector2(0.4f, 35f), new Vector2(0.05f, 35.6f) }, 16), new[] { red }, Vector3.zero);
            // Railing posts around the gallery.
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI * 2 / 24;
                var p = new Vector3(Mathf.Cos(a) * 5.2f, 29.1f, Mathf.Sin(a) * 5.2f);
                Prim(root, PrimitiveType.Cylinder, "Rail", p, new Vector3(0.08f, 0.6f, 0.08f), metal, local: true);
            }
            Mesh(root, "RailRing", ProceduralMeshes.Lathe("LH_RailRing", new[] { new Vector2(5.15f, 29.6f), new Vector2(5.25f, 29.6f), new Vector2(5.25f, 29.75f), new Vector2(5.15f, 29.75f) }, 28), new[] { metal }, Vector3.zero);
            // Door facing the harbour (south-east).
            var door = Prim(root, PrimitiveType.Cube, "Door", new Vector3(0, 1.5f, 0), new Vector3(1.6f, 3f, 0.4f), Lit("DarkWood", null, new Color(0.3f, 0.2f, 0.13f)), local: true);
            var toHarbour = (IslandLayout.ToWorld(IslandLayout.GetPlace(IslandLayout.Harbour).XZ, 0) - basePos); toHarbour.y = 0;
            door.transform.localPosition = toHarbour.normalized * 4.95f + Vector3.up * 1.5f;
            door.transform.rotation = Quaternion.LookRotation(toHarbour.normalized);
            // Empty crystal socket inside the lamp room (Phase 6 fills it).
            Prim(root, PrimitiveType.Cylinder, "CrystalSocket", new Vector3(0, 29.2f, 0), new Vector3(1.2f, 0.4f, 1.2f), Lit("Brass", null, new Color(0.85f, 0.64f, 0.26f), 0.75f), local: true);

            // Keeper's cottage.
            var cottage = area.Find("KeepersCottage");
            if (cottage != null)
                Place(root, Pirate, "Environment_House2", new Vector3(cottage.position.x, cottage.position.y - cottage.localScale.y / 2, cottage.position.z),
                    200, Vector3.one * 0.9f, collider: false, cull: 0.008f);
            return "lighthouse: lathe tower, gallery, lamp room, roof, railing, door, cottage";
        }

        // ================================================================ bridge

        static string DressBridge()
        {
            var area = GameObject.Find("Greybox/Area_Bridge").transform;
            var toggles = Object.FindFirstObjectByType<GreyboxToggles>();
            var wood = Lit("BridgePlank", null, new Color(0.58f, 0.43f, 0.28f), 0.05f);
            var newWood = Lit("BridgePlankNew", null, new Color(0.82f, 0.64f, 0.40f), 0.05f);
            var rope = Lit("Rope", null, new Color(0.62f, 0.52f, 0.36f), 0.05f);
            var root = Group("Bridge");

            Transform west = area.Find("BridgeDeck_West"), east = area.Find("BridgeDeck_East"), span = area.Find("BridgeRepairSpan");
            foreach (var part in new[] { west, east, span })
                foreach (var r in part.GetComponentsInChildren<Renderer>(true)) r.enabled = false;   // colliders stay

            // Deck endpoints from the greybox deck pieces.
            var wDeck = west.Find("Deck"); var eDeck = east.Find("Deck");
            Vector3 a = wDeck.position - wDeck.forward * wDeck.localScale.z / 2;
            Vector3 b = eDeck.position + eDeck.forward * eDeck.localScale.z / 2;
            var dir = (b - a).normalized;
            var right = Vector3.Cross(Vector3.up, dir).normalized;
            float len = Vector3.Distance(a, b);
            const float sag = 0.15f;
            Vector3 DeckAt(float t) => Vector3.Lerp(a, b, t) + Vector3.down * sag * 4 * t * (1 - t) + Vector3.up * 0.1f;

            int planks = 0;
            void Planks(Transform parent, float t0, float t1, Material mat)
            {
                for (float d = t0 * len + 0.25f; d < t1 * len; d += 0.5f)
                {
                    float t = d / len;
                    var p = DeckAt(t);
                    var pl = Prim(parent, PrimitiveType.Cube, "Plank", p, new Vector3(2.9f + (float)_rng.NextDouble() * 0.3f, 0.1f, 0.38f), mat);
                    pl.transform.rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(((float)_rng.NextDouble() - 0.5f) * 3f, ((float)_rng.NextDouble() - 0.5f) * 4f, 0);
                    planks++;
                }
            }
            Planks(root, 0, 0.35f, wood);
            Planks(root, 0.65f, 1f, wood);
            var repairVis = new GameObject("RepairPlanks").transform;
            repairVis.SetParent(span, false);
            Planks(repairVis, 0.35f, 0.65f, newWood);

            // Hand ropes: whole when repaired, snapped and dangling while broken.
            var broken = new GameObject("BrokenVisuals").transform;
            broken.SetParent(root);
            foreach (float side in new[] { -1.6f, 1.6f })
            {
                Vector3 ra = a + right * side + Vector3.up * 1.15f, rb = b + right * side + Vector3.up * 1.15f;
                var pts = ProceduralMeshes.Catenary(ra, rb, 0.5f, 24);
                Rope(root, pts.Take(9).ToArray(), rope);                           // west part
                Rope(root, pts.Skip(15).ToArray(), rope);                          // east part
                Rope(repairVis, pts.Skip(8).Take(8).ToArray(), rope);              // middle (repaired)
                Rope(broken, new[] { pts[8], pts[8] + Vector3.down * 3.5f + dir * 0.4f }, rope);    // snapped ends
                Rope(broken, new[] { pts[15], pts[15] + Vector3.down * 4f - dir * 0.3f }, rope);
                // Hangers from the hand rope to the deck edge.
                for (int i = 1; i < pts.Length - 1; i++)
                {
                    float t = i / (float)(pts.Length - 1);
                    var parent = t > 0.35f && t < 0.65f ? repairVis : root;
                    Rope(parent, new[] { pts[i], DeckAt(t) + right * side }, rope, 0.025f);
                }
            }
            // Dangling planks at the broken ends.
            for (int k = 0; k < 3; k++)
            {
                foreach (var (t, s) in new[] { (0.35f, 1f), (0.65f, -1f) })
                {
                    var p = DeckAt(t) + dir * s * (0.2f + k * 0.15f) + Vector3.down * (0.6f + k * 0.5f) + right * ((float)_rng.NextDouble() - 0.5f) * 2f;
                    var pl = Prim(broken, PrimitiveType.Cube, "DanglingPlank", p, new Vector3(2.6f, 0.1f, 0.38f), wood);
                    pl.transform.rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(60 + k * 10, (k - 1) * 12f, 0);
                }
            }
            toggles.bridgeBrokenVisuals = broken.gameObject;
            broken.gameObject.SetActive(!toggles.BridgeRepaired);

            // Climb faces: rock with chalked orange handholds.
            var rockMat = Lit("ClimbRock", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/Art_Rock.asset"), new Color(0.9f, 0.86f, 0.8f), 0.05f);
            var chalk = Lit("ClimbHold", null, new Color(0.98f, 0.62f, 0.2f), 0.2f);
            foreach (Transform t in area)
            {
                if (t.name == "ClimbRock") t.GetComponent<Renderer>().sharedMaterial = rockMat;
                if (!t.name.StartsWith("ClimbFace_")) continue;
                var face = t.GetComponent<ClimbFace>();
                for (float y = face.bottomY + 0.8f; y < face.topY - 0.3f; y += 0.9f)
                for (int k = 0; k < 2; k++)
                {
                    float s = ((float)_rng.NextDouble() - 0.5f) * face.width * 0.8f;
                    var p = face.PointOnFace(s, y + (float)_rng.NextDouble() * 0.4f) + face.Normal * 0.04f;
                    var hold = Prim(root, PrimitiveType.Sphere, "Hold", p, new Vector3(0.28f, 0.16f, 0.12f), chalk);
                    hold.transform.rotation = Quaternion.LookRotation(face.Normal);
                }
            }
            return $"bridge: {planks} planks, ropes, broken ends, climb holds";
        }

        static void Rope(Transform parent, Vector3[] pts, Material mat, float radius = 0.045f)
        {
            for (int i = 1; i < pts.Length; i++)
            {
                var d = pts[i] - pts[i - 1];
                var seg = Prim(parent, PrimitiveType.Cylinder, "Rope", (pts[i] + pts[i - 1]) / 2, new Vector3(radius * 2, d.magnitude / 2, radius * 2), mat);
                seg.transform.rotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
                seg.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // ================================================================ temple + chamber

        static string DressTemple()
        {
            var area = GameObject.Find("Greybox/Area_Temple").transform;
            var stone = Lit("TempleStone", BrickTexture(), Color.white, 0.05f);
            var darkStone = Lit("TempleDoor", BrickTexture(), new Color(0.55f, 0.5f, 0.55f), 0.05f);
            var glow = Emissive("TempleGlyph", new Color(0.2f, 0.5f, 0.55f), new Color(0.2f, 1.6f, 1.8f));
            Transform door = null, mech = null;
            foreach (Transform t in area)
            {
                var r = t.GetComponent<Renderer>();
                if (t.name == "TempleGateDoor") { door = t; r.sharedMaterial = darkStone; }
                else if (t.name == "GearMechanism") { mech = t; r.enabled = false; }
                else if (r != null) r.sharedMaterial = stone;
            }
            var root = Group("Temple");
            var rot = door.rotation;
            var fwd = door.forward; var right = door.right;
            var baseP = door.position - Vector3.up * door.localScale.y / 2;

            // Columns either side of the door, steps in front.
            var colMesh = ProceduralMeshes.Lathe("TempleColumn", new[] { new Vector2(0.9f, 0), new Vector2(0.9f, 0.5f), new Vector2(0.7f, 0.6f),
                new Vector2(0.6f, 9.4f), new Vector2(0.95f, 9.6f), new Vector2(0.95f, 10.2f), new Vector2(0.05f, 10.2f) }, 16);
            foreach (float s in new[] { -4.4f, 4.4f })
                Mesh(root, "Column", colMesh, new[] { stone }, Vector3.zero).transform.position = baseP + right * s - fwd * 3.4f;
            for (int i = 0; i < 3; i++)
            {
                // Each step rises 0.25 m: within a character's step height from either side.
                var step = Prim(root, PrimitiveType.Cube, "Step", baseP - fwd * (5f + i * 0.9f) + Vector3.up * (0.1f - i * 0.25f),
                    new Vector3(12f - i, 0.3f, 1.2f), stone);
                step.transform.rotation = rot;
                step.AddComponent<BoxCollider>();
            }
            // Glowing glyphs on the door (children of the door: they go when the gate opens).
            for (int i = 0; i < 5; i++)
            {
                var g = Prim(door, PrimitiveType.Cube, "Glyph", door.position - fwd * 0.62f + right * (-2.4f + i * 1.2f) + Vector3.up * 3f,
                    new Vector3(0.5f, 0.7f, 0.05f), glow);
                g.transform.rotation = rot * Quaternion.Euler(0, 0, i * 25f);
                g.transform.localScale = new Vector3(0.5f / door.localScale.x, 0.7f / door.localScale.y, 0.05f / door.localScale.z);
            }
            var seam = Prim(door, PrimitiveType.Cube, "Seam", door.position - fwd * 0.62f, new Vector3(0.08f, door.localScale.y, 0.05f), glow);
            seam.transform.rotation = rot;
            seam.transform.localScale = new Vector3(0.08f / door.localScale.x, 1, 0.05f / door.localScale.z);
            // The gear mechanism (missing one gear: the harbour's brass gear fits here in Phase 6).
            if (mech != null)
            {
                var brass = Lit("Brass", null, new Color(0.85f, 0.64f, 0.26f), 0.75f);
                var big = new GameObject("Gear_Big", typeof(MeshFilter), typeof(MeshRenderer));
                big.transform.SetParent(root);
                big.transform.SetPositionAndRotation(mech.position, rot * Quaternion.Euler(90, 0, 0));
                big.GetComponent<MeshFilter>().sharedMesh = ProceduralMeshes.Gear("Gear_Big", 0.9f, 18, 0.15f, 0.2f);
                big.GetComponent<MeshRenderer>().sharedMaterial = brass;
                var slot = Prim(root, PrimitiveType.Cylinder, "EmptyGearAxle", mech.position + right * 1.5f + Vector3.up * 0.6f, new Vector3(0.15f, 0.15f, 0.15f), brass);
                slot.transform.rotation = rot * Quaternion.Euler(90, 0, 0);
            }
            // Vines and ferns at the temple's feet.
            for (int i = 0; i < 10; i++)
            {
                var p = baseP + right * (((float)_rng.NextDouble() - 0.5f) * 26f) - fwd * (2.5f + (float)_rng.NextDouble() * 2f);
                p.y = CharacterBody.GroundHeight(p);
                Place(root, Nature + "/Models", i % 2 == 0 ? "Fern_1" : "Plant_1_Big", p, _rng.Next(360), Vector3.one * 0.5f, collider: false, cull: 0.03f, shadows: false);
            }
            return "temple: stone, columns, steps, glowing glyphs, gear mechanism";
        }

        static string DressChamber()
        {
            var chXZ = IslandLayout.GetPlace(IslandLayout.Chamber).XZ;
            var root = Group("Chamber");
            var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "ChamberWater";
            Object.DestroyImmediate(water.GetComponent<Collider>());
            water.transform.SetParent(root);
            water.transform.position = IslandLayout.ToWorld(chXZ, IslandLayout.ChamberFloor + 0.25f);
            water.transform.localScale = Vector3.one * 7f;
            water.GetComponent<Renderer>().sharedMaterial = Water("Water_Chamber",
                new Color(0.35f, 0.75f, 0.85f, 0.5f), new Color(0.06f, 0.25f, 0.4f, 0.9f), 1.5f, 0.02f, 0.4f, Vector4.zero);
            water.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            // Rock pillars round the inside of the pit.
            for (int i = 0; i < 9; i++)
            {
                float ang = i * Mathf.PI * 2 / 9 + 0.3f;
                var p = chXZ + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (IslandLayout.ChamberRadius - 6f);
                Place(root, Nature + "/Models", "Rock_Medium_" + (1 + i % 3), IslandLayout.ToWorld(p, IslandLayout.ChamberFloor - 0.5f), _rng.Next(360),
                    new Vector3(2.2f, 5f + (float)_rng.NextDouble() * 4f, 2.2f), collider: false, cull: 0.01f);
            }
            var stone = Lit("TempleStone", BrickTexture(), Color.white, 0.05f);
            foreach (var r in GameObject.Find("Greybox/Area_Chamber").GetComponentsInChildren<Renderer>())
                if (r.name == "Pedestal") r.sharedMaterial = stone;
            return "chamber: water, rock pillars";
        }

        static Texture2D _brick;
        static Texture2D BrickTexture()
        {
            if (_brick != null) return _brick;
            const int n = 256;
            var px = new Color[n * n];
            var rng = new System.Random(5);
            var tints = new float[64];
            for (int i = 0; i < tints.Length; i++) tints[i] = 0.85f + (float)rng.NextDouble() * 0.2f;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int row = y / 32;
                int xo = (x + (row % 2) * 32) % n;
                int col = xo / 64;
                bool mortar = y % 32 < 2 || xo % 64 < 2;
                float k = tints[(row * 4 + col) % tints.Length] * (0.94f + 0.06f * Mathf.PerlinNoise(x * 0.08f, y * 0.08f));
                var c = mortar ? new Color(0.45f, 0.42f, 0.36f) : new Color(0.76f, 0.70f, 0.57f) * k;
                c.a = 1;
                px[y * n + x] = c;
            }
            string path = $"{TexDir}/TempleStone.asset";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            bool isNew = tex == null;
            if (isNew) tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "TempleStone" };
            tex.SetPixels(px);
            tex.Apply(true);
            if (isNew) AssetDatabase.CreateAsset(tex, path); else EditorUtility.SetDirty(tex);
            return _brick = tex;
        }

        // ================================================================ atmosphere

        static void TuneAtmosphere()
        {
            // Phase 4 animates all of this from the storm clock; here: a pleasant late-afternoon baseline.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 140f;
            RenderSettings.fogEndDistance = 950f;
            RenderSettings.fogColor = new Color(0.74f, 0.82f, 0.9f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.85f);
            RenderSettings.ambientEquatorColor = new Color(0.62f, 0.64f, 0.55f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.3f, 0.24f);
            if (RenderSettings.sun != null)
            {
                RenderSettings.sun.color = new Color(1f, 0.9f, 0.76f);
                RenderSettings.sun.intensity = 1.5f;
            }
            var cam = Camera.main;
            if (cam != null) cam.farClipPlane = 1000f;
        }

        // ================================================================ helpers

        static Transform Group(string name)
        {
            var existing = _art.Find(name);
            if (existing != null) return existing;
            var go = new GameObject(name) { isStatic = true };
            go.transform.SetParent(_art);
            return go.transform;
        }

        static GameObject Place(Transform parent, string folder, string model, Vector3 pos, float yaw, Vector3 scale,
            bool collider, float cull, bool shadows = true)
        {
            var asset = Model(folder, model);
            if (asset == null) { Debug.LogWarning("Missing model " + model); return new GameObject("missing_" + model); }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            go.transform.localScale = scale;
            SetStatic(go);
            if (!shadows)
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            if (collider)
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                    if (mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>().convex = true;
            if (cull > 0)
            {
                var lod = go.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(cull, go.GetComponentsInChildren<Renderer>()) });
            }
            return go;
        }

        static GameObject Mesh(Transform parent, string name, Mesh mesh, Material[] mats, Vector3 localPos)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)) { isStatic = true };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterials = mats;
            return go;
        }

        static GameObject Prim(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat, bool local = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, local);
            if (local) { go.transform.localPosition = pos; go.transform.localScale = scale; }
            else { go.transform.position = pos; go.transform.localScale = scale; }
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.isStatic = true;
            return go;
        }

        static void SetStatic(GameObject go)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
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
