using System.Collections.Generic;
using System.Linq;
using System.Text;
using OffScript.Brains;
using OffScript.Characters;
using OffScript.Story;
using OffScript.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OffScript.UI
{
    /// <summary>
    /// The round minimap (bottom left, turns with the camera: teammates as coloured arrows, the gold objective marker,
    /// place names) and the full map (M): the island from above with everyone's current goal, the state of every route,
    /// and the Mind View — pick a teammate (1/2/3 or click) to see what they're doing, why, and what they believe.
    /// The map picture is rendered from above by the editor (Resources/UI/IslandMap).
    /// </summary>
    public class MapUI : MonoBehaviour
    {
        public Party party;
        public StoryDirector director;

        // the baked map covers x 0..900, z -190..710 (see MapBaker)
        public const float MapMinX = 0, MapMinZ = -190, MapSize = 900;
        const float MiniRadius = 150, MiniMetres = 115;

        public static bool FullOpen { get; private set; }
        public static MapUI Instance { get; private set; }

        Texture2D _mapTex;
        CanvasGroup _hudGroup;
        // minimap
        RectTransform _rotator, _miniMap, _playerArrow, _north, _objMini;
        readonly Image[] _miniMates = new Image[3];
        readonly List<(RectTransform rt, Vector2 world)> _miniLabels = new List<(RectTransform, Vector2)>();
        Text _miniPlace;
        // full map
        RectTransform _full, _fullMap;
        readonly RectTransform[] _fullMates = new RectTransform[3];
        readonly Text[] _fullMateNames = new Text[3];
        readonly List<Image>[] _goalDots = { new List<Image>(), new List<Image>(), new List<Image>() };
        RectTransform _objFull;
        Text _status, _mindTitle, _mindBody;
        readonly Button[] _mindTabs = new Button[3];
        readonly List<Image> _trailDots = new List<Image>();
        int _mind = -1;
        float _nextMind;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) { Instance = null; FullOpen = false; } }

        void Start()
        {
            _mapTex = Resources.Load<Texture2D>("UI/IslandMap");
            var root = UIKit.Canvas(transform, "MapCanvas", 85);
            var hud = UIKit.Stretch(root, "Minimap");
            _hudGroup = hud.gameObject.AddComponent<CanvasGroup>();
            _hudGroup.alpha = 0;
            BuildMinimap(hud);
            var fullRoot = UIKit.Canvas(transform, "FullMapCanvas", 150);
            BuildFull(fullRoot);
        }

        // ------------------------------------------------------------------ helpers

        public static Vector2 MapUV(Vector3 world) => new Vector2((world.x - MapMinX) / MapSize, (world.z - MapMinZ) / MapSize);
        static Vector2 MapUV(Vector2 xz) => new Vector2((xz.x - MapMinX) / MapSize, (xz.y - MapMinZ) / MapSize);
        static Vector2 ToPx(Vector2 uv, float size) => (uv - new Vector2(0.5f, 0.5f)) * size;

        RawImage MapImage(Transform parent, float size)
        {
            var rt = UIKit.Rect(parent, "Map", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));
            var img = rt.gameObject.AddComponent<RawImage>();
            img.texture = _mapTex;
            img.color = _mapTex != null ? Color.white : new Color(0.2f, 0.35f, 0.3f);
            img.raycastTarget = false;
            return img;
        }

        // ------------------------------------------------------------------ minimap

        void BuildMinimap(RectTransform hud)
        {
            var frame = UIKit.Rect(hud, "MiniFrame", Vector2.zero, new Vector2(40, 40), new Vector2(MiniRadius * 2 + 16, MiniRadius * 2 + 16), Vector2.zero);
            var bg = UIKit.Icon(frame, "Shadow", UIKit.Soft, new Vector2(MiniRadius * 2 + 120, MiniRadius * 2 + 120), new Color(0, 0, 0, 0.55f));
            var maskImg = UIKit.Icon(frame, "Mask", UIKit.Circle, new Vector2(MiniRadius * 2, MiniRadius * 2), new Color(0.12f, 0.24f, 0.3f, 1f));
            maskImg.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            _rotator = UIKit.Rect(maskImg.transform, "Rotator", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            float size = MapSize * MiniRadius / MiniMetres;
            _miniMap = MapImage(_rotator, size).rectTransform;
            _miniMap.GetComponent<RawImage>().color = new Color(0.92f, 0.92f, 0.92f);

            foreach (var p in IslandLayout.Places)
            {
                var t = UIKit.Label(_miniMap, ShortName(p.Name), 15, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), ToPx(MapUV(p.XZ), size), new Vector2(160, 24));
                _miniLabels.Add((t.rectTransform, p.XZ));
            }
            for (int i = 0; i < 3; i++)
            {
                _miniMates[i] = UIKit.Icon(_miniMap, "Mate" + i, UIKit.Arrow, new Vector2(22, 22), CharacterBody.Profiles[i].Color);
                var outline = _miniMates[i].gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0, 0, 0, 0.8f);
            }
            _objMini = UIKit.Icon(maskImg.transform, "Objective", UIKit.Diamond, new Vector2(22, 22), UIKit.Gold).rectTransform;
            UIKit.Icon(frame, "Ring", UIKit.Ring, new Vector2(MiniRadius * 2 + 10, MiniRadius * 2 + 10), new Color(0.98f, 0.85f, 0.6f, 0.85f));
            _playerArrow = UIKit.Icon(frame, "You", UIKit.Arrow, new Vector2(26, 26), Color.white).rectTransform;
            _playerArrow.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.9f);
            _north = UIKit.Label(frame, "N", 20, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30, 30), UIKit.BodyBold, UIKit.Gold).rectTransform;
            _miniPlace = UIKit.Label(hud, "", 20, TextAnchor.LowerCenter, Vector2.zero, new Vector2(40 + MiniRadius + 8, 40 + MiniRadius * 2 + 22), new Vector2(360, 30));
        }

        static string ShortName(string n) => n.Replace("Abandoned ", "").Replace("Whispering ", "").Replace(" Entrance", "");

        void UpdateMinimap()
        {
            var cam = Camera.main;
            var me = party.Active;
            if (cam == null || me == null) return;
            float yaw = cam.transform.eulerAngles.y;
            float size = _miniMap.sizeDelta.x;
            _rotator.localEulerAngles = new Vector3(0, 0, yaw);
            _miniMap.anchoredPosition = -ToPx(MapUV(me.transform.position), size);
            foreach (var (rt, _) in _miniLabels) rt.localEulerAngles = new Vector3(0, 0, -yaw);
            for (int i = 0; i < 3; i++)
            {
                var m = party.members[i];
                bool show = i != party.ActiveIndex;
                _miniMates[i].enabled = show;
                if (!show) continue;
                _miniMates[i].rectTransform.anchoredPosition = ToPx(MapUV(m.transform.position), size);
                _miniMates[i].rectTransform.localEulerAngles = new Vector3(0, 0, -m.transform.eulerAngles.y);
            }
            _playerArrow.localEulerAngles = new Vector3(0, 0, yaw - me.transform.eulerAngles.y);
            // N on the ring
            float a = (90 + yaw) * Mathf.Deg2Rad;
            _north.anchoredPosition = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (MiniRadius + 2);
            // objective: on the map, or pinned to the edge in its direction
            var obj = StoryHUD.ObjectiveWhere;
            _objMini.gameObject.SetActive(obj.HasValue);
            if (obj.HasValue)
            {
                var d = new Vector2(obj.Value.x - me.transform.position.x, obj.Value.z - me.transform.position.z) * (MiniRadius / MiniMetres);
                d = (Vector2)(Quaternion.Euler(0, 0, yaw) * d);
                _objMini.anchoredPosition = Vector2.ClampMagnitude(d, MiniRadius - 10);
                _objMini.localScale = Vector3.one * (d.magnitude > MiniRadius - 10 ? 0.8f : 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 5));
            }
            var place = StoryDirector.PlaceAt(me.transform.position);
            _miniPlace.text = place != null ? IslandLayout.GetPlace(place).Name : "";
        }

        // ------------------------------------------------------------------ full map

        void BuildFull(RectTransform root)
        {
            _full = UIKit.Stretch(root, "FullMap");
            UIKit.Fill(_full, "Dim", new Color(0.02f, 0.03f, 0.05f, 0.97f)).raycastTarget = true;
            const float size = 960;
            var holder = UIKit.Rect(_full, "MapHolder", new Vector2(0.5f, 0.5f), new Vector2(-330, -10), new Vector2(size, size));
            UIKit.Panel(holder, "Frame", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size + 16, size + 16), new Color(0.75f, 0.62f, 0.4f, 0.9f));
            _fullMap = MapImage(holder, size).rectTransform;

            // routes
            var trail = IslandLayout.GetPath("forest_trail").Points;
            for (int i = 0; i < trail.Length; i += 2)
                _trailDots.Add(UIKit.Icon(_fullMap, "Trail", UIKit.Circle, new Vector2(7, 7), UIKit.Good));
            for (int i = 0; i < _trailDots.Count; i++)
                _trailDots[i].rectTransform.anchoredPosition = ToPx(MapUV(trail[Mathf.Min(i * 2, trail.Length - 1)]), size);

            foreach (var p in IslandLayout.Places)
            {
                var pos = ToPx(MapUV(p.XZ), size);
                UIKit.Icon(_fullMap, "Dot", UIKit.Circle, new Vector2(12, 12), new Color(1, 1, 1, 0.9f)).rectTransform.anchoredPosition = pos;
                UIKit.Label(_fullMap, p.Name, 22, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), pos + new Vector2(0, 24), new Vector2(300, 30), UIKit.BodyBold);
            }
            for (int i = 0; i < 3; i++)
            {
                for (int k = 0; k < 24; k++)
                {
                    var dot = UIKit.Icon(_fullMap, "Goal", UIKit.Circle, new Vector2(6, 6), CharacterBody.Profiles[i].Color);
                    _goalDots[i].Add(dot);
                }
            }
            _objFull = UIKit.Icon(_fullMap, "Objective", UIKit.Diamond, new Vector2(30, 30), UIKit.Gold).rectTransform;
            for (int i = 0; i < 3; i++)
            {
                var arrow = UIKit.Icon(_fullMap, "Mate" + i, UIKit.Arrow, new Vector2(30, 30), CharacterBody.Profiles[i].Color);
                arrow.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.9f);
                _fullMates[i] = arrow.rectTransform;
                _fullMateNames[i] = UIKit.Label(_fullMap, CharacterBody.Profiles[i].Name, 20, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(140, 26), UIKit.BodyBold, CharacterBody.Profiles[i].Color);
            }

            // right column: route status + Mind View
            var col = UIKit.Rect(_full, "Side", new Vector2(0.5f, 0.5f), new Vector2(520, -10), new Vector2(640, 960));
            UIKit.Label(col, "THE ISLAND", 40, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 0), new Vector2(640, 60), UIKit.TitleFont, UIKit.Gold).rectTransform.pivot = new Vector2(0, 1);
            _status = UIKit.Label(col, "", 21, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, -62), new Vector2(640, 200));
            _status.rectTransform.pivot = new Vector2(0, 1);
            UIKit.Label(col, "MIND VIEW", 30, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, -262), new Vector2(640, 44), UIKit.TitleFont, UIKit.Gold).rectTransform.pivot = new Vector2(0, 1);
            for (int i = 0; i < 3; i++)
            {
                int who = i;
                var p = CharacterBody.Profiles[i];
                _mindTabs[i] = UIKit.Button(col, $"{i + 1}  {p.Name}", new Vector2(0, 1), new Vector2(i * 212, -312), new Vector2(200, 48), () => _mind = who, 22);
                _mindTabs[i].GetComponent<RectTransform>().pivot = new Vector2(0, 1);
            }
            var mindBox = UIKit.Panel(col, "MindBox", new Vector2(0, 1), new Vector2(0, -372), new Vector2(636, 560), UIKit.Ink, new Vector2(0, 1));
            _mindTitle = UIKit.Label(mindBox.transform, "", 30, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(22, -14), new Vector2(600, 44), UIKit.TitleFont);
            _mindTitle.rectTransform.pivot = new Vector2(0, 1);
            _mindBody = UIKit.Label(mindBox.transform, "", 20, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(22, -62), new Vector2(596, 490));
            _mindBody.rectTransform.pivot = new Vector2(0, 1);

            UIKit.Label(_full, $"{UIKit.Key("M")} or {UIKit.Key("Esc")} close    {UIKit.Key("1")} {UIKit.Key("2")} {UIKit.Key("3")} look inside a teammate's head",
                20, TextAnchor.MiddleCenter, new Vector2(0.5f, 0), new Vector2(0, 26), new Vector2(1400, 30), null, UIKit.Muted);
            _full.gameObject.SetActive(false);
        }

        /// <summary>Opens the full map on someone's Mind View (tests and screenshots).</summary>
        public void OpenFor(int mind) { _mind = mind; SetFull(true); }
        public void Close() => SetFull(false);

        void SetFull(bool open)
        {
            if (open == FullOpen) return;
            FullOpen = open;
            _full.gameObject.SetActive(open);
            OffScript.Audio.AudioBus.Ui(open ? "map_open" : "map_close");
            GameSession.SetPaused(open);
            party.player.InputEnabled = !open;
            if (open && _mind < 0) _mind = party.ActiveIndex;
            _nextMind = 0;
        }

        void UpdateFull()
        {
            const float size = 960;
            for (int i = 0; i < 3; i++)
            {
                var m = party.members[i];
                var pos = ToPx(MapUV(m.transform.position), size);
                _fullMates[i].anchoredPosition = pos;
                _fullMates[i].localEulerAngles = new Vector3(0, 0, -m.transform.eulerAngles.y);
                _fullMates[i].localScale = Vector3.one * (i == party.ActiveIndex ? 1.3f : 1f);
                _fullMateNames[i].rectTransform.anchoredPosition = pos + new Vector2(0, -26);
                _fullMateNames[i].text = i == party.ActiveIndex && !party.WatchMode ? CharacterBody.Profiles[i].Name + " (you)" : CharacterBody.Profiles[i].Name;
                // dotted line to where they're heading
                Vector3? goal = null;
                var pl = party.Planner(i);
                if (i == party.ActiveIndex && !party.WatchMode) goal = StoryHUD.ObjectiveWhere;
                else if (pl != null && !pl.Suspended) goal = pl.Destination;
                else if (party.Ai(i).Destination.HasValue) goal = party.Ai(i).Destination;
                var dots = _goalDots[i];
                Vector2 to = goal.HasValue ? ToPx(MapUV(goal.Value), size) : pos;
                int n = goal.HasValue ? Mathf.Clamp((int)(Vector2.Distance(pos, to) / 14f), 0, dots.Count) : 0;
                for (int k = 0; k < dots.Count; k++)
                {
                    dots[k].enabled = k < n;
                    if (k < n) dots[k].rectTransform.anchoredPosition = Vector2.Lerp(pos, to, (k + 1f) / (n + 1f));
                }
            }
            var obj = StoryHUD.ObjectiveWhere;
            _objFull.gameObject.SetActive(obj.HasValue && !party.WatchMode);
            if (obj.HasValue) _objFull.anchoredPosition = ToPx(MapUV(obj.Value), size);
            _objFull.localScale = Vector3.one * (1f + 0.15f * Mathf.Sin(Time.unscaledTime * 5));

            foreach (var d in _trailDots)
            {
                d.enabled = director.TrailDiscovered;
                d.color = director.TrapsActive ? UIKit.Danger : UIKit.Good;
            }
            _status.text = StatusText();

            var kb = Keyboard.current;
            if (kb.digit1Key.wasPressedThisFrame) _mind = 0;
            if (kb.digit2Key.wasPressedThisFrame) _mind = 1;
            if (kb.digit3Key.wasPressedThisFrame) _mind = 2;
            for (int i = 0; i < 3; i++)
            {
                var c = _mindTabs[i].colors;
                c.normalColor = i == _mind ? CharacterBody.Profiles[i].Color * 0.75f : new Color(0.13f, 0.17f, 0.23f, 0.92f);
                _mindTabs[i].colors = c;
            }
            if (Time.unscaledTime >= _nextMind) { _nextMind = Time.unscaledTime + 0.5f; MindView(_mind); }
        }

        string StatusText()
        {
            var d = director;
            string ok(string s) => $"<color=#{UIKit.Hex(UIKit.Good)}>{s}</color>";
            string bad(string s) => $"<color=#{UIKit.Hex(UIKit.Danger)}>{s}</color>";
            string mid(string s) => $"<color=#{UIKit.Hex(UIKit.Gold)}>{s}</color>";
            var sb = new StringBuilder();
            sb.Append("Bridge: ").Append(d.BridgeOpen ? ok("repaired") : bad("broken — needs timber and Kabir")).Append('\n');
            sb.Append("Hidden trail: ").Append(!d.TrailDiscovered ? mid("not found yet") : d.TrapsActive ? bad("found — snares not marked") : ok("found, snares marked")).Append('\n');
            sb.Append("Ravine walls: ").Append(mid("Aria can climb them")).Append('\n');
            sb.Append("Temple gate: ").Append(d.GateOpen ? (d.Flooded ? bad("open — chamber flooded") : mid($"open — floods in {Mathf.Max(0, d.FloodsAt - d.Now):0} s"))
                : $"{(d.MechanismRepaired ? ok("gear fitted") : bad("gear missing"))}, {(d.SymbolsDecoded ? ok("symbols decoded") : bad("symbols unread"))}").Append('\n');
            var crystal = d.Item(StoryIds.Crystal);
            string where = d.CrystalInstalled ? ok("in the lighthouse") : crystal != null && crystal.Holder != null ? mid("carried by " + crystal.Holder.Current.Name) : "in the chamber";
            sb.Append("Sun Crystal: ").Append(where).Append('\n');
            sb.Append("Lighthouse lamp: ").Append(d.LighthouseOperational ? ok("repaired") : bad("broken")).Append('\n');
            sb.Append($"<size=17><color=#{UIKit.Hex(UIKit.Muted)}>AI teammates: {OffScript.Brains.BrainClient.Describe()}</color></size>");
            return sb.ToString();
        }

        void MindView(int i)
        {
            if (i < 0) return;
            var d = director;
            var m = party.members[i];
            var p = m.Current;
            var acts = m.GetComponent<CharacterActions>();
            var pl = party.Planner(i);
            bool you = i == party.ActiveIndex && !party.WatchMode;
            string by = you ? "Controlled by you" : pl != null && pl.Suspended ? "Following your radio order"
                : pl != null && pl.ChosenBy == "player" ? "Your order (Free rules: bending the rules)"
                : pl != null && pl.ChosenBy == "ai" ? "Directed by the AI Brain"
                : pl != null && pl.ChosenBy == "lesson" ? "Remembering a past game" : "Following its own rules";
            _mindTitle.text = $"<color=#{UIKit.Hex(p.Color)}>{p.Name}</color> <size=22><color=#{UIKit.Hex(UIKit.Muted)}>{p.Title} · {by}</color></size>";

            var sb = new StringBuilder();
            string strategy = you ? pl?.Advise().Strategy : pl?.Strategy;
            string now = acts != null && acts.Busy ? acts.CurrentLabel + $" ({acts.Progress01 * 100:0}%)"
                : pl != null && pl.Suspended ? party.Ai(i).Status
                : !string.IsNullOrEmpty(strategy) ? Guidance.Objective(strategy, i) : "—";
            sb.Append($"<b>{(you ? "Next step" : "Doing now")}</b>\n{now}\n");
            var llm = m.GetComponent<OffScript.Brains.LlmBrain>();
            bool byAi = !you && pl != null && !pl.Suspended && pl.ChosenBy == "ai";
            if (!you && pl != null && !pl.Suspended && pl.ChosenBy == "lesson" && pl.ActiveLesson != null)
                sb.Append($"<color=#{UIKit.Hex(UIKit.Gold)}>Lesson from a past game</color>\n<i>“{pl.ActiveLesson.text}”</i>\n");
            else if (byAi && llm != null && !string.IsNullOrEmpty(llm.LastThought))
                sb.Append($"<color=#{UIKit.Hex(UIKit.Water)}>Chosen by the AI Brain</color> <size=17><color=#{UIKit.Hex(UIKit.Muted)}>" +
                          $"({llm.LastSource}{(string.IsNullOrEmpty(llm.LastProvider) ? "" : ", " + llm.LastProvider)})</color></size>\n<i>“{llm.LastThought}”</i>\n");
            else if (!string.IsNullOrEmpty(strategy) && !(pl != null && pl.Suspended && !you))
            {
                var why = Guidance.Why(strategy, i);
                if (why.Length > 0) sb.Append($"<color=#{UIKit.Hex(UIKit.Muted)}>Chosen by its rules</color>\n<i>{why}</i>\n");
            }
            if (llm != null && llm.Thinking) sb.Append($"<size=17><color=#{UIKit.Hex(UIKit.Water)}>… thinking it over</color></size>\n");
            if (acts != null && acts.Carrying.Count > 0) sb.Append($"Carrying: {string.Join(", ", acts.Carrying.Select(x => x.displayName))}\n");
            if (d.IsTrapped(i)) sb.Append($"<color=#{UIKit.Hex(UIKit.Danger)}>Trapped in the flooded chamber</color>\n");

            sb.Append("\n<b>Believes vs reality</b>\n");
            void Row(string what, bool believes, bool truth)
            {
                string col = believes == truth ? UIKit.Hex(UIKit.Text) : UIKit.Hex(UIKit.Danger);
                sb.Append($"<color=#{col}>{what}: thinks {(believes ? "yes" : "no")}{(believes == truth ? "" : $" — really {(truth ? "yes" : "no")}")}</color>\n");
            }
            Row("A hidden trail leads to the temple", d.KnowsTrail[i], true);
            if (d.KnowsTrail[i]) Row("The trail is still trapped", d.BelievesTrapped[i], d.TrapsActive);
            Row("The bridge is passable", d.BridgeOpen, d.BridgeOpen);

            sb.Append("\n<b>Recent memories</b>\n");
            var mem = d.Events.Where(e => e.Actor == i && e.Kind != "arrived" && e.Kind != "action_started").Reverse().Take(5).ToList();
            if (mem.Count == 0) sb.Append($"<color=#{UIKit.Hex(UIKit.Muted)}>Nothing yet.</color>\n");
            foreach (var e in mem) sb.Append($"<color=#{UIKit.Hex(UIKit.Muted)}>{(int)(e.Time / 60)}:{(int)(e.Time % 60):00}</color>  {e.Text}\n");
            _mindBody.text = sb.ToString();
        }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            if (party == null || party.Active == null || director == null) return;
            bool playing = director.Started && !GameSession.InMenu && !GameMenus.MenuOpen && !StoryHUD.EndingShown && !Cutscenes.Playing;
            UIKit.FadeTo(_hudGroup, playing && !FullOpen ? 1 : 0, 3f);
            if (_hudGroup.alpha > 0) UpdateMinimap();

            var kb = Keyboard.current;
            if (kb != null && playing && !StoryHUD.TwistMenuOpen && !party.Switching && !RadioChat.Open)
            {
                if (kb.mKey.wasPressedThisFrame) SetFull(!FullOpen);
                else if (FullOpen && kb.escapeKey.wasPressedThisFrame) { GameMenus.ConsumeEscape(); SetFull(false); }
            }
            if (FullOpen && (!playing)) SetFull(false);
            if (FullOpen) UpdateFull();
        }
    }
}
