using System.Collections.Generic;
using System.Linq;
using OffScript.Characters;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

namespace OffScript.EditorTools
{
    /// <summary>
    /// Builds the three character prefabs (Aria, Kabir, Meera) from the Quaternius base bodies, hair and outfits,
    /// and the shared animator controller from the Universal Animation Library clips.
    /// Menu: Off Script → Build Characters. Safe to re-run.
    /// </summary>
    public static class CharacterBuilder
    {
        const string Q = "Assets/ThirdParty/Quaternius/";
        const string PrefabDir = "Assets/_Project/Prefabs/Characters";
        const string MatDir = "Assets/_Project/Art/Materials/Characters";
        const string AnimDir = "Assets/_Project/Art/Animation";
        public const string ControllerPath = AnimDir + "/Character.controller";

        /// <summary>
        /// One character: an outfit (a complete rigged clothed body, no head) + a head cut from a base body +
        /// eyes, eyebrows and hair, all skinned to the outfit's skeleton.
        /// </summary>
        public class Look
        {
            public string Name;
            public string Outfit;              // Outfits/<name>.fbx
            public string OutfitTexture;       // colourway
            public string OutfitNormal;
            public Color OutfitTint = Color.white;  // multiplies the outfit texture: pushes it toward the character colour
            public string[] HideOutfitParts = new string[0];
            public string HeadBody;            // base body the head is cut from
            public string HeadSkin, HeadNormal;
            public string HandSkin;            // texture for the outfit's bare hands (null = flat HandColor)
            public Color HandColor = Color.white;
            public string Hair;                // null = none (hood)
            public string Brows;
            public string[] Extras = new string[0];
            public Color HairTint = Color.white;
        }

        public static readonly Look[] Looks =
        {
            // Aria, the Explorer: corset and rolled sleeves, auburn buns, amber accents.
            new Look { Name = "Aria", Outfit = "Female_Peasant", OutfitTexture = "T_Peasant_BaseColor", OutfitNormal = "T_Peasant_Normal",
                HeadBody = "Superhero_Female_FullBody", HeadSkin = "T_Superhero_Female_Light_BaseColor", HeadNormal = "T_Superhero_Female_Normal",
                HandSkin = null, HandColor = new Color(0.86f, 0.66f, 0.54f),
                Hair = "Hair_Buns", Brows = "Eyebrows_Female", HairTint = new Color(0.78f, 0.42f, 0.24f) },
            // Kabir, the Engineer: work shirt and trousers, beard, blue accents.
            new Look { Name = "Kabir", Outfit = "Male_Peasant", OutfitTexture = "T_Peasant_BaseColor", OutfitNormal = "T_Peasant_Normal",
                OutfitTint = new Color(0.62f, 0.8f, 1f),
                HeadBody = "Superhero_Male_FullBody", HeadSkin = "T_Superhero_Male_Dark_BaseColor", HeadNormal = "T_Superhero_Male_Normal",
                HandSkin = "T_Regular_Male_Dark_BaseColor",
                Hair = "Hair_SimpleParted", Brows = "Eyebrows_Regular", Extras = new[] { "Hair_Beard" },
                HairTint = new Color(0.28f, 0.2f, 0.16f) },
            // Meera, the Scout: hooded ranger, green accents.
            new Look { Name = "Meera", Outfit = "Female_Ranger", OutfitTexture = "T_Ranger_BaseColor", OutfitNormal = "T_Ranger_Normal",
                HideOutfitParts = new[] { "Acc_Pauldrons" },
                HeadBody = "Superhero_Female_FullBody", HeadSkin = "T_Superhero_Female_Dark_BaseColor", HeadNormal = "T_Superhero_Female_Normal",
                HandSkin = "T_Regular_Female_Dark_BaseColor",
                Hair = null, Brows = "Eyebrows_Female", HairTint = new Color(0.18f, 0.14f, 0.13f) },
        };

        [MenuItem("Off Script/Build Characters")]
        public static string Build()
        {
            Ensure(PrefabDir); Ensure(MatDir); Ensure(AnimDir);
            var controller = BuildController(out string clipReport);
            var made = new List<string>();
            foreach (var look in Looks) made.Add(BuildPrefab(look, controller));
            AssetDatabase.SaveAssets();
            return "Prefabs: " + string.Join(", ", made) + "\n" + clipReport;
        }

        public static GameObject LoadPrefab(string name) =>
            AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{name}.prefab");

        // ------------------------------------------------------------------ prefab

        static string BuildPrefab(Look look, RuntimeAnimatorController controller)
        {
            var outfitAsset = Find<GameObject>(look.Outfit, "t:Model");
            var root = (GameObject)PrefabUtility.InstantiatePrefab(outfitAsset);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            root.name = look.Name;

            var cloth = Lit($"{look.Name}_Outfit", Tex(look.OutfitTexture), Tex(look.OutfitNormal), look.OutfitTint, 0.2f);
            var hands = Lit($"{look.Name}_Hands", look.HandSkin != null ? Tex(look.HandSkin) : null, null,
                look.HandSkin != null ? Color.white : look.HandColor, 0.3f);
            var skin = Lit($"{look.Name}_Skin", Tex(look.HeadSkin), Tex(look.HeadNormal), Color.white, 0.32f);
            var eyes = Lit("Eyes", Tex("T_Eye_Brown"), null, Color.white, 0.75f);
            var hair = Lit($"{look.Name}_Hair", Tex(look.Hair != null && (look.Hair.Contains("Buns") || look.Hair.Contains("Long"))
                ? "T_Hair_2_BaseColor" : "T_Hair_1_BaseColor"), null, look.HairTint, 0.35f);

            // Outfit: clothing material, bare skin (hands) material, optional parts hidden.
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (look.HideOutfitParts.Any(h => smr.name.EndsWith(h))) { Object.DestroyImmediate(smr.gameObject); continue; }
                var mats = smr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    mats[i] = mats[i] != null && mats[i].name.Contains("Regular") ? hands : cloth;
                smr.sharedMaterials = mats;
                smr.updateWhenOffscreen = false;
            }

            var bones = root.GetComponentsInChildren<Transform>().ToDictionary(t => t.name, t => t, System.StringComparer.Ordinal);

            // Head (cut from the base body), eyes and eyebrows.
            var headBody = Find<GameObject>(look.HeadBody, "t:Model");
            var bodySmrs = headBody.GetComponentsInChildren<SkinnedMeshRenderer>();
            var bodySmr = bodySmrs.First(s => s.sharedMaterial != null && s.sharedMaterial.name.Contains("Superhero"));
            Skin(root, bones, "Head", HeadMesh(bodySmr, look.HeadBody), bodySmr, new[] { skin });
            var eyesSmr = bodySmrs.First(s => s.sharedMaterial != null && s.sharedMaterial.name.Contains("Eye"));
            Skin(root, bones, "Eyes", eyesSmr.sharedMesh, eyesSmr, new[] { eyes });

            foreach (var part in new[] { look.Hair, look.Brows }.Concat(look.Extras).Where(p => p != null))
                AttachPart(root, bones, part, hair);

            var anim = root.GetComponent<Animator>();
            if (anim == null) anim = root.AddComponent<Animator>();
            anim.avatar = AvatarOf(look.Outfit);
            // Same rig and proportions: borrow a sibling outfit's avatar if this file's auto-mapping failed.
            if (anim.avatar == null || !anim.avatar.isHuman)
                anim.avatar = AvatarOf(look.Outfit.StartsWith("Female") ? "Female_Ranger" : "Male_Ranger") ?? AvatarOf(look.HeadBody);
            if (anim.avatar == null || !anim.avatar.isHuman) Debug.LogWarning($"{look.Name}: outfit has no humanoid avatar");
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            root.AddComponent<ClimbIK>();

            string path = $"{PrefabDir}/{look.Name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return path;
        }

        /// <summary>Add a skinned mesh to the character, bound to its skeleton by bone name.</summary>
        static void Skin(GameObject body, Dictionary<string, Transform> bones, string name, Mesh mesh,
            SkinnedMeshRenderer source, Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(body.transform, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.sharedMaterials = materials;
            smr.bones = source.bones.Select(b => b != null && bones.TryGetValue(b.name, out var t) ? t : null).ToArray();
            smr.rootBone = source.rootBone != null && bones.TryGetValue(source.rootBone.name, out var rb) ? rb : null;
            smr.localBounds = source.localBounds;
            smr.updateWhenOffscreen = false;
        }

        /// <summary>
        /// The head and neck of a base body as its own mesh: every triangle whose vertices are mostly driven by
        /// the head or neck bones. The outfit packs ask for "only the head" and the free base bodies have no
        /// separate head, so it is cut out here (saved as a mesh asset, rebuilt on every run).
        /// </summary>
        static Mesh HeadMesh(SkinnedMeshRenderer bodySmr, string bodyName)
        {
            var src = bodySmr.sharedMesh;
            var bones = bodySmr.bones;
            bool HeadBone(int i) { var n = bones[i].name.ToLowerInvariant(); return n.Contains("head") || n.Contains("neck"); }
            var weights = src.boneWeights;
            var keepVert = new bool[src.vertexCount];
            for (int v = 0; v < weights.Length; v++)
            {
                var w = weights[v];
                float head = (HeadBone(w.boneIndex0) ? w.weight0 : 0) + (HeadBone(w.boneIndex1) ? w.weight1 : 0) +
                             (HeadBone(w.boneIndex2) ? w.weight2 : 0) + (HeadBone(w.boneIndex3) ? w.weight3 : 0);
                keepVert[v] = head >= 0.5f;
            }

            var tris = src.triangles;
            var map = new Dictionary<int, int>();
            var newTris = new List<int>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                if (!(keepVert[tris[t]] && keepVert[tris[t + 1]] && keepVert[tris[t + 2]])) continue;
                for (int k = 0; k < 3; k++)
                {
                    int old = tris[t + k];
                    if (!map.TryGetValue(old, out int nu)) { nu = map.Count; map[old] = nu; }
                    newTris.Add(nu);
                }
            }
            var order = map.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToArray();
            T[] Pick<T>(T[] a) => a == null || a.Length == 0 ? a : order.Select(i => a[i]).ToArray();

            var m = new Mesh { name = "Head_" + bodyName };
            m.vertices = Pick(src.vertices);
            m.normals = Pick(src.normals);
            m.tangents = Pick(src.tangents);
            m.uv = Pick(src.uv);
            m.boneWeights = Pick(weights);
            m.bindposes = src.bindposes;
            m.triangles = newTris.ToArray();
            m.RecalculateBounds();

            Ensure("Assets/_Project/Art/Models/Heads");
            string path = $"Assets/_Project/Art/Models/Heads/Head_{bodyName}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { EditorUtility.CopySerialized(m, existing); EditorUtility.SetDirty(existing); return existing; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>Skin a hair/outfit part to the body's skeleton by bone name.</summary>
        public static void AttachPart(GameObject body, Dictionary<string, Transform> bones, string partName, Material material)
        {
            var asset = Find<GameObject>(partName, "t:Model");
            if (asset == null) { Debug.LogWarning("Missing part " + partName); return; }
            var inst = (GameObject)Object.Instantiate(asset);
            foreach (var src in inst.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var go = new GameObject(partName + (src.name != partName ? "_" + src.name : ""));
                go.transform.SetParent(body.transform, false);
                var smr = go.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = src.sharedMesh;
                smr.sharedMaterials = material != null ? Enumerable.Repeat(material, src.sharedMaterials.Length).ToArray() : src.sharedMaterials;
                smr.bones = src.bones.Select(b => b != null && bones.TryGetValue(b.name, out var t) ? t : null).ToArray();
                smr.rootBone = src.rootBone != null && bones.TryGetValue(src.rootBone.name, out var rb) ? rb : null;
                smr.localBounds = src.localBounds;
                smr.updateWhenOffscreen = false;
                int missing = smr.bones.Count(b => b == null);
                if (missing > 0) Debug.LogWarning($"{partName}: {missing} bones not found on {body.name}");
            }
            Object.DestroyImmediate(inst);
        }

        // ------------------------------------------------------------------ animator

        static AnimatorController BuildController(out string report)
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ctrl != null) AssetDatabase.DeleteAsset(ControllerPath);
            ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("MotionSpeed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("VerticalSpeed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Climbing", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("ClimbSpeed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("ClimbOver", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Work", AnimatorControllerParameterType.Int);      // 0 none, 1 kneel (repair), 2 stand (operate)
            ctrl.AddParameter("PickUp", AnimatorControllerParameterType.Trigger);
            foreach (var p in ctrl.parameters)
                if (p.name == "MotionSpeed") p.defaultFloat = 1;
            ctrl.parameters = ctrl.parameters.Select(p => { if (p.name == "MotionSpeed") p.defaultFloat = 1; return p; }).ToArray();

            var layers = ctrl.layers;
            layers[0].iKPass = true;
            ctrl.layers = layers;
            var sm = ctrl.layers[0].stateMachine;

            var missing = new List<string>();
            AnimationClip C(params string[] names)
            {
                foreach (var n in names) { var c = Clip(n); if (c != null) return c; }
                missing.Add(names[0]);
                return null;
            }

            // Locomotion blend: 0 idle, 2 walk, 5 jog, 8 sprint (in base m/s; MotionSpeed scales playback).
            var tree = new BlendTree { name = "Locomotion", blendParameter = "Speed", blendType = BlendTreeType.Simple1D, useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(tree, ctrl);
            tree.AddChild(C("Idle_Loop"), 0f);
            tree.AddChild(C("Walk_Loop"), 2f);
            tree.AddChild(C("Jog_Fwd_Loop"), 5f);
            tree.AddChild(C("Sprint_Loop"), 8f);
            var loco = sm.AddState("Locomotion");
            loco.motion = tree;
            loco.speedParameter = "MotionSpeed";
            loco.speedParameterActive = true;
            sm.defaultState = loco;

            var jumpStart = sm.AddState("JumpStart"); jumpStart.motion = C("Jump_Start"); jumpStart.speed = 2.2f;
            var air = sm.AddState("InAir"); air.motion = C("Jump_Loop");
            var land = sm.AddState("Land"); land.motion = C("Jump_Land"); land.speed = 2f;
            var climb = sm.AddState("Climb"); climb.motion = C("Idle_Rail_Loop", "Jump_Loop", "Idle_Loop"); climb.speed = 0.6f;
            var over = sm.AddState("ClimbOver"); over.motion = C("ClimbUp_1m", "Jump_Land"); over.speed = 1.3f;

            T(loco, jumpStart, 0.08f).AddCondition(AnimatorConditionMode.If, 0, "Jump");
            var js = T(jumpStart, air, 0.15f, exitTime: 0.45f);
            T(loco, air, 0.2f).AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");
            var toLand = T(air, land, 0.08f); toLand.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            var jsLand = T(jumpStart, land, 0.08f); jsLand.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            jsLand.AddCondition(AnimatorConditionMode.Less, -0.5f, "VerticalSpeed");
            T(land, loco, 0.15f, exitTime: 0.35f);
            var landMove = T(land, loco, 0.12f); landMove.AddCondition(AnimatorConditionMode.Greater, 1.5f, "Speed");

            var anyClimb = sm.AddAnyStateTransition(climb);
            anyClimb.duration = 0.15f; anyClimb.canTransitionToSelf = false;
            anyClimb.AddCondition(AnimatorConditionMode.If, 0, "Climbing");
            var anyOver = sm.AddAnyStateTransition(over);
            anyOver.duration = 0.1f; anyOver.canTransitionToSelf = false;
            anyOver.AddCondition(AnimatorConditionMode.If, 0, "ClimbOver");
            var climbOut = T(climb, air, 0.15f); climbOut.AddCondition(AnimatorConditionMode.IfNot, 0, "Climbing");
            T(over, loco, 0.2f, exitTime: 0.85f);

            // Story actions: kneel for repairs, stand and operate, bend to pick up.
            var kneel = sm.AddState("Kneel"); kneel.motion = C("Fixing_Kneeling");
            var operate = sm.AddState("Operate"); operate.motion = C("Interact");
            var pick = sm.AddState("PickUp"); pick.motion = C("PickUp_Table"); pick.speed = 1.4f;
            var toKneel = sm.AddAnyStateTransition(kneel); toKneel.duration = 0.25f; toKneel.canTransitionToSelf = false;
            toKneel.AddCondition(AnimatorConditionMode.Equals, 1, "Work");
            var toOperate = sm.AddAnyStateTransition(operate); toOperate.duration = 0.25f; toOperate.canTransitionToSelf = false;
            toOperate.AddCondition(AnimatorConditionMode.Equals, 2, "Work");
            var toPick = sm.AddAnyStateTransition(pick); toPick.duration = 0.15f; toPick.canTransitionToSelf = false;
            toPick.AddCondition(AnimatorConditionMode.If, 0, "PickUp");
            T(kneel, loco, 0.3f).AddCondition(AnimatorConditionMode.Equals, 0, "Work");
            T(operate, loco, 0.3f).AddCondition(AnimatorConditionMode.Equals, 0, "Work");
            T(pick, loco, 0.2f, exitTime: 0.9f);

            EditorUtility.SetDirty(ctrl);
            report = missing.Count == 0 ? "All animation clips found." : "Missing clips (fallbacks used): " + string.Join(", ", missing);
            return ctrl;
        }

        static AnimatorStateTransition T(AnimatorState from, AnimatorState to, float duration, float exitTime = -1)
        {
            var t = from.AddTransition(to);
            t.duration = duration;
            t.hasExitTime = exitTime >= 0;
            if (exitTime >= 0) t.exitTime = exitTime;
            return t;
        }

        static AnimationClip Clip(string name)
        {
            foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { Q + "Animations" }))
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(g)))
                // skip Unity's "__preview__" copies (editor-only clips for the import inspector: they don't animate the rig)
                if (o is AnimationClip c && !c.name.StartsWith("__preview__") && (c.name == name || c.name.EndsWith("|" + name)))
                    return c;
            return null;
        }

        // ------------------------------------------------------------------ helpers

        static T Find<T>(string name, string filter) where T : Object
        {
            foreach (var g in AssetDatabase.FindAssets($"{name} {filter}", new[] { Q }))
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                if (System.IO.Path.GetFileNameWithoutExtension(p) == name) return AssetDatabase.LoadAssetAtPath<T>(p);
            }
            return null;
        }

        static Texture2D Tex(string name) => Find<Texture2D>(name, "t:Texture2D");

        static Avatar AvatarOf(string model)
        {
            var go = Find<GameObject>(model, "t:Model");
            if (go == null) return null;
            var av = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(go)).OfType<Avatar>().FirstOrDefault();
            return av != null && av.isHuman ? av : null;
        }

        static Material Lit(string name, Texture2D albedo, Texture2D normal, Color tint, float smoothness)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(GraphicsSettings.currentRenderPipeline.defaultMaterial.shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetTexture("_BaseMap", albedo);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", smoothness);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Ensure(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int i = path.LastIndexOf('/');
            Ensure(path.Substring(0, i));
            AssetDatabase.CreateFolder(path.Substring(0, i), path.Substring(i + 1));
        }
    }
}
