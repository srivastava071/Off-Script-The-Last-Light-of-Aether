using System.Collections.Generic;
using System.Linq;
using OffScript.Brains;
using OffScript.Characters;
using OffScript.Environment;
using OffScript.Story;
using OffScript.UI;
using OffScript.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace OffScript.EditorTools
{
    /// <summary>
    /// Phase 6: turns the dressed island into the playable story — story items (timber, gear, toolkit, Sun Crystal),
    /// action stations (bridge, temple door, lighthouse door, both ends of the hidden trail), the temple lever, the flood
    /// wall, trap markers, per-character action runners and planners, the StoryDirector, session and HUD.
    /// Run after the atmosphere and before baking the AI NavMesh. Menu: Off Script → Set Up Story.
    /// </summary>
    public static class StorySetupBuilder
    {
        const string Nature = "Assets/ThirdParty/Quaternius/Nature/Models";
        const string Pirate = "Assets/ThirdParty/Quaternius/Pirate";

        [MenuItem("Off Script/Set Up Story")]
        public static string Run()
        {
            var old = GameObject.Find("Story");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("Story").transform;
            var log = new List<string>();
            var toggles = Object.FindFirstObjectByType<GreyboxToggles>();
            var party = Object.FindFirstObjectByType<Party>();

            // ---------------------------------------------------------------- items
            var items = new List<StoryItem>();
            var timberOld = GameObject.Find("Greybox/Area_Harbour/TimberPlanks");
            var timberPos = timberOld.transform.position;
            Object.DestroyImmediate(timberOld);
            var artWood = GameObject.Find("Art/Harbour")?.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.StartsWith("UI_Wood"));
            if (artWood != null) Object.DestroyImmediate(artWood.gameObject);
            var timber = Item(root, "Item_Timber", StoryIds.Timber, "timber planks", heavy: true, timberPos, Model(Pirate, "UI_Wood"), 3.2f,
                new Vector3(1.6f, 0.9f, 1.6f));
            timber.carryOffset = new Vector3(0.15f, 1.5f, -0.05f); timber.carryEuler = new Vector3(0, 90, 0);
            timber.transform.GetChild(0).localScale = Vector3.one * 2.2f;
            items.Add(timber);

            var gearOld = GameObject.Find("Greybox/Area_Harbour/BrassGear");
            var gearPos = gearOld.transform.position;
            Object.DestroyImmediate(gearOld);
            var gear = Item(root, "Item_Gear", StoryIds.Gear, "brass gear", heavy: false, gearPos, null, 1f, new Vector3(1f, 0.3f, 1f));
            var gm = new GameObject("Gear", typeof(MeshFilter), typeof(MeshRenderer));
            gm.transform.SetParent(gear.transform, false);
            gm.GetComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Models/Generated/Gear_Small.asset");
            gm.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Environment/Brass.mat");
            gear.carryOffset = new Vector3(0.38f, 0.95f, 0.15f); gear.carryEuler = new Vector3(90, 0, 0);
            gm.transform.localScale = Vector3.one * 0.7f;
            items.Add(gear);

            var kabir = party.members[StoryIds.Kabir];
            var kit = Item(root, "Item_Toolkit", StoryIds.Toolkit, "toolkit", heavy: false, kabir.transform.position, Model(Pirate, "Prop_Chest_Closed"), 0.45f,
                new Vector3(0.7f, 0.5f, 0.5f));
            kit.carryOffset = new Vector3(0, 1.05f, -0.32f);
            items.Add(kit);

            var sphere = GameObject.Find("Greybox/Area_Chamber/SunCrystal");
            var light = GameObject.Find("Greybox/Area_Chamber/CrystalLight");
            var crystalGo = new GameObject("Item_SunCrystal");
            crystalGo.transform.SetParent(root);
            crystalGo.transform.position = sphere.transform.position;
            sphere.transform.SetParent(crystalGo.transform, true);
            if (light != null) light.transform.SetParent(crystalGo.transform, true);
            var cc = crystalGo.AddComponent<SphereCollider>(); cc.radius = 0.6f;
            var crystal = crystalGo.AddComponent<StoryItem>();
            crystal.id = StoryIds.Crystal; crystal.displayName = "Sun Crystal";
            crystal.carryOffset = new Vector3(0, 1.25f, 0.45f);
            items.Add(crystal);
            log.Add($"{items.Count} items");

            // ---------------------------------------------------------------- stations
            var wDeck = GameObject.Find("Greybox/Area_Bridge/BridgeDeck_West/Deck").transform;
            var eDeck = GameObject.Find("Greybox/Area_Bridge/BridgeDeck_East/Deck").transform;
            Vector3 bWest = wDeck.position - wDeck.forward * wDeck.localScale.z / 2, bEast = eDeck.position + eDeck.forward * eDeck.localScale.z / 2;
            var bridgeSt = Station(root, "Station_Bridge", IslandLayout.Bridge, "Broken bridge", Ground(bWest - (bEast - bWest).normalized * 2f), 4.5f,
                StoryAction.RepairBridge);

            var door = GameObject.Find("Greybox/Area_Temple/TempleGateDoor").transform;
            var fwd = door.forward; fwd.y = 0; fwd.Normalize();
            var right = Vector3.Cross(Vector3.up, fwd);
            var templeSt = Station(root, "Station_TempleDoor", IslandLayout.Temple, "Temple gate", Ground(door.position - fwd * 5f), 6f,
                StoryAction.RepairMechanism, StoryAction.DecodeSymbols, StoryAction.PullLever);

            var lhDoor = GameObject.Find("Art/Lighthouse/Door").transform;
            var lhSt = Station(root, "Station_Lighthouse", IslandLayout.Lighthouse, "Lighthouse", Ground(lhDoor.position + lhDoor.forward * 2.5f), 5f,
                StoryAction.RepairLighthouse, StoryAction.InstallCrystal, StoryAction.ActivateLighthouse);

            var trail = IslandLayout.GetPath("forest_trail").Points;
            var forestSt = Station(root, "Station_TrailForestEnd", IslandLayout.Forest, "Edge of the thorns", Ground(At(trail, 0.06f)), 7f,
                StoryAction.DiscoverRoute, StoryAction.DetectTraps);
            var trailTempleSt = Station(root, "Station_TrailTempleEnd", IslandLayout.Temple, "Trail by the temple", Ground(At(trail, 0.93f)), 7f,
                StoryAction.DiscoverRoute, StoryAction.DetectTraps);
            log.Add("5 stations");

            // ---------------------------------------------------------------- lever, flood wall, trap markers
            var stone = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Environment/TempleStone.mat");
            var brass = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Environment/Brass.mat");
            var leverBase = Ground(door.position + right * 5.8f - fwd * 3.2f);
            var post = Prim(root, PrimitiveType.Cube, "LeverPost", leverBase + Vector3.up * 0.6f, new Vector3(0.6f, 1.2f, 0.6f), stone);
            var pivot = new GameObject("LeverPivot").transform;
            pivot.SetParent(post.transform.parent);
            pivot.position = leverBase + Vector3.up * 1.2f;
            pivot.rotation = Quaternion.LookRotation(-fwd);
            var handle = Prim(pivot, PrimitiveType.Cylinder, "LeverHandle", pivot.position + Vector3.up * 0.6f, new Vector3(0.12f, 0.6f, 0.12f), brass);
            pivot.localRotation = Quaternion.LookRotation(-fwd) * Quaternion.Euler(35, 0, 0);

            var gatePath = IslandLayout.GetPath("temple_gate").Points;
            var wallXZ = At(gatePath, 0.3f);
            var wallDir = (At(gatePath, 0.33f) - At(gatePath, 0.27f)).normalized;
            var flood = new GameObject("FloodWall");
            flood.transform.SetParent(root);
            flood.transform.SetPositionAndRotation(IslandLayout.ToWorld(wallXZ, CharacterBody.GroundHeight(IslandLayout.ToWorld(wallXZ, 0)) + 4f),
                Quaternion.LookRotation(new Vector3(wallDir.x, 0, wallDir.y)));
            var fc = flood.AddComponent<BoxCollider>(); fc.size = new Vector3(12f, 10f, 2f);
            var fo = flood.AddComponent<NavMeshObstacle>(); fo.shape = NavMeshObstacleShape.Box; fo.size = fc.size; fo.carving = true;
            var fwater = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(fwater.GetComponent<Collider>());
            fwater.transform.SetParent(flood.transform, false);
            fwater.transform.localScale = new Vector3(12f, 9.5f, 1.8f);
            fwater.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Environment/Water_Chamber.mat");
            flood.SetActive(false);

            var snares = GameObject.Find("Greybox/Area_Forest").GetComponentsInChildren<Transform>().Where(t => t.name == "Snare").ToArray();
            var flagMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Environment/ClimbHold.mat");
            var markers = new List<GameObject>();
            foreach (var s in snares)
            {
                var m = Prim(root, PrimitiveType.Cylinder, "TrapMarker", s.position + new Vector3(0.9f, 0.9f, 0), new Vector3(0.06f, 0.9f, 0.06f), flagMat);
                var flag = Prim(m.transform, PrimitiveType.Cube, "Flag", m.transform.position + new Vector3(0.18f, 0.7f, 0), new Vector3(0.35f, 0.22f, 0.02f), flagMat);
                flag.transform.localScale = new Vector3(0.35f / 0.06f, 0.22f / 0.9f, 0.02f / 0.06f);
                markers.Add(m);
            }
            log.Add("lever, flood wall, trap markers");

            // ---------------------------------------------------------------- characters
            foreach (var b in party.members)
            {
                var acts = b.GetComponent<CharacterActions>();
                if (acts == null) acts = b.gameObject.AddComponent<CharacterActions>();
                acts.body = b;
                var sb = b.GetComponent<ScriptedBrain>();
                if (sb == null) sb = b.gameObject.AddComponent<ScriptedBrain>();
                sb.body = b;
            }

            // ---------------------------------------------------------------- director, session, HUD
            var dirGo = new GameObject("StoryDirector");
            dirGo.transform.SetParent(root);
            var d = dirGo.AddComponent<StoryDirector>();
            d.party = party;
            d.toggles = toggles;
            d.storm = Object.FindFirstObjectByType<StormController>();
            d.items = items.ToArray();
            d.bridgeStation = bridgeSt; d.templeStation = templeSt; d.lighthouseStation = lhSt;
            d.forestStation = forestSt; d.trailTempleStation = trailTempleSt;
            d.snares = snares;
            d.snareMarkers = markers.ToArray();
            d.chamberWater = GameObject.Find("Art/Chamber/ChamberWater")?.transform;
            d.floodWall = flood;
            d.gearFixture = GameObject.Find("Art/Temple/EmptyGearAxle")?.transform;
            d.crystalSocket = GameObject.Find("Art/Lighthouse/CrystalSocket")?.transform;
            d.lever = pivot;
            d.glyphs = door.GetComponentsInChildren<Renderer>().Where(r => r.name == "Glyph").ToArray();
            d.bridgeWest = bWest; d.bridgeEast = bEast;
            d.trailGap = toggles.trailOvergrowth.transform.position;
            d.eastClimbFace = Object.FindObjectsByType<ClimbFace>(FindObjectsSortMode.None).First(f => f.name.EndsWith("East"));
            d.fallenTreePrefab = Model(Nature, "DeadTree_2");
            d.rockslidePrefab = Model(Nature, "Rock_Medium_2");
            dirGo.AddComponent<GameSession>();
            var hud = dirGo.AddComponent<StoryHUD>();
            hud.director = d;
            hud.party = party;
            log.Add("director, session, HUD");
            return "story: " + string.Join(", ", log);
        }

        // ---------------------------------------------------------------- helpers

        static GameObject Model(string folder, string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{folder}/{name}.fbx");

        static StoryItem Item(Transform parent, string goName, string id, string display, bool heavy, Vector3 pos, GameObject model, float scale, Vector3 colSize)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(parent);
            go.transform.position = Ground(pos);
            if (model != null)
            {
                var m = (GameObject)PrefabUtility.InstantiatePrefab(model, go.transform);
                m.transform.localPosition = Vector3.zero;
                m.transform.localScale = Vector3.one * scale;
            }
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0, colSize.y / 2, 0);
            col.size = colSize;
            var item = go.AddComponent<StoryItem>();
            item.id = id; item.displayName = display; item.heavy = heavy;
            return item;
        }

        static StoryStation Station(Transform parent, string name, string place, string label, Vector3 pos, float radius, params StoryAction[] actions)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.transform.position = pos;
            var st = go.AddComponent<StoryStation>();
            st.placeId = place; st.label = label; st.radius = radius; st.actions = actions;
            return st;
        }

        static GameObject Prim(Transform parent, PrimitiveType t, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(t);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, true);
            go.transform.position = pos;
            go.transform.localScale = scale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        static Vector3 Ground(Vector3 p)
        {
            p.y = CharacterBody.SurfaceHeight(p, p.y + 6f);
            return p;
        }

        static Vector2 At(Vector2[] line, float t)
        {
            float total = IslandLayout.PolylineLength(line), want = t * total, acc = 0;
            for (int i = 1; i < line.Length; i++)
            {
                float seg = Vector2.Distance(line[i - 1], line[i]);
                if (acc + seg >= want) return Vector2.Lerp(line[i - 1], line[i], (want - acc) / Mathf.Max(seg, 1e-4f));
                acc += seg;
            }
            return line[line.Length - 1];
        }

        static Vector3 Ground(Vector2 xz) => Ground(IslandLayout.ToWorld(xz, 60f));
    }
}
