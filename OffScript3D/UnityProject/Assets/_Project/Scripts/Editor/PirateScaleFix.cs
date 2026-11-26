using UnityEditor;
using UnityEngine;

namespace OffScript.EditorTools
{
    /// <summary>
    /// The Pirate Kit FBX files come in with a ×100 scale on their root and centimetre-sized meshes. Anything that sets
    /// an instance's scale (every builder does: "Vector3.one * 1.6") replaces that ×100, and the model shrinks to 1 % —
    /// the harbour's docks, ships, houses and the timber planks were all invisible because of it. This bakes the root
    /// scale into the meshes and children on import, so a scale of 1 is the model's real size.
    /// </summary>
    public class PirateScaleFix : AssetPostprocessor
    {
        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith("Assets/ThirdParty/Quaternius/Pirate/")) return;
            var k = root.transform.localScale;
            if (Mathf.Abs(k.x - 1f) < 0.001f && Mathf.Abs(k.y - 1f) < 0.001f && Mathf.Abs(k.z - 1f) < 0.001f) return;

            var mf = root.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) ScaleMesh(mf.sharedMesh, k);
            foreach (Transform child in root.transform)
            {
                child.localPosition = Vector3.Scale(child.localPosition, k);
                child.localScale = Vector3.Scale(child.localScale, k);
            }
            root.transform.localScale = Vector3.one;
        }

        static void ScaleMesh(Mesh m, Vector3 k)
        {
            var v = m.vertices;
            for (int i = 0; i < v.Length; i++) v[i] = Vector3.Scale(v[i], k);
            m.vertices = v;
            m.RecalculateBounds();
        }
    }
}
