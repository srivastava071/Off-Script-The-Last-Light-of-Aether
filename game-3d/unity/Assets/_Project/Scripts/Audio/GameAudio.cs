using OffScript.Brains;
using OffScript.Characters;
using OffScript.Environment;
using OffScript.Story;
using OffScript.World;
using UnityEngine;

namespace OffScript.Audio
{
    /// <summary>
    /// Everything you hear: music that follows the storm (calm → tense → urgent, an ending piece), the island's
    /// ambience (sea by the coast, wind and rain with the storm, birds in fair weather, thunder after each lightning
    /// flash, water pouring into the chamber), footsteps on grass, sand, stone and wood, and the story's sounds
    /// (pick-ups, hammering, the gear, the gate, the horn, the beacon). Missing clips are simply silent.
    /// </summary>
    public class GameAudio : MonoBehaviour
    {
        Party _party;
        StoryDirector _director;
        StormController _storm;

        // music: two sources for crossfades
        AudioSource _musicA, _musicB;
        string _track;
        float _musicFade = 1;
        // ambience
        AudioSource _waves, _wind, _rainLight, _rainHeavy, _birds, _flood, _work;
        string _workClip;
        // footsteps
        readonly float[] _stepAcc = new float[3];
        readonly Vector3[] _lastPos = new Vector3[3];
        readonly bool[] _wasGrounded = new bool[3];
        Terrain _terrain;
        string[] _layerSurface;

        void Start()
        {
            _party = Party.Instance;
            _director = StoryDirector.Instance;
            _storm = StormController.Instance;
            _terrain = Terrain.activeTerrain;
            _layerSurface = _terrain != null ? System.Array.ConvertAll(_terrain.terrainData.terrainLayers, l => Surface(l != null ? l.name : "")) : new string[0];

            _musicA = MusicSource();
            _musicB = MusicSource();
            var amb = new GameObject("Ambience");
            amb.transform.SetParent(transform);
            _waves = AudioBus.Loop(amb, "Ambience/waves", Bus.Ambience, 0);
            _wind = AudioBus.Loop(amb, "Ambience/wind", Bus.Ambience, 0);
            _rainLight = AudioBus.Loop(amb, "Ambience/rain_light", Bus.Ambience, 0);
            _rainHeavy = AudioBus.Loop(amb, "Ambience/rain_heavy", Bus.Ambience, 0);
            _birds = AudioBus.Loop(amb, "Ambience/birds", Bus.Ambience, 0);
            var chamber = new GameObject("FloodSound");
            chamber.transform.SetParent(transform);
            chamber.transform.position = IslandLayout.ToWorld(IslandLayout.GetPlace(IslandLayout.Chamber).XZ, 8);
            _flood = AudioBus.Loop(chamber, "Ambience/flood", Bus.Ambience, 0, spatial: true, maxDistance: 140);
            var work = new GameObject("WorkSound");
            work.transform.SetParent(transform);
            _work = work.AddComponent<AudioSource>();
            _work.loop = true; _work.spatialBlend = 1; _work.rolloffMode = AudioRolloffMode.Linear; _work.maxDistance = 50; _work.dopplerLevel = 0;
            AudioBus.Register(_work, Bus.Effects, 0.55f);

            if (_storm != null) _storm.LightningStruck += OnLightning;
            if (_director != null) _director.EventRecorded += OnEvent;
            if (_party != null) _party.RadioSpoke += OnRadio;
            if (_party != null) for (int i = 0; i < 3; i++) _lastPos[i] = _party.members[i].transform.position;
        }

        void OnDestroy()
        {
            if (_storm != null) _storm.LightningStruck -= OnLightning;
            if (_director != null) _director.EventRecorded -= OnEvent;
            if (_party != null) _party.RadioSpoke -= OnRadio;
        }

        AudioSource MusicSource()
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.loop = true; s.playOnAwake = false; s.spatialBlend = 0; s.ignoreListenerPause = true;
            AudioBus.Register(s, Bus.Music, 0);
            return s;
        }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            if (_party == null || _party.Active == null) return;
            Music();
            Ambience();
            Footsteps();
            Work();
        }

        void Music()
        {
            string want = "calm";
            float storm = _storm != null ? _storm.Progress : 0;
            if (GameSession.InMenu) want = "menu";
            else if (_director != null && _director.Ended) want = _director.Ending == Ending.LastStorm ? "ending_lose" : "ending_win";
            else if (_director != null && ((_director.GateOpen && !_director.Flooded) || (_director.Mode == GameMode.Game && _director.Remaining < 90) || storm > 0.78f)) want = "urgent";
            else if (storm > 0.4f) want = "tense";
            if (want != _track)
            {
                var clip = AudioBus.Clip("Music/" + want) ?? (want == "menu" ? AudioBus.Clip("Music/calm") : null);
                if (clip != null || _track == null)
                {
                    _track = want;
                    (_musicA, _musicB) = (_musicB, _musicA);      // A is now the incoming one
                    _musicA.clip = clip;
                    _musicA.loop = !want.StartsWith("ending");
                    _musicA.time = 0;
                    if (clip != null) _musicA.Play();
                    _musicFade = 0;
                }
            }
            float speed = _track != null && _track.StartsWith("ending") ? 0.7f : 0.25f;   // slow crossfades, a quicker cut to the ending
            _musicFade = Mathf.MoveTowards(_musicFade, 1, Time.unscaledDeltaTime * speed);
            float level = _track == "urgent" ? 0.75f : _track == "menu" ? 0.8f : 0.6f;
            if (GameSession.Paused && !GameSession.InMenu) level *= 0.45f;     // ducked under the pause menu
            if (VoicePlayer.Speaking) level *= 0.45f;                           // and under a speaking voice
            AudioBus.SetBase(_musicA, level * _musicFade);
            AudioBus.SetBase(_musicB, level * (1 - _musicFade));
            if (_musicFade >= 1 && _musicB.isPlaying) _musicB.Stop();
        }

        void Ambience()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var p = cam.transform.position;
            float storm = _storm != null ? _storm.Progress : 0;
            float rain = _storm != null ? _storm.RainAmount : 0;
            bool beacon = _storm != null && _storm.BeaconLit;
            float coast = IslandLayout.SignedCoastDistance(new Vector2(p.x, p.z));   // > 0 inside the island
            float sea = Mathf.Lerp(0.85f, 0.12f, Mathf.InverseLerp(10, 140, coast)) * (1 + storm * 0.4f);
            float high = Mathf.InverseLerp(40, 140, p.y);                           // the menu camera high above the island
            AudioBus.SetBase(_waves, Mathf.Clamp01(Mathf.Lerp(sea, 0.4f, high)));
            AudioBus.SetBase(_wind, Mathf.Lerp(0.12f, 0.75f, storm) * (beacon ? 0.5f : 1f) + high * 0.2f);
            AudioBus.SetBase(_rainLight, Mathf.Clamp01(rain * 2f) * 0.55f * (1 - Mathf.InverseLerp(0.6f, 1f, rain) * 0.5f));
            AudioBus.SetBase(_rainHeavy, Mathf.InverseLerp(0.45f, 1f, rain) * 0.8f);
            bool forest = StoryDirector.PlaceAt(p) == IslandLayout.Forest || IslandLayout.DistanceToPolyline(new Vector2(p.x, p.z), IslandLayout.GetPath("forest_path").Points) < 30;
            AudioBus.SetBase(_birds, Mathf.Clamp01(1 - storm * 2.2f) * (forest ? 0.6f : 0.25f) * (1 - high));
            bool flooding = _director != null && _director.GateOpen;
            AudioBus.SetBase(_flood, flooding ? (_director.Flooded ? 0.45f : 1f) : 0f);
        }

        // ------------------------------------------------------------------ footsteps

        void Footsteps()
        {
            for (int i = 0; i < 3; i++)
            {
                var b = _party.members[i];
                var pos = b.transform.position;
                var d = pos - _lastPos[i]; d.y = 0;
                _lastPos[i] = pos;
                bool grounded = b.IsGrounded && b.CurrentState == CharacterBody.State.Ground;
                if (grounded && !_wasGrounded[i]) Step(b, 1.2f);        // landing
                _wasGrounded[i] = grounded;
                if (!grounded || d.magnitude > 3f) { _stepAcc[i] = 0; continue; }
                float speed = b.HorizontalSpeed;
                if (speed < 0.4f) continue;
                float stride = Mathf.Lerp(0.75f, 1.55f, Mathf.InverseLerp(2f, 8f, speed));
                _stepAcc[i] += d.magnitude;
                if (_stepAcc[i] >= stride) { _stepAcc[i] = 0; Step(b, Mathf.Lerp(0.55f, 1f, Mathf.InverseLerp(2f, 8f, speed))); }
            }
        }

        void Step(CharacterBody b, float loudness)
        {
            string surface = SurfaceUnder(b.transform.position);
            bool active = _party.Active == b;
            AudioBus.Play("SFX/step_" + surface, b.transform.position, loudness * (active ? 0.55f : 0.4f), 0.1f, 25f);
        }

        string SurfaceUnder(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out var hit, 1.5f, ~0, QueryTriggerInteraction.Ignore) && !(hit.collider is TerrainCollider))
            {
                string n = hit.collider.name.ToLowerInvariant();
                return n.Contains("rock") || n.Contains("stone") || n.Contains("step") || n.Contains("temple") ? "stone" : "wood";
            }
            if (_terrain == null || _layerSurface.Length == 0) return "grass";
            var td = _terrain.terrainData;
            var local = p - _terrain.transform.position;
            int x = Mathf.Clamp((int)(local.x / td.size.x * td.alphamapWidth), 0, td.alphamapWidth - 1);
            int z = Mathf.Clamp((int)(local.z / td.size.z * td.alphamapHeight), 0, td.alphamapHeight - 1);
            var a = td.GetAlphamaps(x, z, 1, 1);
            int best = 0;
            for (int l = 1; l < a.GetLength(2); l++) if (a[0, 0, l] > a[0, 0, best]) best = l;
            return best < _layerSurface.Length ? _layerSurface[best] : "grass";
        }

        static string Surface(string layerName)
        {
            string n = layerName.ToLowerInvariant();
            if (n.Contains("sand") || n.Contains("beach")) return "sand";
            if (n.Contains("rock") || n.Contains("cliff") || n.Contains("stone")) return "stone";
            if (n.Contains("dirt") || n.Contains("path") || n.Contains("mud") || n.Contains("ground")) return "dirt";
            return "grass";
        }

        // ------------------------------------------------------------------ the story's sounds

        void Work()
        {
            // a held sound while someone works: hammering for repairs, scratching for decoding
            CharacterActions busy = null;
            string clip = null;
            for (int i = 0; i < 3; i++)
            {
                var a = _party.members[i].GetComponent<CharacterActions>();
                if (a == null || !a.Busy || a.Current == null) continue;
                string c = a.Current.Value switch
                {
                    StoryAction.RepairBridge or StoryAction.RepairLighthouse or StoryAction.RepairMechanism => "SFX/hammer",
                    StoryAction.DecodeSymbols or StoryAction.DiscoverRoute or StoryAction.DetectTraps => "SFX/search",
                    _ => null,
                };
                if (c == null) continue;
                if (busy == null || i == _party.ActiveIndex) { busy = a; clip = c; }
            }
            if (busy == null) { if (_work.isPlaying) _work.Stop(); _workClip = null; return; }
            _work.transform.position = busy.transform.position + Vector3.up;
            if (clip != _workClip)
            {
                _workClip = clip;
                _work.clip = AudioBus.Clip(clip);
                if (_work.clip != null) _work.Play();
            }
        }

        void OnEvent(StoryEvent e)
        {
            Vector3? at = e.Actor >= 0 && _party != null ? _party.members[e.Actor].transform.position + Vector3.up : (Vector3?)null;
            switch (e.Kind)
            {
                case "item_picked_up": AudioBus.Play(e.Text.Contains("Crystal") ? "SFX/crystal" : "SFX/pickup", at, 0.9f); break;
                case "item_dropped": case "item_given": AudioBus.Play("SFX/drop", at, 0.8f); break;
                case "mechanism_repaired": AudioBus.Play("SFX/gear", at, 1f); break;
                case "bridge_repaired": case "lighthouse_repaired": AudioBus.Play("SFX/repaired", at, 1f); break;
                case "gate_opened": AudioBus.Play("SFX/gate", at, 1f, 0.02f, 120f); AudioBus.Play("SFX/lever", at, 0.8f); break;
                case "signalled": AudioBus.Play("SFX/horn", at, 1f, 0.02f, 400f); break;
                case "route_discovered": case "traps_marked": case "symbols_decoded": AudioBus.Ui("discover", 0.6f); break;
                case "trap_sprung": AudioBus.Play("SFX/snare", at, 1f); break;
                case "crystal_installed": AudioBus.Play("SFX/crystal", at, 1f); break;
                case "lighthouse_activated": AudioBus.Play("SFX/beacon", null, 1f); break;
                case "chamber_flooded": AudioBus.Play("SFX/splash", _flood.transform.position, 1f, 0.02f, 160f); break;
                case "story_twist": AudioBus.Play("SFX/rumble", null, 0.9f); break;
                case "storm_warning": case "flood_warning": AudioBus.Ui("warning", 0.8f); break;
                case "route_cleared": AudioBus.Play("SFX/clear", at, 0.9f); break;
            }
        }

        void OnLightning(float distance)
        {
            StartCoroutine(Thunder(distance));
        }

        System.Collections.IEnumerator Thunder(float distance)
        {
            yield return new WaitForSeconds(0.3f + distance * 3.5f);
            AudioBus.Play("Ambience/thunder", null, Mathf.Lerp(1f, 0.45f, distance), 0.08f);
        }

        void OnRadio(Party.RadioLine line) => AudioBus.Ui("radio", 0.35f);
    }
}
