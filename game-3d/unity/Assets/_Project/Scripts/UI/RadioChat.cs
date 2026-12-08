using System.Collections;
using System.Collections.Generic;
using System.Text;
using OffScript.Brains;
using OffScript.Story;
using OffScript.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace OffScript.UI
{
    /// <summary>
    /// The radio (Phase 10): Enter opens a message bar — "To: Kabir ▸ ___". Type a question or an order in your own
    /// words; Tab changes who you're talking to (or just start with a name: "Meera, …"). The explorer answers in
    /// character through the LLM Brain and may act on it (one of its allowed plans, go somewhere, follow, wait, carry
    /// on). Without the Brain, simple orders still work ("follow me", "wait", "go to the temple", "carry on").
    /// Voice input: hold V and speak; on release the recording goes to the Brain's /listen (Sarvam speech-to-text,
    /// Groq Whisper as backup) and the words are sent on the radio exactly as if they had been typed.
    /// </summary>
    public class RadioChat : MonoBehaviour
    {
        public Party party;
        public StoryDirector director;

        public static bool Open { get; private set; }
        /// <summary>The microphone is recording (V held).</summary>
        public static bool Recording { get; private set; }

        static readonly string[] PlaceIds =
            { IslandLayout.Harbour, IslandLayout.Lighthouse, IslandLayout.Bridge, IslandLayout.Forest, IslandLayout.Temple, IslandLayout.Chamber };

        RectTransform _bar;
        InputField _input;
        Text _to, _hint;
        readonly Button[] _names = new Button[3];
        int _recipient = -1;
        bool _restoreInput;
        float _openedAt;

        // the on-screen Talk button: click, speak ("Hey Kabir, …"), click again to send
        Button _talkBtn;
        Image _talkBg;
        Text _talkLabel, _talkSub;
        bool _clickRec;
        /// <summary>Recording started from the Talk button (the mouse pointer stays visible so the second click can send).</summary>
        public static bool ClickRecording { get; private set; }
        /// <summary>Alt held during play: show the mouse pointer so the Talk button can be clicked.</summary>
        public static bool AltHeld => Keyboard.current != null && (Keyboard.current.leftAltKey.isPressed || Keyboard.current.rightAltKey.isPressed);

        // voice input
        const int MicRate = 16000, MaxSeconds = 12;
        AudioClip _mic;
        float _recStart, _hintUntil;
        bool _listening;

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

            _talkBtn = UIKit.Button(canvas, "TALK", new Vector2(1, 0), new Vector2(-120, 170), new Vector2(124, 124), OnTalkClicked, 26);
            _talkBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            _talkBg = _talkBtn.GetComponent<Image>();
            _talkBg.sprite = UIKit.Circle;
            _talkLabel = _talkBtn.transform.Find("Label").GetComponent<Text>();
            _talkLabel.font = UIKit.BodyBold;
            _talkSub = UIKit.Label(canvas, "", 17, TextAnchor.UpperCenter, new Vector2(1, 0), new Vector2(-120, 78), new Vector2(260, 54), null, UIKit.Muted);
        }

        void OnTalkClicked()
        {
            if (Recording && _clickRec) { StopRecording(); return; }
            if (Recording || _listening || !CanOpen()) return;
            _clickRec = true;
            StartRecording();
            if (!Recording) _clickRec = false;
        }

        /// <summary>"Hey Kabir…" / "Hey Meera…": the teammates you can talk to right now.</summary>
        string Example()
        {
            var names = new List<string>();
            for (int i = 0; i < 3; i++) if (IsTeammate(i)) names.Add($"\"Hey {party.members[i].Current.Name}…\"");
            return string.Join(" / ", names.Count > 2 ? names.GetRange(0, 2) : names);
        }

        /// <summary>The Talk button's look follows what the radio is doing.</summary>
        void UpdateTalkButton()
        {
            if (_talkBtn == null) return;
            bool show = (CanOpen() || Recording || _listening) && !Open;
            if (_talkBtn.gameObject.activeSelf != show) { _talkBtn.gameObject.SetActive(show); _talkSub.gameObject.SetActive(show); }
            ClickRecording = Recording && _clickRec;
            if (!show) return;
            bool rec = Recording && _clickRec;
            var cb = _talkBtn.colors;
            cb.normalColor = rec ? new Color(0.78f, 0.22f, 0.2f, 0.95f) : _listening ? new Color(0.3f, 0.34f, 0.42f, 0.95f) : new Color(0.45f, 0.33f, 0.12f, 0.95f);
            cb.highlightedColor = cb.normalColor * 1.15f;
            cb.selectedColor = cb.normalColor;
            _talkBtn.colors = cb;
            _talkLabel.text = rec ? "SEND" : _listening ? "…" : "TALK";
            bool locked = Cursor.lockState == CursorLockMode.Locked && !rec;
            _talkSub.text = rec ? "Listening… click to send"
                          : _listening ? "Understanding…"
                          : locked ? $"Hold Alt for the mouse, click,\nthen say {Example()}"
                          : $"Click, then say\n{Example()}";
        }

        void OnDestroy()
        {
            Open = false;
            if (Recording) { Microphone.End(null); Recording = false; }
        }

        bool CanOpen() => director != null && director.Started && !director.Ended && !GameSession.InMenu && !GameMenus.MenuOpen &&
                          !MapUI.FullOpen && !StoryHUD.TwistMenuOpen && !StoryHUD.EndingShown && !Cutscenes.Playing && !party.Switching && !Dashboard.Open;

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || party == null || party.Active == null) return;
            UpdateTalkButton();
            if (!Open)
            {
                if (Recording)
                {
                    if (_clickRec && kb.escapeKey.wasPressedThisFrame) { GameMenus.ConsumeEscape(); CancelRecording(); return; }
                    bool done = _clickRec ? (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) : !kb.vKey.isPressed;
                    if (done || Time.unscaledTime - _recStart > MaxSeconds || !CanOpen()) StopRecording();
                    else Hint($"<color=#{UIKit.Hex(UIKit.Danger)}>●</color> Listening… {Mathf.CeilToInt(MaxSeconds - (Time.unscaledTime - _recStart))} s · " +
                              "start with a name (\"Hey Kabir…\") or \"everyone\" · " +
                              (_clickRec ? "click SEND or press Enter · Esc cancels" : "release V to send"), 0.2f, UIKit.Gold);
                    return;
                }
                if (kb.vKey.wasPressedThisFrame && CanOpen() && !_listening) { StartRecording(); return; }
                if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && CanOpen()) Show();
                if (!_listening && _hint.text.Length > 0 && Time.unscaledTime > _hintUntil) _hint.text = "";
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
            _hint.color = UIKit.Muted;
            _hint.text = "Click a name or press Tab to choose who · Enter sends · Esc cancels · next time, hold V to speak" +
                         (OffScript.Core.GameSettings.FreeRules ? "   · Free rules: they'll try what you ask, even if they normally can't" : "") +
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

        // Names as people say them, and as speech-to-text often writes them.
        static readonly string[][] NameForms =
        {
            new[] { "aria", "ariya", "arya", "aaria", "ariah", "area" },
            new[] { "kabir", "kabeer", "kabira", "kaveer", "kabhir", "kebir" },
            new[] { "meera", "mira", "meeraa", "mirah", "meerah", "mera" },
        };
        static readonly string[] EveryoneForms = { "everyone", "everybody", "team", "guys", "sab", "sabhi", "saare", "sare" };

        /// <summary>
        /// Who the message is for: a teammate named in it ("Hey Kabir, …", "Meera, follow me", "ok aria go"), the first
        /// name said wins; "everyone" / "team" goes to every teammate; otherwise whoever is selected in the radio bar.
        /// </summary>
        List<int> Addressed(string message)
        {
            var words = new List<string>();
            foreach (var w in System.Text.RegularExpressions.Regex.Split(message.ToLowerInvariant(), "[^a-z]+"))
                if (w.Length > 0) words.Add(w);
            // look for a name near the start first ("hey kabir ..."), then anywhere ("... right now, meera")
            for (int pass = 0; pass < 2; pass++)
                for (int k = 0; k < words.Count && (pass == 1 || k < 4); k++)
                {
                    // "mera" is also Hindi for "my": only count it as Meera's name at the very start
                    for (int i = 0; i < 3; i++)
                        if (System.Array.IndexOf(NameForms[i], words[k]) >= 0 && IsTeammate(i) && !(words[k] == "mera" && k > 1) &&
                            !(words[k] == "area" && k > 1))
                            return new List<int> { i };
                    if (pass == 0 && System.Array.IndexOf(EveryoneForms, words[k]) >= 0)
                    {
                        var all = new List<int>();
                        for (int i = 0; i < 3; i++) if (IsTeammate(i)) all.Add(i);
                        return all;
                    }
                }
            return new List<int> { _recipient >= 0 && IsTeammate(_recipient) ? _recipient : NextRecipient(party.ActiveIndex) };
        }

        void Send(string message)
        {
            var targets = Addressed(message);
            _recipient = targets[0];
            string you = party.WatchMode ? "You" : $"You ({party.Active.Current.Name})";
            party.SayRaw(you, UIKit.Gold, message);
            foreach (int who in targets) Ask(who, message);
        }

        void Ask(int who, string message)
        {
            var body = party.members[who];
            var llm = body.GetComponent<LlmBrain>();
            bool canFollow = !party.WatchMode;
            var places = party.WatchMode ? new List<string>() : new List<string>(PlaceIds);
            var free = OffScript.Core.GameSettings.FreeRules ? FreeActions(who) : null;
            if (BrainClient.Online && llm != null)
                StartCoroutine(llm.Talk(message, party.WatchMode ? "" : party.Active.Current.Name, canFollow, places, r =>
                {
                    if (!r.Ok) { Local(who, message); return; }
                    Apply(who, r.Text, r.Action, r.Value, r.Speak);
                }, free?.ConvertAll(f => (f.id, f.summary))));
            else Local(who, message);
        }

        void Apply(int who, string reply, string action, string value, string speak = null)
        {
            var body = party.members[who];
            if (!string.IsNullOrEmpty(reply))
            {
                party.Say(body, reply, voiced: !string.IsNullOrEmpty(speak));
                OffScript.Audio.VoicePlayer.Reply(body.Current.Name, reply, speak);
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
                case "do":
                    // Free rules: the player's order may bend the rules for this one action
                    var f = FreeActions(who).Find(x => x.id == value);
                    if (f.id == null) break;
                    party.OrderCarryOn(who, speak: false);
                    director.GrantFree(who, f.action);
                    party.Planner(who)?.FreeOrder(f.action, f.station, f.item);
                    break;
            }
        }

        struct FreeAction { public string id, summary; public StoryAction action; public StoryStation station; public StoryItem item; }

        /// <summary>
        /// Under Free rules, what this explorer may be ordered to do even if the rules normally say no: any station action
        /// that isn't done yet (whoever's skill it is, without the tools or earlier steps), and picking up any loose item,
        /// however heavy. Being at the right place still matters, and the Sun Crystal must still be carried to the lamp.
        /// </summary>
        List<FreeAction> FreeActions(int who)
        {
            var d = director;
            var list = new List<FreeAction>();
            void Add(string id, string summary, StoryAction a, StoryStation st, StoryItem it = null)
            {
                bool own = Abilities.Duration(who, a) != null;
                list.Add(new FreeAction { id = id, summary = summary + (own ? "" : " (not your skill: Free rules allow it)"), action = a, station = st, item = it });
            }
            if (!d.BridgeOpen) Add("repair_bridge", "Repair the Main Bridge, even without timber or tools", StoryAction.RepairBridge, d.bridgeStation);
            if (!d.TrailDiscovered) Add("discover_route", "Search the forest edge for the hidden trail", StoryAction.DiscoverRoute, d.forestStation);
            if (d.TrapsActive) Add("detect_traps", "Find and mark the snares on the hidden trail", StoryAction.DetectTraps, d.forestStation);
            if (!d.MechanismRepaired) Add("repair_mechanism", "Fix the temple mechanism, even without the brass gear", StoryAction.RepairMechanism, d.templeStation);
            if (!d.SymbolsDecoded) Add("decode_symbols", "Decode the symbols on the temple gate", StoryAction.DecodeSymbols, d.templeStation);
            if (!d.GateOpen) Add("pull_lever", "Pull the temple lever, even before the gear and symbols are done", StoryAction.PullLever, d.templeStation);
            if (!d.LighthouseOperational) Add("repair_lighthouse", "Repair the lighthouse lamp, even without the toolkit", StoryAction.RepairLighthouse, d.lighthouseStation);
            if (d.CrystalInstalled && !d.BeaconLit) Add("light_beacon", "Light the beacon, even if the lamp isn't repaired", StoryAction.ActivateLighthouse, d.lighthouseStation);
            Add("signal", "Sound the horn to share what you know about the trail", StoryAction.Signal, null);
            foreach (var id in new[] { StoryIds.Timber, StoryIds.Toolkit, StoryIds.Gear, StoryIds.Crystal })
            {
                var it = d.Item(id);
                if (it != null && it.portable && it.Holder == null && !it.Consumed)
                    Add("pickup:" + id, $"Pick up the {it.displayName}{(it.heavy ? ", however heavy" : "")}", StoryAction.PickUp, null, it);
            }
            return list;
        }

        // ------------------------------------------------------------------ voice input (hold V)

        void Hint(string text, float seconds, Color? color = null)
        {
            _hint.supportRichText = true;
            _hint.color = color ?? UIKit.Muted;
            _hint.text = text;
            _hintUntil = Time.unscaledTime + seconds;
        }

        void StartRecording()
        {
            if (!BrainClient.Online || !BrainClient.ListenOn)
            {
                Hint("Voice input needs the Brain service with a Sarvam or Groq key. Press Enter to type instead.", 4f);
                return;
            }
            if (Microphone.devices.Length == 0) { Hint("No microphone found. Press Enter to type instead.", 4f); return; }
            if (_recipient < 0 || !IsTeammate(_recipient)) _recipient = NextRecipient(party.ActiveIndex);   // used only if no name is said
            _mic = Microphone.Start(null, false, MaxSeconds + 1, MicRate);
            if (_mic == null) { Hint("The microphone couldn't start. Press Enter to type instead.", 4f); return; }
            _recStart = Time.unscaledTime;
            Recording = true;
            OffScript.Audio.AudioBus.Ui("open", 0.4f);
        }

        void CancelRecording()
        {
            Microphone.End(null);
            Recording = false;
            _clickRec = false;
            if (_mic != null) Destroy(_mic);
            Hint("Cancelled.", 1.5f);
        }

        void StopRecording()
        {
            int samples = Microphone.GetPosition(null);
            Microphone.End(null);
            Recording = false;
            _clickRec = false;
            if (_mic == null) return;
            if (samples < MicRate * 0.4f)
            {
                Hint("Too short: hold V while you speak, then let go.", 3f);
                Destroy(_mic);
                return;
            }
            var data = new float[samples * _mic.channels];
            _mic.GetData(data, 0);
            byte[] wav = Wav(data, _mic.channels, _mic.frequency);
            Destroy(_mic);
            StartCoroutine(Listen(wav));
        }

        IEnumerator Listen(byte[] wav)
        {
            _listening = true;
            Hint("Understanding…", 15f);
            string url = $"{BrainClient.Url}/listen?lang={OffScript.Core.GameSettings.LanguageCode}";
            using (var req = new UnityWebRequest(url, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(wav);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "audio/wav");
                req.timeout = 15;
                yield return req.SendWebRequest();
                _listening = false;
                if (req.result != UnityWebRequest.Result.Success) { Hint("Couldn't reach the Brain. Press Enter to type instead.", 4f); yield break; }
                var a = JsonUtility.FromJson<Heard>(req.downloadHandler.text);
                string text = a?.text?.Trim() ?? "";
                Debug.Log($"[Radio] heard \"{text}\" ({a?.source})");
                if (text.Length == 0) { Hint("Didn't catch that. Hold V and try again, or press Enter to type.", 4f); yield break; }
                _hint.text = "";
                if (CanOpen()) Send(text);
            }
        }

        [System.Serializable] class Heard { public string text; public string source; }

        /// <summary>16-bit mono WAV, which the speech-to-text services expect.</summary>
        static byte[] Wav(float[] samples, int channels, int rate)
        {
            int n = samples.Length / Mathf.Max(1, channels);
            var ms = new System.IO.MemoryStream(44 + n * 2);
            var w = new System.IO.BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
            for (int i = 0; i < n; i++)
            {
                float v = 0;
                for (int c = 0; c < channels; c++) v += samples[i * channels + c];
                w.Write((short)Mathf.Clamp(v / channels * 32767f, -32768f, 32767f));
            }
            return ms.ToArray();
        }

        /// <summary>Who a message would go to (tests): names of the teammates, comma-separated.</summary>
        public string AddressedNames(string message) => string.Join(",", Addressed(message).ConvertAll(i => party.members[i].Current.Name));

        /// <summary>Send a recording as if it came from the microphone (tests).</summary>
        public void ListenForTest(byte[] wav) => StartCoroutine(Listen(wav));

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
