using System.Collections.Generic;
using System.Linq;
using System.Text;
using OffScript.Audio;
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
    /// The in-game HUD (DESIGN §6.4): top right the storm clock and one objective line (what your character should do
    /// next, from the same rules the AI uses), with a gold marker in the world; the objectives list that fades when
    /// nothing changes; the context prompt (E / X) and action progress; banners for big story moments; a short feed of
    /// what teammates did; the controls card (H); the twist menu (T); Watch Mode's camera cuts; and the ending report.
    /// </summary>
    public class StoryHUD : MonoBehaviour
    {
        public StoryDirector director;
        public Party party;

        public static bool TwistMenuOpen;
        Text _narration;
        CanvasGroup _narrGroup;
        float _narratedAt = -99;
        public static bool EndingShown { get; private set; }
        /// <summary>The player's current objective (shared with the minimap and the full map).</summary>
        public static string ObjectiveText { get; private set; }
        public static Vector3? ObjectiveWhere { get; private set; }

        RectTransform _root;
        CanvasGroup _hud, _listGroup, _helpGroup, _toastGroup, _feedGroup;
        Text _clock, _phase, _objective, _list, _prompt, _toast, _toastSub, _feed, _twists, _waypointText, _watchLine;
        Image _staminaBg, _staminaFill;
        CanvasGroup _staminaGroup;
        Image _promptBg, _progressBg, _progressFill, _floodBg, _floodFill, _waypoint, _objPulse;
        GameObject _twistPanel;
        bool _twistOpen;
        string _twistResult;
        float _twistResultAt = -99, _lastCut, _listShownAt = -99, _helpUntil, _nextAdvice, _objectiveChangedAt = -99, _toastAt = -99;
        int _logSeen, _toastSeen, _listHash;
        string _lastObjective;
        // ending report
        GameObject _endRoot;
        CanvasGroup _endGroup;
        bool _endBuilt;
        // run stats
        readonly float[] _distance = new float[3];
        readonly Vector3[] _lastPos = new Vector3[3];
        bool _statsInit;

        void OnDestroy() { EndingShown = false; TwistMenuOpen = false; ObjectiveWhere = null; ObjectiveText = null; }

        void Start()
        {
            EndingShown = false;
            _root = UIKit.Canvas(transform, "StoryCanvas", 80);
            var hudRt = UIKit.Stretch(_root, "HUD");
            _hud = hudRt.gameObject.AddComponent<CanvasGroup>();
            _hud.alpha = 0;
            var hud = hudRt;

            // top right: clock and objective
            var tr = UIKit.Rect(hud, "TopRight", new Vector2(1, 1), new Vector2(-40, -30), new Vector2(760, 400), new Vector2(1, 1));
            _clock = UIKit.Label(tr, "", 46, TextAnchor.UpperRight, new Vector2(1, 1), Vector2.zero, new Vector2(760, 60), UIKit.TitleFont);
            _clock.rectTransform.pivot = new Vector2(1, 1);
            _phase = UIKit.Label(tr, "", 20, TextAnchor.UpperRight, new Vector2(1, 1), new Vector2(0, -60), new Vector2(760, 28), null, UIKit.Muted);
            _phase.rectTransform.pivot = new Vector2(1, 1);
            _floodBg = UIKit.Panel(tr, "Flood", new Vector2(1, 1), new Vector2(0, -94), new Vector2(330, 10), new Color(0, 0, 0, 0.5f), new Vector2(1, 1));
            _floodFill = UIKit.Panel(_floodBg.transform, "Fill", new Vector2(0, 0.5f), Vector2.zero, new Vector2(330, 10), UIKit.Water, new Vector2(0, 0.5f));
            _objPulse = UIKit.Panel(tr, "ObjBg", new Vector2(1, 1), new Vector2(10, -112), new Vector2(740, 54), new Color(0.98f, 0.79f, 0.43f, 0f), new Vector2(1, 1));
            _objective = UIKit.Label(tr, "", 27, TextAnchor.UpperRight, new Vector2(1, 1), new Vector2(0, -120), new Vector2(740, 80), UIKit.BodyBold);
            _objective.rectTransform.pivot = new Vector2(1, 1);
            var listRt = UIKit.Rect(tr, "List", new Vector2(1, 1), new Vector2(0, -200), new Vector2(740, 200), new Vector2(1, 1));
            _listGroup = listRt.gameObject.AddComponent<CanvasGroup>();
            _list = UIKit.Label(listRt, "", 21, TextAnchor.UpperRight, new Vector2(1, 1), Vector2.zero, new Vector2(740, 200));
            _list.rectTransform.pivot = new Vector2(1, 1);

            // world waypoint
            _waypoint = UIKit.Icon(hud, "Waypoint", UIKit.Diamond, new Vector2(30, 30), UIKit.Gold);
            _waypoint.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.7f);
            _waypointText = UIKit.Label(_waypoint.transform, "", 18, TextAnchor.UpperCenter, new Vector2(0.5f, 0.5f), new Vector2(0, -32), new Vector2(120, 26), UIKit.BodyBold, UIKit.Gold);

            // bottom centre: prompt and progress
            _promptBg = UIKit.Panel(hud, "PromptBg", new Vector2(0.5f, 0), new Vector2(0, 150), new Vector2(600, 64));
            _prompt = UIKit.Label(_promptBg.transform, "", 27, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1300, 90));
            _progressBg = UIKit.Panel(hud, "Progress", new Vector2(0.5f, 0), new Vector2(0, 128), new Vector2(440, 12), new Color(0, 0, 0, 0.6f));
            _progressFill = UIKit.Panel(_progressBg.transform, "Fill", new Vector2(0, 0.5f), Vector2.zero, new Vector2(0, 12), UIKit.Gold, new Vector2(0, 0.5f));

            // sprint stamina (Shift): shows while running or recovering
            _staminaBg = UIKit.Panel(hud, "Stamina", new Vector2(0.5f, 0), new Vector2(0, 104), new Vector2(260, 8), new Color(0, 0, 0, 0.55f));
            _staminaGroup = _staminaBg.gameObject.AddComponent<CanvasGroup>();
            _staminaGroup.alpha = 0;
            _staminaFill = UIKit.Panel(_staminaBg.transform, "Fill", new Vector2(0, 0.5f), Vector2.zero, new Vector2(260, 8), UIKit.Water, new Vector2(0, 0.5f));

            // top centre: story banners
            var toast = UIKit.Rect(hud, "Toast", new Vector2(0.5f, 1), new Vector2(0, -150), new Vector2(1400, 140));
            _toastGroup = toast.gameObject.AddComponent<CanvasGroup>();
            _toastGroup.alpha = 0;
            UIKit.Icon(toast, "Glow", UIKit.Soft, new Vector2(1300, 220), new Color(0, 0, 0, 0.55f));
            _toast = UIKit.Label(toast, "", 50, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, 18), new Vector2(1400, 70), UIKit.TitleFont, UIKit.Gold);
            _toastSub = UIKit.Label(toast, "", 24, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, -36), new Vector2(1400, 36));

            // left: what the others did (fades)
            var feedRt = UIKit.Rect(hud, "Feed", new Vector2(0, 0), new Vector2(40, 400), new Vector2(720, 220), new Vector2(0, 0));
            _feedGroup = feedRt.gameObject.AddComponent<CanvasGroup>();
            _feed = UIKit.Label(feedRt, "", 20, TextAnchor.LowerLeft, Vector2.zero, Vector2.zero, new Vector2(720, 220));
            _feed.rectTransform.pivot = Vector2.zero;

            // the Director's narration (Watch Mode, LLM Brain): a lower-third line that fades
            var narr = UIKit.Rect(hud, "Narration", new Vector2(0.5f, 0), new Vector2(0, 115), new Vector2(1500, 50));
            _narrGroup = narr.gameObject.AddComponent<CanvasGroup>();
            _narrGroup.alpha = 0;
            _narration = UIKit.Label(narr, "", 30, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500, 50), UIKit.TitleFont, new Color(0.93f, 0.9f, 0.82f));
            OffScript.Brains.DirectorBrain.Narrate = t => { _narration.text = t; _narratedAt = Time.unscaledTime; };

            // Watch Mode caption
            _watchLine = UIKit.Label(hud, "", 24, TextAnchor.MiddleCenter, new Vector2(0.5f, 0), new Vector2(0, 60), new Vector2(1400, 34), null, UIKit.Muted);

            // controls card
            var help = UIKit.Panel(hud, "Help", new Vector2(0, 0.5f), new Vector2(40, 60), new Vector2(470, 430), UIKit.Ink, new Vector2(0, 0.5f));
            _helpGroup = help.gameObject.AddComponent<CanvasGroup>();
            string k(string x) => UIKit.Key(x);
            UIKit.Label(help.transform, "<b>Controls</b>  <size=18><color=#a9b2bf>(H shows this again)</color></size>\n" +
                $"{k("WASD")} move · hold {k("Shift")} to run fast\n{k("E")} act on what's here\n{k("X")} drop or hand over\n" +
                $"{k("Tab")} switch explorer\n{k("Enter")} talk on the radio · {k("O")} quick orders\n{k("M")} map and Mind View\n{k("Esc")} pause\n\n" +
                $"<color=#{UIKit.Hex(UIKit.Gold)}>Follow the gold marker</color> to your next objective.",
                22, TextAnchor.UpperLeft, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(420, 390));
            _helpGroup.alpha = 0;

            // twist menu
            _twistPanel = UIKit.Panel(hud, "Twists", new Vector2(0, 0.5f), new Vector2(40, 60), new Vector2(560, 330)).gameObject;
            _twists = UIKit.Label(_twistPanel.transform, "", 22, TextAnchor.UpperLeft, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(510, 300));
            _twistPanel.SetActive(false);
        }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            if (director == null || party == null || party.Active == null || _clock == null) return;
            bool live = director.Started && !GameSession.InMenu;
            UIKit.FadeTo(_hud, live && !GameMenus.MenuOpen && !MapUI.FullOpen && !EndingShown && !Cutscenes.Playing ? 1 : 0, Cutscenes.Playing ? 6f : 3f);
            if (!live) return;
            if (_helpUntil == 0) _helpUntil = director.Mode == GameMode.Game ? Time.unscaledTime + 16f : 0.01f;
            Stats();
            Clock();
            Objective();
            ObjectivesList();
            Waypoint();
            Prompt();
            StaminaBar();
            Toasts();
            Feed();
            Help();
            Twists();
            WatchCuts();
            Ending();
        }

        void Stats()
        {
            if (director.Ended) return;
            for (int i = 0; i < 3; i++)
            {
                var p = party.members[i].transform.position;
                if (_statsInit) { var d = p - _lastPos[i]; d.y = 0; if (d.magnitude < 20f) _distance[i] += d.magnitude; }
                _lastPos[i] = p;
            }
            _statsInit = true;
        }

        static string Clock(float s) => $"{(int)(s / 60):00}:{(int)(s % 60):00}";

        void Clock()
        {
            var storm = OffScript.Environment.StormController.Instance;
            bool game = director.Mode == GameMode.Game;
            _clock.text = game ? $"<size=26>STORM IN</size>  {Clock(director.Remaining)}" : $"<size=26>WATCH ×{GameSession.WatchSpeed:0}</size>  {Clock(director.Now)}";
            bool urgent = game && director.Remaining < 60;
            _clock.color = urgent ? Color.Lerp(UIKit.Danger, Color.white, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6)) :
                game && director.Remaining < 120 ? UIKit.Danger : UIKit.Text;
            _phase.text = storm != null ? storm.PhaseName : "";
            bool flooding = director.GateOpen && !director.Flooded;
            _floodBg.gameObject.SetActive(flooding);
            if (flooding)
            {
                float left = Mathf.Max(0, director.FloodsAt - director.Now);
                _floodFill.rectTransform.sizeDelta = new Vector2(330 * left / StoryTiming.FloodSeconds, 10);
                _phase.text = $"<color=#{UIKit.Hex(UIKit.Water)}>Chamber floods in {left:0} s</color>   " + _phase.text;
            }
        }

        void Objective()
        {
            if (Time.unscaledTime >= _nextAdvice)
            {
                _nextAdvice = Time.unscaledTime + 0.4f;
                string text;
                Vector3? where = null;
                if (director.Ended) text = "";
                else if (party.WatchMode)
                {
                    var pl = party.Planner(party.ActiveIndex);
                    text = $"<color=#{UIKit.Hex(party.Active.Current.Color)}>{party.Active.Current.Name}:</color> " +
                           (pl != null ? Guidance.Objective(pl.Strategy, party.ActiveIndex) : "");
                }
                else if (director.IsTrapped(party.ActiveIndex)) text = $"<color=#{UIKit.Hex(UIKit.Danger)}>Trapped in the flooded chamber — switch to another explorer ({UIKit.Key("Tab")})</color>";
                else
                {
                    var pl = party.Planner(party.ActiveIndex);
                    (text, where) = pl != null ? Guidance.ForPlayer(pl) : ("", null);
                }
                ObjectiveWhere = where;
                if (text != _lastObjective)
                {
                    if (!string.IsNullOrEmpty(_lastObjective) && !party.WatchMode) { _objectiveChangedAt = Time.unscaledTime; AudioBus.Ui("objective", 0.5f); }
                    _lastObjective = text;
                    ObjectiveText = text;
                }
            }
            string dist = "";
            if (ObjectiveWhere.HasValue)
            {
                float m = Vector3.Distance(party.Active.transform.position, ObjectiveWhere.Value);
                if (m > 6) dist = $"  <size=21><color=#{UIKit.Hex(UIKit.Muted)}>{m:0} m</color></size>";
            }
            _objective.text = string.IsNullOrEmpty(_lastObjective) ? "" : $"<color=#{UIKit.Hex(UIKit.Gold)}>◆</color> {_lastObjective}{dist}";
            float age = Time.unscaledTime - _objectiveChangedAt;
            var c = _objPulse.color; c.a = age < 1.5f ? 0.28f * (1 - age / 1.5f) : 0; _objPulse.color = c;
        }

        void ObjectivesList()
        {
            var sb = new StringBuilder();
            foreach (var o in director.Objectives)
            {
                string mark = o.Done == true ? $"<color=#{UIKit.Hex(UIKit.Good)}>✓</color>" : o.Done == false ? $"<color=#{UIKit.Hex(UIKit.Danger)}>✗</color>" : "○";
                string title = o.Done == true ? $"<color=#{UIKit.Hex(UIKit.Muted)}>{o.Title}</color>" : o.Title;
                sb.Append($"{title}{(o.Optional ? "" : " <size=16>(main)</size>")}  {mark}\n");
            }
            int beats = director.Beats.Count;
            var last = StoryBeats.All.LastOrDefault(b => director.Beats.ContainsKey(b.id));
            sb.Append($"<size=17><color=#{UIKit.Hex(UIKit.Muted)}>Story {beats}/{StoryBeats.All.Length} · {last.title}</color></size>");
            string text = sb.ToString();
            int hash = text.GetHashCode();
            if (hash != _listHash) { _listHash = hash; _listShownAt = Time.unscaledTime; }
            _list.text = text;
            bool show = Time.unscaledTime - _listShownAt < 9f || (!RadioChat.Open && (Keyboard.current?.hKey.isPressed ?? false));
            UIKit.FadeTo(_listGroup, show ? 1 : 0, 1.5f);
        }

        void Waypoint()
        {
            var cam = Camera.main;
            bool on = ObjectiveWhere.HasValue && cam != null && !party.WatchMode && !director.Ended && !party.Switching;
            float m = on ? Vector3.Distance(party.Active.transform.position, ObjectiveWhere.Value) : 0;
            on &= m > 7f;
            _waypoint.enabled = on;
            _waypointText.enabled = on;
            if (!on) return;
            var world = ObjectiveWhere.Value + Vector3.up * 2.2f;
            var sp = cam.WorldToScreenPoint(world);
            var canvas = _root.rect.size;
            var scale = canvas.x / Screen.width;
            var p = new Vector2(sp.x, sp.y) * scale;
            if (sp.z < 0) p = canvas - p;            // behind: mirror so it points the right way
            const float margin = 60;
            bool clamped = sp.z < 0 || p.x < margin || p.y < margin || p.x > canvas.x - margin || p.y > canvas.y - margin;
            if (clamped)
            {
                var centre = canvas * 0.5f;
                var dir = p - centre;
                if (sp.z < 0 && dir.y > 0) dir.y = -dir.y;
                float k = Mathf.Min((centre.x - margin) / Mathf.Max(0.01f, Mathf.Abs(dir.x)), (centre.y - margin) / Mathf.Max(0.01f, Mathf.Abs(dir.y)));
                p = centre + dir * k;
            }
            var rt = _waypoint.rectTransform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.anchoredPosition = p;
            rt.localScale = Vector3.one * (1f + 0.1f * Mathf.Sin(Time.unscaledTime * 4));
            _waypointText.text = $"{m:0} m";
        }

        void StaminaBar()
        {
            var b = party.Active;
            bool show = !party.WatchMode && (b.IsSprinting || b.Stamina01 < 0.995f);
            UIKit.FadeTo(_staminaGroup, show ? 1 : 0, show ? 6f : 1.5f);
            _staminaFill.rectTransform.sizeDelta = new Vector2(260 * b.Stamina01, 8);
            _staminaFill.color = b.Exhausted ? UIKit.Danger : b.Encumbered ? UIKit.Gold : UIKit.Water;
        }

        void Prompt()
        {
            var acts = party.Active.GetComponent<CharacterActions>();
            bool busy = acts != null && acts.Busy;
            _progressBg.gameObject.SetActive(busy);
            string text = "";
            Color col = UIKit.Text;
            if (busy)
            {
                text = $"{acts.CurrentLabel}…";
                _progressFill.rectTransform.sizeDelta = new Vector2(440 * acts.Progress01, 12);
            }
            else if (!director.Ended && !party.WatchMode && acts != null)
            {
                if (Time.unscaledTime - party.player.LastRefusalTime < 2.5f)
                {
                    text = party.player.LastRefusal;
                    col = UIKit.Danger;
                }
                else
                {
                    var sb = new StringBuilder();
                    var options = StoryInteraction.Here(acts);
                    if (options.Count > 0)
                    {
                        var o = options[0];
                        sb.Append(o.Blocked == null
                            ? $"{UIKit.Key("E")}  {o.Label} <size=20><color=#{UIKit.Hex(UIKit.Muted)}>{o.Seconds:0.#} s</color></size>"
                            : $"<color=#{UIKit.Hex(UIKit.Danger)}>{o.Label}: {o.Blocked}</color>");
                    }
                    else if (party.Active.Current.CanClimb && party.Active.CurrentFace == null && NearClimbFace(party.Active.transform.position))
                        sb.Append($"{UIKit.Key("E")}  Climb the rock face");
                    var drop = StoryInteraction.DropOrGive(acts);
                    bool onlyKit = drop.HasValue && drop.Value.Label.Contains("toolkit") && !drop.Value.Label.StartsWith("Give") && sb.Length == 0;
                    if (drop.HasValue && drop.Value.Blocked == null && !onlyKit) sb.Append($"{(sb.Length > 0 ? "      " : "")}{UIKit.Key("X")}  {drop.Value.Label}");
                    if (acts.Carrying.Count > 0 && sb.Length > 0)
                        sb.Append($"\n<size=19><color=#{UIKit.Hex(UIKit.Muted)}>Carrying: {string.Join(", ", acts.Carrying.Select(i => i.displayName))}</color></size>");
                    text = sb.ToString();
                }
            }
            _prompt.text = text;
            _prompt.color = col;
            bool show = text.Length > 0;
            _promptBg.enabled = show;
            if (show)
            {
                float w = Mathf.Clamp(_prompt.preferredWidth + 70, 240, 1300);
                float h = Mathf.Max(64, _prompt.preferredHeight + 26);
                _promptBg.rectTransform.sizeDelta = new Vector2(w, h);
            }
        }

        static bool NearClimbFace(Vector3 p)
        {
            foreach (var f in ClimbFace.All)
            {
                var top = f.TopExit(0);
                if (new Vector2(top.x - p.x, top.z - p.z).magnitude < 5f && Mathf.Abs(top.y - p.y) < 3f) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ banners and feed

        static readonly Dictionary<string, string> Banners = new Dictionary<string, string>
        {
            { "bridge_repaired", "The bridge is repaired" },
            { "route_discovered", "A hidden trail!" },
            { "traps_marked", "The snares are marked" },
            { "mechanism_repaired", "The gear turns" },
            { "symbols_decoded", "The symbols are read" },
            { "gate_opened", "The temple gate opens" },
            { "chamber_flooded", "The chamber floods" },
            { "crystal_installed", "The crystal is in place" },
            { "lighthouse_repaired", "The lamp is repaired" },
            { "lighthouse_activated", "The beacon is lit" },
            { "storm_warning", "The storm is coming" },
            { "flood_warning", "The water is rising" },
            { "trap_sprung", "Caught in a snare!" },
            { "story_twist", "A twist" },
        };

        void Toasts()
        {
            for (; _toastSeen < director.Events.Count; _toastSeen++)
            {
                var e = director.Events[_toastSeen];
                if (e.Kind == "item_picked_up" && e.Text.Contains("Crystal")) Banner("The Sun Crystal!", e.Text, UIKit.Gold);
                else if (Banners.TryGetValue(e.Kind, out var title))
                {
                    bool bad = e.Kind is "storm_warning" or "flood_warning" or "trap_sprung" or "chamber_flooded";
                    Banner(title, e.Text, bad ? UIKit.Danger : e.Kind == "story_twist" ? UIKit.Water : UIKit.Gold);
                }
            }
            float age = Time.unscaledTime - _toastAt;
            _toastGroup.alpha = age < 0.3f ? age / 0.3f : age < 3.8f ? 1 : Mathf.Max(0, 1 - (age - 3.8f) / 0.8f);
        }

        void Banner(string title, string sub, Color c)
        {
            _toast.text = title.ToUpperInvariant();
            _toast.color = c;
            _toastSub.text = sub;
            _toastAt = Time.unscaledTime;
        }

        void Feed()
        {
            var lines = director.Events.Where(e => e.Kind is not ("action_started" or "arrived" or "item_dropped" or "story_beat" or "run_started")).ToList();
            var sb = new StringBuilder();
            float newest = -99;
            foreach (var e in lines.Skip(Mathf.Max(0, lines.Count - 4)))
            {
                string c = e.Actor >= 0 ? UIKit.Hex(party.members[e.Actor].Current.Color) : "dddddd";
                sb.Append($"<size=16><color=#{UIKit.Hex(UIKit.Muted)}>{Clock(e.Time)}</color></size>  <color=#{c}>{e.Text}</color>\n");
                newest = e.Time;
            }
            _feed.text = sb.ToString();
            bool fresh = director.Now - newest < 8f && _helpGroup.alpha < 0.05f;
            UIKit.FadeTo(_feedGroup, fresh ? 0.95f : 0f, 0.6f);
        }

        void Help()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.hKey.wasPressedThisFrame && !TwistMenuOpen && !RadioChat.Open) _helpUntil = Time.unscaledTime < _helpUntil ? 0.01f : Time.unscaledTime + 12f;
            bool show = Time.unscaledTime < _helpUntil && !_twistOpen && !director.Ended && !party.WatchMode;
            UIKit.FadeTo(_helpGroup, show ? 1 : 0, 2f);
            _watchLine.text = party.WatchMode && !director.Ended
                ? $"Watching {party.Active.Current.Name} · {UIKit.Key("1")} {UIKit.Key("2")} {UIKit.Key("3")} follow someone · {UIKit.Key("F10")} speed · {UIKit.Key("M")} map"
                : "";
        }

        void Twists()
        {
            var kb = Keyboard.current;
            if (kb == null || director.Mode != GameMode.Game || GameSession.Paused || RadioChat.Open) return;
            if (kb.tKey.wasPressedThisFrame && !director.Ended) { _twistOpen = !_twistOpen; AudioBus.Ui(_twistOpen ? "open" : "back"); }
            if (_twistOpen && kb.escapeKey.wasPressedThisFrame) { GameMenus.ConsumeEscape(); _twistOpen = false; }
            _twistPanel.SetActive(_twistOpen);
            TwistMenuOpen = _twistOpen;
            if (!_twistOpen) return;
            string r = null;
            if (kb.digit1Key.wasPressedThisFrame) r = StoryTwists.BlockRoute(0) ?? "";
            else if (kb.digit2Key.wasPressedThisFrame) r = StoryTwists.BlockRoute(1) ?? "";
            else if (kb.digit3Key.wasPressedThisFrame) r = StoryTwists.BlockRoute(2) ?? "";
            else if (kb.digit4Key.wasPressedThisFrame) r = StoryTwists.WashGearAway() ?? "";
            else if (kb.digit5Key.wasPressedThisFrame) r = StoryTwists.StormCloser() ?? "";
            if (r != null) { _twistResult = r; _twistResultAt = Time.unscaledTime; if (r.Length == 0) _twistOpen = false; }
            var sb = new StringBuilder($"<b>WRITE A TWIST</b>  <size=18><color=#{UIKit.Hex(UIKit.Muted)}>{StoryTiming.MaxTwists - director.TwistsUsed} left · T closes</color></size>\n" +
                                       "<size=18>Make the story harder: the team has to adapt.</size>\n\n");
            for (int i = 0; i < StoryTwists.Blockable.Length; i++) sb.Append($"{UIKit.Key((i + 1).ToString())}  {StoryTwists.Blockable[i].label}\n");
            sb.Append($"{UIKit.Key("4")}  A wave carries the brass gear away\n{UIKit.Key("5")}  The storm comes a minute closer\n");
            if (Time.unscaledTime - _twistResultAt < 3f && !string.IsNullOrEmpty(_twistResult)) sb.Append($"\n<color=#{UIKit.Hex(UIKit.Danger)}>{_twistResult}</color>");
            _twists.text = sb.ToString();
        }

        /// <summary>Watch Mode: the camera cuts (sky switch) to whoever does something that matters.</summary>
        void WatchCuts()
        {
            float na = Time.unscaledTime - _narratedAt;
            _narrGroup.alpha = na < 0.6f ? na / 0.6f : na < 7f ? 1f : Mathf.Max(0, 1 - (na - 7f) / 1.2f);
            if (!party.WatchMode) return;
            if (OffScript.Brains.DirectorBrain.Active) { _logSeen = director.Events.Count; return; }   // the LLM Director has the camera
            for (; _logSeen < director.Events.Count; _logSeen++)
            {
                var e = director.Events[_logSeen];
                if (e.Actor < 0 || e.Actor == party.ActiveIndex) continue;
                bool big = e.Kind is "bridge_repaired" or "route_discovered" or "gate_opened" or "item_picked_up" or "trap_sprung"
                    or "crystal_installed" or "lighthouse_activated" or "mechanism_repaired" or "symbols_decoded";
                if (big && Time.unscaledTime - _lastCut > 12f && !party.Switching)
                {
                    _lastCut = Time.unscaledTime;
                    party.SwitchTo(e.Actor);
                }
            }
        }

        // ------------------------------------------------------------------ ending report

        void Ending()
        {
            if (!director.Ended) return;
            if (!_endBuilt)
            {
                _endBuilt = true;
                _twistOpen = false;
                _twistPanel.SetActive(false);
                TwistMenuOpen = false;
                BuildEnding();
                _endShowAt = Time.unscaledTime + 2.5f;    // let the moment (beacon, or the storm) play first
            }
            if (!Cutscenes.EndingDone && Time.unscaledTime < _endShowAt + 10f) return;   // the ending shots first
            if (!EndingShown)
            {
                EndingShown = true;
                party.player.InputEnabled = false;
                _endRoot.SetActive(true);
                var first = _endRoot.GetComponentInChildren<Button>();
                if (first != null && UnityEngine.EventSystems.EventSystem.current != null)
                    UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(first.gameObject);
            }
            UIKit.FadeTo(_endGroup, 1, 1.2f);
        }
        float _endShowAt;

        void BuildEnding()
        {
            UIKit.EnsureEventSystem();
            var root = UIKit.Stretch(_root, "Ending");
            _endRoot = root.gameObject;
            _endGroup = _endRoot.AddComponent<CanvasGroup>();
            _endGroup.alpha = 0;
            UIKit.Fill(root, "Dim", new Color(0.02f, 0.03f, 0.05f, 0.95f)).raycastTarget = true;
            bool lost = director.Ending == OffScript.Story.Ending.LastStorm;
            var titleColor = lost ? new Color(0.72f, 0.77f, 0.88f) : UIKit.Gold;

            UIKit.Label(root, director.EndingTitle, 84, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0, -110), new Vector2(1700, 110), UIKit.TitleFont, titleColor);
            UIKit.Label(root, director.EndingExplanation, 26, TextAnchor.UpperCenter, new Vector2(0.5f, 1), new Vector2(0, -200), new Vector2(1300, 80), null, UIKit.Muted)
                .rectTransform.pivot = new Vector2(0.5f, 1);

            // left: objectives and how the story went
            var left = UIKit.Panel(root, "Left", new Vector2(0.5f, 0.5f), new Vector2(-440, -40), new Vector2(820, 560));
            var sb = new StringBuilder("<b>Objectives</b>\n");
            foreach (var o in director.Objectives)
                sb.Append($"{(o.Done == true ? $"<color=#{UIKit.Hex(UIKit.Good)}>✓</color>" : $"<color=#{UIKit.Hex(UIKit.Danger)}>✗</color>")}  {o.Title}\n");
            sb.Append("\n<b>How the story went</b>\n");
            foreach (var b in StoryBeats.All)
            {
                if (!director.Beats.TryGetValue(b.id, out var t)) continue;
                sb.Append($"<color=#{UIKit.Hex(UIKit.Muted)}>{Clock(t)}</color>  {b.title}\n");
            }
            string who(int i) => i >= 0 ? StoryDirector.Name(i) : "nobody";
            sb.Append($"\n<size=20><color=#{UIKit.Hex(UIKit.Muted)}>Gate opened by {who(director.GateOpenedBy)} · crystal taken by {who(director.CrystalTakenBy)} · " +
                      $"{(int)(director.Now / 60)} min {(int)(director.Now % 60)} s · twists {director.TwistsUsed}</color></size>");
            UIKit.Label(left.transform, sb.ToString(), 22, TextAnchor.UpperLeft, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 510));

            // right: one card per explorer
            for (int i = 0; i < 3; i++)
            {
                var p = CharacterBody.Profiles[i];
                var card = UIKit.Panel(root, "Card" + i, new Vector2(0.5f, 0.5f), new Vector2(440, 170 - i * 192), new Vector2(820, 176));
                UIKit.Panel(card.transform, "Bar", new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(8, 150), p.Color, new Vector2(0, 0.5f));
                var names = director.Visited[i].Select(x => IslandLayout.GetPlace(x).Name.Replace("Abandoned ", "").Replace("Whispering ", "").Replace(" Entrance", ""));
                string route = director.TempleRoute[i] != null ? $" · reached the temple by the {StoryDirector.RouteName(director.TempleRoute[i])}" : "";
                int deeds = director.Events.Count(e => e.Actor == i && e.Kind is "bridge_repaired" or "route_discovered" or "traps_marked" or "mechanism_repaired"
                    or "symbols_decoded" or "gate_opened" or "crystal_installed" or "lighthouse_repaired" or "lighthouse_activated" or "route_cleared");
                int snares = director.Events.Count(e => e.Actor == i && e.Kind == "trap_sprung");
                string you = GameSession.Mode == GameMode.Game && i == GameSession.PlayerCharacter ? "  <size=20>(you)</size>" : "";
                string body =
                    $"<color=#{UIKit.Hex(p.Color)}><b>{p.Name}</b></color>{you}  <size=19><color=#{UIKit.Hex(UIKit.Muted)}>{p.Title}</color></size>\n" +
                    $"<size=19>{string.Join(" → ", names)}{route}</size>\n" +
                    $"<size=19><color=#{UIKit.Hex(UIKit.Muted)}>walked {_distance[i]:0} m · {deeds} key task{(deeds == 1 ? "" : "s")}" +
                    $"{(snares > 0 ? $" · caught in {snares} snare{(snares > 1 ? "s" : "")}" : "")}{(director.IsTrapped(i) ? " · trapped by the flood" : "")}</color></size>";
                UIKit.Label(card.transform, body, 24, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(30, -14), new Vector2(770, 160)).rectTransform.pivot = new Vector2(0, 1);
            }

            // buttons
            int me = GameSession.PlayerCharacter;
            var labels = new List<(string, System.Action)>();
            if (GameSession.Mode == GameMode.Game)
            {
                labels.Add(($"Play again as {StoryDirector.Name(me)}", () => GameSession.Restart(GameMode.Game, me)));
                labels.Add(($"Play as {StoryDirector.Name((me + 1) % 3)}", () => GameSession.Restart(GameMode.Game, (me + 1) % 3)));
            }
            else labels.Add(("Watch again", () => GameSession.Restart(GameMode.Watch, me)));
            labels.Add(("Watch the team play it", () => GameSession.Restart(GameMode.Watch, me)));
            labels.Add(("Main menu", GameSession.ToMenu));
            if (GameSession.Mode == GameMode.Watch) labels.RemoveAt(1);
            float wBtn = 380, gap = 24, total = labels.Count * wBtn + (labels.Count - 1) * gap;
            for (int i = 0; i < labels.Count; i++)
            {
                var (label, act) = labels[i];
                UIKit.Button(root, label, new Vector2(0.5f, 0), new Vector2(-total / 2 + wBtn / 2 + i * (wBtn + gap), 80), new Vector2(wBtn, 62), act, 24,
                    i == 0 ? new Color(0.45f, 0.33f, 0.12f, 0.95f) : (Color?)null);
            }
            _endRoot.SetActive(false);
        }
    }
}
