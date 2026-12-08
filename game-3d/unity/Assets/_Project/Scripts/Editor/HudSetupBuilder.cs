using System.IO;
using System.Linq;
using OffScript.Brains;
using OffScript.Characters;
using OffScript.Environment;
using OffScript.Story;
using OffScript.UI;
using OffScript.World;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace OffScript.EditorTools
{
    /// <summary>
    /// Phase 7: renders the map picture (the island from straight above at noon, no fog) into Resources/UI/IslandMap.png,
    /// and adds the menus, map and menu camera to the story scene. Run after StorySetupBuilder.
    /// </summary>
    public static class HudSetupBuilder
    {
        public const string MapPath = "Assets/_Project/Resources/UI/IslandMap.png";

        public static string Run()
        {
            var party = Object.FindFirstObjectByType<Party>();
            var director = Object.FindFirstObjectByType<StoryDirector>();
            if (party == null || director == null) return "HUD setup: no party / story director in the scene";

            string map = BakeMap(2048);

            var old = GameObject.Find("GameUI");
            if (old != null) Object.DestroyImmediate(old);
            var ui = new GameObject("GameUI");

            // menu camera: circles the island behind the main menu
            var camGo = new GameObject("MenuCam");
            camGo.transform.SetParent(ui.transform);
            var cam = camGo.AddComponent<CinemachineCamera>();
            var pr = cam.Priority; pr.Enabled = true; pr.Value = 0; cam.Priority = pr;
            cam.Lens = new LensSettings { FieldOfView = 42, NearClipPlane = 0.5f, FarClipPlane = 2000 };

            var menus = ui.AddComponent<GameMenus>();
            menus.party = party;
            menus.director = director;
            menus.menuCam = cam;
            // a slow, low orbit off the west coast: harbour, cliff stairs and the lighthouse against the sea
            menus.orbitCentre = new Vector3(130, 14, 280);
            menus.orbitRadius = 200f;
            menus.orbitHeight = 26f;
            menus.orbitSeconds = 120f;
            var mapUi = ui.AddComponent<MapUI>();
            mapUi.party = party;
            mapUi.director = director;
            ui.AddComponent<OffScript.Audio.GameAudio>();
            return $"HUD: {map}, menus, map, audio";
        }

        /// <summary>Top-down orthographic render of x 0..900, z -190..710 (see MapUI) at storm 0, sun high, no fog.</summary>
        public static string BakeMap(int size)
        {
            var storm = Object.FindFirstObjectByType<StormController>();
            float oldProgress = storm != null ? storm.progress : 0;
            bool oldFog = RenderSettings.fog;
            var sun = storm != null ? storm.sun : null;
            Quaternion oldSun = sun != null ? sun.transform.rotation : Quaternion.identity;
            float oldSunI = sun != null ? sun.intensity : 1;

            // things that don't belong on a map
            var hide = Object.FindObjectsByType<CharacterBody>(FindObjectsSortMode.None).Select(c => c.gameObject)
                .Concat(Object.FindObjectsByType<BillboardLabel>(FindObjectsSortMode.None).Select(c => c.gameObject))
                .Concat(Object.FindObjectsByType<RainController>(FindObjectsSortMode.None).Select(c => c.gameObject))
                .Where(g => g.activeSelf).ToList();
            if (storm != null && storm.stormWall != null && storm.stormWall.gameObject.activeSelf) hide.Add(storm.stormWall.gameObject);
            foreach (var g in hide) g.SetActive(false);

            var go = new GameObject("MapCam");
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = MapUI.MapSize / 2;
            cam.transform.position = new Vector3(MapUI.MapMinX + MapUI.MapSize / 2, 400, MapUI.MapMinZ + MapUI.MapSize / 2);
            cam.transform.rotation = Quaternion.Euler(90, 0, 0);
            cam.nearClipPlane = 1; cam.farClipPlane = 900;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.36f, 0.45f);
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.renderShadows = true;
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            try
            {
                RenderSettings.fog = false;
                if (sun != null) { sun.transform.rotation = Quaternion.Euler(62, 35, 0); sun.intensity = Mathf.Max(oldSunI, 1.4f); }
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                Stylize(tex);
                Directory.CreateDirectory(Path.GetDirectoryName(MapPath));
                File.WriteAllBytes(MapPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            finally
            {
                RenderSettings.fog = oldFog;
                if (sun != null) { sun.transform.rotation = oldSun; sun.intensity = oldSunI; }
                if (storm != null) storm.progress = oldProgress;
                foreach (var g in hide) g.SetActive(true);
                cam.targetTexture = null;
                Object.DestroyImmediate(go);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
            AssetDatabase.ImportAsset(MapPath);
            var imp = (TextureImporter)AssetImporter.GetAtPath(MapPath);
            imp.textureType = TextureImporterType.Default;
            imp.mipmapEnabled = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.maxTextureSize = size;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            return $"map {size}px";
        }

        /// <summary>
        /// Map-like: land toned down a little; the sea (which the water shader can't show from straight above) painted
        /// from the coastline — light turquoise in the shallows, deep blue offshore — keeping piers and boats.
        /// </summary>
        static void Stylize(Texture2D tex)
        {
            int n = tex.width;
            var px = tex.GetPixels();
            Color shallow = new Color(0.36f, 0.72f, 0.74f), deep = new Color(0.12f, 0.32f, 0.47f), foam = new Color(0.86f, 0.93f, 0.9f);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y * n + x;
                var c = px[i];
                var world = new Vector2(MapUI.MapMinX + (x + 0.5f) / n * MapUI.MapSize, MapUI.MapMinZ + (y + 0.5f) / n * MapUI.MapSize);
                float d = IslandLayout.SignedCoastDistance(world);      // > 0 on land
                Color.RGBToHSV(c, out float h, out float s, out float v);
                if (d < -1.5f && s < 0.22f)
                {
                    float k = Mathf.InverseLerp(0, 70, -d);
                    var sea = Color.Lerp(shallow, deep, Mathf.SmoothStep(0, 1, k));
                    float wave = 0.012f * Mathf.Sin(world.x * 0.09f + world.y * 0.05f) * Mathf.Sin(world.y * 0.11f);
                    sea += new Color(wave, wave, wave);
                    if (-d < 5f) sea = Color.Lerp(foam, sea, Mathf.InverseLerp(1.5f, 5f, -d));
                    px[i] = sea;
                    continue;
                }
                s = Mathf.Clamp01(s * 0.82f);
                v = Mathf.Clamp01(v * 0.9f);
                px[i] = Color.HSVToRGB(h, s, v);
            }
            tex.SetPixels(px);
            tex.Apply();
        }
    }
}
