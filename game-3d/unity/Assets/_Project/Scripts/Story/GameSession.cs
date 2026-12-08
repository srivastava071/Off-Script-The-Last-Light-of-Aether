using System.Collections;
using OffScript.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace OffScript.Story
{
    /// <summary>
    /// Which kind of run this is and how to start another. The first launch opens the main menu over the island
    /// (<see cref="InMenu"/>); choosing a character or Watch Mode reloads the island and starts the story.
    /// Shortcuts: F7 new Game Mode run as the next character · F8 new Watch Mode run · F10 Watch Mode speed (×1/×2/×4).
    /// Command line: -watch, -play aria|kabir|meera, -speed 1..4 (these skip the menu).
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class GameSession : MonoBehaviour
    {
        public static GameMode Mode = GameMode.Game;
        public static int PlayerCharacter = StoryIds.Aria;
        public static float WatchSpeed = 1f;
        /// <summary>True while the main menu is showing: the story waits, the camera circles the island.</summary>
        public static bool InMenu = true;
        /// <summary>The opening cutscene plays before the story clock starts (not for benchmarks or -noIntro).</summary>
        public static bool IntroPending = true;
        public static bool IntroAllowed => _introAllowed;
        static bool _introAllowed = true;
        /// <summary>True while the pause menu or full map has stopped time.</summary>
        public static bool Paused { get; private set; }
        public static int RunNumber { get; private set; }
        static bool _argsRead;

        /// <summary>The time scale when nothing is paused or slowed (Watch Mode speed-up).</summary>
        public static float NormalTimeScale => Mode == GameMode.Watch ? WatchSpeed : 1f;

        void Awake()
        {
            if (!_argsRead)
            {
                _argsRead = true;
                var args = System.Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "-watch") { Mode = GameMode.Watch; InMenu = false; }
                    if (args[i] == "-play" && i + 1 < args.Length)
                    {
                        Mode = GameMode.Game;
                        InMenu = false;
                        PlayerCharacter = System.Array.IndexOf(new[] { "aria", "kabir", "meera" }, args[i + 1].ToLowerInvariant());
                        if (PlayerCharacter < 0) PlayerCharacter = 0;
                    }
                    if (args[i] == "-speed" && i + 1 < args.Length && float.TryParse(args[i + 1], out var s)) WatchSpeed = Mathf.Clamp(s, 1, 8);   // up to 8 for batch runs
                    if (args[i] == "-benchmark") { InMenu = false; _introAllowed = false; }
                    if (args[i] == "-noIntro") _introAllowed = false;
                    if (args[i] == "-noBrain") OffScript.Brains.BrainClient.Enabled = false;
                    if (args[i] == "-brain" && i + 1 < args.Length) OffScript.Brains.BrainClient.Url = args[i + 1].TrimEnd('/');
                }
                GameSettings.ApplyAtStartup();
                if (!GameSettings.AiBrain) OffScript.Brains.BrainClient.Enabled = false;
                RunRecorder.ReadArgs(args);
                StoryDirector.DirectorTwists = GameSettings.DirectorTwists || System.Array.IndexOf(args, "-directorTwists") >= 0;
                // compile the shader variants the island uses (recorded in a full play-through) before the first frame,
                // instead of hitching the first time each is seen
                var svc = Resources.Load<ShaderVariantCollection>("ShaderWarmup");
                if (svc != null)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    svc.WarmUp();
                    Debug.Log($"[Startup] warmed {svc.variantCount} shader variants in {sw.ElapsedMilliseconds} ms");
                }
                if (System.Array.IndexOf(args, "-fpsLog") >= 0) new GameObject("RunProfiler").AddComponent<RunProfiler>();
            }
            Paused = false;
            AudioListener.pause = false;
            Time.timeScale = InMenu ? 1f : NormalTimeScale;
            IntroPending = !InMenu && _introAllowed;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || InMenu || _loading) return;
            if (kb.f7Key.wasPressedThisFrame) Restart(GameMode.Game, (PlayerCharacter + (Mode == GameMode.Game ? 1 : 0)) % 3);
            if (kb.f8Key.wasPressedThisFrame) Restart(GameMode.Watch, PlayerCharacter);
            if (kb.f10Key.wasPressedThisFrame && Mode == GameMode.Watch && !Paused)
            {
                WatchSpeed = WatchSpeed >= 4 ? 1 : WatchSpeed * 2;
                Time.timeScale = WatchSpeed;
            }
        }

        /// <summary>Stops (or resumes) time and world sound for the pause menu and the full map.</summary>
        public static void SetPaused(bool paused)
        {
            Paused = paused;
            Time.timeScale = paused ? 0f : NormalTimeScale;
            AudioListener.pause = paused;
        }

        /// <summary>Starts a new run (reloads the island behind a loading card).</summary>
        public static void Restart(GameMode mode, int playerCharacter)
        {
            Mode = mode;
            PlayerCharacter = playerCharacter;
            InMenu = false;
            Load();
        }

        /// <summary>Back to the main menu.</summary>
        public static void ToMenu()
        {
            InMenu = true;
            Load();
        }

        static bool _loading;

        static void Load()
        {
            if (_loading) return;
            _loading = true;
            RunNumber++;
            Paused = false;
            AudioListener.pause = false;
            Time.timeScale = 1;
            var host = new GameObject("Loader");
            DontDestroyOnLoad(host);
            host.AddComponent<Loader>();
        }

        /// <summary>Shows the loading card, loads the island asynchronously, fades the card out.</summary>
        class Loader : MonoBehaviour
        {
            IEnumerator Start()
            {
                var card = OffScript.UI.LoadingCard.Show(InMenu ? "Back to the harbour…" :
                    Mode == GameMode.Watch ? "The three explorers land on Aether…" :
                    $"{OffScript.Characters.CharacterBody.Profiles[PlayerCharacter].Name} lands on Aether…");
                yield return null;
                yield return null;   // let the card draw before the load stalls the frame
                var op = SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex);
                while (!op.isDone) yield return null;
                _loading = false;
                yield return new WaitForSecondsRealtime(0.4f);
                yield return OffScript.UI.LoadingCard.Hide(card);
                Destroy(gameObject);
            }
        }
    }
}
