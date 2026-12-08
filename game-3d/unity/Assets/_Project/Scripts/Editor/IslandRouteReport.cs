using System.Text;
using OffScript.Characters;
using OffScript.World;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace OffScript.EditorTools
{
    /// <summary>
    /// Phase 1 measurements on the open greybox scene:
    ///  · walking distance and time of every story route (NavMesh paths) for Aria, Kabir and Meera,
    ///  · that the ravine + thorn wall really cut the temple off until the bridge or the trail opens,
    ///  · the sightlines DESIGN.md §4.3 promises.
    /// Menu: Off Script → Measure Routes and Sightlines. Leaves no NavMesh data behind.
    /// </summary>
    public static class IslandRouteReport
    {
        const float JogSpeed = 5f;

        [MenuItem("Off Script/Measure Routes and Sightlines")]
        public static string Run()
        {
            var toggles = Object.FindFirstObjectByType<GreyboxToggles>();
            if (toggles == null) return "Open the Island scene first.";
            bool b0 = toggles.BridgeRepaired, t0 = toggles.TrailOpen, g0 = toggles.GateOpen;

            // The AI's baked NavMesh would overlap the measuring one: switch it off while measuring.
            var aiSurface = GameObject.Find("AINavMesh")?.GetComponent<NavMeshSurface>();
            if (aiSurface != null) aiSurface.enabled = false;

            var go = new GameObject("~NavMeshMeasure");
            var surface = go.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.3f;
            surface.overrideTileSize = true;
            surface.tileSize = 128;

            var sb = new StringBuilder();
            var timer = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                sb.AppendLine("ROUTES (NavMesh walking distance; time at jog 5 m/s × character speed)");
                sb.AppendLine($"{"Route",-46} {"metres",7} {"Aria",7} {"Meera",7} {"Kabir",7}");

                // A: bridge repaired, trail still hidden, gate open.
                Bake(surface, toggles, bridge: true, trail: false, gate: true);
                Route(sb, "Cliff Stairs: Harbour → Lighthouse", IslandLayout.Harbour, IslandLayout.Lighthouse);
                Route(sb, "Coast Road: Harbour → Bridge", IslandLayout.Harbour, IslandLayout.Bridge);
                Route(sb, "Forest Path: Harbour → Forest", IslandLayout.Harbour, IslandLayout.Forest);
                Route(sb, "Main Bridge (repaired): Bridge → Temple", IslandLayout.Bridge, IslandLayout.Temple);
                Route(sb, "Temple Gate: Temple → Chamber", IslandLayout.Temple, IslandLayout.Chamber);
                Route(sb, "Return: Chamber → Lighthouse (via bridge)", IslandLayout.Chamber, IslandLayout.Lighthouse);
                float bakeA = timer.ElapsedMilliseconds / 1000f;

                // B: bridge broken, trail discovered.
                Bake(surface, toggles, bridge: false, trail: true, gate: true);
                Route(sb, "Hidden Trail: Forest → Temple", IslandLayout.Forest, IslandLayout.Temple);
                Route(sb, "Return: Chamber → Lighthouse (via trail)", IslandLayout.Chamber, IslandLayout.Lighthouse);

                // C: nothing open yet: the temple must be unreachable from the harbour.
                Bake(surface, toggles, bridge: false, trail: false, gate: false);
                sb.AppendLine();
                sb.AppendLine("BARRIER CHECK (bridge broken, trail hidden, gate locked)");
                sb.AppendLine("  Harbour → Temple: " + Reach(IslandLayout.Harbour, IslandLayout.Temple) + "   (should be BLOCKED)");
                sb.AppendLine("  Harbour → Bridge: " + Reach(IslandLayout.Harbour, IslandLayout.Bridge) + "   (should be reachable)");
                Bake(surface, toggles, bridge: true, trail: true, gate: false);
                sb.AppendLine("  Temple → Chamber with gate locked: " + Reach(IslandLayout.Temple, IslandLayout.Chamber) + "   (should be BLOCKED)");
                sb.AppendLine($"  (one NavMesh bake ≈ {bakeA:0.0} s)");
            }
            finally
            {
                surface.RemoveData();
                Object.DestroyImmediate(go);
                toggles.Set(b0, t0, g0);
                if (aiSurface != null) aiSurface.enabled = true;
            }

            sb.AppendLine();
            sb.AppendLine("SIGHTLINES (DESIGN §4.3) — eye height 1.7 m at the place, line of sight to target");
            Sight(sb, "Harbour → lighthouse lamp", IslandLayout.Harbour, LampPoint());
            Sight(sb, "Harbour → bridge rope posts", IslandLayout.Harbour, PlacePoint(IslandLayout.Bridge, 5.5f));
            Sight(sb, "Lighthouse lamp → temple", LampPoint(), PlacePoint(IslandLayout.Temple, 8f));
            Sight(sb, "Lighthouse lamp → bridge", LampPoint(), PlacePoint(IslandLayout.Bridge, 1f));
            Sight(sb, "Bridge → temple facade", IslandLayout.Bridge, PlacePoint(IslandLayout.Temple, 8f));
            Sight(sb, "Temple → lighthouse lamp", IslandLayout.Temple, LampPoint());
            Sight(sb, "Forest → lighthouse lamp", IslandLayout.Forest, LampPoint());
            return sb.ToString();
        }

        static void Bake(NavMeshSurface s, GreyboxToggles t, bool bridge, bool trail, bool gate)
        {
            t.Set(bridge, trail, gate);
            Physics.SyncTransforms();
            s.BuildNavMesh();
        }

        static void Route(StringBuilder sb, string label, string from, string to)
        {
            var path = new NavMeshPath();
            if (!Ends(from, to, out var a, out var b) ||
                !NavMesh.CalculatePath(a, b, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
            {
                sb.AppendLine($"{label,-46} {"NO PATH",7}");
                return;
            }
            float len = 0;
            for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            string T(float mult) => $"{len / (JogSpeed * mult),6:0}s";
            sb.AppendLine($"{label,-46} {len,7:0} {T(1.25f),7} {T(1f),7} {T(0.8f),7}");
        }

        static string Reach(string from, string to)
        {
            var path = new NavMeshPath();
            if (!Ends(from, to, out var a, out var b)) return "NO NAVMESH AT ENDS";
            NavMesh.CalculatePath(a, b, NavMesh.AllAreas, path);
            return path.status == NavMeshPathStatus.PathComplete ? "reachable" : "BLOCKED";
        }

        static bool Ends(string from, string to, out Vector3 a, out Vector3 b)
        {
            a = b = default;
            if (!NavMesh.SamplePosition(Approach(from), out var ha, 12f, NavMesh.AllAreas)) return false;
            if (!NavMesh.SamplePosition(Approach(to), out var hb, 12f, NavMesh.AllAreas)) return false;
            a = ha.position; b = hb.position;
            return true;
        }

        static Vector3 PlacePoint(string id, float up)
        {
            var p = IslandLayout.GetPlace(id);
            var w = IslandLayout.ToWorld(p.XZ, 0);
            w.y = id == IslandLayout.Chamber ? IslandLayout.ChamberFloor : CharacterBody.GroundHeight(w);
            w.y += up;
            return w;
        }

        /// <summary>Where a walker arrives at a place: the lighthouse's centre is inside the tower, so use its door side.</summary>
        static Vector3 Approach(string id)
        {
            if (id != IslandLayout.Lighthouse) return PlacePoint(id, 0);
            var xz = IslandLayout.GetPlace(id).XZ + new Vector2(9f, -7f);
            var w = IslandLayout.ToWorld(xz, 0);
            w.y = CharacterBody.GroundHeight(w);
            return w;
        }

        static Vector3 LampPoint() => PlacePoint(IslandLayout.Lighthouse, 30f);

        static void Sight(StringBuilder sb, string label, string fromPlace, Vector3 target)
            => Sight(sb, label, PlacePoint(fromPlace, 1.7f), target);

        static void Sight(StringBuilder sb, string label, Vector3 eye, Vector3 target)
        {
            // A hit within 8 m of the target is the target itself (the lamp room, the facade).
            var dir = target - eye;
            float dist = dir.magnitude;
            bool blocked = Physics.Raycast(eye, dir / dist, out var hit, dist) && Vector3.Distance(hit.point, target) > 8f;
            // Tree canopies have no colliders; check them as spheres separately.
            string canopy = "";
            if (!blocked)
            {
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    if (r.name != "Canopy") continue;
                    var c = r.bounds.center;
                    float rad = r.bounds.extents.x;
                    if (Vector3.Distance(c, eye) < rad) continue;
                    var ray = new Ray(eye, dir / dist);
                    if (new Bounds(c, Vector3.one * rad * 1.6f).IntersectRay(ray, out float d) && d < dist - 3f)
                    {
                        canopy = " (through trees)";
                        break;
                    }
                }
            }
            sb.AppendLine($"  {label,-30} {(blocked ? "BLOCKED by " + hit.collider.name : "visible" + canopy)}  [{dist:0} m]");
        }
    }
}
