using UnityEditor;
using UnityEngine;

namespace OffScript.EditorTools
{
    /// <summary>
    /// Import settings for Quaternius models and animations (Assets/ThirdParty/Quaternius), following the pack's
    /// Unity_Setup guide: bake axis conversion, Humanoid rig, loop every clip whose name ends in "_Loop".
    /// Root motion is not used (we import the non-RM animation file); the character controller moves the body.
    /// </summary>
    public class QuaterniusImportSettings : AssetPostprocessor
    {
        const string Root = "Assets/ThirdParty/Quaternius/";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Root)) return;
            var mi = (ModelImporter)assetImporter;
            mi.bakeAxisConversion = true;
            mi.globalScale = 1f;
            mi.importCameras = false;
            mi.importLights = false;

            // Environment (Nature, Pirate): static props, no rig, colliders added by the island builder.
            if (!assetPath.StartsWith(Root + "Characters/") && !assetPath.StartsWith(Root + "Animations/"))
            {
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
                mi.importBlendShapes = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                mi.isReadable = false;
                return;
            }

            // Hair and outfit parts are skinned to the body's skeleton at runtime, so they need no avatar of their own.
            // Full outfits (Outfits/*.fbx) are complete rigged bodies and get their own Humanoid avatar.
            bool part = assetPath.Contains("/Hair/") || assetPath.Contains("/Outfits/Parts/");
            mi.animationType = part ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.Human;
            mi.avatarSetup = part ? ModelImporterAvatarSetup.NoAvatar : ModelImporterAvatarSetup.CreateFromThisModel;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importAnimation = assetPath.Contains("/Animations/");
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root) && !assetPath.StartsWith("Assets/ThirdParty/PolyHaven/")) return;
            var ti = (TextureImporter)assetImporter;
            // 1K is plenty on integrated graphics (DESIGN §10 texture budget).
            ti.maxTextureSize = 1024;
            ti.textureCompression = TextureImporterCompression.Compressed;
            // Only names ENDING in _Normal are normal maps ("Bark_NormalTree" is a colour texture).
            string file = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            bool normal = file.EndsWith("_Normal") || file.Contains("_nor_gl");
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !normal && !file.EndsWith("_Roughness");
            // Leaf, grass and flower cards are cut out by alpha.
            if (assetPath.Contains("/Nature/")) ti.alphaIsTransparency = true;
        }

        void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(Root)) return;
            var mi = (ModelImporter)assetImporter;
            var clips = mi.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;
            foreach (var c in clips)
            {
                // Work animations loop while an action lasts.
                bool loop = c.name.EndsWith("_Loop") || c.name.EndsWith("Fixing_Kneeling") || c.name.EndsWith("|Interact");
                c.loopTime = loop;
                c.loopPose = false;
                // Keep the body where the controller puts it.
                c.lockRootRotation = true;
                c.lockRootHeightY = true;
                c.lockRootPositionXZ = true;
                c.keepOriginalOrientation = true;
                c.keepOriginalPositionY = true;
                c.keepOriginalPositionXZ = true;
            }
            mi.clipAnimations = clips;
        }
    }
}
