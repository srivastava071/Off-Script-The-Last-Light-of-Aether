using UnityEngine;

namespace OffScript.Core
{
    /// <summary>
    /// The Low / Medium / High presets (DESIGN §10). The URP asset per level (render scale, shadows) is set up in
    /// Project Settings by the editor tool; this applies the per-scene part: grass distance and density, terrain
    /// detail, LOD bias. F6 cycles presets in play.
    /// </summary>
    public static class QualityApplier
    {
        public static string Current => QualitySettings.names[QualitySettings.GetQualityLevel()];

        public static void Cycle() => Apply((QualitySettings.GetQualityLevel() + 1) % QualitySettings.names.Length);

        public static bool Apply(string name)
        {
            int i = System.Array.IndexOf(QualitySettings.names, name);
            if (i < 0) return false;
            Apply(i);
            return true;
        }

        public static void Apply(int level)
        {
            QualitySettings.SetQualityLevel(level, true);
            ApplyScene();
        }

        /// <summary>How far trees keep full detail for the current preset (menus and cutscenes raise it).</summary>
        public static float NormalLodBias => Current == "Low" ? 0.6f : Current == "High" ? 1.5f : 1f;

        /// <summary>Per-scene settings for the current level; call after the scene loads too.</summary>
        public static void ApplyScene()
        {
            string n = Current;
            float grass = n == "Low" ? 22f : n == "High" ? 60f : 35f;
            float density = n == "Low" ? 0.55f : n == "High" ? 1f : 0.8f;
            float pixelError = n == "Low" ? 10f : n == "High" ? 4f : 7f;
            foreach (var t in Terrain.activeTerrains)
            {
                t.detailObjectDistance = grass;
                t.detailObjectDensity = density;
                t.heightmapPixelError = pixelError;
            }
            QualitySettings.lodBias = NormalLodBias;
        }
    }
}
