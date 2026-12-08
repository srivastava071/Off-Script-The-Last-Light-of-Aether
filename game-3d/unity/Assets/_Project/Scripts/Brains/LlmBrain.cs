using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using OffScript.Characters;
using OffScript.Story;
using OffScript.World;
using UnityEngine;
using UnityEngine.Networking;

namespace OffScript.Brains
{
    /// <summary>
    /// Lets the LLM Brain service (game-3d/brain) choose what this explorer does. When something that matters
    /// happens — or the options its rules allow change — it sends the character's Perception (only what *it* believes)
    /// and the options, in the background. The ScriptedBrain keeps acting meanwhile; a valid answer becomes its
    /// preferred strategy, an answer that's late, invalid or no longer allowed is dropped. Never blocks the game.
    /// </summary>
    public class LlmBrain : MonoBehaviour
    {
        public CharacterBody body;
        public float minSecondsBetweenAsks = 10f;
        public float requestTimeout = 9f;
        public int maxAsksPerRun = 40;              // protects free-tier quotas (the service has its own budget too)

        public string LastThought { get; private set; }
        public string LastSource { get; private set; }      // llm / mock / fallback
        public string LastProvider { get; private set; }
        public int LastLatencyMs { get; private set; }
        public float LastAnswerAt { get; private set; } = -99;
        public int Asks { get; private set; }
        public int Overrides { get; private set; }          // times it chose something other than the rules' default
        public bool Thinking => _inFlight;

        ScriptedBrain _planner;
        bool _inFlight;
        float _lastAsk = -99, _nextCheck;
        string _lastOptionsKey = "", _pendingTrigger;
        int _eventsSeen;
        int Who => body.profileIndex;
        StoryDirector D => StoryDirector.Instance;

        static readonly HashSet<string> Significant = new HashSet<string>
        {
            "bridge_repaired", "route_discovered", "signalled", "traps_marked", "mechanism_repaired", "symbols_decoded",
            "gate_opened", "chamber_flooded", "storm_warning", "flood_warning", "trap_sprung", "story_twist",
            "crystal_installed", "lighthouse_repaired", "route_cleared", "action_failed", "item_given",
        };

        void Awake() => _planner = GetComponent<ScriptedBrain>();

        bool InCharge()
        {
            var party = Party.Instance;
            if (D == null || !D.Started || D.Ended || party == null || !BrainClient.Online || !BrainClient.UseLLM) return false;
            if (D.IsTrapped(Who) || _planner == null || _planner.Suspended) return false;    // radio orders win
            return D.Mode == GameMode.Watch || party.ActiveIndex != Who;                     // never the player's own explorer
        }

        void Update()
        {
            if (D == null) return;
            // notice what happened since last frame
            for (; _eventsSeen < D.Events.Count; _eventsSeen++)
            {
                var e = D.Events[_eventsSeen];
                if (!Significant.Contains(e.Kind) && !(e.Kind == "item_picked_up" && e.Text.Contains("Crystal"))) continue;
                if (e.Kind == "action_failed" && e.Actor != Who) continue;
                _pendingTrigger = e.Text;
            }
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1f;
            if (!InCharge() || _inFlight || Asks >= maxAsksPerRun || Time.unscaledTime - _lastAsk < minSecondsBetweenAsks) return;

            var options = _planner.Options();
            if (options.Count < 2) { _lastOptionsKey = Key(options); return; }    // nothing to choose
            string key = Key(options);
            bool changed = key != _lastOptionsKey;
            if (_pendingTrigger == null && !changed) return;
            string trigger = _pendingTrigger ?? (Asks == 0 ? "You have just landed at the harbour." : "Your situation has changed.");
            _pendingTrigger = null;
            _lastOptionsKey = key;
            StartCoroutine(Ask(trigger, options));
        }

        static string Key(List<ScriptedBrain.Advice> o) => string.Join("|", o.Select(x => x.Strategy));

        IEnumerator Ask(string trigger, List<ScriptedBrain.Advice> options)
        {
            _inFlight = true;
            _lastAsk = Time.unscaledTime;   // real seconds: free-tier quotas are per real minute
            Asks++;
            float sentAt = Time.unscaledTime;
            string json = Request(trigger, options);
            using (var req = new UnityWebRequest(BrainClient.Url + "/decide", "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = Mathf.CeilToInt(requestTimeout);
                yield return req.SendWebRequest();
                _inFlight = false;
                if (req.result != UnityWebRequest.Result.Success)
                {
                    BrainClient.ReportFailure(req.error);
                    yield break;
                }
                var answer = JsonUtility.FromJson<Answer>(req.downloadHandler.text);
                LastSource = answer.source;
                LastProvider = answer.provider;
                LastLatencyMs = answer.latency_ms;
                LastAnswerAt = Time.time;
                BrainClient.ReportAnswer(answer.source);
                if (!InCharge() || answer.source == "fallback") yield break;          // the rules' default stands
                // still allowed? (the world may have moved on while it thought)
                var now = _planner.Options();
                if (!now.Exists(o => o.Strategy == answer.strategy)) { Debug.Log($"[Brain] {body.Current.Name}: dropped stale choice {answer.strategy}"); yield break; }
                LastThought = string.IsNullOrEmpty(answer.thought) ? null : answer.thought;
                bool overrides = answer.strategy != now[0].Strategy;
                if (overrides) Overrides++;
                _planner.Prefer(answer.strategy);
                Debug.Log($"[Brain] {body.Current.Name} ({answer.source}{(string.IsNullOrEmpty(answer.provider) ? "" : " " + answer.provider)}, " +
                          $"{(Time.unscaledTime - sentAt) * 1000:0} ms): {answer.strategy}{(overrides ? " (instead of " + now[0].Strategy + ")" : "")} — {answer.thought}");
            }
        }

        [System.Serializable]
        class Answer { public int choice; public string strategy; public string thought; public string source; public string provider; public int latency_ms; public string note; }

        // ------------------------------------------------------------------ the Perception (only what this character believes)

        string Request(string trigger, List<ScriptedBrain.Advice> options)
        {
            var w = new Json();
            w.Begin();
            w.Str("character", body.Current.Name);
            w.Str("trigger", trigger);
            WritePerception(w);
            WriteOptions(w, "options", options);
            w.End();
            return w.ToString();
        }

        void WriteOptions(Json w, string key, List<ScriptedBrain.Advice> options)
        {
            w.Key(key); w.BeginArr();
            foreach (var o in options)
            {
                w.Begin(); w.Str("strategy", o.Strategy); w.Str("summary", OffScript.UI.Guidance.Objective(o.Strategy, Who)); w.End();
            }
            w.EndArr();
        }

        void WritePerception(Json w)
        {
            var d = D;
            var acts = body.GetComponent<CharacterActions>();
            w.Key("perception"); w.Begin();
            string place = d.PlaceOf(Who);
            w.Str("place", place != null ? IslandLayout.GetPlace(place).Name : "travelling between places");
            w.Num("time_seconds", d.Now);
            if (d.Mode == GameMode.Game) w.Num("storm_in_seconds", d.Remaining);
            w.Arr("carrying", acts != null ? acts.Carrying.Select(i => i.displayName) : Enumerable.Empty<string>());
            w.Arr("beliefs", Beliefs());
            w.Arr("teammates", Teammates());
            w.Arr("memories", d.Events.Where(e => (e.Actor == Who || e.Actor < 0) && e.Kind != "arrived" && e.Kind != "action_started" && e.Kind != "run_started")
                                      .Reverse().Take(6).Reverse().Select(e => $"[{e.Time:0}s] {e.Text}"));
            if (LastOrder != null && Time.unscaledTime - _orderAt < 120f) w.Str("player_order", LastOrder);
            var lessons = OffScript.Core.RunRecorder.LessonTexts(Who);
            if (lessons.Length > 0) w.Arr("lessons", lessons.Take(4));
            w.End();
        }

        // ------------------------------------------------------------------ the radio (Phase 10)

        /// <summary>What the player last said to this explorer (part of its Perception for two minutes).</summary>
        public string LastOrder { get; private set; }
        float _orderAt;

        public struct Reply { public string Text, Speak, Action, Value, Source, Provider; public bool Ok; }

        /// <summary>
        /// The player speaks on the radio. The Brain answers in character and may pick one allowed action: one of the
        /// explorer's plan options, go to a place, follow, wait, carry on. done(reply) runs when it answers (or fails).
        /// </summary>
        public IEnumerator Talk(string message, string playerAs, bool canFollow, IList<string> placeIds, System.Action<Reply> done,
                                IList<(string id, string summary)> freeActions = null)
        {
            LastOrder = message;
            _orderAt = Time.unscaledTime;
            var w = new Json();
            w.Begin();
            w.Str("character", body.Current.Name);
            w.Str("player_as", playerAs ?? "");
            w.Str("message", message.Length > 240 ? message.Substring(0, 240) : message);
            WritePerception(w);
            WriteOptions(w, "options", _planner != null ? _planner.Options() : new List<ScriptedBrain.Advice>());
            w.Key("places"); w.BeginArr();
            foreach (var id in placeIds) { w.Begin(); w.Str("id", id); w.Str("name", IslandLayout.GetPlace(id).Name); w.End(); }
            w.EndArr();
            w.Key("can_follow"); w.Raw(canFollow ? "true" : "false");
            w.Str("language", OffScript.Core.GameSettings.LanguageCode);
            if (freeActions != null && freeActions.Count > 0)
            {
                // Free rules: things this explorer may do on the player's order even though the rules normally say no
                w.Key("free"); w.Raw("true");
                w.Key("free_actions"); w.BeginArr();
                foreach (var (id, summary) in freeActions) { w.Begin(); w.Str("strategy", id); w.Str("summary", summary); w.End(); }
                w.EndArr();
            }
            w.End();
            using (var req = new UnityWebRequest(BrainClient.Url + "/talk", "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(w.ToString()));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = Mathf.CeilToInt(requestTimeout);
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    BrainClient.ReportFailure(req.error);
                    done?.Invoke(new Reply { Ok = false });
                    yield break;
                }
                var a = JsonUtility.FromJson<TalkAnswer>(req.downloadHandler.text);
                BrainClient.ReportAnswer(a.source);
                Debug.Log($"[Radio→{body.Current.Name}] \"{message}\" → \"{a.reply}\" [{a.action} {a.value}] ({a.source})");
                done?.Invoke(new Reply { Ok = true, Text = a.reply, Speak = a.speak, Action = a.action, Value = a.value, Source = a.source, Provider = a.provider });
            }
        }

        [System.Serializable]
        class TalkAnswer { public string reply; public string speak; public string action; public string value; public string source; public string provider; public int latency_ms; }

        /// <summary>This explorer for a chat with a teammate (/banter): name, what it's doing, its Perception.</summary>
        public string BanterSide(string doing)
        {
            var w = new Json();
            w.Begin();
            w.Str("name", body.Current.Name);
            w.Str("doing", doing ?? "");
            WritePerception(w);
            w.End();
            return w.ToString();
        }

        IEnumerable<string> Beliefs()
        {
            var d = D;
            yield return d.BridgeOpen ? "The Main Bridge over the ravine is repaired." : "The Main Bridge over the ravine is broken; it needs timber and Kabir's tools.";
            if (d.KnowsTrail[Who])
                yield return d.BelievesTrapped[Who] ? "A hidden trail through the forest leads to the temple, but it is lined with snares." : "A hidden trail through the forest leads to the temple; its snares are marked.";
            yield return d.GateOpen ? "The temple gate is open." :
                $"The temple door is shut: the gear mechanism is {(d.MechanismRepaired ? "repaired" : "missing its brass gear")}, the symbols are {(d.SymbolsDecoded ? "decoded" : "not decoded")}.";
            if (d.GateOpen && !d.Flooded) yield return $"The chamber below the temple floods in {Mathf.Max(0, d.FloodsAt - d.Now):0} seconds.";
            if (d.Flooded) yield return "The chamber has flooded.";
            var crystal = d.Item(StoryIds.Crystal);
            if (d.CrystalInstalled) yield return "The Sun Crystal is in the lighthouse lamp.";
            else if (crystal != null && crystal.Holder != null) yield return $"{crystal.Holder.Current.Name} is carrying the Sun Crystal.";
            else yield return "The Sun Crystal lies in the chamber under the temple.";
            yield return d.LighthouseOperational ? "The lighthouse lamp is repaired." : "The lighthouse lamp is broken.";
            if (d.BeaconLit) yield return "The beacon is lit.";
        }

        IEnumerable<string> Teammates()
        {
            var party = Party.Instance;
            for (int i = 0; i < 3; i++)
            {
                if (i == Who) continue;
                var m = party.members[i];
                string where = D.PlaceOf(i) is string p ? "at the " + IslandLayout.GetPlace(p).Name : "on the move";
                var a = m.GetComponent<CharacterActions>();
                string doing = a != null && a.Busy ? $", {a.CurrentLabel.ToLowerInvariant()}" : "";
                string who = i == party.ActiveIndex && D.Mode == GameMode.Game ? " (the player)" : "";
                yield return $"{m.Current.Name}{who} is {where}{doing}.";
            }
        }

        /// <summary>A tiny JSON writer (Unity's JsonUtility can't write optional values or string lists cleanly).</summary>
        class Json
        {
            readonly StringBuilder _sb = new StringBuilder();
            bool _needComma, _afterKey;
            void Sep() { if (_afterKey) { _afterKey = false; return; } if (_needComma) _sb.Append(','); }
            public void Begin() { Sep(); _sb.Append('{'); _needComma = false; }
            public void End() { _sb.Append('}'); _needComma = true; }
            public void BeginArr() { Sep(); _sb.Append('['); _needComma = false; }
            public void EndArr() { _sb.Append(']'); _needComma = true; }
            public void Key(string k) { Sep(); _sb.Append(Quote(k)).Append(':'); _afterKey = true; }
            public void Str(string k, string v) { Key(k); _afterKey = false; _sb.Append(Quote(v)); _needComma = true; }
            public void Raw(string json) { _afterKey = false; _sb.Append(json); _needComma = true; }
            public void Num(string k, float v) { Key(k); _afterKey = false; _sb.Append(v.ToString("0.##", CultureInfo.InvariantCulture)); _needComma = true; }
            public void Arr(string k, IEnumerable<string> items)
            {
                Key(k); _afterKey = false;
                _sb.Append('[');
                bool first = true;
                foreach (var it in items) { if (!first) _sb.Append(','); _sb.Append(Quote(it)); first = false; }
                _sb.Append(']');
                _needComma = true;
            }
            static string Quote(string s)
            {
                var b = new StringBuilder("\"");
                foreach (char c in s ?? "")
                {
                    if (c == '"') b.Append("\\\""); else if (c == '\\') b.Append("\\\\");
                    else if (c == '\n') b.Append("\\n"); else if (c == '\r') { }
                    else if (c < 0x20) b.Append(' '); else b.Append(c);
                }
                return b.Append('"').ToString();
            }
            public override string ToString() => _sb.ToString();
        }
    }

    /// <summary>Where the Brain service is and whether it's answering (checked at start and every 20 s).</summary>
    public static class BrainClient
    {
        public static string Url = "http://127.0.0.1:8765";
        public static bool Enabled = true;                       // Settings / -noBrain
        /// <summary>False with -noLLM: the journal still records and learns, but nobody asks the LLM (rules-only runs).</summary>
        public static bool UseLLM = true;
        public static bool Online { get; private set; }
        public static string Mode { get; private set; } = "offline";      // mock / live / offline
        public static string Providers { get; private set; } = "";
        public static int Answers, Fallbacks, Failures;
        public static string LastError { get; private set; }
        /// <summary>The Brain can speak (it has a Sarvam key).</summary>
        public static bool VoiceOn { get; private set; }
        /// <summary>The Brain can turn the microphone into text (it has a Sarvam or Groq key).</summary>
        public static bool ListenOn { get; private set; }

        /// <summary>One line for menus and the map: "LLM Brain (live: groq:…), 12 decisions" / "rules only".</summary>
        public static string Describe()
        {
            if (!Enabled) return "rules only (Brain switched off in Settings)";
            if (!Online) return "rules only — Brain service not running (start it: game-3d/brain → python -m brain)";
            if (!UseLLM) return "rules only (-noLLM) · team journal on";
            string how = Mode == "live" ? "live, " + string.Join("/", Providers.Split(',').Select(p => p.Split(':')[0].Trim())) : "mock";
            return $"LLM Brain ({how}) · {Answers} decisions{(Fallbacks > 0 ? $", {Fallbacks} kept the rules" : "")}" +
                   (VoiceOn ? " · voices on" : " · voices off (no Sarvam key)");
        }

        public static void ReportAnswer(string source) { Answers++; if (source == "fallback") Fallbacks++; }
        public static void ReportFailure(string error)
        {
            Failures++;
            LastError = error;
            if (Failures % 3 == 0) Online = false;               // stop asking until the next health check
        }

        public static IEnumerator Health()
        {
            if (!Enabled) { Online = false; Mode = "off"; yield break; }
            using (var req = UnityWebRequest.Get(Url + "/health"))
            {
                req.timeout = 3;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { Online = false; Mode = "offline"; LastError = req.error; yield break; }
                var h = JsonUtility.FromJson<HealthAnswer>(req.downloadHandler.text);
                bool was = Online;
                Online = true;
                Mode = h.mode;
                Providers = h.providers != null ? string.Join(", ", h.providers) : "";
                VoiceOn = !string.IsNullOrEmpty(h.voice) && h.voice != "off";
                ListenOn = !string.IsNullOrEmpty(h.listen) && h.listen != "off";
                if (!was) Debug.Log($"[Brain] connected: {Mode}{(Providers.Length > 0 ? " (" + Providers + ")" : "")} at {Url}");
            }
        }

        [System.Serializable] class HealthAnswer { public string status; public string mode; public string[] providers; public string voice; public string listen; }
    }
}
