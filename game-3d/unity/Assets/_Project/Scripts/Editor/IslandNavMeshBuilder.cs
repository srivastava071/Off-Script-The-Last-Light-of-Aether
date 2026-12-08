using OffScript.World;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace OffScript.EditorTools
{
    /// <summary>
    /// Bakes the island's walkable NavMesh for the AI teammates, with every story path open, and gives each story
    /// barrier a carving NavMesh obstacle that is active while the barrier is: the bridge gap (while broken), the
    /// hidden-trail overgrowth (until discovered) and the temple door (while locked). Opening a path in the story
    /// therefore opens it for the AI at once, without re-baking. Menu: Off Script → Bake AI NavMesh.
    /// </summary>
    public static class IslandNavMeshBuilder
    {
        const string DataPath = "Assets/_Project/Scenes/Island_NavMesh.asset";

        [MenuItem("Off Script/Bake AI NavMesh")]
        public static string Bake()
        {
            var toggles = Object.FindFirstObjectByType<GreyboxToggles>();
            if (toggles == null) return "Open the Island scene first.";
            bool b0 = toggles.BridgeRepaired, t0 = toggles.TrailOpen, g0 = toggles.GateOpen;

            var go = GameObject.Find("AINavMesh") ?? new GameObject("AINavMesh");
            var surface = go.GetComponent<NavMeshSurface>();
            if (surface == null) surface = go.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.3f;
            surface.overrideTileSize = true;
            surface.tileSize = 128;
            // The characters themselves must not end up baked as obstacles.
            surface.layerMask = ~0;

            var chars = new System.Collections.Generic.List<GameObject>();
            foreach (var b in Object.FindObjectsByType<OffScript.Characters.CharacterBody>(FindObjectsSortMode.None))
            {
                chars.Add(b.gameObject);
                b.gameObject.SetActive(false);
            }

            toggles.Set(bridgeRepaired: true, trailOpen: true, gateOpen: true);
            Physics.SyncTransforms();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            surface.BuildNavMesh();
            long ms = sw.ElapsedMilliseconds;

            AssetDatabase.DeleteAsset(DataPath);
            AssetDatabase.CreateAsset(surface.navMeshData, DataPath);
            surface.navMeshData = AssetDatabase.LoadAssetAtPath<NavMeshData>(DataPath);

            foreach (var c in chars) c.SetActive(true);
            toggles.Set(b0, t0, g0);

            // Carving obstacles for the story barriers.
            int n = 0;
            n += Obstacle(toggles.trailOvergrowth);
            n += Obstacle(toggles.templeGateDoor);
            if (toggles.bridgeBrokenVisuals != null)
            {
                var gap = toggles.bridgeBrokenVisuals.transform.Find("BridgeGapBlocker")?.gameObject;
                if (gap == null)
                {
                    gap = new GameObject("BridgeGapBlocker");
                    gap.transform.SetParent(toggles.bridgeBrokenVisuals.transform, false);
                }
                var span = toggles.bridgeRepairSpan.transform.Find("Deck");
                gap.transform.SetPositionAndRotation(span.position, span.rotation);
                var o = gap.GetComponent<NavMeshObstacle>();
                if (o == null) o = gap.AddComponent<NavMeshObstacle>();
                o.shape = NavMeshObstacleShape.Box;
                o.center = Vector3.zero;
                o.size = new Vector3(5f, 4f, span.localScale.z + 1f);
                o.carving = true;
                o.carveOnlyStationary = true;
                n++;
            }
            return $"AI NavMesh baked in {ms} ms ({DataPath}); {n} story obstacles carve it while closed";
        }

        static int Obstacle(GameObject barrier)
        {
            if (barrier == null) return 0;
            var o = barrier.GetComponent<NavMeshObstacle>();
            if (o == null) o = barrier.AddComponent<NavMeshObstacle>();
            o.shape = NavMeshObstacleShape.Box;
            o.center = Vector3.zero;
            o.size = Vector3.one * 1.05f;      // the barrier boxes are unit cubes scaled by their transform
            o.carving = true;
            o.carveOnlyStationary = true;
            return 1;
        }
    }
}
