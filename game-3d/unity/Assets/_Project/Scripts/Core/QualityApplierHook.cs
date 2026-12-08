using UnityEngine;

namespace OffScript.Core
{
    /// <summary>Applies the scene part of the quality preset when the island loads.</summary>
    public class QualityApplierHook : MonoBehaviour
    {
        void Start() => QualityApplier.ApplyScene();
    }
}
