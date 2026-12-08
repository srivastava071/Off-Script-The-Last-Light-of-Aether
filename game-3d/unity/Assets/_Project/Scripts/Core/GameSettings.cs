using UnityEngine;

namespace OffScript.Core
{
    /// <summary>Player settings saved between runs (PlayerPrefs): quality preset, mouse sensitivity, volumes, fullscreen.</summary>
    public static class GameSettings
    {
        public static event System.Action Changed;

        public static string Quality
        {
            get => PlayerPrefs.GetString("quality", "Medium");
            set { PlayerPrefs.SetString("quality", value); QualityApplier.Apply(value); ApplyFrameRate(); Save(); }
        }

        /// <summary>Mouse look multiplier, 0.25 … 3 (1 = default).</summary>
        public static float Sensitivity
        {
            get => PlayerPrefs.GetFloat("sensitivity", 1f);
            set { PlayerPrefs.SetFloat("sensitivity", Mathf.Clamp(value, 0.25f, 3f)); Save(); }
        }

        public static bool InvertY
        {
            get => PlayerPrefs.GetInt("invertY", 0) == 1;
            set { PlayerPrefs.SetInt("invertY", value ? 1 : 0); Save(); }
        }

        /// <summary>V-Sync on: no tearing, but a frame that misses 60 fps waits for the next refresh (drops to 30).
        /// Off (default): frames show as soon as they're ready, capped at 60.</summary>
        public static bool VSync
        {
            get => PlayerPrefs.GetInt("vsync", 0) == 1;
            set { PlayerPrefs.SetInt("vsync", value ? 1 : 0); ApplyFrameRate(); Save(); }
        }

        public static void ApplyFrameRate()
        {
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = VSync ? -1 : 60;
        }

        /// <summary>Teammates ask the LLM Brain service (when it's running) instead of only following their rules.</summary>
        public static bool AiBrain
        {
            get => PlayerPrefs.GetInt("aiBrain", 1) == 1;
            set { PlayerPrefs.SetInt("aiBrain", value ? 1 : 0); OffScript.Brains.BrainClient.Enabled = value; Save(); }
        }

        /// <summary>Watch Mode: the LLM Director may add one twist to the story.</summary>
        public static bool DirectorTwists
        {
            get => PlayerPrefs.GetInt("directorTwists", 0) == 1;
            set { PlayerPrefs.SetInt("directorTwists", value ? 1 : 0); OffScript.Story.StoryDirector.DirectorTwists = value; Save(); }
        }

        /// <summary>Character voices (Sarvam, via the Brain): 0 off, 1 replies to you + the narrator, 2 all radio.</summary>
        public static int Voices
        {
            get => PlayerPrefs.GetInt("voices", 1);
            set { PlayerPrefs.SetInt("voices", ((value % 3) + 3) % 3); Save(); }
        }

        /// <summary>Spoken language of AI replies, chats and narration: English, or Hinglish (Hindi in Roman letters on
        /// screen, spoken by a Hindi voice). Needs the Brain; without it the built-in lines stay in English.</summary>
        public static bool Hinglish
        {
            get => PlayerPrefs.GetString("language", "English") == "Hinglish";
            set { PlayerPrefs.SetString("language", value ? "Hinglish" : "English"); Save(); }
        }

        /// <summary>"en" or "hinglish", as the Brain expects it.</summary>
        public static string LanguageCode => Hinglish ? "hinglish" : "en";

        /// <summary>Your radio orders under Free rules: a teammate will do what you ask even if it normally can't
        /// (another explorer's skill, too heavy, missing tools or steps). Strict (default): only what the rules allow.
        /// The teammates' own decisions always stay rule-checked.</summary>
        public static bool FreeRules
        {
            get => PlayerPrefs.GetString("aiRules", "Strict") == "Free";
            set { PlayerPrefs.SetString("aiRules", value ? "Free" : "Strict"); Save(); }
        }

        /// <summary>Teammates chat with each other when they meet.</summary>
        public static bool Chatter
        {
            get => PlayerPrefs.GetInt("chatter", 1) == 1;
            set { PlayerPrefs.SetInt("chatter", value ? 1 : 0); Save(); }
        }

        /// <summary>Teammates use lessons from the team journal (and Watch Mode tests new ones). Needs the Brain.</summary>
        public static bool Learning
        {
            get => PlayerPrefs.GetInt("learning", 1) == 1;
            set { PlayerPrefs.SetInt("learning", value ? 1 : 0); Save(); }
        }

        public static float Master { get => Get("volMaster", 0.9f); set => Set("volMaster", value); }
        public static float Music { get => Get("volMusic", 0.7f); set => Set("volMusic", value); }
        public static float Effects { get => Get("volEffects", 0.9f); set => Set("volEffects", value); }
        public static float Ambience { get => Get("volAmbience", 0.8f); set => Set("volAmbience", value); }

        public static bool Fullscreen
        {
            get => Screen.fullScreen;
            set { Screen.fullScreen = value; Save(); }
        }

        /// <summary>Applies the saved quality preset once at start-up (command-line -quality wins).</summary>
        public static void ApplyAtStartup()
        {
            var args = System.Environment.GetCommandLineArgs();
            int qi = System.Array.IndexOf(args, "-quality");
            if (qi >= 0 && qi + 1 < args.Length) QualityApplier.Apply(args[qi + 1]);
            else if (QualityApplier.Current != Quality) QualityApplier.Apply(Quality);
            else QualityApplier.ApplyScene();
            ApplyFrameRate();
        }

        static float Get(string k, float d) => PlayerPrefs.GetFloat(k, d);
        static void Set(string k, float v) { PlayerPrefs.SetFloat(k, Mathf.Clamp01(v)); Save(); }
        static void Save() { PlayerPrefs.Save(); Changed?.Invoke(); }
    }
}
