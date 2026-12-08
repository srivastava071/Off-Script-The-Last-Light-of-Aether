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
    /// The live dashboard (B, or the DASHBOARD button): the game keeps running underneath while it shows, refreshed
    /// every second, how the story is going and how the three explorers are thinking: story progress over time, the AI
    /// Brain's questions over time, who has been in charge of each explorer (its rules, the AI, a lesson, the player),
    /// one card per explorer (where, doing what, who decided and why, the AI's own words), and the latest events.
    /// It only reads the game; nothing on it changes the story.
    /// </summary>
    public class Dashboard : MonoBehaviour
    {
        public Party party;
        public StoryDirector director;

        public static bool Open { get; private set; }

        // one sample per story second, from the start of the run (kept even while the dashboard is closed)
        struct Sample { public float t; public int beats; public int[] asks; public int[] changes; public string[] by; }
        readonly List<Sample> _samples = new List<Sample>();
        float _nextSample;

        RectTransform _canvas, _root, _content;
        Button _openBtn;
        CanvasGroup _group;
        float _nextRefresh;
        bool _restoreInput;

        static readonly string[] ByOrder = { "rules", "ai", "lesson", "player", "you" };
        static readonly string[] ByLabel = { "its rules", "AI Brain", "a lesson", "your order", "you" };
        static Color ByColor(string by) => by switch
        {
            "ai" => UIKit.Water,
            "lesson" => UIKit.Gold,
            "player" => new Color(0.95f, 0.6f, 0.9f),
            "you" => new Color(0.92f, 0.92f, 0.92f),
            _ => new Color(0.45f, 0.5f, 0.58f),
        };

        void Start()
        {
            _canvas = UIKit.Canvas(transform, "DashboardCanvas", 140);
            _openBtn = UIKit.Button(_canvas, "DASHBOARD", new Vector2(1, 0), new Vector2(-120, 296), new Vector2(190, 46), Toggle, 19);
            _openBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            _root = UIKit.Stretch(_canvas, "Dashboard");
            _group = _root.gameObject.AddComponent<CanvasGroup>();
            UIKit.Fill(_root, "Dim", new Color(0.02f, 0.03f, 0.05f, 1f)).raycastTarget = true;
            _content = UIKit.Stretch(_root, "Content");
            _root.gameObject.SetActive(false);
        }

        void OnDestroy() => Open = false;

        bool CanShow() => director != null && director.Started && !GameSession.InMenu && !GameMenus.MenuOpen && !MapUI.FullOpen &&
                          !StoryHUD.EndingShown && !Cutscenes.Playing && !RadioChat.Open && !StoryHUD.TwistMenuOpen;

        void Update()
        {
            if (party == null || director == null) return;
            Record();
            var kb = Keyboard.current;
            bool show = CanShow();
            if (_openBtn != null) _openBtn.gameObject.SetActive(show && !Open && !RadioChat.Recording);
            if (Open)
            {
                if (!show && !GameMenus.MenuOpen) { Close(); return; }
                if (kb != null && (kb.bKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame))
                {
                    if (kb.escapeKey.wasPressedThisFrame) GameMenus.ConsumeEscape();
                    Close();
                    return;
                }
                if (Time.unscaledTime >= _nextRefresh) { _nextRefresh = Time.unscaledTime + 1f; Build(); }
            }
            else if (kb != null && kb.bKey.wasPressedThisFrame && show && !RadioChat.Recording) Show();
        }

        void Toggle() { if (Open) Close(); else if (CanShow()) Show(); }

        void Show()
        {
            Open = true;
            _root.gameObject.SetActive(true);
            _restoreInput = party.player.InputEnabled;
            party.player.InputEnabled = false;
            party.Active.Command = default;
            _nextRefresh = 0;
            OffScript.Audio.AudioBus.Ui("open", 0.4f);
        }

        void Close()
        {
            Open = false;
            _root.gameObject.SetActive(false);
            if (_restoreInput && !GameMenus.MenuOpen) party.player.InputEnabled = true;
        }

        /// <summary>Open the dashboard now (tests).</summary>
        public void OpenForTest() { if (!Open) Show(); }

        // ------------------------------------------------------------------ data

        string ChosenBy(int i)
        {
            if (!party.WatchMode && i == party.ActiveIndex) return "you";
            var pl = party.Planner(i);
            if (pl == null) return "rules";
            if (pl.Suspended) return "player";
            return pl.ChosenBy;
        }

        void Record()
        {
            if (!director.Started || director.Ended || director.Now < _nextSample) return;
            _nextSample = director.Now + 1f;
            var s = new Sample { t = director.Now, beats = director.Beats.Count, asks = new int[3], changes = new int[3], by = new string[3] };
            for (int i = 0; i < 3; i++)
            {
                var llm = party.members[i].GetComponent<LlmBrain>();
                s.asks[i] = llm != null ? llm.Asks : 0;
                s.changes[i] = llm != null ? llm.Overrides : 0;
                s.by[i] = ChosenBy(i);
            }
            _samples.Add(s);
        }

        // ------------------------------------------------------------------ drawing

        void Build()
        {
            for (int k = _content.childCount - 1; k >= 0; k--) Destroy(_content.GetChild(k).gameObject);
            var d = director;
            string muted = UIKit.Hex(UIKit.Muted);
            string clock = d.Mode == GameMode.Game ? $"storm in {(int)(d.Remaining / 60)}:{(int)(d.Remaining % 60):00}" : "Watch mode";
            UIKit.Label(_content, "Live Dashboard", 44, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(480, -58), new Vector2(900, 60), UIKit.TitleFont, UIKit.Gold);
            UIKit.Label(_content, $"<color=#{muted}>story time</color> {(int)(d.Now / 60)}:{(int)(d.Now % 60):00}   ·   {clock}   ·   " +
                                  $"<color=#{muted}>{BrainClient.Describe()}</color>",
                20, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(980, -104), new Vector2(1900, 30));
            UIKit.Label(_content, $"{UIKit.Key("B")} or {UIKit.Key("Esc")} to close · the game keeps running", 19, TextAnchor.MiddleRight,
                new Vector2(1, 1), new Vector2(-330, -58), new Vector2(600, 40), null, UIKit.Muted);

            StoryGraph(Panel("Story progress", new Vector2(-590, 220), new Vector2(640, 300)));
            AskGraph(Panel("AI Brain questions over time", new Vector2(50, 220), new Vector2(600, 300)));
            ChargeBars(Panel("Who has been in charge", new Vector2(640, 220), new Vector2(540, 300)));
            for (int i = 0; i < 3; i++) CharacterCard(i, new Vector2(-610 + i * 610, -110));
            Events();
        }

        RectTransform Panel(string title, Vector2 pos, Vector2 size)
        {
            var p = UIKit.Panel(_content, title, new Vector2(0.5f, 0.5f), pos, size).rectTransform;
            UIKit.Label(p, $"<b>{title}</b>", 22, TextAnchor.MiddleLeft, new Vector2(0.5f, 1), new Vector2(0, -26), new Vector2(size.x - 40, 34));
            return p;
        }

        static Image Rect(Transform parent, Vector2 pos, Vector2 size, Color c, Vector2 pivot)
        {
            var img = UIKit.Panel(parent, "Bar", new Vector2(0.5f, 0.5f), pos, size, c, pivot);
            img.sprite = null;
            img.raycastTarget = false;
            return img;
        }

        static void Line(Transform parent, Vector2 a, Vector2 b, Color c, float width = 3f)
        {
            var go = new GameObject("Line", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0, 0.5f);
            var delta = b - a;
            rt.sizeDelta = new Vector2(delta.magnitude, width);
            rt.anchoredPosition = a;
            rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        }

        float Span() => Mathf.Max(director.Mode == GameMode.Game ? StoryTiming.Deadline : 300f, Mathf.Ceil(director.Now / 60f + 0.5f) * 60f);

        void Axis(RectTransform p, float x0, float w, float y0, float span)
        {
            Rect(p, new Vector2(x0, y0), new Vector2(w, 2), new Color(1, 1, 1, 0.35f), new Vector2(0, 0.5f));
            int step = span > 600 ? 2 : span > 300 ? 2 : 1;
            for (int m = 0; m <= span / 60f + 0.01f; m += step)
                UIKit.Label(p, m.ToString(), 15, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(x0 + w * m * 60f / span, y0 - 15), new Vector2(40, 20), null, UIKit.Muted);
            UIKit.Label(p, "min", 15, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(x0 + w + 26, y0 - 15), new Vector2(40, 20), null, UIKit.Muted);
        }

        void StoryGraph(RectTransform p)
        {
            const float x0 = -270, w = 520, y0 = -100, h = 125;
            float span = Span();
            float X(float t) => x0 + w * Mathf.Clamp01(t / span);
            int total = StoryBeats.All.Length;
            var beats = director.Beats.Values.OrderBy(t => t).ToList();
            for (int k = 0; k < beats.Count; k++)
            {
                float from = beats[k], to = k + 1 < beats.Count ? beats[k + 1] : director.Now;
                Rect(p, new Vector2(X(from), y0), new Vector2(Mathf.Max(2, X(to) - X(from)), h * (k + 1) / total),
                    new Color(UIKit.Gold.r, UIKit.Gold.g, UIKit.Gold.b, 0.5f), new Vector2(0, 0));
            }
            if (director.Mode == GameMode.Game)
                Rect(p, new Vector2(X(StoryTiming.Deadline), y0 + h / 2), new Vector2(2, h), new Color(UIKit.Danger.r, UIKit.Danger.g, UIKit.Danger.b, 0.8f), new Vector2(0.5f, 0.5f));
            Rect(p, new Vector2(X(director.Now), y0 + h / 2), new Vector2(2, h), UIKit.Gold, new Vector2(0.5f, 0.5f));
            Axis(p, x0, w, y0, span);
            int done = director.Objectives.Count(o => o.Done == true);
            string last = StoryBeats.All.Where(b => director.Beats.ContainsKey(b.id)).Select(b => b.title).LastOrDefault() ?? "Just begun";
            UIKit.Label(p, $"<b>{beats.Count}/{total}</b> story beats · objectives {done}/{director.Objectives.Count}\n<size=16><color=#{UIKit.Hex(UIKit.Muted)}>Latest: {last}</color></size>",
                18, TextAnchor.UpperLeft, new Vector2(0.5f, 0.5f), new Vector2(-10, 72), new Vector2(580, 48));
        }

        void AskGraph(RectTransform p)
        {
            const float x0 = -250, w = 480, y0 = -100, h = 130;
            float span = Span();
            float X(float t) => x0 + w * Mathf.Clamp01(t / span);
            int max = Mathf.Max(5, _samples.Count > 0 ? _samples.Max(s => s.asks.Max()) : 0);
            float Y(int v) => y0 + h * v / max;
            for (int g = 1; g <= 4; g++)
                Rect(p, new Vector2(x0, y0 + h * g / 4f), new Vector2(w, 1), new Color(1, 1, 1, 0.08f), new Vector2(0, 0.5f));
            UIKit.Label(p, max.ToString(), 15, TextAnchor.MiddleRight, new Vector2(0.5f, 0.5f), new Vector2(x0 - 30, y0 + h), new Vector2(40, 20), null, UIKit.Muted);
            for (int i = 0; i < 3; i++)
            {
                var c = CharacterBody.Profiles[i].Color;
                Vector2? prev = null;
                // thin out long runs so the line stays light to draw
                int stride = Mathf.Max(1, _samples.Count / 120);
                for (int k = 0; k < _samples.Count; k += stride)
                {
                    var pt = new Vector2(X(_samples[k].t), Y(_samples[k].asks[i]));
                    if (prev.HasValue) Line(p, prev.Value, pt, c, 3f);
                    prev = pt;
                }
            }
            Axis(p, x0, w, y0, span);
            var sb = new StringBuilder();
            for (int i = 0; i < 3; i++)
            {
                var llm = party.members[i].GetComponent<LlmBrain>();
                sb.Append($"<color=#{UIKit.Hex(CharacterBody.Profiles[i].Color)}>■ {CharacterBody.Profiles[i].Name} {(llm != null ? llm.Asks : 0)}</color>" +
                          $"<color=#{UIKit.Hex(UIKit.Muted)}> ({(llm != null ? llm.Overrides : 0)} changed)</color>   ");
            }
            UIKit.Label(p, sb.ToString(), 16, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(0, 72), new Vector2(560, 26));
            if (!BrainClient.Online)
                UIKit.Label(p, "Brain service not running: the explorers follow their rules only", 17, TextAnchor.MiddleCenter,
                    new Vector2(0.5f, 0.5f), new Vector2(0, -20), new Vector2(520, 30), null, UIKit.Muted);
        }

        void ChargeBars(RectTransform p)
        {
            const float x0 = -150, w = 380;
            for (int i = 0; i < 3; i++)
            {
                float y = 60 - i * 62;
                var prof = CharacterBody.Profiles[i];
                UIKit.Label(p, prof.Name, 19, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(-210, y), new Vector2(110, 30), UIKit.BodyBold, prof.Color);
                int n = Mathf.Max(1, _samples.Count);
                float x = x0;
                foreach (var by in ByOrder)
                {
                    int count = _samples.Count(s => s.by[i] == by);
                    if (count == 0) continue;
                    float bw = w * count / n;
                    Rect(p, new Vector2(x, y), new Vector2(bw, 24), ByColor(by), new Vector2(0, 0.5f));
                    x += bw;
                }
                if (_samples.Count == 0) Rect(p, new Vector2(x0, y), new Vector2(w, 24), ByColor("rules"), new Vector2(0, 0.5f));
            }
            var legend = new StringBuilder();
            for (int k = 0; k < ByOrder.Length; k++)
                if (_samples.Any(s => s.by.Contains(ByOrder[k])) || k < 2)
                    legend.Append($"<color=#{UIKit.Hex(ByColor(ByOrder[k]))}>■</color> {ByLabel[k]}   ");
            UIKit.Label(p, legend.ToString(), 16, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, -118), new Vector2(510, 26), null, UIKit.Muted);
        }

        void CharacterCard(int i, Vector2 pos)
        {
            var d = director;
            var m = party.members[i];
            var prof = m.Current;
            var acts = m.GetComponent<CharacterActions>();
            var pl = party.Planner(i);
            var llm = m.GetComponent<LlmBrain>();
            string by = ChosenBy(i);
            var card = UIKit.Panel(_content, "Card" + i, new Vector2(0.5f, 0.5f), pos, new Vector2(580, 320)).rectTransform;
            Rect(card, new Vector2(-290, 0), new Vector2(8, 320), prof.Color, new Vector2(0, 0.5f));
            string place = d.PlaceOf(i) is string pid ? IslandLayout.GetPlace(pid).Name : "on the move";
            string byText = by switch
            {
                "you" => "controlled by you", "player" => "following your order", "ai" => "decided by the AI Brain",
                "lesson" => "remembering a past game", _ => "following its own rules",
            };
            var muted = UIKit.Hex(UIKit.Muted);
            var sb = new StringBuilder();
            sb.Append($"<color=#{UIKit.Hex(prof.Color)}><b>{prof.Name}</b></color>  <size=17><color=#{muted}>{prof.Title} · {place}</color></size>\n");
            string strategy = by == "you" ? pl?.Advise().Strategy : pl?.Strategy;
            string now = acts != null && acts.Busy ? $"{acts.CurrentLabel} ({acts.Progress01 * 100:0}%)"
                : by == "player" ? party.Ai(i).Status
                : !string.IsNullOrEmpty(strategy) ? Guidance.Objective(strategy, i) : "—";
            sb.Append($"<size=16><color=#{muted}>{(by == "you" ? "NEXT STEP" : "DOING NOW")}</color></size>\n{now}\n");
            sb.Append($"<size=16><color=#{muted}>WHO DECIDED</color></size>  <color=#{UIKit.Hex(ByColor(by))}>{byText}</color>\n");
            string why = by == "ai" && llm != null && !string.IsNullOrEmpty(llm.LastThought) ? $"“{llm.LastThought}”"
                : by == "lesson" && pl?.ActiveLesson != null ? $"“{pl.ActiveLesson.text}”"
                : by == "rules" && !string.IsNullOrEmpty(strategy) ? Guidance.Why(strategy, i) : "";
            if (why.Length > 0) sb.Append($"<size=16><color=#{muted}>{(by == "ai" ? "AI THOUGHT" : "WHY")}</color></size>\n<i>{why}</i>\n");
            if (llm != null && llm.Thinking) sb.Append($"<color=#{UIKit.Hex(UIKit.Water)}>… asking the AI Brain</color>\n");
            if (acts != null && acts.Carrying.Count > 0) sb.Append($"<size=17>Carrying: {string.Join(", ", acts.Carrying.Select(x => x.displayName))}</size>\n");
            if (d.IsTrapped(i)) sb.Append($"<color=#{UIKit.Hex(UIKit.Danger)}>Trapped in the flooded chamber</color>\n");
            var label = UIKit.Label(card, sb.ToString(), 19, TextAnchor.UpperLeft, new Vector2(0.5f, 0.5f), new Vector2(10, 0), new Vector2(530, 296));
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
        }

        void Events()
        {
            var p = UIKit.Panel(_content, "Events", new Vector2(0.5f, 0.5f), new Vector2(0, -395), new Vector2(1830, 200)).rectTransform;
            UIKit.Label(p, "<b>Latest events</b>", 22, TextAnchor.MiddleLeft, new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(1790, 30));
            var list = director.Events.Where(e => e.Kind != "arrived" && e.Kind != "action_started" && e.Kind != "run_started")
                                      .Reverse().Take(6).ToList();
            var muted = UIKit.Hex(UIKit.Muted);
            for (int col = 0; col < 2; col++)
            {
                var sb = new StringBuilder();
                foreach (var e in list.Skip(col * 3).Take(3))
                {
                    string who = e.Actor >= 0 ? $"<color=#{UIKit.Hex(CharacterBody.Profiles[e.Actor].Color)}>●</color> " : "";
                    string text = e.Text.Length > 95 ? e.Text.Substring(0, 92) + "…" : e.Text;
                    sb.Append($"<color=#{muted}>{(int)(e.Time / 60)}:{(int)(e.Time % 60):00}</color>  {who}{text}\n");
                }
                var l = UIKit.Label(p, sb.Length > 0 ? sb.ToString() : (col == 0 ? $"<color=#{muted}>Nothing yet</color>" : ""), 17, TextAnchor.UpperLeft,
                    new Vector2(0.5f, 0.5f), new Vector2(-450 + col * 905, -18), new Vector2(880, 120));
                l.horizontalOverflow = HorizontalWrapMode.Wrap;
            }
        }
    }
}
