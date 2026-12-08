using System.Collections;
using System.Collections.Generic;
using System.Linq;
using OffScript.Audio;
using OffScript.Brains;
using OffScript.Characters;
using OffScript.Core;
using OffScript.Story;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OffScript.UI
{
    /// <summary>
    /// Main menu (over the island at golden hour, the camera circling it), character select, how to play, settings
    /// and the pause menu (Esc). Owns the mouse cursor: free whenever a menu, the map or the ending report is up,
    /// captured while playing.
    /// </summary>
    [DefaultExecutionOrder(500)]   // after the panels that use Esc to close themselves
    public class GameMenus : MonoBehaviour
    {
        public Party party;
        public StoryDirector director;
        public CinemachineCamera menuCam;
        public Vector3 orbitCentre = new Vector3(400, 20, 250);
        public float orbitRadius = 330f, orbitHeight = 120f, orbitSeconds = 240f;

        enum Page { None, Main, Characters, HowTo, Settings, Pause, Journal }
        Page _screen = Page.None, _back = Page.None;
        readonly Dictionary<Page, GameObject> _screens = new Dictionary<Page, GameObject>();
        RectTransform _root;
        CanvasGroup _group;
        Text _pauseInfo, _settingsText;
        readonly List<(Button b, System.Func<string> label)> _settingRows = new List<(Button, System.Func<string>)>();
        bool _lockAfterMenu;
        Cutscenes _cutscenes;

        static int _escFrame = -1;
        public static GameMenus Instance { get; private set; }
        /// <summary>A menu is open (the HUD hides, the cursor is free).</summary>
        public static bool MenuOpen => Instance != null && Instance._screen != Page.None;
        /// <summary>Something on screen wants the mouse pointer.</summary>
        public static bool PointerWanted => MenuOpen || MapUI.FullOpen || StoryHUD.EndingShown || RadioChat.Open ||
                                            RadioChat.ClickRecording || Dashboard.Open || (RadioChat.AltHeld && !GameSession.InMenu);
        /// <summary>A panel that closes on Esc calls this so the pause menu doesn't also open.</summary>
        public static void ConsumeEscape() => _escFrame = Time.frameCount;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        void Start()
        {
            UIKit.EnsureEventSystem();
            // the floating place names from the greybox are replaced by the minimap and map labels
            foreach (var l in FindObjectsByType<OffScript.World.BillboardLabel>(FindObjectsSortMode.None)) l.gameObject.SetActive(false);
            _root = UIKit.Canvas(transform, "MenuCanvas", 200);
            _group = _root.gameObject.AddComponent<CanvasGroup>();
            BuildMain();
            BuildCharacters();
            BuildHowTo();
            BuildSettings();
            BuildPause();
            BuildJournal();
            gameObject.AddComponent<OffScript.Audio.VoicePlayer>();
            var rec = gameObject.AddComponent<OffScript.Core.RunRecorder>();
            rec.party = party; rec.director = director;
            var radio = gameObject.AddComponent<RadioChat>();
            radio.party = party; radio.director = director;
            var dir = gameObject.AddComponent<OffScript.Brains.DirectorBrain>();
            dir.party = party; dir.director = director;
            var dash = gameObject.AddComponent<Dashboard>();
            dash.party = party; dash.director = director;
            var chat = gameObject.AddComponent<OffScript.Brains.Banter>();
            chat.party = party; chat.director = director;
            _cutscenes = gameObject.AddComponent<Cutscenes>();
            _cutscenes.party = party; _cutscenes.director = director; _cutscenes.cam = menuCam;
            if (GameSession.InMenu)
            {
                party.player.InputEnabled = false;
                SetMenuCam(true);
                Show(Page.Main);
            }
            else
            {
                SetMenuCam(false);
                Show(Page.None);
                if (GameSession.Mode == GameMode.Game) Cursor.lockState = CursorLockMode.Locked;
                if (GameSession.IntroPending) _cutscenes.Intro(() => { GameSession.IntroPending = false; director.Begin(); });
            }
        }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && _escFrame != Time.frameCount) Escape();
            if (GameSession.InMenu) Orbit();
            if (_screen == Page.Pause) RefreshPause();
            UIKit.FadeTo(_group, _screen == Page.None ? 0 : 1, 6f);
            // the menu backdrop and cutscenes are slow wide shots: full-detail trees further out
            float lod = OffScript.Core.QualityApplier.NormalLodBias * (GameSession.InMenu || Cutscenes.Playing ? 3f : 1f);
            if (!Mathf.Approximately(QualitySettings.lodBias, lod)) QualitySettings.lodBias = lod;
            _group.blocksRaycasts = _screen != Page.None;
            Cursors();
        }

        void Escape()
        {
            switch (_screen)
            {
                case Page.None:
                    if (director != null && director.Started && !director.Ended && !party.Switching) OpenPause();
                    break;
                case Page.Pause: Resume(); break;
                case Page.Main: break;
                default: AudioBus.Ui("back"); Show(_back); break;
            }
        }

        void Cursors()
        {
            if (PointerWanted)
            {
                if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; _lockAfterMenu = true; }
                Cursor.visible = true;
            }
            else if (_lockAfterMenu && Application.isFocused)
            {
                _lockAfterMenu = false;
                if (GameSession.Mode == GameMode.Game && director != null && !director.Ended) Cursor.lockState = CursorLockMode.Locked;
            }
        }

        void Orbit()
        {
            if (menuCam == null) return;
            // swings slowly to and fro over the sea west of the island, always looking in at the harbour and lighthouse
            float a = (205f + 55f * Mathf.Sin(Time.unscaledTime / orbitSeconds * Mathf.PI * 2f)) * Mathf.Deg2Rad;
            var pos = orbitCentre + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * orbitRadius + Vector3.up * orbitHeight;
            var look = orbitCentre + new Vector3(60f, 0, 0);
            menuCam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
        }

        void SetMenuCam(bool on)
        {
            if (menuCam == null) return;
            var p = menuCam.Priority; p.Enabled = true; p.Value = on ? 200 : 0; menuCam.Priority = p;
            if (on) Orbit();
        }

        // ------------------------------------------------------------------ navigation

        void Show(Page s)
        {
            if (_screen == Page.Main || _screen == Page.Pause) _back = _screen;   // sub-pages go back where they came from
            _screen = s;
            foreach (var kv in _screens) kv.Value.SetActive(kv.Key == s);
            if (s == Page.Settings) RefreshSettings();
            if (s == Page.Journal) StartCoroutine(LoadJournal());
            // keyboard / gamepad: the first button is selected so Enter and the arrows work
            var es = EventSystem.current;
            if (es != null)
            {
                Selectable first = null;
                if (_screens.TryGetValue(s, out var go)) first = go.GetComponentInChildren<Button>();
                es.SetSelectedGameObject(first != null ? first.gameObject : null);
            }
        }

        void StartRun(GameMode mode, int character)
        {
            AudioBus.Ui("confirm");
            GameSession.Mode = mode;
            GameSession.PlayerCharacter = character;
            if (GameSession.InMenu)
            {
                // First run: start in place — the camera flies down from the menu orbit to the character.
                GameSession.InMenu = false;
                Time.timeScale = GameSession.NormalTimeScale;
                party.BeginRun();
                Show(Page.None);
                if (GameSession.IntroAllowed)
                    _cutscenes.Intro(() => { GameSession.IntroPending = false; director.Begin(); });   // the shots end on the explorer
                else { SetMenuCam(false); director.Begin(); }
                _lockAfterMenu = mode == GameMode.Game;
            }
            else GameSession.Restart(mode, character);
        }

        /// <summary>Test hooks: open the pause menu, or one of its pages ("Settings", "HowTo").</summary>
        public void TestOpen(string page)
        {
            if (_screen == Page.None) OpenPause();
            if (page == "Settings") Show(Page.Settings);
            if (page == "HowTo") Show(Page.HowTo);
            if (page == "Pause") Show(Page.Pause);
        }

        void OpenPause()
        {
            AudioBus.Ui("open");
            GameSession.SetPaused(true);
            party.player.InputEnabled = false;
            Show(Page.Pause);
        }

        void Resume()
        {
            AudioBus.Ui("back");
            GameSession.SetPaused(false);
            party.player.InputEnabled = true;
            Show(Page.None);
        }


        // ------------------------------------------------------------------ screens

        RectTransform NewScreen(Page s, bool dimAll)
        {
            var rt = UIKit.Stretch(_root, s.ToString());
            if (dimAll) UIKit.Fill(rt, "Dim", new Color(0.02f, 0.03f, 0.05f, 0.93f));
            _screens[s] = rt.gameObject;
            rt.gameObject.SetActive(false);
            return rt;
        }

        void Title(Transform parent, string text, Vector2 pos, int size = 64)
        {
            UIKit.Label(parent, text, size, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), pos, new Vector2(1600, size * 1.6f), UIKit.TitleFont, UIKit.Gold);
        }

        void BuildMain()
        {
            var s = NewScreen(Page.Main, false);
            // a dark wash on the left so the text reads over the island
            var wash = UIKit.Rect(s, "Wash", new Vector2(0, 0.5f), Vector2.zero, new Vector2(1100, 1400), new Vector2(0, 0.5f));
            var img = wash.gameObject.AddComponent<RawImage>();
            img.texture = Gradient();
            img.raycastTarget = false;

            var col = UIKit.Rect(s, "Column", new Vector2(0, 0.5f), new Vector2(130, 0), new Vector2(760, 900), new Vector2(0, 0.5f));
            UIKit.Label(col, "OFF SCRIPT", 104, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, -40), new Vector2(900, 130), UIKit.TitleFont, UIKit.Gold).rectTransform.pivot = new Vector2(0, 1);
            UIKit.Label(col, "The Last Light of Aether", 40, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(4, -165), new Vector2(900, 60), UIKit.TitleFont).rectTransform.pivot = new Vector2(0, 1);
            UIKit.Label(col, "A storm is coming to Aether. The lighthouse is dark, and its Sun Crystal lies sealed in a temple " +
                             "across a broken island. Three friends have ten minutes to bring the light back.",
                24, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(4, -240), new Vector2(680, 120), null, UIKit.Muted).rectTransform.pivot = new Vector2(0, 1);

            string[] labels = { "Play", "Watch the team", "Team journal", "How to play", "Settings", "Quit" };
            System.Action[] actions =
            {
                () => Show(Page.Characters),
                () => StartRun(GameMode.Watch, GameSession.PlayerCharacter),
                () => Show(Page.Journal),
                () => Show(Page.HowTo),
                () => Show(Page.Settings),
                Quit,
            };
            for (int i = 0; i < labels.Length; i++)
            {
                var b = UIKit.Button(col, labels[i], new Vector2(0, 1), new Vector2(0, -380 - i * 72), new Vector2(380, 58), actions[i], 27);
                b.GetComponent<RectTransform>().pivot = new Vector2(0, 1);
                b.transform.Find("Label").GetComponent<Text>().alignment = TextAnchor.MiddleLeft;
            }
            UIKit.Label(s, "Watch the team: all three explorers play the story on their own — the camera follows the action.",
                18, TextAnchor.LowerLeft, new Vector2(0, 0), new Vector2(134, 40), new Vector2(1200, 30), null, UIKit.Muted).rectTransform.pivot = Vector2.zero;
        }

        static Texture2D Gradient()
        {
            var t = new Texture2D(256, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 256; x++)
            {
                float k = x / 255f;
                t.SetPixel(x, 0, new Color(0.02f, 0.03f, 0.05f, Mathf.Lerp(0.97f, 0f, Mathf.SmoothStep(0, 1, k))));
            }
            t.Apply();
            return t;
        }

        static readonly string[][] Abilities =
        {
            new[] { "Fastest on her feet", "Climbs the ravine walls", "Pulls the temple lever fastest", "Steps over snares unharmed" },
            new[] { "The only one who can repair", "Carries three things, even heavy timber", "Starts with his toolkit", "Slow, but steady" },
            new[] { "Finds the hidden forest trail", "Spots and marks snares", "Decodes old symbols fastest", "Signal horn to tell the team (G)" },
        };

        void BuildCharacters()
        {
            var s = NewScreen(Page.Characters, true);
            Title(s, "Who will you be?", new Vector2(0, -120));
            UIKit.Label(s, "The other two follow their own plans. Switch between all three at any time with Tab.",
                24, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0, -205), new Vector2(1400, 40), null, UIKit.Muted);
            for (int i = 0; i < 3; i++)
            {
                int who = i;
                var p = CharacterBody.Profiles[i];
                var card = UIKit.Button(s, "", new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 470, -30), new Vector2(430, 520),
                    () => StartRun(GameMode.Game, who), 1, new Color(0.08f, 0.11f, 0.16f, 0.95f));
                var bar = UIKit.Panel(card.transform, "Bar", new Vector2(0.5f, 1), new Vector2(0, -10), new Vector2(410, 10), p.Color, new Vector2(0.5f, 1));
                bar.raycastTarget = false;
                UIKit.Label(card.transform, p.Name, 60, TextAnchor.UpperCenter, new Vector2(0.5f, 1), new Vector2(0, -40), new Vector2(400, 80), UIKit.TitleFont, p.Color)
                    .rectTransform.pivot = new Vector2(0.5f, 1);
                UIKit.Label(card.transform, p.Title, 26, TextAnchor.UpperCenter, new Vector2(0.5f, 1), new Vector2(0, -120), new Vector2(400, 40), null, UIKit.Muted)
                    .rectTransform.pivot = new Vector2(0.5f, 1);
                var sb = new System.Text.StringBuilder();
                foreach (var a in Abilities[i]) sb.Append($"<color=#{UIKit.Hex(p.Color)}>•</color>  {a}\n");
                UIKit.Label(card.transform, sb.ToString(), 24, TextAnchor.UpperLeft, new Vector2(0.5f, 1), new Vector2(0, -190), new Vector2(360, 240))
                    .rectTransform.pivot = new Vector2(0.5f, 1);
                UIKit.Label(card.transform, "Play as " + p.Name, 26, TextAnchor.MiddleCenter, new Vector2(0.5f, 0), new Vector2(0, 50), new Vector2(400, 40), UIKit.BodyBold, UIKit.Gold);
            }
            UIKit.Button(s, "Back", new Vector2(0.5f, 0), new Vector2(0, 90), new Vector2(240, 56), () => { AudioBus.Ui("back"); Show(_back); });
        }

        void BuildHowTo()
        {
            var s = NewScreen(Page.HowTo, true);
            Title(s, "How to play", new Vector2(0, -100));
            string k(string x) => UIKit.Key(x);
            string controls =
                $"<b>Controls</b>\n" +
                $"{k("W A S D")}  move      {k("Mouse")}  look\n" +
                $"{k("Shift")}  sprint      {k("Ctrl")}  walk      {k("Space")}  jump\n" +
                $"{k("E")}  do what the prompt says: pick up, repair, decode, pull, climb\n" +
                $"{k("X")}  put down what you carry, or hand it to a teammate beside you\n" +
                $"{k("G")}  Meera's signal horn\n" +
                $"{k("Tab")}  hold to switch character   {k("1")} {k("2")} {k("3")}  switch now\n" +
                $"{k("O")}  radio orders to the others\n" +
                $"{k("M")}  map and Mind View      {k("T")}  write a twist\n" +
                $"{k("Esc")}  pause      {k("R")}  unstuck (back to the nearest place)";
            string story =
                "<b>The goal</b>\n" +
                "Light the lighthouse beacon before the storm arrives. It needs the <b>Sun Crystal</b> from the chamber " +
                "under the temple, and a repaired lamp.\n\n" +
                "<b>The way</b>\n" +
                "The temple is across a ravine. Repair the bridge (Kabir, with timber), find the hidden trail (Meera), " +
                "or climb the ravine walls (Aria). The temple door needs its brass gear, its symbols decoded, and the lever pulled. " +
                "Opening it lets the sea in: the chamber floods two minutes later.\n\n" +
                "<b>Follow the gold line</b>\n" +
                "Top right always says what your character should do next, and the gold marker shows where.\n\n" +
                "<b>Four endings</b>\n" +
                "The Light Returns · An Unexpected Route · A Costly Victory · The Last Storm";
            UIKit.Panel(s, "Left", new Vector2(0.5f, 0.5f), new Vector2(-420, -10), new Vector2(780, 640));
            UIKit.Panel(s, "Right", new Vector2(0.5f, 0.5f), new Vector2(420, -10), new Vector2(780, 640));
            UIKit.Label(s, controls, 23, TextAnchor.UpperLeft, new Vector2(0.5f, 0.5f), new Vector2(-420, -20), new Vector2(720, 580));
            UIKit.Label(s, story, 23, TextAnchor.UpperLeft, new Vector2(0.5f, 0.5f), new Vector2(420, -20), new Vector2(720, 580));
            UIKit.Button(s, "Back", new Vector2(0.5f, 0), new Vector2(0, 70), new Vector2(240, 56), () => { AudioBus.Ui("back"); Show(_back); });
        }

        void BuildSettings()
        {
            var s = NewScreen(Page.Settings, true);
            Title(s, "Settings", new Vector2(0, -120));
            var rows = new (string name, System.Func<string> value, System.Action<int> step)[]
            {
                ("Graphics quality", () => GameSettings.Quality, d =>
                {
                    var names = QualitySettings.names;
                    int i = (System.Array.IndexOf(names, GameSettings.Quality) + d + names.Length) % names.Length;
                    GameSettings.Quality = names[i];
                }),
                ("Fullscreen", () => GameSettings.Fullscreen ? "On" : "Off", d => GameSettings.Fullscreen = !GameSettings.Fullscreen),
                ("V-Sync (off = smoother on this laptop)", () => GameSettings.VSync ? "On" : "Off", d => GameSettings.VSync = !GameSettings.VSync),
                ("AI teammates", () => GameSettings.AiBrain ? "LLM Brain" : "Rules only", d => GameSettings.AiBrain = !GameSettings.AiBrain),
                ("Voices (Sarvam AI)", () => GameSettings.Voices == 0 ? "Off" : GameSettings.Voices == 1 ? "Replies & narrator" : "All radio",
                    d => GameSettings.Voices += d),
                ("Rules for your radio orders", () => GameSettings.FreeRules ? "Free" : "Strict", d => GameSettings.FreeRules = !GameSettings.FreeRules),
                ("Language of AI voices", () => GameSettings.Hinglish ? "Hinglish" : "English", d => GameSettings.Hinglish = !GameSettings.Hinglish),
                ("Teammates chat when they meet", () => GameSettings.Chatter ? "On" : "Off", d => GameSettings.Chatter = !GameSettings.Chatter),
                ("Learning from past games", () => GameSettings.Learning ? "On" : "Off", d => GameSettings.Learning = !GameSettings.Learning),
                ("Director twists (Watch Mode)", () => GameSettings.DirectorTwists ? "Allowed" : "Off", d => GameSettings.DirectorTwists = !GameSettings.DirectorTwists),
                ("Mouse sensitivity", () => $"{GameSettings.Sensitivity:0.00}×", d => GameSettings.Sensitivity = Mathf.Round((GameSettings.Sensitivity + d * 0.25f) * 4) / 4),
                ("Invert mouse Y", () => GameSettings.InvertY ? "On" : "Off", d => GameSettings.InvertY = !GameSettings.InvertY),
                ("Master volume", () => Pct(GameSettings.Master), d => GameSettings.Master = Step(GameSettings.Master, d)),
                ("Music", () => Pct(GameSettings.Music), d => GameSettings.Music = Step(GameSettings.Music, d)),
                ("Sound effects", () => Pct(GameSettings.Effects), d => GameSettings.Effects = Step(GameSettings.Effects, d)),
                ("Ambience (sea, wind, rain)", () => Pct(GameSettings.Ambience), d => GameSettings.Ambience = Step(GameSettings.Ambience, d)),
            };
            // many settings: two columns side by side, so every row stays big enough to click
            int cols = rows.Length > 12 ? 2 : 1;
            int perCol = (rows.Length + cols - 1) / cols;
            float step = perCol > 9 ? 60f : 72f;
            float top = perCol * step / 2f - 10;
            for (int c = 0; c < cols; c++)
                UIKit.Panel(s, "Box" + c, new Vector2(0.5f, 0.5f), new Vector2(cols == 2 ? (c == 0 ? -470 : 470) : 0, -20), new Vector2(900, perCol * step + 50));
            for (int i = 0; i < rows.Length; i++)
            {
                var r = rows[i];
                int c = i / perCol;
                float x = cols == 2 ? (c == 0 ? -470 : 470) : 0;
                float y = top - (i % perCol) * step - step / 2f + 16;
                UIKit.Label(s, r.name, 25, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(x - 170, y), new Vector2(460, 50));
                UIKit.Button(s, "<", new Vector2(0.5f, 0.5f), new Vector2(x + 150, y), new Vector2(56, 50), () => { r.step(-1); RefreshSettings(); }, 28);
                var val = UIKit.Button(s, "", new Vector2(0.5f, 0.5f), new Vector2(x + 270, y), new Vector2(170, 50), () => { r.step(+1); RefreshSettings(); }, 24);
                UIKit.Button(s, ">", new Vector2(0.5f, 0.5f), new Vector2(x + 390, y), new Vector2(56, 50), () => { r.step(+1); RefreshSettings(); }, 28);
                _settingRows.Add((val, r.value));
            }
            _settingsText = UIKit.Label(s, "Saved automatically. Low is fastest on integrated graphics; Medium is the default.",
                20, TextAnchor.MiddleCenter, new Vector2(0.5f, 0), new Vector2(0, 150), new Vector2(1200, 30), null, UIKit.Muted);
            UIKit.Button(s, "Back", new Vector2(0.5f, 0), new Vector2(0, 70), new Vector2(240, 56), () => { AudioBus.Ui("back"); Show(_back); });
        }

        static string Pct(float v) => $"{Mathf.RoundToInt(v * 100)}%";
        static float Step(float v, int d) => Mathf.Clamp01(Mathf.Round((v + d * 0.1f) * 10) / 10);

        void RefreshSettings()
        {
            foreach (var (b, label) in _settingRows) UIKit.SetLabel(b, label());
        }


        // ------------------------------------------------------------------ the team journal (Phase 11)

        Text _journalRuns, _journalLessons;

        void BuildJournal()
        {
            var s = NewScreen(Page.Journal, true);
            Title(s, "Team journal", new Vector2(0, -90));
            UIKit.Label(s, "Every run is recorded. After Watch runs the explorers look back at their long waits, and the next Watch run tests one lesson: kept if the team does better, rejected if not.",
                21, TextAnchor.MiddleCenter, new Vector2(0.5f, 1), new Vector2(0, -170), new Vector2(1500, 60), null, UIKit.Muted);
            UIKit.Panel(s, "Runs", new Vector2(0.5f, 0.5f), new Vector2(-430, -40), new Vector2(820, 640));
            UIKit.Panel(s, "Lessons", new Vector2(0.5f, 0.5f), new Vector2(430, -40), new Vector2(820, 640));
            _journalRuns = UIKit.Label(s, "", 19, TextAnchor.UpperLeft, new Vector2(0.5f, 0.5f), new Vector2(-430, -50), new Vector2(770, 600));
            _journalLessons = UIKit.Label(s, "", 19, TextAnchor.UpperLeft, new Vector2(0.5f, 0.5f), new Vector2(430, -50), new Vector2(770, 600));
            UIKit.Button(s, "Back", new Vector2(0.5f, 0), new Vector2(0, 60), new Vector2(240, 56), () => { AudioBus.Ui("back"); Show(_back); });
        }

        [System.Serializable] class JournalRun { public string id; public string started; public string tag; public string mode; public string brain; public string ending_title; public float story_seconds; public int objectives; public string verdict; }
        [System.Serializable] class JournalLesson { public string id; public string character; public string text; public string status; public string verdict; }
        [System.Serializable] class JournalData { public JournalRun[] runs; public JournalLesson[] lessons; }

        IEnumerator LoadJournal()
        {
            _journalRuns.text = "<b>Recent runs</b>\nLoading…";
            _journalLessons.text = "<b>Lessons</b>";
            JournalData data = null;
            if (OffScript.Brains.BrainClient.Online)
                using (var req = UnityEngine.Networking.UnityWebRequest.Get(OffScript.Brains.BrainClient.Url + "/journal"))
                {
                    req.timeout = 5;
                    yield return req.SendWebRequest();
                    if (req.result == UnityEngine.Networking.UnityWebRequest.Result.Success)
                        data = JsonUtility.FromJson<JournalData>(req.downloadHandler.text);
                }
            string t(float x) => $"{(int)(x / 60)}:{(int)(x % 60):00}";
            var sb = new System.Text.StringBuilder("<b>Recent runs</b>\n");
            if (data?.runs == null || data.runs.Length == 0)
                sb.Append(OffScript.Brains.BrainClient.Online ? "No runs yet: finish a story and it appears here."
                    : "The Brain isn't running, so the journal can't be read. Start it (game-3d/brain/start_brain.bat). Runs are still saved on this PC.");
            else
                foreach (var r in data.runs.Reverse().Take(14))
                {
                    string who = r.mode == "watch" ? "Watch" : "Game";
                    string brain = r.brain == "live" ? "LLM" : r.brain == "mock" ? "mock LLM" : "rules";
                    sb.Append($"<color=#{UIKit.Hex(UIKit.Gold)}>{r.ending_title}</color>  {t(r.story_seconds)} · {r.objectives}/4 · {who}, {brain}" +
                              (string.IsNullOrEmpty(r.tag) ? "" : $" · {r.tag}") + "\n");
                    if (!string.IsNullOrEmpty(r.verdict) && r.verdict != "recorded")
                        sb.Append($"<size=16><color=#{UIKit.Hex(UIKit.Muted)}>   {r.verdict}</color></size>\n");
                }
            _journalRuns.text = sb.ToString();
            var lb = new System.Text.StringBuilder("<b>Lessons</b>\n");
            if (data?.lessons == null || data.lessons.Length == 0) lb.Append("None yet: lessons come from long waits in Watch runs.");
            else
                foreach (var l in data.lessons.OrderBy(l => l.status == "kept" ? 0 : l.status == "candidate" ? 1 : 2).Take(12))
                {
                    var col = l.status == "kept" ? UIKit.Good : l.status == "rejected" ? UIKit.Danger : UIKit.Muted;
                    lb.Append($"<color=#{UIKit.Hex(col)}>{l.status.ToUpperInvariant()}</color>  <b>{l.character}</b>: {l.text}\n");
                    if (!string.IsNullOrEmpty(l.verdict)) lb.Append($"<size=16><color=#{UIKit.Hex(UIKit.Muted)}>   {l.verdict}</color></size>\n");
                }
            _journalLessons.text = lb.ToString();
        }

        void BuildPause()
        {
            var s = NewScreen(Page.Pause, true);
            Title(s, "Paused", new Vector2(0, -140), 72);
            _pauseInfo = UIKit.Label(s, "", 24, TextAnchor.UpperCenter, new Vector2(0.5f, 1), new Vector2(0, -230), new Vector2(1200, 120), null, UIKit.Muted);
            _pauseInfo.rectTransform.pivot = new Vector2(0.5f, 1);
            string[] labels = { "Resume", "How to play", "Settings", "Restart this run", "Main menu", "Quit to desktop" };
            System.Action[] actions =
            {
                Resume,
                () => Show(Page.HowTo),
                () => Show(Page.Settings),
                () => GameSession.Restart(GameSession.Mode, GameSession.PlayerCharacter),
                GameSession.ToMenu,
                Quit,
            };
            for (int i = 0; i < labels.Length; i++)
                UIKit.Button(s, labels[i], new Vector2(0.5f, 0.5f), new Vector2(0, 110 - i * 74), new Vector2(380, 60), actions[i], 27);
        }

        void RefreshPause()
        {
            if (director == null || party == null || party.Active == null) return;
            string t(float x) => $"{(int)(x / 60)}:{(int)(x % 60):00}";
            string who = GameSession.Mode == GameMode.Watch ? "Watch Mode" : "Playing as " + party.Active.Current.Name;
            string clock = director.Mode == GameMode.Game ? $"storm in {t(director.Remaining)}" : $"{t(director.Now)} played";
            int done = 0;
            foreach (var o in director.Objectives) if (o.Done == true) done++;
            _pauseInfo.text = $"{who} · {clock} · objectives {done}/{director.Objectives.Count}\n" +
                              $"<size=20>AI teammates: {OffScript.Brains.BrainClient.Describe()}</size>";
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }

    /// <summary>The card shown while the island loads (survives the scene change, then fades).</summary>
    public static class LoadingCard
    {
        static readonly string[] Tips =
        {
            "Only Kabir can repair things — but anyone can carry the timber to him.",
            "Meera's horn (G) tells everyone about the hidden trail she found.",
            "Aria can climb the ravine walls: press E at the rock face.",
            "Opening the temple gate lets the sea in. You have two minutes.",
            "Hold Tab to switch to another explorer. The one you leave carries on with their plan.",
            "Press M for the map. Pick a teammate there to look inside their head.",
            "The sky is the clock: the darker it gets, the less time is left.",
        };

        public static CanvasGroup Show(string text)
        {
            var root = UIKit.Canvas(null, "LoadingCard", 1000);
            Object.DontDestroyOnLoad(root.gameObject);
            var g = root.gameObject.AddComponent<CanvasGroup>();
            UIKit.Fill(root, "Bg", new Color(0.03f, 0.045f, 0.07f, 1f));
            UIKit.Label(root, text, 48, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, 30), new Vector2(1600, 80), UIKit.TitleFont, UIKit.Gold);
            UIKit.Label(root, Tips[Random.Range(0, Tips.Length)], 24, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, -50), new Vector2(1400, 60), null, UIKit.Muted);
            return g;
        }

        public static IEnumerator Hide(CanvasGroup g)
        {
            while (g != null && g.alpha > 0)
            {
                g.alpha -= Time.unscaledDeltaTime * 2.5f;
                yield return null;
            }
            if (g != null) Object.Destroy(g.gameObject);
        }
    }
}
