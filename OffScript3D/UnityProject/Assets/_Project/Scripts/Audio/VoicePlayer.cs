using System.Collections;
using System.Collections.Generic;
using System.Text;
using OffScript.Brains;
using OffScript.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace OffScript.Audio
{
    /// <summary>
    /// Speaks lines out loud in each character's voice (Sarvam AI text-to-speech, through the Brain's /speak): the
    /// teammates' radio replies sound like a radio, the Director's narration is clean. One line at a time; lines that
    /// waited too long are dropped so the voice never lags behind the subtitles. Music ducks while someone speaks.
    /// Without the Brain or a Sarvam key it stays silent (subtitles only).
    /// </summary>
    public class VoicePlayer : MonoBehaviour
    {
        public static VoicePlayer Instance { get; private set; }
        /// <summary>Someone is speaking (the music ducks).</summary>
        public static bool Speaking => Instance != null && (Instance._radio.isPlaying || Instance._narrator.isPlaying);

        struct Line { public string Role, Text, Speak; public float At; }
        readonly Queue<Line> _queue = new Queue<Line>();
        AudioSource _radio, _narrator;
        bool _busy;
        const float MaxWait = 12f;
        static readonly string[] Roles = { "Aria", "Kabir", "Meera" };

        void Awake()
        {
            Instance = this;
            _radio = MakeSource("RadioVoice", radio: true);
            _narrator = MakeSource("NarratorVoice", radio: false);
        }

        void Start()
        {
            var party = Party.Instance;
            if (party != null) party.RadioSpoke += OnRadio;
        }

        void OnDestroy()
        {
            var party = Party.Instance;
            if (party != null) party.RadioSpoke -= OnRadio;
            if (Instance == this) Instance = null;
        }

        AudioSource MakeSource(string name, bool radio)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0;
            AudioBus.Register(s, Bus.Effects, 1f);
            if (radio)
            {
                // a light radio colour: thin the lows and the very highs, keep it easy to understand
                go.AddComponent<AudioHighPassFilter>().cutoffFrequency = 250f;
                go.AddComponent<AudioLowPassFilter>().cutoffFrequency = 6000f;
            }
            return s;
        }

        // ------------------------------------------------------------------ what gets spoken

        /// <summary>A teammate's reply to the player (Voices: "Replies & narrator" or "All radio").</summary>
        public static void Reply(string role, string text, string speak = null)
        {
            // "All radio" speaks plain lines through OnRadio; a Hindi line is queued here so it keeps its Devanagari
            if (GameSettings.Voices == 1 || (GameSettings.Voices == 2 && !string.IsNullOrEmpty(speak))) Enqueue(role, text, speak);
        }

        /// <summary>One explorer talking to another when they meet (the chatter); spoken whenever voices are on.</summary>
        public static void Chat(string role, string text, string speak = null)
        {
            if (GameSettings.Voices >= 1) Enqueue(role, text, speak);
        }

        /// <summary>The Director's narration (Watch Mode).</summary>
        public static void Narrate(string text, string speak = null)
        {
            if (GameSettings.Voices >= 1) Enqueue("Narrator", text, speak);
        }

        void OnRadio(Party.RadioLine line)
        {
            if (GameSettings.Voices < 2 || string.IsNullOrEmpty(line.Who) || line.Voiced) return;
            if (System.Array.IndexOf(Roles, line.Who) >= 0) Enqueue(line.Who, line.Text);
            else if (line.Who == "Storm Radio") Enqueue("Narrator", line.Text);
        }

        static void Enqueue(string role, string text, string speak = null)
        {
            var me = Instance;
            if (me == null || string.IsNullOrEmpty(text) || !BrainClient.Online || !BrainClient.VoiceOn) return;
            if (me._queue.Count >= 4) me._queue.Dequeue();          // never build up a backlog
            me._queue.Enqueue(new Line { Role = role, Text = text, Speak = speak, At = Time.unscaledTime });
            if (!me._busy) me.StartCoroutine(me.Run());
        }

        IEnumerator Run()
        {
            _busy = true;
            while (_queue.Count > 0)
            {
                var line = _queue.Dequeue();
                if (Time.unscaledTime - line.At > MaxWait) continue;
                AudioClip clip = null;
                yield return Fetch(line, c => clip = c);
                if (clip == null) continue;
                var src = line.Role == "Narrator" ? _narrator : _radio;
                while (Speaking) yield return null;                 // one voice at a time
                src.clip = clip;
                src.Play();
                while (src.isPlaying) yield return null;
                Destroy(clip);
                yield return new WaitForSecondsRealtime(0.15f);
            }
            _busy = false;
        }

        IEnumerator Fetch(Line line, System.Action<AudioClip> done)
        {
            // a Hinglish line has its Devanagari twin for the Hindi voice; otherwise Indian English
            bool hindi = !string.IsNullOrEmpty(line.Speak);
            string body = "{\"role\":" + Q(line.Role) + ",\"text\":" + Q(hindi ? line.Speak : line.Text) +
                          ",\"language\":" + Q(hindi ? "hi-IN" : "en-IN") + "}";
            string url = BrainClient.Url + "/speak";
            using (var req = new UnityWebRequest(url, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                req.downloadHandler = new DownloadHandlerAudioClip(url, AudioType.WAV);
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 15;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success || req.responseCode != 200) { done(null); yield break; }
                var clip = DownloadHandlerAudioClip.GetContent(req);
                done(clip != null && clip.length > 0.05f ? clip : null);
            }
        }

        static string Q(string s)
        {
            var b = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                if (c == '"') b.Append("\\\""); else if (c == '\\') b.Append("\\\\");
                else if (c < 0x20) b.Append(' '); else b.Append(c);
            }
            return b.Append('"').ToString();
        }
    }
}
