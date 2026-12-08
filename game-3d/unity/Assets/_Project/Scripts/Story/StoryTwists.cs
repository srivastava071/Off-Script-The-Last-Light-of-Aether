using OffScript.Characters;
using OffScript.World;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace OffScript.Story
{
    /// <summary>
    /// The player as co-author (agents/storyteller.py), made physical: a tree crashes across a road, a rockslide buries
    /// the cliff stairs, a wave carries the brass gear to the bridge, the storm comes closer. Game Mode only; at most
    /// three twists, 45 s apart. Obstructions can be cleared by Aria or Kabir.
    /// </summary>
    public static class StoryTwists
    {
        public static readonly (string label, string route)[] Blockable =
        {
            ("A tree crashes across the Coast Road", StoryIds.CoastRoad),
            ("A rockslide buries the Cliff Stairs", StoryIds.CliffStairs),
            ("A tree falls across the Forest Path", StoryIds.ForestPath),
        };

        public static string BlockRoute(int index)
        {
            var d = StoryDirector.Instance;
            if (!d.CanTwist(out var why)) return why;
            var (label, route) = Blockable[index];
            if (d.IsObstructed(route)) return "That way is already blocked.";
            var path = IslandLayout.GetPath(route).Points;
            var mid = path[path.Length / 2];
            var next = path[path.Length / 2 + 1];
            var dir = (next - mid).normalized;
            var pos = IslandLayout.ToWorld(mid, 0);
            pos.y = CharacterBody.GroundHeight(pos);

            var go = new GameObject("Obstruction_" + route);
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(new Vector3(dir.x, 0, dir.y)));
            var model = d.fallenTreePrefab != null && route != StoryIds.CliffStairs ? d.fallenTreePrefab : d.rockslidePrefab;
            if (model != null)
            {
                var v = Object.Instantiate(model, go.transform);
                v.transform.localPosition = Vector3.up * 0.5f;
                v.transform.localRotation = route == StoryIds.CliffStairs ? Quaternion.identity : Quaternion.Euler(0, 90, 88);
                v.transform.localScale = route == StoryIds.CliffStairs ? new Vector3(4f, 2.2f, 2.5f) : Vector3.one * 1.1f;
            }
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 1.5f, 0);
            col.size = new Vector3(12f, 3f, 2.2f);
            var obs = go.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.center = col.center; obs.size = col.size + new Vector3(0, 0, 0.6f);
            obs.carving = true;
            var o = go.AddComponent<Obstruction>();
            o.routeId = route; o.description = label;
            // The clearing spots are either side of the obstruction.
            foreach (float side in new[] { -1f, 1f })
            {
                var s = new GameObject("ClearSpot");
                s.transform.SetParent(go.transform, false);
                s.transform.localPosition = new Vector3(0, 0, side * 2.5f);
                var st = s.AddComponent<StoryStation>();
                st.actions = new[] { StoryAction.ClearRoute };
                st.obstruction = o;
                st.radius = 4f;
                st.label = "Fallen debris";
            }
            d.AddObstruction(o);
            d.RegisterTwist(label + "!");
            return null;
        }

        public static string WashGearAway()
        {
            var d = StoryDirector.Instance;
            if (!d.CanTwist(out var why)) return why;
            var gear = d.Item(StoryIds.Gear);
            if (gear == null || gear.Holder != null || gear.Consumed) return "The gear isn't lying anywhere a wave can reach.";
            var to = d.bridgeStation.transform.position + new Vector3(-3, 0, 4);
            gear.DropAt(to);
            d.RegisterTwist("A freak wave sweeps the brass gear up the coast — it lands near the broken bridge.");
            return null;
        }

        public static string StormCloser()
        {
            var d = StoryDirector.Instance;
            if (!d.CanTwist(out var why)) return why;
            if (!d.StormCloser()) return "The storm can only be brought closer while more than 3 minutes remain.";
            d.RegisterTwist("The wind turns: the storm will arrive a minute sooner!");
            return null;
        }
    }
}
