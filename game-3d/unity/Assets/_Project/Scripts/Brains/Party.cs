using System.Collections;
using System.Collections.Generic;
using OffScript.Characters;
using OffScript.Story;
using OffScript.World;
using Unity.Cinemachine;
using UnityEngine;

namespace OffScript.Brains
{
    /// <summary>
    /// The three explorers as a team: who the player controls, the GTA-style switch (the camera rises into the sky,
    /// flies across the island and drops onto the other character), orders to the other two, and the radio log.
    /// </summary>
    public class Party : MonoBehaviour
    {
        public static Party Instance { get; private set; }

        public CharacterBody[] members;
        public PlayerBrain player;
        public CinemachineCamera followCam;
        public CinemachineCamera skyCam;
        public CinemachineBrain cameraBrain;
        public int startIndex;

        [Header("Sky switch")]
        public float riseHeight = 110f;
        public float riseSeconds = 1.1f;
        public float crossSeconds = 1.3f;
        public float dropSeconds = 1.1f;

        public int ActiveIndex { get; private set; } = -1;
        public CharacterBody Active => ActiveIndex >= 0 ? members[ActiveIndex] : null;
        public bool Switching { get; private set; }

        public struct RadioLine { public float Time; public string Who; public Color Color; public string Text; public bool Voiced; }
        public readonly List<RadioLine> Radio = new List<RadioLine>();
        public event System.Action<RadioLine> RadioSpoke;

        CinemachineThirdPersonFollow _tpf;
        float _baseFov, _fovKick;

        /// <summary>Running fast widens the view a little, so the speed reads on screen.</summary>
        void LateUpdate()
        {
            if (Active == null) return;
            float target = Active.IsSprinting && Active.PlayerControlled ? 1f : 0f;
            _fovKick = Mathf.MoveTowards(_fovKick, target, Time.unscaledDeltaTime * (target > _fovKick ? 2.5f : 1.5f));
            var lens = followCam.Lens;
            lens.FieldOfView = _baseFov + 10f * Mathf.SmoothStep(0, 1, _fovKick);
            followCam.Lens = lens;
        }

        public AiBrain Ai(int i) => members[i].GetComponent<AiBrain>();

        void Awake()
        {
            Instance = this;
            _tpf = followCam.GetComponent<CinemachineThirdPersonFollow>();
            _baseFov = followCam.Lens.FieldOfView;
            foreach (var m in members) m.GetComponent<AiBrain>().Say = Say;
            // Phase 9: each explorer can ask the LLM Brain what to do (it only picks among its rules' options)
            foreach (var m in members)
                if (m.GetComponent<ScriptedBrain>() != null && m.GetComponent<LlmBrain>() == null) m.gameObject.AddComponent<LlmBrain>().body = m;
        }

        /// <summary>A story run is going on (teammates follow their own plans instead of the player).</summary>
        public bool StoryMode => StoryDirector.Instance != null;
        public bool WatchMode => StoryMode && GameSession.Mode == GameMode.Watch;
        public ScriptedBrain Planner(int i) => members[i].GetComponent<ScriptedBrain>();

        void Start()
        {
            if (StoryMode) StartCoroutine(BrainHealth());
            int first = StoryMode ? GameSession.PlayerCharacter : startIndex;
            SetActive(first, instant: true);
            if (WatchMode) { player.Commanding = false; return; }
            // Outside a story run, everyone else starts by following the player around the harbour.
            if (!StoryMode)
                for (int i = 0; i < members.Length; i++)
                    if (i != ActiveIndex) Ai(i).FollowPlayer(Active, FormationOffset(i));
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        IEnumerator BrainHealth()
        {
            while (true)
            {
                yield return BrainClient.Health();
                yield return new WaitForSecondsRealtime(BrainClient.Online ? 30f : 15f);
            }
        }

        Vector3 FormationOffset(int i) => i == (ActiveIndex + 1) % members.Length ? new Vector3(-2.5f, 0, -3f) : new Vector3(2.5f, 0, -3.5f);

        void SetActive(int index, bool instant)
        {
            var previous = Active;
            ActiveIndex = index;
            for (int i = 0; i < members.Length; i++)
            {
                var ai = Ai(i);
                ai.Active = i != index || WatchMode;      // in Watch Mode everyone runs on their own
                members[i].CameraFollow = i == index ? _tpf : null;
                members[i].PlayerControlled = i == index && !WatchMode;
                if (i != index) members[i].Command = default;
            }
            // GTA rule: the character you leave stays where you left them — or, in a story run, carries on with their plan.
            if (previous != null && previous != Active)
            {
                if (StoryMode) { var pl = previous.GetComponent<ScriptedBrain>(); if (pl) pl.Suspended = false; }
                else previous.GetComponent<AiBrain>().Wait();
            }
            // Anyone following the old leader now follows the new one.
            for (int i = 0; i < members.Length; i++)
                if (i != index && Ai(i).Order == OrderKind.Follow) Ai(i).FollowPlayer(Active, FormationOffset(i));
            player.SetBody(Active, keepView: false);
            followCam.Follow = Active.cameraRoot;
            if (instant) followCam.PreviousStateIsValid = false;
        }

        /// <summary>Leaving the main menu: take the chosen character (or hand everyone to their plans in Watch Mode).</summary>
        public void BeginRun()
        {
            SetActive(GameSession.PlayerCharacter, instant: true);
            player.Commanding = !WatchMode;
            player.InputEnabled = true;
        }

        /// <summary>Switch the player to another character (with the sky camera unless instant).</summary>
        public void SwitchTo(int index, bool instant = false)
        {
            if (index == ActiveIndex || index < 0 || index >= members.Length || Switching) return;
            if (instant || skyCam == null) { SetActive(index, true); return; }
            StartCoroutine(SkySwitch(index));
        }

        IEnumerator SkySwitch(int index)
        {
            Switching = true;
            player.InputEnabled = false;
            Active.Command = default;
            var from = Active.transform.position;
            var to = members[index].transform.position;
            var blend = cameraBrain.DefaultBlend;
            cameraBrain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, riseSeconds);

            // 1. Rise: the sky camera hangs high above the current character, looking down; the brain blends up to it.
            Vector3 Above(Vector3 p) => p + Vector3.up * riseHeight + Vector3.back * 25f;
            skyCam.transform.SetPositionAndRotation(Above(from), Quaternion.LookRotation(from - Above(from)));
            SetPriority(skyCam, 50);
            yield return new WaitForSeconds(riseSeconds);

            // 2. Cross the island to above the other character.
            float t = 0;
            while (t < 1)
            {
                t += Time.deltaTime / crossSeconds;
                float k = Mathf.SmoothStep(0, 1, t);
                var focus = Vector3.Lerp(from, to, k);
                var pos = Above(focus) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 40f;
                skyCam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(focus - pos));
                yield return null;
            }

            // 3. Take over the new character and drop down behind them.
            SetActive(index, instant: false);
            followCam.PreviousStateIsValid = false;
            cameraBrain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, dropSeconds);
            SetPriority(skyCam, 0);
            yield return new WaitForSeconds(dropSeconds);

            cameraBrain.DefaultBlend = blend;
            player.InputEnabled = true;
            Switching = false;
        }

        static void SetPriority(CinemachineCamera cam, int value)
        {
            var p = cam.Priority;
            p.Enabled = true;
            p.Value = value;
            cam.Priority = p;
        }

        // ------------------------------------------------------------------ orders and radio

        /// <summary>Radio orders override a teammate's own plan until "carry on" (2D: follow_orders).</summary>
        void TakeOver(int who) { var pl = Planner(who); if (pl) pl.Suspended = true; Ai(who).Quiet = false; }

        public void OrderCarryOn(int who, bool speak = true)
        {
            if (who == ActiveIndex && !WatchMode) return;
            var pl = Planner(who);
            if (pl) pl.Suspended = false;
            if (speak) Say(members[who], "Back to my own plan.");
        }

        public void OrderGoTo(int who, string placeId)
        {
            if (who == ActiveIndex || WatchMode) return;
            TakeOver(who);
            var place = IslandLayout.GetPlace(placeId);
            var spot = AiBrain.Approach(placeId) + Spread(who);
            Ai(who).GoTo(spot, place.Name);
        }

        public void OrderFollow(int who, bool speak = true)
        {
            if (who == ActiveIndex || WatchMode) return;
            TakeOver(who);
            Ai(who).FollowPlayer(Active, FormationOffset(who));
            if (speak) Say(members[who], "Right behind you.");
        }

        public void OrderWait(int who, bool speak = true)
        {
            if (who == ActiveIndex || WatchMode) return;
            TakeOver(who);
            Ai(who).Wait(speak ? "I'll wait here." : null);
        }

        Vector3 Spread(int who) => new Vector3((who - 1) * 2.2f, 0, (who % 2) * 1.8f);

        /// <summary>A radio line with an explicit speaker ("" for narration coloured by who it is about).</summary>
        public void SayRaw(string who, Color color, string text)
        {
            var line = new RadioLine { Time = Time.unscaledTime, Who = who, Color = color, Text = text };
            Radio.Add(line);
            if (Radio.Count > 30) Radio.RemoveAt(0);
            RadioSpoke?.Invoke(line);
            Debug.Log($"[Radio] {(who.Length > 0 ? who + ": " : "")}{text}");
        }

        /// <param name="voiced">The line is already being spoken elsewhere (a Hindi reply, a chat), so "All radio" skips it.</param>
        public void Say(CharacterBody who, string text) => Say(who, text, false);

        public void Say(CharacterBody who, string text, bool voiced)
        {
            var line = new RadioLine { Time = Time.unscaledTime, Who = who.Current.Name, Color = who.Current.Color, Text = text, Voiced = voiced };
            Radio.Add(line);
            if (Radio.Count > 30) Radio.RemoveAt(0);
            RadioSpoke?.Invoke(line);
            Debug.Log($"[Radio] {line.Who}: {text}");
        }
    }
}
