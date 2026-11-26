using UnityEditor;
using UnityEngine;

namespace OffScript.EditorTools
{
    /// <summary>
    /// Import settings for Resources/Audio and Resources/Fonts: music streams from disk, ambience stays compressed in
    /// memory, short effects are decompressed for instant playback; fonts fall back to Segoe UI Symbol for ◆ ✓ ✗.
    /// </summary>
    public class AudioFontImportSettings : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.Contains("/Resources/Audio/")) return;
            var imp = (AudioImporter)assetImporter;
            var s = imp.defaultSampleSettings;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            if (assetPath.Contains("/Audio/Music/")) { s.loadType = AudioClipLoadType.Streaming; s.quality = 0.55f; }
            else if (assetPath.Contains("/Audio/Ambience/")) { s.loadType = AudioClipLoadType.CompressedInMemory; s.quality = 0.5f; }
            else { s.loadType = AudioClipLoadType.DecompressOnLoad; s.quality = 0.7f; }
            s.preloadAudioData = !assetPath.Contains("/Audio/Music/");
            imp.defaultSampleSettings = s;
            imp.loadInBackground = assetPath.Contains("/Audio/Music/");
        }

        void OnPreprocessAsset()
        {
            if (!assetPath.Contains("/Resources/Fonts/") || !assetPath.EndsWith(".ttf")) return;
            var imp = (TrueTypeFontImporter)assetImporter;
            imp.fontTextureCase = FontTextureCase.Dynamic;
            imp.includeFontData = true;
            imp.fontNames = new[] { "Segoe UI Symbol", "Segoe UI", "Arial" };
        }
    }
}
