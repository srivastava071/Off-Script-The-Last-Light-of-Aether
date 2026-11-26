using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OffScript.Brains;
using OffScript.Story;
using UnityEngine;
using UnityEngine.Networking;

namespace OffScript.Core
{
    /// <summary>
    /// Learning and evaluation (Phase 11). At the start of a run it asks the Brain's team journal for lessons (kept
    /// ones, plus one to test in Watch Mode). At the ending it writes a full record of the run — ending, times, beats,
    /// each explorer's work, waits, decisions and lessons, LLM and radio use — posts it to the journal (which judges the
    /// tested lesson and finds new ones) and keeps a local copy. Command line for experiments: -runTag name, -learn,
    /// -noLLM, -quitAtEnd.
    /// </summary>
    public class RunRecorder : MonoBehaviour
    {
        public Party party;
        public StoryDirector director;

        public static string Tag = "";
        public static bool Learn;          // apply lessons (and test one in Watch Mode)
        public static bool NoLearn;        // -noLearn: no lessons at all (baselines)
        public static bool QuitAtEnd;
        public static string LastSaved { get; private set; }
        public static string LastVerdict { get; private set; }

        string _runId, _testing, _started;
        float _realStart, _frames;
        bool _written;
        readonly float[] _distance = new float[3];
        readonly Vector3[] _last = new Vector3[3];
        bool _init;

        public static void ReadArgs(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-runTag" && i + 1 < args.Length) Tag = args[i + 1];
                if (args[i] == "-learn") Learn = true;
                if (args[i] == "-noLearn") NoLearn = true;
                if (args[i] == "-quitAtEnd") QuitAtEnd = true;
                if (args[i] == "-noLLM") BrainClient.UseLLM = false;
            }
        }

        void Start()
        {
            _runId = System.DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Random.Range(1000, 9999);
            _started = System.DateTime.UtcNow.ToString("o");
            foreach (var l in ScriptedBrain.Lessons) l.Clear();
            if (director != null) director.EndingReached += OnEnding;
            StartCoroutine(FetchPlan());
        }

        void OnDestroy() { if (director != null) director.EndingReached -= OnEnding; }

        void Update()
        {
            if (director == null || !director.Started || director.Ended) return;
            if (_realStart == 0) _realStart = Time.unscaledTime;
            _frames++;
            for (int i = 0; i < 3; i++)
            {
                var p = party.members[i].transform.position;
                if (_init) { var d = p - _last[i]; d.y = 0; if (d.magnitude < 20f) _distance[i] += d.magnitude; }
                _last[i] = p;
            }
            _init = true;
        }

        // ------------------------------------------------------------------ lessons for this run

        IEnumerator FetchPlan()
        {
            // wait for the Brain's health check (it starts with the party)
            float until = Time.unscaledTime + 6f;
            while (!BrainClient.Online && Time.unscaledTime < until) yield return null;
            bool learn = !NoLearn && (Learn || GameSettings.Learning);
            if (!BrainClient.Online || !learn) yield break;
            bool watch = GameSession.Mode == GameMode.Watch;
            string url = $"{BrainClient.Url}/journal/plan?test={(watch && (Learn || GameSettings.Learning) ? 1 : 0)}&tag={UnityWebRequest.EscapeURL(Tag)}";
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = 5;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) yield break;
                var plan = JsonUtility.FromJson<Plan>(req.downloadHandler.text);
                if (plan?.lessons == null) yield break;
                foreach (var l in plan.lessons)
                {
                    int who = System.Array.FindIndex(OffScript.Characters.CharacterBody.Profiles, p => p.Name == l.character);
                    if (who < 0) continue;
                    ScriptedBrain.Lessons[who].Add(l);
                    if (l.status == "testing") _testing = l.id;
                }
                Debug.Log($"[Journal] {plan.lessons.Length} lesson(s) this run{(_testing != null ? ", testing " + _testing : "")}");
            }
        }

        [System.Serializable] class Plan { public ScriptedBrain.Lesson[] lessons; }

        /// <summary>Kept lessons of one explorer, as text for the LLM's Perception.</summary>
        public static string[] LessonTexts(int who) => ScriptedBrain.Lessons[who].Where(l => l.status == "kept").Select(l => l.text).ToArray();

        // ------------------------------------------------------------------ the record

        void OnEnding() => StartCoroutine(WriteRecord());

        IEnumerator WriteRecord()
        {
            if (_written) yield break;
            _written = true;
            yield return new WaitForSecondsRealtime(0.3f);
            for (int i = 0; i < 3; i++) party.Planner(i)?.CloseWaits();
            string json = Build();
            try
            {
                string dir = Path.Combine(Application.persistentDataPath, "runs");
                Directory.CreateDirectory(dir);
                LastSaved = Path.Combine(dir, _runId + ".json");
                File.WriteAllText(LastSaved, json);
            }
            catch (System.Exception e) { Debug.LogWarning("[Journal] couldn't save the run locally: " + e.Message); }

            if (BrainClient.Online)
                using (var req = new UnityWebRequest(BrainClient.Url + "/runs", "POST"))
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = 10;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        var r = JsonUtility.FromJson<Saved>(req.downloadHandler.text);
                        LastVerdict = r.verdict;
                        Debug.Log($"[Journal] run {_runId} saved · {r.verdict} · {r.new_lessons} new lesson(s)");
                    }
                    else Debug.LogWarning("[Journal] couldn't send the run: " + req.error);
                }
            if (QuitAtEnd && FindFirstObjectByType<RunProfiler>() == null)
            {
                yield return new WaitForSecondsRealtime(1f);
                Application.Quit();
            }
        }

        [System.Serializable] class Saved { public string id; public string verdict; public int new_lessons; }

        string Build()
        {
            var d = director;
            var sb = new StringBuilder("{");
            void S(string k, string v) => sb.Append(Q(k)).Append(':').Append(Q(v)).Append(',');
            void N(string k, float v) => sb.Append(Q(k)).Append(':').Append(v.ToString("0.##", CultureInfo.InvariantCulture)).Append(',');
            void B(string k, bool v) => sb.Append(Q(k)).Append(':').Append(v ? "true" : "false").Append(',');
            S("run_id", _runId);
            S("started", _started);
            S("tag", Tag);
            S("mode", d.Mode == GameMode.Watch ? "watch" : "game");
            S("player", d.Mode == GameMode.Watch ? "" : party.members[GameSession.PlayerCharacter].Current.Name);
            S("brain", !BrainClient.Online ? "offline" : !BrainClient.UseLLM ? "rules" : BrainClient.Mode);
            B("learning", !NoLearn && (Learn || GameSettings.Learning));
            S("ending", d.Ending.ToString());
            S("ending_title", d.EndingTitle ?? "");
            N("story_seconds", d.Now);
            N("real_seconds", Time.unscaledTime - _realStart);
            N("avg_fps", _frames / Mathf.Max(1f, Time.unscaledTime - _realStart));
            N("twists", d.TwistsUsed);
            sb.Append("\"temple_routes\":{").Append(string.Join(",", Enumerable.Range(0, 3).Select(i =>
                $"{Q(party.members[i].Current.Name)}:{(d.TempleRoute[i] != null ? Q(d.TempleRoute[i]) : "null")}"))).Append("},");
            S("gate_opened_by", d.GateOpenedBy >= 0 ? party.members[d.GateOpenedBy].Current.Name : "");
            S("crystal_taken_by", d.CrystalTakenBy >= 0 ? party.members[d.CrystalTakenBy].Current.Name : "");
            N("director_calls", DirectorBrain.Instance != null ? DirectorBrain.Instance.Calls : 0);
            N("radio_messages", party.Radio.Count(l => l.Who.StartsWith("You")));
            sb.Append("\"objectives\":{").Append(string.Join(",", d.Objectives.Select(o => $"{Q(o.Id)}:{(o.Done == true ? "true" : "false")}"))).Append("},");
            sb.Append("\"beats\":[").Append(string.Join(",", d.Beats.OrderBy(b => b.Value).Select(b => $"{{\"id\":{Q(b.Key)},\"time\":{b.Value.ToString("0.#", CultureInfo.InvariantCulture)}}}"))).Append("],");
            sb.Append("\"events\":[").Append(string.Join(",", d.Events.Where(e => e.Kind != "arrived" && e.Kind != "action_started").Take(300)
                .Select(e => $"{{\"time\":{e.Time.ToString("0.#", CultureInfo.InvariantCulture)},\"kind\":{Q(e.Kind)},\"actor\":{e.Actor},\"text\":{Q(e.Text)}}}"))).Append("],");
            sb.Append("\"lessons_testing\":").Append(_testing != null ? Q(_testing) : "null").Append(',');
            sb.Append("\"characters\":[");
            for (int i = 0; i < 3; i++)
            {
                var m = party.members[i];
                var pl = party.Planner(i);
                var llm = m.GetComponent<LlmBrain>();
                if (i > 0) sb.Append(',');
                sb.Append('{');
                S("name", m.Current.Name);
                N("distance", _distance[i]);
                N("deeds", d.Events.Count(e => e.Actor == i && e.Kind is "bridge_repaired" or "route_discovered" or "traps_marked" or "mechanism_repaired"
                    or "symbols_decoded" or "gate_opened" or "crystal_installed" or "lighthouse_repaired" or "lighthouse_activated" or "route_cleared"));
                N("snares", d.Events.Count(e => e.Actor == i && e.Kind == "trap_sprung"));
                B("trapped", d.IsTrapped(i));
                N("llm_asks", llm != null ? llm.Asks : 0);
                N("llm_overrides", llm != null ? llm.Overrides : 0);
                sb.Append("\"lessons_applied\":[").Append(string.Join(",", (pl != null ? pl.LessonsApplied : new System.Collections.Generic.HashSet<string>()).Select(Q))).Append("],");
                sb.Append("\"waits\":[");
                if (pl != null)
                    sb.Append(string.Join(",", pl.Waits.Select(w =>
                        $"{{\"strategy\":{Q(w.strategy)},\"place\":{Q(w.place)},\"start\":{w.start.ToString("0.#", CultureInfo.InvariantCulture)},\"end\":{w.end.ToString("0.#", CultureInfo.InvariantCulture)}," +
                        $"\"alternatives\":[{string.Join(",", w.alternatives.Select(a => $"{{\"strategy\":{Q(a.strategy)},\"summary\":{Q(a.summary)}}}"))}]}}")));
                sb.Append("]}");
            }
            sb.Append("]}");
            return sb.ToString();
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
