using System.Collections.Generic;
using OffScript.Brains;
using OffScript.Story;
using OffScript.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OffScript.UI
{
    /// <summary>
    /// The radio (Phase 10): Enter opens a message bar — "To: Kabir ▸ ___". Type a question or an order in your own
    /// words; Tab changes who you're talking to (or just start with a name: "Meera, …"). The explorer answers in
    /// character through the LLM Brain and may act on it (one of its allowed plans, go somewhere, follow, wait, carry
    /// on). Without the Brain, simple orders still work ("follow me", "wait", "go to the temple", "carry on").
    /// </summary>
    public class RadioChat : MonoBehaviour
    {
        public Party party;
        public StoryDirector director;

        public static bool Open { get; private set; }

        static readonly string[] PlaceIds =
            { IslandLayout.Harbour, IslandLayout.Lighthouse, IslandLayout.Bridge, IslandLayout.Forest, IslandLayout.Temple, IslandLayout.Chamber };

        RectTransform _bar;
        InputField _input;
        Text _to, _hint;
        readonly Button[] _names = new Button[3];
        int _recipient = -1;
        bool _restoreInput;
        float _openedAt;

        void Start()
        {
            var canvas = UIKit.Canvas(transform, "RadioCanvas", 95);
            var panel = UIKit.Panel(canvas, "RadioBar", new Vector2(0.5f, 0), new Vector2(0, 250), new Vector2(1100, 64), UIKit.InkSolid);
            _bar = panel.rectTransform;
            _to = UIKit.Label(_bar, "To:", 24, TextAnchor.MiddleLeft, new Vector2(0, 0.5f), new Vector2(18, 0), new Vector2(50, 50), UIKit.BodyBold);
            _to.rectTransform.pivot = new Vector2(0, 0.5f);
            // who you're talking to: click a name (the mouse pointer shows while the radio is open), or Tab
            for (int i = 0; i < 3; i++)
            {
                int who = i;
                var p = OffScript.Characters.CharacterBody.Profiles[i];
                var b = UIKit.Button(_bar, p.Name, new Vector2(0, 0.5f), new Vector2(66 + i * 118, 0), new Vector2(110, 44), () =>
                {
                    _recipient = who;
                    RefreshTo();
                    _input.ActivateInputField();
                }, 22);
                b.GetComponent<RectTransform>().pivot = new Vector2(0, 0.5f);
                b.navigation = new Navigation { mode = Navigation.Mode.None };
                _names[i] = b;
            }

            var fieldBg = UIKit.Panel(_bar, "Field", new Vector2(0, 0.5f), new Vector2(430, 0), new Vector2(655, 46), new Color(1, 1, 1, 0.06f), new Vector2(0, 0.5f));
            var text = UIKit.Label(fieldBg.transform, "", 23, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(625, 40), null, UIKit.Text, false);
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var placeholder = UIKit.Label(fieldBg.transform, "Ask or tell them something…", 21,
                TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(625, 40), null, UIKit.Muted, false);
            _input = fieldBg.gameObject.AddComponent<InputField>();
            _input.textComponent = text;
            _input.placeholder = placeholder;
            _input.characterLimit = 200;
            _input.lineType = InputField.LineType.SingleLine;
            _input.customCaretColor = true;
            _input.caretColor = UIKit.Gold;
            _input.selectionColor = new Color(UIKit.Gold.r, UIKit.Gold.g, UIKit.Gold.b, 0.35f);
            _hint = UIKit.Label(canvas, "", 18, TextAnchor.MiddleCenter, new Vector2(0.5f, 0), new Vector2(0, 205), new Vector2(1100, 26), null, UIKit.Muted);
            _bar.gameObject.SetActive(false);
            _hint.text = "";
        }

        void OnDestroy() => Open = false;

        bool CanOpen() => director != null && director.Started && !director.Ended && !GameSession.InMenu && !GameMenus.MenuOpen &&
                          !MapUI.FullOpen && !StoryHUD.TwistMenuOpen && !StoryHUD.EndingShown && !Cutscenes.Playing && !party.Switching;

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || party == null || party.Active == null) return;
            if (!Open)
            {
                if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && CanOpen()) Show();
                return;
            }
            if (!CanOpen() && !party.Switching) { Hide(); return; }
            if (kb.escapeKey.wasPressedThisFrame) { GameMenus.ConsumeEscape(); Hide(); return; }
            if (kb.tabKey.wasPressedThisFrame) { _recipient = NextRecipient(_recipient); RefreshTo(); _input.ActivateInputField(); }
            if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && Time.unscaledTime - _openedAt > 0.1f)
            {
                string msg = _input.text.Trim();
                if (msg.Length > 0) Send(msg);
                Hide();
            }
        }

        // ------------------------------------------------------------------ open / close

        void Show()
        {
            Open = true;
            _openedAt = Time.unscaledTime;
            if (_recipient < 0 || !IsTeammate(_recipient)) _recipient = NextRecipient(party.ActiveIndex);
            RefreshTo();
            _bar.gameObject.SetActive(true);
            _input.text = "";
            _restoreInput = party.player.InputEnabled;
            party.player.InputEnabled = false;
            party.Active.Command = default;
            UIKit.EnsureEventSystem();
            EventSystem.current?.SetSelectedGameObject(_input.gameObject);
            _input.ActivateInputField();
            OffScript.Audio.AudioBus.Ui("open", 0.4f);
            _hint.text = "Click a name or press Tab to choose who · Enter sends · Esc cancels" +
                         (BrainClient.Online ? "" : "   (Brain not running: simple orders only — follow me · wait · go to the temple · carry on)");
        }

        void Hide()
        {
            Open = false;
            _bar.gameObject.SetActive(false);
            _input.DeactivateInputField();
            EventSystem.current?.SetSelectedGameObject(null);
            if (_restoreInput) party.player.InputEnabled = true;
            _hint.text = "";
        }

        bool IsTeammate(int i) => party.WatchMode || i != party.ActiveIndex;

        int NextRecipient(int from)
        {
            for (int k = 1; k <= 3; k++)
            {
                int i = ((from < 0 ? 0 : from) + k) % 3;
                if (IsTeammate(i)) return i;
            }
            return 0;
        }

        void RefreshTo()
        {
            int slot = 0;
            for (int i = 0; i < 3; i++)
            {
                var b = _names[i];
                b.gameObject.SetActive(IsTeammate(i));
                if (IsTeammate(i)) b.GetComponent<RectTransform>().anchoredPosition = new Vector2(66 + slot++ * 118, 0);   // no gap for your own explorer
                var p = party.members[i].Current;
                bool on = i == _recipient;
                var cb = b.colors;
                cb.normalColor = on ? new Color(p.Color.r * 0.7f, p.Color.g * 0.7f, p.Color.b * 0.7f, 1f) : new Color(0.13f, 0.17f, 0.23f, 0.92f);
                cb.highlightedColor = on ? cb.normalColor : new Color(0.2f, 0.25f, 0.32f, 1f);
                cb.selectedColor = cb.normalColor;
                b.colors = cb;
                var label = b.transform.Find("Label").GetComponent<Text>();
                label.color = on ? Color.white : p.Color;
                label.fontStyle = on ? FontStyle.Bold : FontStyle.Normal;
            }
        }

        // ------------------------------------------------------------------ send and act

        /// <summary>Open the radio bar (tests), and the recipient the bar currently shows.</summary>
        public void OpenForTest() => Show();
        public string RecipientName => _recipient >= 0 ? party.members[_recipient].Current.Name : "";
        public void ClickName(int i) => _names[i].onClick.Invoke();

        /// <summary>Send a message as if typed in the radio bar (tests).</summary>
        public void SendTo(int who, string message) { _recipient = who; Send(message); }

        void Send(string message)
        {
            int who = _recipient;
            // "Meera, …" talks to Meera whoever is selected
            for (int i = 0; i < 3; i++)
            {
                string n = party.members[i].Current.Name;
                if (IsTeammate(i) && message.StartsWith(n, System.StringComparison.OrdinalIgnoreCase)) { who = i; break; }
            }
            _recipient = who;
            string you = party.WatchMode ? "You" : $"You ({party.Active.Current.Name})";
            party.SayRaw(you, UIKit.Gold, message);
            var body = party.members[who];
            var llm = body.GetComponent<LlmBrain>();
            bool canFollow = !party.WatchMode;
            var places = party.WatchMode ? new List<string>() : new List<string>(PlaceIds);
            if (BrainClient.Online && llm != null)
                StartCoroutine(llm.Talk(message, party.WatchMode ? "" : party.Active.Current.Name, canFollow, places, r =>
                {
                    if (!r.Ok) { Local(who, message); return; }
                    Apply(who, r.Text, r.Action, r.Value);
                }));
            else Local(who, message);
        }

        void Apply(int who, string reply, string action, string value)
        {
            var body = party.members[who];
            if (!string.IsNullOrEmpty(reply))
            {
                party.Say(body, reply);
                OffScript.Audio.VoicePlayer.Reply(body.Current.Name, reply);
            }
            switch (action)
            {
                case "option":
                    party.OrderCarryOn(who, speak: false);
                    party.Planner(who)?.Prefer(value);
                    break;
                case "goto": if (!string.IsNullOrEmpty(value)) party.OrderGoTo(who, value); break;
                case "follow": party.OrderFollow(who, speak: false); break;
                case "wait": party.OrderWait(who, speak: false); break;
                case "carry_on": party.OrderCarryOn(who, speak: false); break;
            }
        }

        /// <summary>No Brain: understand the simple orders and acknowledge.</summary>
        void Local(int who, string message)
        {
            string m = message.ToLowerInvariant();
            string name = party.members[who].Current.Name;
            if (m.Contains("carry on") || m.Contains("your plan") || m.Contains("continue")) { Apply(who, "Back to my own plan.", "carry_on", null); return; }
            if (!party.WatchMode && (m.Contains("follow") || m.Contains("with me") || m.Contains("come here"))) { Apply(who, "Right behind you.", "follow", null); return; }
            if (!party.WatchMode && (m.Contains("wait") || m.Contains("stop") || m.Contains("stay"))) { Apply(who, "I'll wait here.", "wait", null); return; }
            if (!party.WatchMode)
                foreach (var id in PlaceIds)
                {
                    var place = IslandLayout.GetPlace(id);
                    string key = place.Name.Split(' ')[place.Name.Split(' ').Length - 1].ToLowerInvariant();   // "temple", "bridge", …
                    if (id == IslandLayout.Temple) key = "temple";
                    if (m.Contains(key) || m.Contains(id)) { Apply(who, $"Heading to the {place.Name}.", "goto", id); return; }
                }
            Apply(who, $"{name} here. I can only follow simple orders right now: follow me, wait, go to a place, carry on.", "none", null);
        }
    }
}
