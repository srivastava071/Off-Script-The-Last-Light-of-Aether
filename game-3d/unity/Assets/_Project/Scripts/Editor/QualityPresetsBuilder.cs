using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OffScript.EditorTools
{
    /// <summary>
    /// Creates the Low / Medium / High quality levels (DESIGN §10), each with its own URP asset, and makes Medium the
    /// default for Windows. Menu: Off Script → Set Up Quality Presets. Safe to re-run.
    /// </summary>
    public static class QualityPresetsBuilder
    {
        const string Dir = "Assets/_Project/Settings";

        struct Preset
        {
            public string Name;
            public float RenderScale, ShadowDistance, LodBias;
            public int Cascades, ShadowRes;
            public bool SoftShadows;
        }

        static readonly Preset[] Presets =
        {
            new Preset { Name = "Low", RenderScale = 0.7f, ShadowDistance = 45, Cascades = 1, ShadowRes = 1024, SoftShadows = false, LodBias = 0.6f },
            new Preset { Name = "Medium", RenderScale = 0.8f, ShadowDistance = 80, Cascades = 2, ShadowRes = 2048, SoftShadows = true, LodBias = 1f },
            new Preset { Name = "High", RenderScale = 1f, ShadowDistance = 120, Cascades = 4, ShadowRes = 2048, SoftShadows = true, LodBias = 1.5f },
        };

        [MenuItem("Off Script/Set Up Quality Presets")]
        public static string Run()
        {
            var log = new StringBuilder();
            string src = AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("PC_RPAsset t:UniversalRenderPipelineAsset")[0]);
            var assets = new UniversalRenderPipelineAsset[Presets.Length];
            for (int i = 0; i < Presets.Length; i++)
            {
                var p = Presets[i];
                string path = $"{Dir}/URP_{p.Name}.asset";
                if (AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path) == null) AssetDatabase.CopyAsset(src, path);
                var a = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                var so = new SerializedObject(a);
                Set(so, "m_RenderScale", p.RenderScale, log);
                Set(so, "m_ShadowDistance", p.ShadowDistance, log);
                Set(so, "m_ShadowCascadeCount", p.Cascades, log);
                Set(so, "m_MainLightShadowmapResolution", p.ShadowRes, log);
                Set(so, "m_SoftShadowsSupported", p.SoftShadows, log);
                Set(so, "m_RequireOpaqueTexture", false, log);   // nothing samples it: saves a full-screen copy per frame
                Set(so, "m_RequireDepthTexture", true, log);     // the water's foam and depth colour need it
                Set(so, "m_SupportsHDR", true, log);
                Set(so, "m_MSAA", 1, log);
                so.ApplyModifiedPropertiesWithoutUndo();
                assets[i] = a;
                log.AppendLine($"{p.Name}: scale {a.renderScale}, shadows {a.shadowDistance} m × {a.shadowCascadeCount} cascades @ {a.mainLightShadowmapResolution}");
            }

            var qs = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            var levels = qs.FindProperty("m_QualitySettings");
            levels.arraySize = Presets.Length;
            for (int i = 0; i < Presets.Length; i++)
            {
                var e = levels.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("name").stringValue = Presets[i].Name;
                e.FindPropertyRelative("customRenderPipeline").objectReferenceValue = assets[i];
                e.FindPropertyRelative("lodBias").floatValue = Presets[i].LodBias;
                e.FindPropertyRelative("vSyncCount").intValue = 1;
                e.FindPropertyRelative("antiAliasing").intValue = 0;
                e.FindPropertyRelative("anisotropicTextures").intValue = Presets[i].Name == "Low" ? 0 : 1;
                e.FindPropertyRelative("realtimeReflectionProbes").boolValue = false;
                e.FindPropertyRelative("softParticles").boolValue = false;
                // The template's first level was "Mobile", excluded from desktop builds: every preset must ship everywhere.
                var excluded = e.FindPropertyRelative("excludedTargetPlatforms");
                if (excluded != null) excluded.arraySize = 0;
            }
            var perPlatform = qs.FindProperty("m_PerPlatformDefaultQuality");
            for (int i = 0; i < perPlatform.arraySize; i++)
                perPlatform.GetArrayElementAtIndex(i).FindPropertyRelative("second").intValue = 1;   // Medium everywhere
            qs.FindProperty("m_CurrentQuality").intValue = 1;
            qs.ApplyModifiedPropertiesWithoutUndo();

            GraphicsSettings.defaultRenderPipeline = assets[1];
            QualitySettings.SetQualityLevel(1, true);
            AssetDatabase.SaveAssets();
            log.AppendLine("Quality levels: " + string.Join(", ", QualitySettings.names) + $" (current {QualitySettings.names[QualitySettings.GetQualityLevel()]})");
            return log.ToString();
        }

        static void Set(SerializedObject so, string prop, object value, StringBuilder log)
        {
            var p = so.FindProperty(prop);
            if (p == null) { log.AppendLine("  (no property " + prop + ")"); return; }
            switch (value)
            {
                case float f: p.floatValue = f; break;
                case int i: p.intValue = i; break;
                case bool b: p.boolValue = b; break;
            }
        }
    }
}
