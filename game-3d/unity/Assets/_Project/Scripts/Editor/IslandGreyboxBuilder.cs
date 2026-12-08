using System.Collections.Generic;
using OffScript.Brains;
using OffScript.Characters;
using OffScript.UI;
using OffScript.Core;
using OffScript.World;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OffScript.EditorTools
{
    /// <summary>
    /// Builds the Phase 1 greybox island scene from IslandLayout: terrain (shape + paint), sea, grey blocks for
    /// every place, the story's barriers (broken bridge, thorn wall + hidden trail, temple gate), trees,
    /// a test player with a third-person camera, and the debug tools. Re-running replaces the scene.
    /// Menu: Off Script → Build Greybox Island.
    /// </summary>
    public static class IslandGreyboxBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Island.unity";
        const string TerrainDir = "Assets/_Project/Art/Terrain";
        const string MatDir = "Assets/_Project/Art/Materials/Greybox";

        // Terrain covers x -90..934, z -262..762, heights -20..100 m (sea level is y = 0).
        public static readonly Vector3 TerrainOrigin = new Vector3(-90, -20, -262);
        const float TerrainSize = 1024f, TerrainHeight = 120f;
        const int HeightRes = 513, AlphaRes = 512;

        static TerrainData _td;

        [MenuItem("Off Script/Build Greybox Island")]
        public static string Build()
        {
            EnsureFolder(TerrainDir);
            EnsureFolder(MatDir);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var mats = new Mats();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var terrain = BuildTerrain();
            long terrainMs = sw.ElapsedMilliseconds;

            BuildEnvironment();
            BuildSea(mats);
            var root = new GameObject("Greybox").transform;
            var toggles = BuildLandmarks(root, mats);
            int trees = BuildTrees(root, mats);
            BuildLabels(root);
            BuildParty(mats, out var cam, out var brain);

            var tools = new GameObject("DebugTools");
            var hud = tools.AddComponent<DebugHud>();
            hud.toggles = toggles;
            var bench = new GameObject("Benchmark").AddComponent<GreyboxBenchmark>();
            bench.cam = cam;
            bench.cinemachineBrain = brain;
            bench.debugHud = tools;

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuild(ScenePath);
            AssetDatabase.SaveAssets();
            return $"Built {ScenePath}: terrain {terrainMs} ms, {trees} trees, total {sw.ElapsedMilliseconds} ms";
        }

        // ---------------------------------------------------------------- terrain shape

        public static float HeightAt(Vector2 p)
        {
            // 1. Base land: inverse-distance weighted control heights + gentle noise.
            float wsum = 0, hsum = 0;
            foreach (var (xz, ch) in IslandLayout.HeightControls)
            {
                float d2 = (p - xz).sqrMagnitude + 400f;
                float w = 1f / (d2 * d2);
                wsum += w; hsum += w * ch;
            }
            float baseH = hsum / wsum;
            float noise = (Mathf.PerlinNoise(p.x * 0.012f + 31, p.y * 0.012f + 17) - 0.5f) * 6f
                        + (Mathf.PerlinNoise(p.x * 0.045f + 7, p.y * 0.045f + 91) - 0.5f) * 1.6f;

            // 2. Paths are smooth: remove the noise near them.
            float pathK = 0;
            foreach (var path in IslandLayout.Paths)
            {
                if (path.Id == "temple_gate") continue;
                float d = IslandLayout.DistanceToPolyline(p, path.Points);
                pathK = Mathf.Max(pathK, Smooth(path.HalfWidth + 4f, path.HalfWidth, d));
            }
            float h0 = baseH + noise * (1 - pathK);

            // 3. Flat ground at the places that need it.
            h0 = Flatten(h0, p, IslandLayout.GetPlace(IslandLayout.Harbour).XZ, 40, 65, 2f);
            h0 = Flatten(h0, p, IslandLayout.GetPlace(IslandLayout.Lighthouse).XZ, 16, 30, 55f);
            h0 = Flatten(h0, p, IslandLayout.GetPlace(IslandLayout.Temple).XZ, 22, 38, 30f);
            h0 = Flatten(h0, p, new Vector2(388, 144), 7, 16, 25f);
            h0 = Flatten(h0, p, new Vector2(420, 144), 7, 16, 25f);

            // 4. Coast: land falls to a beach, the sea floor drops away. High ground meets the sea as cliffs.
            float coast = IslandLayout.SignedCoastDistance(p);
            float h;
            if (coast >= 0)
            {
                float ramp = Mathf.Lerp(45f, 14f, Mathf.InverseLerp(20f, 45f, h0));
                h = Mathf.Lerp(0.6f, h0, Mathf.SmoothStep(0, 1, coast / ramp));
            }
            else h = Mathf.Lerp(0.6f, -14f, Mathf.SmoothStep(0, 1, -coast / 35f));

            // 5. Ravine: steep walls, floor at the bottom, a sea inlet at the mouth, shallowing at the head.
            float rd = IslandLayout.DistanceToPolyline(p, IslandLayout.Ravine, out float along);
            float hw = IslandLayout.RavineHalfWidth * Mathf.Lerp(1f, 0.45f, Smooth(0.86f, 1f, along));
            if (rd < hw + 1f)
            {
                float floor = along < 0.25f
                    ? Mathf.Lerp(-7f, IslandLayout.RavineFloorAtBridge, Smooth(0.08f, 0.25f, along))
                    : IslandLayout.RavineFloorAtBridge + 1.5f * Smooth(0.5f, 0.85f, along);
                floor = Mathf.Lerp(floor, h, Smooth(0.86f, 1f, along));
                float wall = Smooth(hw * 0.55f, hw, rd);
                h = Mathf.Min(h, Mathf.Lerp(floor, h, wall));
            }

            // 6. Temple gate tunnel: a trench sloping down from the temple to the chamber.
            var gate = IslandLayout.GetPath("temple_gate");
            float gd = IslandLayout.DistanceToPolyline(p, gate.Points, out float gt);
            if (gd < gate.HalfWidth + 4f)
            {
                float floor = Mathf.Lerp(30f, IslandLayout.ChamberFloor, Smooth(0.08f, 0.92f, gt));
                h = Mathf.Min(h, Mathf.Lerp(floor, h, Smooth(gate.HalfWidth, gate.HalfWidth + 3.5f, gd)));
            }

            // 7. The sunken chamber.
            float cd = Vector2.Distance(p, IslandLayout.GetPlace(IslandLayout.Chamber).XZ);
            if (cd < IslandLayout.ChamberRadius + 3f)
                h = Mathf.Min(h, Mathf.Lerp(IslandLayout.ChamberFloor, h,
                    Smooth(IslandLayout.ChamberRadius - 4f, IslandLayout.ChamberRadius + 2f, cd)));

            return h;
        }

        static float Flatten(float h, Vector2 p, Vector2 c, float inner, float outer, float target)
            => Mathf.Lerp(h, target, Smooth(outer, inner, Vector2.Distance(p, c)));

        /// <summary>0 at a, 1 at b, smooth in between (works with a &gt; b too).</summary>
        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }

        static Terrain BuildTerrain()
        {
            var layers = new[]
            {
                Layer("Grass", new Color(0.42f, 0.52f, 0.33f), new Color(0.34f, 0.43f, 0.27f), 4f, true),
                Layer("Rock", new Color(0.50f, 0.49f, 0.46f), new Color(0.44f, 0.43f, 0.41f), 6f, false),
                Layer("Sand", new Color(0.80f, 0.74f, 0.58f), new Color(0.74f, 0.68f, 0.53f), 4f, false),
                Layer("Path", new Color(0.55f, 0.44f, 0.31f), new Color(0.50f, 0.40f, 0.28f), 2f, false),
            };

            // Update the asset in place on rebuilds: deleting and re-creating it at the same path lost the paint.
            string path = TerrainDir + "/TerrainData_Island.asset";
            var td = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            bool isNew = td == null;
            if (isNew) td = new TerrainData();
            td.heightmapResolution = HeightRes;
            td.alphamapResolution = AlphaRes;
            td.baseMapResolution = 512;
            td.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);
            td.terrainLayers = layers;

            var heights = new float[HeightRes, HeightRes];
            for (int iz = 0; iz < HeightRes; iz++)
            for (int ix = 0; ix < HeightRes; ix++)
            {
                var p = new Vector2(TerrainOrigin.x + ix * TerrainSize / (HeightRes - 1),
                                    TerrainOrigin.z + iz * TerrainSize / (HeightRes - 1));
                heights[iz, ix] = Mathf.Clamp01((HeightAt(p) - TerrainOrigin.y) / TerrainHeight);
            }
            td.SetHeights(0, 0, heights);
            if (isNew) AssetDatabase.CreateAsset(td, path);
            _td = td;

            PaintTerrain(td);
            EditorUtility.SetDirty(td);
            AssetDatabase.SaveAssets();

            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "Terrain";
            go.transform.position = TerrainOrigin;
            go.isStatic = true;
            var terrain = go.GetComponent<Terrain>();
            terrain.heightmapPixelError = 6;
            terrain.basemapDistance = 250;
            terrain.drawInstanced = true;
            return terrain;
        }

        static void PaintTerrain(TerrainData td)
        {
            var maps = new float[AlphaRes, AlphaRes, 4];
            for (int iz = 0; iz < AlphaRes; iz++)
            for (int ix = 0; ix < AlphaRes; ix++)
            {
                float nx = (ix + 0.5f) / AlphaRes, nz = (iz + 0.5f) / AlphaRes;
                var p = new Vector2(TerrainOrigin.x + nx * TerrainSize, TerrainOrigin.z + nz * TerrainSize);
                float h = td.GetInterpolatedHeight(nx, nz) + TerrainOrigin.y;
                float steep = td.GetSteepness(nx, nz);

                float path = 0;
                foreach (var pa in IslandLayout.Paths)
                {
                    float d = IslandLayout.DistanceToPolyline(p, pa.Points);
                    path = Mathf.Max(path, Smooth(pa.HalfWidth + 1f, pa.HalfWidth - 0.5f, d));
                }
                float rock = Smooth(32f, 42f, steep);
                float sand = Smooth(3.5f, 1.5f, h) * (1 - rock);
                path *= 1 - rock;
                float grass = Mathf.Max(0, 1 - rock - sand - path);
                float sum = grass + rock + sand + path;
                maps[iz, ix, 0] = grass / sum;
                maps[iz, ix, 1] = rock / sum;
                maps[iz, ix, 2] = sand / sum;
                maps[iz, ix, 3] = path / sum;
            }
            td.SetAlphamaps(0, 0, maps);
        }

        static TerrainLayer Layer(string name, Color a, Color b, float tile, bool grid)
        {
            string texPath = $"{TerrainDir}/GB_{name}_Tex.asset";
            string layerPath = $"{TerrainDir}/GB_{name}.terrainlayer";

            const int n = 64;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            bool newTex = tex == null;
            if (newTex) tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "GB_" + name };
            tex.wrapMode = TextureWrapMode.Repeat;
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float k = Mathf.PerlinNoise(x * 0.15f, y * 0.15f);
                var c = Color.Lerp(a, b, k);
                if (grid && (x == 0 || y == 0)) c *= 0.78f;   // 1 grid square = one tile = 4 m
                // URP terrain reads diffuse alpha as smoothness (1 looked wet) and also uses it when blending
                // layers (0 broke the blend). A small equal value keeps it matte and the blend intact.
                c.a = 0.1f;
                px[y * n + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply(true);
            if (newTex) AssetDatabase.CreateAsset(tex, texPath);
            else EditorUtility.SetDirty(tex);

            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            bool newLayer = layer == null;
            if (newLayer) layer = new TerrainLayer();
            layer.diffuseTexture = tex;
            layer.tileSize = new Vector2(tile, tile);
            layer.smoothness = 0f;
            if (newLayer) AssetDatabase.CreateAsset(layer, layerPath);
            else EditorUtility.SetDirty(layer);
            return layer;
        }

        public static float GroundY(Vector2 xz)
        {
            float nx = (xz.x - TerrainOrigin.x) / TerrainSize, nz = (xz.y - TerrainOrigin.z) / TerrainSize;
            return _td.GetInterpolatedHeight(nx, nz) + TerrainOrigin.y;
        }

        static Vector3 OnGround(Vector2 xz, float up = 0) => IslandLayout.ToWorld(xz, GroundY(xz) + up);

        // ---------------------------------------------------------------- light, sky, sea

        static void BuildEnvironment()
        {
            var sun = new GameObject("Sun");
            var light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.9f, 0.78f);
            light.intensity = 1.6f;
            light.shadows = LightShadows.Soft;
            sun.AddComponent<UniversalAdditionalLightData>();
            // Late afternoon sun, low in the west (story starts at golden hour). Phase 4 animates this.
            sun.transform.rotation = Quaternion.Euler(28f, 110f, 0f);
            RenderSettings.sun = light;

            var volGo = new GameObject("Global Volume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            var guids = AssetDatabase.FindAssets("SampleSceneProfile t:VolumeProfile");
            if (guids.Length > 0)
                vol.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(AssetDatabase.GUIDToAssetPath(guids[0]));

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 250f;
            RenderSettings.fogEndDistance = 1400f;
            RenderSettings.fogColor = new Color(0.72f, 0.78f, 0.84f);
        }

        static void BuildSea(Mats m)
        {
            var sea = GameObject.CreatePrimitive(PrimitiveType.Plane);
            sea.name = "Sea";
            sea.transform.position = new Vector3(420, 0, 250);
            sea.transform.localScale = new Vector3(400, 1, 400);   // 4 km square
            Object.DestroyImmediate(sea.GetComponent<Collider>());
            sea.GetComponent<Renderer>().sharedMaterial = m.Sea;
            sea.isStatic = true;

            // Deep water (more than 1.2 m) is not walkable for AI either: same rule as the player controller.
            var deep = new GameObject("DeepWaterNavBlock");
            var vol = deep.AddComponent<Unity.AI.Navigation.NavMeshModifierVolume>();
            vol.center = new Vector3(420, -15.6f, 250);
            vol.size = new Vector3(1600, 28.8f, 1600);   // y from -30 to -1.2
            vol.area = 1;                               // Not Walkable
        }

        // ---------------------------------------------------------------- landmarks

        static GreyboxToggles BuildLandmarks(Transform root, Mats m)
        {
            var toggles = new GameObject("StoryToggles").AddComponent<GreyboxToggles>();
            toggles.transform.SetParent(root);

            // Harbour: piers into the bay, the wreck, a shed, the timber and gear.
            var harbour = Area(root, "Area_Harbour");
            float pierY = 1.3f;
            foreach (var x in new[] { 128f, 156f, 184f })
                Box(harbour, "Pier", new Vector3(x, pierY, 54), new Vector3(3.5f, 0.6f, 40), m.Wood);
            Box(harbour, "Wreck", new Vector3(212, 1.5f, 22), new Vector3(9, 7, 32), m.DarkWood, Quaternion.Euler(0, 35, 16));
            Box(harbour, "Shed", OnGround(new Vector2(118, 116), 3), new Vector3(12, 6, 8), m.Stone);
            for (int i = 0; i < 5; i++)
                Box(harbour, "Crate", OnGround(new Vector2(170 + (i % 3) * 1.6f, 104 + (i / 3) * 1.6f), 0.6f + (i / 3) * 1.2f),
                    Vector3.one * 1.2f, m.Wood);
            Box(harbour, "TimberPlanks", OnGround(new Vector2(160, 102), 0.3f), new Vector3(1.4f, 0.5f, 4), m.Timber);
            var gear = Prim(harbour, PrimitiveType.Cylinder, "BrassGear", OnGround(new Vector2(146, 104), 0.55f),
                new Vector3(0.9f, 0.08f, 0.9f), m.Brass, Quaternion.Euler(90, 0, 0));
            Object.DestroyImmediate(gear.GetComponent<Collider>());

            // Lighthouse on the cliff.
            var lh = Area(root, "Area_Lighthouse");
            var lhPos = IslandLayout.GetPlace(IslandLayout.Lighthouse).XZ;
            float lhY = GroundY(lhPos);
            Prim(lh, PrimitiveType.Cylinder, "Tower", IslandLayout.ToWorld(lhPos, lhY + 14), new Vector3(9, 14, 9), m.Stone);
            Prim(lh, PrimitiveType.Cylinder, "LampRoom", IslandLayout.ToWorld(lhPos, lhY + 30), new Vector3(7, 2, 7), m.Glass);
            Prim(lh, PrimitiveType.Cylinder, "Roof", IslandLayout.ToWorld(lhPos, lhY + 33), new Vector3(8, 1, 8), m.Roof);
            Box(lh, "KeepersCottage", OnGround(lhPos + new Vector2(18, -10), 2.5f), new Vector3(8, 5, 6), m.Stone);

            // Broken bridge over the ravine.
            var br = Area(root, "Area_Bridge");
            var west = new Vector3(388, 25.5f, 144);
            var east = new Vector3(420, 25.5f, 144);
            west.y = GroundY(new Vector2(388, 144)) + 0.3f;
            east.y = GroundY(new Vector2(420, 144)) + 0.3f;
            // 9.6 m gap: too wide to jump even for Aria at a sprint.
            DeckSpan(br, "BridgeDeck_West", west, east, 0f, 0.35f, m.Wood);
            DeckSpan(br, "BridgeDeck_East", west, east, 0.65f, 1f, m.Wood);
            var span = DeckSpan(br, "BridgeRepairSpan", west, east, 0.35f, 0.65f, m.Timber);
            span.SetActive(false);
            toggles.bridgeRepairSpan = span;
            foreach (var end in new[] { west, east })
            foreach (var side in new[] { -1.8f, 1.8f })
                Prim(br, PrimitiveType.Cylinder, "Post", end + new Vector3(0, 3f, side), new Vector3(0.4f, 3.2f, 0.4f), m.DarkWood);
            // Aria's climb: a vertical rock face on each ravine wall, 30 m north of the bridge. The terrain slope is
            // too coarse to climb, so each face is a rock block filling the wall with a sheer inner side.
            const float climbZ = 176f;
            float cx = 404f, bestDz = float.MaxValue;
            foreach (var rp in IslandLayout.Ravine)
                if (Mathf.Abs(rp.y - climbZ) < bestDz) { bestDz = Mathf.Abs(rp.y - climbZ); cx = rp.x; }
            float floorY = GroundY(new Vector2(cx, climbZ));
            foreach (var side in new[] { -1f, 1f })
            {
                float faceX = cx + side * 5.5f;
                float topY = GroundY(new Vector2(cx + side * 11f, climbZ));
                var block = Box(br, "ClimbRock", new Vector3(cx + side * 8.5f, (floorY - 2f + topY) / 2f, climbZ),
                    new Vector3(6f, topY - floorY + 2f, 5f), m.Climb);
                var faceGo = new GameObject(side < 0 ? "ClimbFace_West" : "ClimbFace_East");
                faceGo.transform.SetParent(br);
                faceGo.transform.SetPositionAndRotation(new Vector3(faceX, floorY, climbZ),
                    Quaternion.LookRotation(new Vector3(-side, 0, 0)));
                var face = faceGo.AddComponent<ClimbFace>();
                face.width = 4f;
                face.bottomY = floorY;
                face.topY = topY;
                face.topExitDepth = 1.6f;
                block.isStatic = true;
            }

            // Forest: traps along the hidden trail (trees are placed separately).
            var forest = Area(root, "Area_Forest");
            var trail = IslandLayout.GetPath("forest_trail").Points;
            foreach (var t in new[] { 0.3f, 0.55f, 0.72f })
            {
                var trap = Prim(forest, PrimitiveType.Cylinder, "Snare", OnGround(Sample(trail, t), 0.05f),
                    new Vector3(1.2f, 0.05f, 1.2f), m.Trap);
                Object.DestroyImmediate(trap.GetComponent<Collider>());
            }

            // Thorn wall from the ravine head to the north coast; the hidden trail is the only gap.
            var barriers = Area(root, "Barriers");
            var a = IslandLayout.ThornWallStart;
            var b = IslandLayout.ThornWallEnd;
            float len = Vector2.Distance(a, b);
            int n = Mathf.CeilToInt(len / 4f);
            var gapPoints = new List<Vector2>();
            for (int i = 0; i < n; i++)
            {
                var c = Vector2.Lerp(a, b, (i + 0.5f) / n);
                if (IslandLayout.DistanceToPolyline(c, trail) < 4.5f) { gapPoints.Add(c); continue; }
                var dir = (b - a).normalized;
                Box(barriers, "ThornWall", OnGround(c, 2.5f), new Vector3(3.5f, 7f, 4.6f), m.Thorn,
                    Quaternion.LookRotation(new Vector3(dir.x, 0, dir.y)));
            }
            if (gapPoints.Count > 0)
            {
                var mid = Vector2.zero;
                foreach (var g in gapPoints) mid += g;
                mid /= gapPoints.Count;
                var dir = (b - a).normalized;
                var over = Box(barriers, "HiddenTrailOvergrowth", OnGround(mid, 2.5f),
                    new Vector3(4f, 7f, gapPoints.Count * 4.6f + 1f), m.Overgrowth, Quaternion.LookRotation(new Vector3(dir.x, 0, dir.y)));
                toggles.trailOvergrowth = over;
            }

            // Temple: facade across the start of the tunnel, with a locked door in the middle.
            var temple = Area(root, "Area_Temple");
            var gatePath = IslandLayout.GetPath("temple_gate").Points;
            var doorXZ = Sample(gatePath, 0.1f);
            var fwd2 = (Sample(gatePath, 0.14f) - Sample(gatePath, 0.06f)).normalized;
            var fwd = new Vector3(fwd2.x, 0, fwd2.y);
            var rot = Quaternion.LookRotation(fwd);
            var right = rot * Vector3.right;
            float doorY = GroundY(Sample(gatePath, 0.02f));
            var doorBase = IslandLayout.ToWorld(doorXZ, doorY);
            Box(temple, "Facade_Left", doorBase + right * -9f + Vector3.up * 6, new Vector3(11, 12, 6), m.TempleStone, rot);
            Box(temple, "Facade_Right", doorBase + right * 9f + Vector3.up * 6, new Vector3(11, 12, 6), m.TempleStone, rot);
            Box(temple, "Lintel", doorBase + Vector3.up * 11, new Vector3(7.2f, 2, 6), m.TempleStone, rot);
            var door = Box(temple, "TempleGateDoor", doorBase + Vector3.up * 5, new Vector3(7f, 10, 1.2f), m.Door, rot);
            toggles.templeGateDoor = door;
            var mech = Prim(temple, PrimitiveType.Cylinder, "GearMechanism", doorBase + right * -4.6f + Vector3.up * 3.5f - fwd * 3.2f,
                new Vector3(2f, 0.2f, 2f), m.Brass, rot * Quaternion.Euler(90, 0, 0));
            Object.DestroyImmediate(mech.GetComponent<Collider>());
            // The tunnel behind the door: walled where it is shallow, roofed where it is deep, so the gate is the
            // only way in. The roof is walkable plateau.
            var chXZ = IslandLayout.GetPlace(IslandLayout.Chamber).XZ;
            float gateHw = IslandLayout.GetPath("temple_gate").HalfWidth;
            for (int i = 1; i < gatePath.Length; i++)
            {
                float t = i / (float)(gatePath.Length - 1);
                if (t < 0.1f) continue;
                Vector2 a2 = gatePath[i - 1], b2 = gatePath[i], mid = (a2 + b2) / 2, d2 = b2 - a2;
                if (Vector2.Distance(mid, chXZ) < IslandLayout.ChamberRadius - 1f) continue;
                var perp = new Vector2(-d2.y, d2.x).normalized;
                var segRot = Quaternion.LookRotation(new Vector3(d2.x, 0, d2.y));
                if (t <= 0.34f)
                {
                    foreach (float s in new[] { -1f, 1f })
                    {
                        var wp = mid + perp * s * (gateHw + 1.2f);
                        Box(temple, "TunnelWall", OnGround(wp, 3f), new Vector3(1.6f, 8f, d2.magnitude + 1f), m.TempleStone, segRot);
                    }
                }
                if (t >= 0.24f)
                {
                    float edgeY = Mathf.Max(GroundY(mid + perp * (gateHw + 4f)), GroundY(mid - perp * (gateHw + 4f)));
                    Box(temple, "TunnelRoof", IslandLayout.ToWorld(mid, edgeY + 0.4f), new Vector3(16f, 1.2f, d2.magnitude + 2f),
                        m.TempleStone, segRot);
                }
            }

            // Rim wall round the chamber pit (the tunnel passes underneath it).
            const int rimSegments = 48;
            float rimR = IslandLayout.ChamberRadius + 2.5f;
            for (int i = 0; i < rimSegments; i++)
            {
                float ang = i * Mathf.PI * 2 / rimSegments;
                var dir2 = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                var rp = chXZ + dir2 * rimR;
                if (IslandLayout.DistanceToPolyline(rp, gatePath) < gateHw + 4.5f) continue;
                Box(temple, "ChamberRim", OnGround(rp, 1.2f), new Vector3(1.2f, 3.5f, rimR * Mathf.PI * 2 / rimSegments + 0.6f),
                    m.TempleStone, Quaternion.LookRotation(new Vector3(-dir2.y, 0, dir2.x)));
            }

            // Chamber: pedestal with the Sun Crystal.
            var ch = Area(root, "Area_Chamber");
            Prim(ch, PrimitiveType.Cylinder, "Pedestal", IslandLayout.ToWorld(chXZ, IslandLayout.ChamberFloor + 0.6f),
                new Vector3(2.5f, 0.6f, 2.5f), m.TempleStone);
            var crystal = Prim(ch, PrimitiveType.Sphere, "SunCrystal", IslandLayout.ToWorld(chXZ, IslandLayout.ChamberFloor + 2f),
                new Vector3(0.7f, 1.1f, 0.7f), m.Crystal);
            Object.DestroyImmediate(crystal.GetComponent<Collider>());
            var glow = new GameObject("CrystalLight").AddComponent<Light>();
            glow.transform.SetParent(ch);
            glow.transform.position = IslandLayout.ToWorld(chXZ, IslandLayout.ChamberFloor + 3f);
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.8f, 0.4f);
            glow.range = 25;
            glow.intensity = 4;

            toggles.Set(bridgeRepaired: false, trailOpen: false, gateOpen: false);
            return toggles;
        }

        static GameObject DeckSpan(Transform parent, string name, Vector3 west, Vector3 east, float t0, float t1, Material mat)
        {
            var a = Vector3.Lerp(west, east, t0);
            var b = Vector3.Lerp(west, east, t1);
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            var dir = b - a;
            var rot = Quaternion.LookRotation(dir.normalized);
            Box(go.transform, "Deck", (a + b) / 2, new Vector3(3f, 0.3f, dir.magnitude), mat, rot);
            Box(go.transform, "Rail_L", (a + b) / 2 + rot * new Vector3(-1.6f, 0.6f, 0), new Vector3(0.15f, 1.1f, dir.magnitude), mat, rot);
            Box(go.transform, "Rail_R", (a + b) / 2 + rot * new Vector3(1.6f, 0.6f, 0), new Vector3(0.15f, 1.1f, dir.magnitude), mat, rot);
            return go;
        }

        // ---------------------------------------------------------------- trees

        static int BuildTrees(Transform root, Mats m)
        {
            var parent = Area(root, "Trees");
            var rng = new System.Random(7);
            int count = 0;
            var forestCentre = new Vector2(360, 390);
            for (float x = -40; x < 880; x += 8f)
            for (float z = -20; z < 520; z += 8f)
            {
                var p = new Vector2(x + (float)rng.NextDouble() * 6f, z + (float)rng.NextDouble() * 6f);
                var e = new Vector2((p.x - forestCentre.x) / 150f, (p.y - forestCentre.y) / 95f);
                float inForest = Mathf.Clamp01(1.3f - e.magnitude);
                float chance = inForest > 0 ? 0.25f + 0.6f * inForest : 0.035f;
                if (rng.NextDouble() > chance) continue;
                if (IslandLayout.SignedCoastDistance(p) < 12f) continue;
                bool blocked = false;
                foreach (var path in IslandLayout.Paths)
                    if (IslandLayout.DistanceToPolyline(p, path.Points) < path.HalfWidth + 2.5f) { blocked = true; break; }
                if (blocked) continue;
                if (IslandLayout.DistanceToPolyline(p, IslandLayout.Ravine) < IslandLayout.RavineHalfWidth + 3f) continue;
                if (IslandLayout.DistanceToPolyline(p, new[] { IslandLayout.ThornWallStart, IslandLayout.ThornWallEnd }) < 4f) continue;
                bool nearPlace = false;
                foreach (var pl in IslandLayout.Places)
                    if (Vector2.Distance(p, pl.XZ) < pl.Radius * 0.8f) { nearPlace = true; break; }
                if (nearPlace) continue;
                if (Vector2.Distance(p, IslandLayout.GetPlace(IslandLayout.Chamber).XZ) < IslandLayout.ChamberRadius + 6f) continue;
                float y = GroundY(p);
                if (y < 2.5f) continue;
                float nx = (p.x - TerrainOrigin.x) / TerrainSize, nz = (p.y - TerrainOrigin.z) / TerrainSize;
                if (_td.GetSteepness(nx, nz) > 30f) continue;

                float s = 0.8f + (float)rng.NextDouble() * 0.5f;
                var tree = new GameObject("Tree");
                tree.transform.SetParent(parent);
                tree.transform.position = IslandLayout.ToWorld(p, y);
                tree.isStatic = true;
                var trunk = Prim(tree.transform, PrimitiveType.Cylinder, "Trunk", tree.transform.position + Vector3.up * 4f * s,
                    new Vector3(0.6f * s, 4f * s, 0.6f * s), m.Bark);
                var canopy = Prim(tree.transform, PrimitiveType.Sphere, "Canopy", tree.transform.position + Vector3.up * 9f * s,
                    new Vector3(5.5f, 6f, 5.5f) * s, inForest > 0 ? m.LeavesDark : m.Leaves);
                Object.DestroyImmediate(canopy.GetComponent<Collider>());
                count++;
            }
            return count;
        }

        // ---------------------------------------------------------------- labels

        static void BuildLabels(Transform root)
        {
            var parent = Area(root, "PlaceLabels");
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            foreach (var p in IslandLayout.Places)
            {
                var go = new GameObject("Label_" + p.Id);
                go.transform.SetParent(parent);
                float y = p.Id == IslandLayout.Chamber ? IslandLayout.ChamberFloor : GroundY(p.XZ);
                go.transform.position = IslandLayout.ToWorld(p.XZ, y + (p.Id == IslandLayout.Lighthouse ? 40 : 12));
                var tm = go.AddComponent<TextMesh>();
                tm.text = p.Name;
                tm.font = font;
                tm.fontSize = 64;
                tm.characterSize = 0.25f;
                tm.anchor = TextAnchor.MiddleCenter;
                tm.color = Color.white;
                go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                go.AddComponent<BillboardLabel>();
            }
        }

        // ---------------------------------------------------------------- player + camera

        /// <summary>
        /// The three explorers at the harbour (Aria, Kabir, Meera), each a CharacterBody with its model, climbing IK and
        /// an AI brain; one PlayerBrain drives whoever the player controls. Cameras: the third-person follow camera and
        /// a sky camera for the character switch.
        /// </summary>
        static Party BuildParty(Mats m, out Camera cam, out CinemachineBrain brain)
        {
            var harbour = IslandLayout.GetPlace(IslandLayout.Harbour).XZ;
            var spawns = new[] { harbour + new Vector2(0, 8), harbour + new Vector2(-3, 5), harbour + new Vector2(3, 5) };
            var bodies = new CharacterBody[3];
            for (int i = 0; i < 3; i++)
            {
                var name = CharacterBody.Profiles[i].Name;
                var go = new GameObject(name) { tag = "Player" };
                go.transform.position = OnGround(spawns[i], 0.1f);
                go.transform.rotation = Quaternion.Euler(0, 40, 0);
                var cc = go.AddComponent<CharacterController>();
                cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0, 0.9f, 0);
                cc.slopeLimit = 45f; cc.stepOffset = 0.5f;
                var camRoot = new GameObject("CameraRoot").transform;
                camRoot.SetParent(go.transform, false);
                camRoot.localPosition = new Vector3(0, 1.55f, 0);
                var body = go.AddComponent<CharacterBody>();
                body.profileIndex = i;
                body.cameraRoot = camRoot;
                var prefab = CharacterBuilder.LoadPrefab(name);
                if (prefab != null)
                {
                    var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, go.transform);
                    model.transform.localPosition = Vector3.zero;
                    model.transform.localRotation = Quaternion.identity;
                    model.GetComponent<ClimbIK>().controller = body;
                    body.animator = model.GetComponent<Animator>();
                }
                else
                {
                    var capsule = Prim(go.transform, PrimitiveType.Capsule, "Body", go.transform.position + Vector3.up * 0.9f,
                        new Vector3(0.7f, 0.9f, 0.7f), m.Player);
                    Object.DestroyImmediate(capsule.GetComponent<Collider>());
                    body.bodyRenderer = capsule.GetComponent<Renderer>();
                }
                go.AddComponent<AiBrain>().body = body;
                bodies[i] = body;
            }

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 2000f;
            cam.fieldOfView = 55f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            brain = camGo.AddComponent<CinemachineBrain>();
            camGo.transform.position = bodies[0].transform.position + new Vector3(0, 3, -5);

            var vcamGo = new GameObject("PlayerFollowCamera");
            var vcam = vcamGo.AddComponent<CinemachineCamera>();
            vcam.Follow = bodies[0].cameraRoot;
            vcam.Lens = new LensSettings { FieldOfView = 55f, NearClipPlane = 0.2f, FarClipPlane = 2000f };
            var pr = vcam.Priority; pr.Enabled = true; pr.Value = 10; vcam.Priority = pr;
            var tpf = vcamGo.AddComponent<CinemachineThirdPersonFollow>();
            tpf.ShoulderOffset = new Vector3(0.7f, 0.15f, 0f);
            tpf.VerticalArmLength = 0.3f;
            tpf.CameraSide = 1f;
            tpf.CameraDistance = 4.2f;
            tpf.Damping = new Vector3(0.1f, 0.3f, 0.3f);
            var obs = tpf.AvoidObstacles;
            obs.Enabled = true;
            obs.CollisionFilter = 1 << 0;  // Default layer (terrain, blocks)
            obs.IgnoreTag = "Player";      // all three explorers: the camera never bumps into a teammate
            obs.CameraRadius = 0.25f;
            obs.DampingIntoCollision = 0.05f;
            obs.DampingFromCollision = 0.4f;
            tpf.AvoidObstacles = obs;

            // The sky camera for switching: positioned by the Party during the switch, idle otherwise.
            var skyGo = new GameObject("SkySwitchCamera");
            var sky = skyGo.AddComponent<CinemachineCamera>();
            sky.Lens = new LensSettings { FieldOfView = 55f, NearClipPlane = 0.5f, FarClipPlane = 2000f };
            var sp = sky.Priority; sp.Enabled = true; sp.Value = 0; sky.Priority = sp;

            var partyGo = new GameObject("Party");
            var party = partyGo.AddComponent<Party>();
            party.members = bodies;
            party.player = partyGo.AddComponent<PlayerBrain>();
            party.followCam = vcam;
            party.skyCam = sky;
            party.cameraBrain = brain;
            partyGo.AddComponent<PartyUI>().party = party;
            return party;
        }

        // ---------------------------------------------------------------- helpers

        static Transform Area(Transform root, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root);
            go.isStatic = true;
            return go.transform;
        }

        static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat, Quaternion? rot = null)
            => Prim(parent, PrimitiveType.Cube, name, pos, size, mat, rot);

        static GameObject Prim(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat,
            Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(pos, rot ?? Quaternion.identity);
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.isStatic = parent == null || parent.gameObject.isStatic || parent.name != "Player";
            return go;
        }

        static Vector2 Sample(Vector2[] line, float t)
        {
            float total = IslandLayout.PolylineLength(line), want = t * total, acc = 0;
            for (int i = 1; i < line.Length; i++)
            {
                float seg = Vector2.Distance(line[i - 1], line[i]);
                if (acc + seg >= want) return Vector2.Lerp(line[i - 1], line[i], (want - acc) / Mathf.Max(seg, 1e-4f));
                acc += seg;
            }
            return line[line.Length - 1];
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int i = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, i));
            AssetDatabase.CreateFolder(path.Substring(0, i), path.Substring(i + 1));
        }

        static void AddSceneToBuild(string path)
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            list.RemoveAll(s => s.path == path);
            list.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        class Mats
        {
            public readonly Material Wood = Mat("Wood", new Color(0.55f, 0.42f, 0.30f));
            public readonly Material DarkWood = Mat("DarkWood", new Color(0.30f, 0.23f, 0.17f));
            public readonly Material Timber = Mat("Timber", new Color(0.86f, 0.66f, 0.38f));
            public readonly Material Stone = Mat("Stone", new Color(0.70f, 0.70f, 0.68f));
            public readonly Material TempleStone = Mat("TempleStone", new Color(0.62f, 0.58f, 0.50f));
            public readonly Material Roof = Mat("Roof", new Color(0.55f, 0.20f, 0.18f));
            public readonly Material Glass = Mat("Glass", new Color(0.55f, 0.70f, 0.75f), 0.9f);
            public readonly Material Brass = Mat("Brass", new Color(0.80f, 0.62f, 0.25f), 0.7f);
            public readonly Material Door = Mat("Door", new Color(0.40f, 0.33f, 0.45f));
            public readonly Material Climb = Mat("ClimbFace", new Color(0.95f, 0.65f, 0.25f));
            public readonly Material Trap = Mat("Trap", new Color(0.80f, 0.20f, 0.15f));
            public readonly Material Thorn = Mat("Thorn", new Color(0.16f, 0.24f, 0.13f));
            public readonly Material Overgrowth = Mat("Overgrowth", new Color(0.30f, 0.45f, 0.22f));
            public readonly Material Bark = Mat("Bark", new Color(0.36f, 0.28f, 0.20f));
            public readonly Material Leaves = Mat("Leaves", new Color(0.33f, 0.50f, 0.27f));
            public readonly Material LeavesDark = Mat("LeavesDark", new Color(0.20f, 0.36f, 0.20f));
            public readonly Material Sea = Mat("Sea", new Color(0.12f, 0.38f, 0.50f), 0.85f);
            public readonly Material Player = Mat("Player", Color.white);
            public readonly Material Crystal = Mat("SunCrystal", new Color(1f, 0.85f, 0.45f), 0.8f, new Color(4f, 3f, 1.2f));
        }

        static Material Mat(string name, Color color, float smoothness = 0.15f, Color? emission = null)
        {
            string path = $"{MatDir}/GB_{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(GraphicsSettings.currentRenderPipeline.defaultMaterial.shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.enableInstancing = true;
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
