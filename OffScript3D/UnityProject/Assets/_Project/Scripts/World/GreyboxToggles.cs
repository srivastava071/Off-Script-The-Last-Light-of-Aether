using UnityEngine;
using UnityEngine.InputSystem;

namespace OffScript.World
{
    /// <summary>
    /// Phase 1 test switches for the story's obstacles, so every route can be walked before the story
    /// systems exist. F1 bridge repaired · F2 hidden trail discovered · F3 temple gate open.
    /// </summary>
    public class GreyboxToggles : MonoBehaviour
    {
        public GameObject bridgeRepairSpan;      // active = bridge repaired
        public GameObject trailOvergrowth;       // active = trail still hidden/blocked
        public GameObject templeGateDoor;        // active = gate locked
        [Tooltip("Visual-only pieces shown while the bridge is broken (snapped ropes, dangling planks).")]
        public GameObject bridgeBrokenVisuals;

        public bool BridgeRepaired => bridgeRepairSpan != null && bridgeRepairSpan.activeSelf;
        public bool TrailOpen => trailOvergrowth != null && !trailOvergrowth.activeSelf;
        public bool GateOpen => templeGateDoor != null && !templeGateDoor.activeSelf;

        /// <summary>F1–F3 are a greybox testing aid; a story run turns them off so the rules can't be skipped.</summary>
        public static bool DebugKeys = true;

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || !DebugKeys) return;
            if (kb.f1Key.wasPressedThisFrame && bridgeRepairSpan) SetBridge(!bridgeRepairSpan.activeSelf);
            if (kb.f2Key.wasPressedThisFrame && trailOvergrowth) trailOvergrowth.SetActive(!trailOvergrowth.activeSelf);
            if (kb.f3Key.wasPressedThisFrame && templeGateDoor) templeGateDoor.SetActive(!templeGateDoor.activeSelf);
        }

        void SetBridge(bool repaired)
        {
            if (bridgeRepairSpan) bridgeRepairSpan.SetActive(repaired);
            if (bridgeBrokenVisuals) bridgeBrokenVisuals.SetActive(!repaired);
        }

        public void Set(bool bridgeRepaired, bool trailOpen, bool gateOpen)
        {
            SetBridge(bridgeRepaired);
            if (trailOvergrowth) trailOvergrowth.SetActive(!trailOpen);
            if (templeGateDoor) templeGateDoor.SetActive(!gateOpen);
        }
    }
}
