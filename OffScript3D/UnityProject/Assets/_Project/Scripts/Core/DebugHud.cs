using System.Collections.Generic;
using System.Text;
using OffScript.Brains;
using OffScript.Characters;
using OffScript.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OffScript.Core
{
    /// <summary>
    /// Phase 1 developer overlay: frame rate, position, current place, and a route stopwatch that times
    /// every walk from one place to another. H hides it. Not the player HUD (that is Phase 7, UI Toolkit).
    /// </summary>
    public class DebugHud : MonoBehaviour
    {
        CharacterBody player => Party.Instance != null ? Party.Instance.Active : null;
        public GreyboxToggles toggles;

        public static readonly List<string> Legs = new List<string>();
        public static float AverageFps { get; private set; }
        public static float WorstFrameMs { get; private set; }

        Text _text;
        readonly Queue<float> _frames = new Queue<float>();
        float _frameSum;
        string _currentPlace, _legFrom;
        float _legStart;
        bool _visible = true;
        readonly StringBuilder _sb = new StringBuilder(512);

        void Awake()
        {
            var canvasGo = new GameObject("DebugHudCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(canvasGo.transform, false);
            _text = textGo.AddComponent<Text>();
            _text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _text.fontSize = 22;
            _text.color = Color.white;
            _text.alignment = TextAnchor.UpperLeft;
            _text.horizontalOverflow = HorizontalWrapMode.Overflow;
            _text.verticalOverflow = VerticalWrapMode.Overflow;
            var shadow = textGo.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, 0.85f);
            shadow.effectDistance = new Vector2(2, -2);
            var rt = _text.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(20, -16);
            rt.sizeDelta = new Vector2(900, 600);
        }

        bool _storyChecked;

        void Update()
        {
            // In a story run the developer overlay starts hidden (F9 shows it): the story HUD is the player's screen.
            if (!_storyChecked && _text != null)
            {
                _storyChecked = true;
                if (OffScript.Story.StoryDirector.Instance != null) { _visible = false; _text.enabled = false; }
            }
            TrackFrameRate();
            TrackRoute();
            if (Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame)
            {
                _visible = !_visible;
                _text.enabled = _visible;
            }
            if (_visible) _text.text = BuildText();
        }

        void TrackFrameRate()
        {
            float dt = Time.unscaledDeltaTime;
            _frames.Enqueue(dt);
            _frameSum += dt;
            while (_frameSum > 1f && _frames.Count > 1) _frameSum -= _frames.Dequeue();
            AverageFps = _frames.Count / Mathf.Max(_frameSum, 1e-4f);
            float worst = 0;
            foreach (var f in _frames) worst = Mathf.Max(worst, f);
            WorstFrameMs = worst * 1000f;
        }

        void TrackRoute()
        {
            if (player == null) return;
            var here = new Vector2(player.transform.position.x, player.transform.position.z);
            string place = null;
            foreach (var p in IslandLayout.Places)
                if (Vector2.Distance(here, p.XZ) <= p.Radius) { place = p.Id; break; }

            if (place != null && place != _currentPlace)
            {
                if (_legFrom != null && _legFrom != place)
                {
                    float t = Time.time - _legStart;
                    string leg = $"{IslandLayout.GetPlace(_legFrom).Name} → {IslandLayout.GetPlace(place).Name}: " +
                                 $"{t:0.0} s as {player.Current.Name}";
                    Legs.Add(leg);
                    Debug.Log("[RouteTimer] " + leg);
                }
                _currentPlace = place;
                _legFrom = null;
            }
            else if (place == null && _currentPlace != null)
            {
                _legFrom = _currentPlace;
                _legStart = Time.time;
                _currentPlace = null;
            }
        }

        string BuildText()
        {
            _sb.Clear();
            _sb.Append($"<b>OFF SCRIPT 3D · greybox</b>   {AverageFps:0} fps   worst {WorstFrameMs:0.0} ms\n");
            if (player != null)
            {
                var pos = player.transform.position;
                _sb.Append($"{player.Current.Name} (×{player.Current.SpeedMultiplier:0.00})   " +
                           $"x {pos.x:0} z {pos.z:0} h {pos.y:0.0} m   {player.HorizontalSpeed:0.0} m/s\n");
                int bars = Mathf.RoundToInt(player.Stamina / player.maxStamina * 20);
                _sb.Append($"Stamina [{new string('|', bars)}{new string('.', 20 - bars)}]  " +
                           $"{(player.CurrentState == CharacterBody.State.Ground ? (player.IsSprinting ? "sprinting" : "") : "CLIMBING · W/S up/down · A/D sideways · Space let go")}\n");
                if (_currentPlace != null) _sb.Append($"At: {IslandLayout.GetPlace(_currentPlace).Name}\n");
                else if (_legFrom != null)
                    _sb.Append($"Travelling from {IslandLayout.GetPlace(_legFrom).Name}: {Time.time - _legStart:0.0} s\n");
                else _sb.Append("\n");
            }
            if (toggles != null)
                _sb.Append($"F1 bridge {(toggles.BridgeRepaired ? "REPAIRED" : "broken")} · " +
                           $"F2 trail {(toggles.TrailOpen ? "OPEN" : "hidden")} · " +
                           $"F3 gate {(toggles.GateOpen ? "OPEN" : "locked")}\n");
            var storm = OffScript.Environment.StormController.Instance;
            if (storm != null)
                _sb.Append($"Storm {storm.Progress:0.00} · {storm.PhaseName}{(storm.autoPlay ? " (playing)" : "")} · quality {QualityApplier.Current}" +
                           "   <size=16>[ ] scrub · F5 play arc · L beacon · F6 quality</size>\n");
            for (int i = Mathf.Max(0, Legs.Count - 5); i < Legs.Count; i++) _sb.Append("  ").Append(Legs[i]).Append('\n');
            _sb.Append("<size=16>WASD move · mouse look (click) · Shift sprint · Ctrl walk · Space jump · " +
                       "E / Space at an orange rock face: climb (Aria) · hold Tab or 1/2/3 switch character · O orders · R respawn · H hide</size>");
            return _sb.ToString();
        }
    }
}
