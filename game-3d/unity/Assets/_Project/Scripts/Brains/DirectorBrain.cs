using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using OffScript.Story;
using OffScript.World;
using UnityEngine;
using UnityEngine.Networking;

namespace OffScript.Brains
{
    /// <summary>
    /// The LLM Director (Phase 10), Watch Mode only: every ~20 s, or a few seconds after a big moment, it is shown the
    /// story so far and chooses where the camera goes — stay, or cut to another explorer — and, if allowed in Settings,
    /// at most one twist per run. It narrates each choice in one line on screen. Without the Brain the old automatic
    /// camera cuts run instead.
    /// </summary>
    public class DirectorBrain : MonoBehaviour
    {
        public Party party;
        public StoryDirector director;
        public float everySeconds = 20f, afterEventSeconds = 4f, minGapSeconds = 12f;

        public static DirectorBrain Instance { get; private set; }
        /// <summary>The Director is in charge of the camera (Watch Mode, Brain online).</summary>
        public static bool Active => Instance != null && Instance.InCharge();
        public static System.Action<string> Narrate;      // the HUD shows it
        public int Calls { get; private set; }
        public string LastNarration { get; private set; }

        float _lastCall = -99, _eventAt = -1;
        int _seen;
        bool _inFlight;

        static readonly HashSet<string> Big = new HashSet<string>
        {
            "bridge_repaired", "route_discovered", "signalled", "traps_marked", "mechanism_repaired", "symbols_decoded",
            "gate_opened", "chamber_flooded", "trap_sprung", "crystal_installed", "lighthouse_repaired", "lighthouse_activated",
            "story_twist", "flood_warning", "storm_warning",
        };

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        bool InCharge() => party != null && director != null && party.WatchMode && director.Started && !director.Ended && BrainClient.Online && BrainClient.UseLLM;

        void Update()
        {
            if (director == null) return;
            for (; _seen < director.Events.Count; _seen++)
            {
                var e = director.Events[_seen];
                if (Big.Contains(e.Kind) || (e.Kind == "item_picked_up" && e.Text.Contains("Crystal"))) _eventAt = Time.unscaledTime;
            }
            if (!InCharge() || _inFlight || party.Switching) return;
            float since = Time.unscaledTime - _lastCall;
            bool eventDue = _eventAt > 0 && Time.unscaledTime - _eventAt > afterEventSeconds && since > minGapSeconds;
            if (since > everySeconds || eventDue)
            {
                _eventAt = -1;
                StartCoroutine(Ask());
            }
        }

        IEnumerator Ask()
        {
            _inFlight = true;
            _lastCall = Time.unscaledTime;
            Calls++;
            var choices = Choices();
            string json = Request(choices);
            using (var req = new UnityWebRequest(BrainClient.Url + "/direct", "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 9;
                yield return req.SendWebRequest();
                _inFlight = false;
                if (req.result != UnityWebRequest.Result.Success) { BrainClient.ReportFailure(req.error); yield break; }
                var a = JsonUtility.FromJson<Answer>(req.downloadHandler.text);
                BrainClient.ReportAnswer(a.source);
                if (!InCharge()) yield break;
                Apply(a.strategy, choices);
                if (!string.IsNullOrEmpty(a.narration))
                {
                    LastNarration = a.narration;
                    Narrate?.Invoke(a.narration);
                    OffScript.Audio.VoicePlayer.Narrate(a.narration, a.speak);
                }
                Debug.Log($"[Director] {a.strategy} ({a.source}) — {a.narration}");
            }
        }

        [System.Serializable]
        class Answer { public int choice; public string strategy; public string narration; public string speak; public string source; public string provider; }

        // ------------------------------------------------------------------ what the Director may do

        List<(string id, string summary)> Choices()
        {
            var list = new List<(string, string)>();
            var focus = party.Active;
            list.Add(("stay", $"Stay on {focus.Current.Name} ({Doing(party.ActiveIndex)})"));
            for (int i = 0; i < 3; i++)
                if (i != party.ActiveIndex)
                    list.Add(($"follow_{party.members[i].Current.Name}", $"Cut to {party.members[i].Current.Name} ({Doing(i)})"));
            if (StoryDirector.DirectorTwists && director.CanTwist(out _))
            {
                for (int k = 0; k < StoryTwists.Blockable.Length; k++)
                    if (!director.IsObstructed(StoryTwists.Blockable[k].route))
                        list.Add(($"twist_route_{k}", "Twist: " + StoryTwists.Blockable[k].label));
                var gear = director.Item(StoryIds.Gear);
                if (gear != null && !gear.Consumed && gear.Holder == null) list.Add(("twist_wave", "Twist: a wave carries the brass gear away"));
            }
            return list;
        }

        string Doing(int i)
        {
            var a = party.members[i].GetComponent<CharacterActions>();
            if (a != null && a.Busy) return a.CurrentLabel.ToLowerInvariant();
            var pl = party.Planner(i);
            return pl != null ? OffScript.UI.Guidance.Objective(pl.Strategy, i).ToLowerInvariant() : "on the move";
        }

        void Apply(string id, List<(string id, string summary)> offered)
        {
            if (!offered.Exists(c => c.id == id)) return;
            if (id.StartsWith("follow_"))
            {
                string name = id.Substring(7);
                for (int i = 0; i < 3; i++)
                    if (party.members[i].Current.Name == name && i != party.ActiveIndex) party.SwitchTo(i);
            }
            else if (id.StartsWith("twist_route_") && int.TryParse(id.Substring(12), out int k)) StoryTwists.BlockRoute(k);
            else if (id == "twist_wave") StoryTwists.WashGearAway();
        }

        string Request(List<(string id, string summary)> choices)
        {
            var d = director;
            var sb = new StringBuilder("{");
            sb.Append($"\"time_seconds\":{d.Now.ToString("0", CultureInfo.InvariantCulture)},");
            sb.Append($"\"language\":\"{OffScript.Core.GameSettings.LanguageCode}\",");
            var storm = OffScript.Environment.StormController.Instance;
            sb.Append($"\"storm\":{Q(storm != null ? storm.PhaseName : "")},");
            sb.Append($"\"focus\":{Q(party.Active.Current.Name)},");
            var beats = StoryBeats.All.Where(b => d.Beats.ContainsKey(b.id)).Select(b => b.title).Take(12);
            sb.Append($"\"story\":[{string.Join(",", beats.Select(Q))}],");
            var recent = d.Events.Where(e => e.Kind != "arrived" && e.Kind != "action_started" && e.Kind != "run_started")
                                 .Reverse().Take(8).Reverse().Select(e => $"[{e.Time:0}s] {e.Text}");
            sb.Append($"\"recent\":[{string.Join(",", recent.Select(Q))}],");
            sb.Append("\"characters\":[");
            for (int i = 0; i < 3; i++)
            {
                var place = d.PlaceOf(i);
                if (i > 0) sb.Append(',');
                sb.Append($"{{\"name\":{Q(party.members[i].Current.Name)},\"place\":{Q(place != null ? IslandLayout.GetPlace(place).Name : "on the move")},\"doing\":{Q(Doing(i))}}}");
            }
            sb.Append("],\"choices\":[");
            sb.Append(string.Join(",", choices.Select(c => $"{{\"strategy\":{Q(c.id)},\"summary\":{Q(c.summary)}}}")));
            sb.Append("]}");
            return sb.ToString();
        }

        static string Q(string s)
        {
            var b = new StringBuilder("\"");
            foreach (char c in (s ?? "").Length > 230 ? s.Substring(0, 230) : s ?? "")
            {
                if (c == '"') b.Append("\\\""); else if (c == '\\') b.Append("\\\\");
                else if (c < 0x20) b.Append(' '); else b.Append(c);
            }
            return b.Append('"').ToString();
        }
    }
}
