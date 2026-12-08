using System.Collections;
using OffScript.Audio;
using OffScript.Brains;
using OffScript.Story;
using OffScript.World;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OffScript.UI
{
    /// <summary>
    /// The opening (before the storm clock starts) and the ending shots (before the report), letterboxed, with captions.
    /// Shots are camera moves of the menu camera (Cinemachine blends in and out of them); any key or click skips.
    /// </summary>
    public class Cutscenes : MonoBehaviour
    {
        public Party party;
        public StoryDirector director;
        public CinemachineCamera cam;

        public static bool Playing { get; private set; }
        /// <summary>True once the ending shots are over (or skipped): the report may show.</summary>
        public static bool EndingDone { get; private set; }

        RectTransform _top, _bottom;
        Text _caption, _skip;
        CanvasGroup _captionGroup, _root;
        bool _skipRequested;
        Coroutine _running;

        // Built in Awake, not Start: when a run starts straight into the island (Play again, F7, -play) the opening is
        // requested in the same frame the component is added, before Start would have run.
        void Awake()
        {
            EndingDone = false;
            var canvas = UIKit.Canvas(transform, "CutsceneCanvas", 190);
            _root = canvas.gameObject.AddComponent<CanvasGroup>();
            _root.alpha = 0;
            _root.blocksRaycasts = false;
            _top = Bar(canvas, new Vector2(0.5f, 1));
            _bottom = Bar(canvas, new Vector2(0.5f, 0));
            var cap = UIKit.Rect(canvas, "Caption", new Vector2(0.5f, 0), new Vector2(0, 150), new Vector2(1600, 120));
            _captionGroup = cap.gameObject.AddComponent<CanvasGroup>();
            _caption = UIKit.Label(cap, "", 40, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1600, 120), UIKit.TitleFont);
            _skip = UIKit.Label(canvas, "any key to skip", 18, TextAnchor.LowerRight, new Vector2(1, 0), new Vector2(-40, 30), new Vector2(400, 30), null, UIKit.Muted);
            _skip.rectTransform.pivot = new Vector2(1, 0);
        }

        void Start()
        {
            if (director != null) director.EndingReached += OnEnding;   // director is assigned right after AddComponent
        }

        void OnDestroy()
        {
            if (director != null) director.EndingReached -= OnEnding;
            Playing = false;
        }

        RectTransform Bar(RectTransform canvas, Vector2 anchor)
        {
            var rt = UIKit.Rect(canvas, "Bar", anchor, Vector2.zero, new Vector2(4000, 0), anchor);
            rt.gameObject.AddComponent<Image>().color = Color.black;
            return rt;
        }

        void Update()
        {
            if (!Playing) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if ((kb != null && kb.anyKey.wasPressedThisFrame) || (mouse != null && mouse.leftButton.wasPressedThisFrame))
            {
                _skipRequested = true;
                if (kb != null && kb.escapeKey.wasPressedThisFrame) GameMenus.ConsumeEscape();
            }
        }

        // ------------------------------------------------------------------ opening

        /// <summary>Plays the opening, then calls done (which starts the story clock).</summary>
        public void Intro(System.Action done)
        {
            if (_running != null) StopCoroutine(_running);
            _running = StartCoroutine(IntroRoutine(done));
        }

        IEnumerator IntroRoutine(System.Action done)
        {
            Begin();
            party.player.InputEnabled = false;
            Vector3 P(string id, float y = 0) { var xz = IslandLayout.GetPlace(id).XZ; var w = IslandLayout.ToWorld(xz, 0); w.y = OffScript.Characters.CharacterBody.GroundHeight(w) + y; return w; }
            var harbour = P(IslandLayout.Harbour, 2);
            var lighthouse = P(IslandLayout.Lighthouse, 22);
            var bridge = P(IslandLayout.Bridge, 4);
            var temple = P(IslandLayout.Temple, 6);
            var hero = party.Active.transform.position + Vector3.up * 1.6f;

            // 1. from the sea toward the harbour
            yield return Shot("Aether. The last evening before the storm.", 4.2f,
                harbour + new Vector3(-150, 30, -80), harbour + new Vector3(-55, 12, -30), harbour + new Vector3(30, 0, 20), harbour);
            // 2. the dark lighthouse on its cliff
            if (!_skipRequested)
                yield return Shot("Its lighthouse has gone dark.", 3.6f,
                    lighthouse + new Vector3(60, -6, -70), lighthouse + new Vector3(38, -10, -42), lighthouse, lighthouse + Vector3.down * 4);
            // 3. over the broken bridge to the temple
            if (!_skipRequested)
                yield return Shot("The Sun Crystal that lit it lies in a temple beyond the broken bridge.", 4.2f,
                    bridge + new Vector3(-50, 25, -40), bridge + new Vector3(10, 18, -20), temple, temple + Vector3.up * 2);
            // 4. down onto the explorer
            if (!_skipRequested)
                yield return Shot(director.Mode == GameMode.Game ? $"Ten minutes until the storm. You are {party.Active.Current.Name}." : "Ten minutes until the storm.", 3.2f,
                    hero + new Vector3(0, 40, -40), hero + new Vector3(0, 4, -7), hero + Vector3.forward * 10, hero);
            yield return End();
            party.player.InputEnabled = true;
            done?.Invoke();
            _running = null;
        }

        // ------------------------------------------------------------------ ending

        void OnEnding()
        {
            if (_running != null) StopCoroutine(_running);
            _running = StartCoroutine(EndingRoutine());
        }

        IEnumerator EndingRoutine()
        {
            yield return new WaitForSeconds(1.2f);           // let the moment happen in the player's own view first
            Begin();
            party.player.InputEnabled = false;
            bool won = director.Ending != Ending.LastStorm;
            var lh = IslandLayout.ToWorld(IslandLayout.GetPlace(IslandLayout.Lighthouse).XZ, 0);
            lh.y = OffScript.Characters.CharacterBody.GroundHeight(lh) + 24;
            // a slow arc round the lighthouse: lit and sweeping the island with its beam, or dark under the lightning
            var storm = OffScript.Environment.StormController.Instance;
            float t = 0, dur = won ? 7f : 6f, nextFlash = 1.2f;
            _caption.text = director.EndingTitle;
            while (t < dur && !_skipRequested)
            {
                t += Time.unscaledDeltaTime;
                float a = Mathf.Lerp(200, 290, t / dur) * Mathf.Deg2Rad;
                float r = won ? 70 : 55;
                var pos = lh + new Vector3(Mathf.Cos(a) * r, (won ? 6 : -4) + t * 1.5f, Mathf.Sin(a) * r);
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lh + Vector3.up * 2 - pos));
                Bars(Mathf.Clamp01(t * 2));
                if (!won && storm != null && t > nextFlash) { storm.TriggerLightning(); nextFlash = t + 1.6f + Random.value * 1.5f; }
                Caption(t, dur);
                yield return null;
            }
            EndingDone = true;
            // the report covers the screen; keep the shot behind it
            while (_root.alpha > 0) { _root.alpha -= Time.unscaledDeltaTime * 2; yield return null; }
            Playing = false;
            _running = null;
        }

        // ------------------------------------------------------------------ helpers

        void Begin()
        {
            Playing = true;
            _skipRequested = false;
            SetPriority(250);
            _root.alpha = 1;
        }

        IEnumerator End()
        {
            SetPriority(0);                                   // Cinemachine blends back to the follow camera
            float k = 1;
            while (k > 0) { k -= Time.unscaledDeltaTime * 1.5f; Bars(k); _captionGroup.alpha = Mathf.Min(_captionGroup.alpha, k); yield return null; }
            _root.alpha = 0;
            Playing = false;
        }

        IEnumerator Shot(string caption, float dur, Vector3 from, Vector3 to, Vector3 lookFrom, Vector3 lookTo)
        {
            _caption.text = caption;
            float t = 0;
            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(lookFrom - from));
            cam.PreviousStateIsValid = false;
            while (t < dur && !_skipRequested)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0, 1, t / dur);
                var pos = Vector3.Lerp(from, to, k);
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.Lerp(lookFrom, lookTo, k) - pos));
                Bars(Mathf.Clamp01(t * 2));
                Caption(t, dur);
                yield return null;
            }
        }

        void Caption(float t, float dur) => _captionGroup.alpha = Mathf.Clamp01(Mathf.Min((t - 0.3f) * 2.5f, (dur - t) * 2.5f));

        void Bars(float k)
        {
            float h = 120 * Mathf.SmoothStep(0, 1, k);
            _top.sizeDelta = new Vector2(4000, h);
            _bottom.sizeDelta = new Vector2(4000, h);
        }

        void SetPriority(int v)
        {
            if (cam == null) return;
            var p = cam.Priority; p.Enabled = true; p.Value = v; cam.Priority = p;
        }
    }
}
