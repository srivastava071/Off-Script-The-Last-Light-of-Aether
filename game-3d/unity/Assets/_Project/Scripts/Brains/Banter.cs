using System.Collections;
using System.Linq;
using System.Text;
using OffScript.Characters;
using OffScript.Core;
using OffScript.Story;
using OffScript.UI;
using OffScript.World;
using UnityEngine;
using UnityEngine.Networking;

namespace OffScript.Brains
{
    /// <summary>
    /// Teammates chat when they meet: when two explorers the player isn't controlling come within a few metres of each
    /// other, one says a short line and the other answers. With the Brain, the lines come from /banter, written from
    /// what each of them believes (never the true world state); without it, from a few lines chosen by the story's
    /// state. Chats are rare (one every 40 s at most, each pair at most every two minutes, ten per run), never during
    /// the radio, cutscenes or menus, and never in batch runs, so they don't spend the LLM budget meant for decisions.
    /// </summary>
    public class Banter : MonoBehaviour
    {
        public Party party;
        public StoryDirector director;

        public float meetDistance = 7f;
        public float minGapSeconds = 40f;
        public float pairGapSeconds = 120f;
        public int maxPerRun = 10;

        public int Chats { get; private set; }
        public static Banter Instance { get; private set; }

        float _last = -999f, _nextCheck;
        readonly float[,] _pairLast = new float[3, 3];
        bool _busy;

        void Awake()
        {
            Instance = this;
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) _pairLast[i, j] = -999f;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        bool Quiet() => !GameSettings.Chatter || Application.isBatchMode || party == null || director == null ||
                        !director.Started || director.Ended || GameSession.InMenu || GameMenus.MenuOpen || Cutscenes.Playing ||
                        RadioChat.Open || RadioChat.Recording || StoryHUD.EndingShown || party.Switching;

        bool Npc(int i) => party.WatchMode || i != party.ActiveIndex;

        void Update()
        {
            if (_busy || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.5f;
            if (Quiet() || Chats >= maxPerRun || Time.unscaledTime - _last < minGapSeconds || director.Now < 20f) return;

            int bestA = -1, bestB = -1;
            float best = meetDistance;
            for (int a = 0; a < 3; a++)
                for (int b = a + 1; b < 3; b++)
                {
                    if (!Npc(a) || !Npc(b) || director.IsTrapped(a) || director.IsTrapped(b)) continue;
                    if (Time.unscaledTime - _pairLast[a, b] < pairGapSeconds) continue;
                    var d = party.members[a].transform.position - party.members[b].transform.position;
                    d.y = 0;
                    if (d.magnitude < best) { best = d.magnitude; bestA = a; bestB = b; }
                }
            if (bestA < 0) return;
            // the one who has been busier opens the conversation, for a bit of variety
            if (Random.value < 0.5f) (bestA, bestB) = (bestB, bestA);
            StartCoroutine(Chat(bestA, bestB));
        }

        /// <summary>Start a chat between two explorers now (tests).</summary>
        public void ChatNow(int a, int b) { if (!_busy) StartCoroutine(Chat(a, b)); }

        IEnumerator Chat(int a, int b)
        {
            _busy = true;
            _last = Time.unscaledTime;
            _pairLast[Mathf.Min(a, b), Mathf.Max(a, b)] = Time.unscaledTime;
            Chats++;
            string lineA = null, lineB = null, speakA = null, speakB = null, source = "local";

            var la = party.members[a].GetComponent<LlmBrain>();
            var lb = party.members[b].GetComponent<LlmBrain>();
            if (BrainClient.Online && BrainClient.UseLLM && la != null && lb != null)
            {
                using (var req = new UnityWebRequest(BrainClient.Url + "/banter", "POST"))
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(Request(a, b, la, lb)));
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = 9;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        var r = JsonUtility.FromJson<Answer>(req.downloadHandler.text);
                        if (r != null && !string.IsNullOrEmpty(r.a_line) && !string.IsNullOrEmpty(r.b_line))
                        {
                            lineA = r.a_line; lineB = r.b_line; speakA = r.a_speak; speakB = r.b_speak; source = r.source;
                        }
                    }
                }
            }
            if (lineA == null) (lineA, lineB) = Local();

            // things may have changed while the Brain was answering
            if (Quiet()) { _busy = false; yield break; }
            var A = party.members[a];
            var B = party.members[b];
            Debug.Log($"[Chat] {A.Current.Name}: {lineA} / {B.Current.Name}: {lineB} ({source})");
            party.Say(A, lineA, voiced: true);
            OffScript.Audio.VoicePlayer.Chat(A.Current.Name, lineA, speakA);
            yield return new WaitForSecondsRealtime(Mathf.Clamp(lineA.Length * 0.06f, 1.6f, 4.5f));
            if (!Quiet())
            {
                party.Say(B, lineB, voiced: true);
                OffScript.Audio.VoicePlayer.Chat(B.Current.Name, lineB, speakB);
            }
            _busy = false;
        }

        [System.Serializable]
        class Answer { public string a_line; public string b_line; public string a_speak; public string b_speak; public string source; }

        string Doing(int i)
        {
            var acts = party.members[i].GetComponent<CharacterActions>();
            return acts != null && acts.Busy ? acts.CurrentLabel.ToLowerInvariant() : "on the move";
        }

        string Request(int a, int b, LlmBrain la, LlmBrain lb)
        {
            string place = director.PlaceOf(a) is string p ? IslandLayout.GetPlace(p).Name : "";
            var recent = director.Events.Where(e => e.Kind != "arrived" && e.Kind != "action_started" && e.Kind != "run_started")
                                        .Reverse().Take(4).Reverse().Select(e => Q($"[{e.Time:0}s] {e.Text}"));
            return "{" + $"\"place\":{Q(place)},\"language\":{Q(GameSettings.LanguageCode)},\"recent\":[{string.Join(",", recent)}]," +
                   $"\"a\":{la.BanterSide(Doing(a))},\"b\":{lb.BanterSide(Doing(b))}" + "}";
        }

        /// <summary>Without the Brain: a line pair that fits the story's state (things all three can see).</summary>
        (string, string) Local()
        {
            var d = director;
            var crystal = d.Item(StoryIds.Crystal);
            string[][] pairs =
                d.GateOpen && !d.Flooded && !d.CrystalInstalled && (crystal == null || crystal.Holder == null)
                    ? new[] { new[] { "The chamber is filling with water!", "Then we move. Now." }, new[] { "Hear that? The sea is coming in.", "Grab the crystal and run." } }
                : crystal != null && crystal.Holder != null && !d.CrystalInstalled
                    ? new[] { new[] { "Get that crystal to the lighthouse!", "Running. Cover me." }, new[] { "Careful with the crystal.", "I won't drop it, promise." } }
                : !d.BridgeOpen
                    ? new[] { new[] { "Is that bridge going to hold?", "With enough timber, it will." }, new[] { "We need a way across the ravine.", "One plank at a time." } }
                : !d.GateOpen
                    ? new[] { new[] { "That temple door won't open by itself.", "Gear, symbols, lever. We'll crack it." }, new[] { "Anyone figured out those symbols?", "Not yet, but we're close." } }
                : !d.LighthouseOperational
                    ? new[] { new[] { "Is the lamp ready for the crystal?", "Not yet, it still needs fixing." }, new[] { "The beacon is our only chance.", "Then let's not waste a second." } }
                    : new[] { new[] { "Storm's getting closer.", "Then we work faster." }, new[] { "Good to see you in one piece.", "Same to you. Keep going." } };
            var pick = pairs[Chats % pairs.Length];
            return (pick[0], pick[1]);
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
