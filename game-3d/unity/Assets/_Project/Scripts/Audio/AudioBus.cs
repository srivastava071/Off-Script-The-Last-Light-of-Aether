using System.Collections.Generic;
using OffScript.Core;
using UnityEngine;

namespace OffScript.Audio
{
    public enum Bus { Music, Effects, Ambience, Ui }

    /// <summary>
    /// The game's mixer: four buses (music, effects, ambience, UI) under one master volume, set from Settings. Sources
    /// register with a bus and a base volume; the bus multiplies it. Clips live in Resources/Audio/&lt;group&gt;/&lt;name&gt;
    /// and are looked up by name, with numbered variations (step_1, step_2 …) picked at random.
    /// Pausing the game pauses everything but the UI and menu music.
    /// </summary>
    public class AudioBus : MonoBehaviour
    {
        static AudioBus _instance;
        public static AudioBus Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("AudioBus");
                    DontDestroyOnLoad(go);
                    _instance = go.AddComponent<AudioBus>();
                }
                return _instance;
            }
        }

        class Entry { public AudioSource Source; public Bus Bus; public float Base; }
        readonly List<Entry> _sources = new List<Entry>();
        AudioSource _ui;
        static readonly Dictionary<string, AudioClip[]> _clips = new Dictionary<string, AudioClip[]>();

        void Awake()
        {
            _ui = gameObject.AddComponent<AudioSource>();
            _ui.playOnAwake = false;
            _ui.ignoreListenerPause = true;
            _ui.spatialBlend = 0;
            GameSettings.Changed += Apply;
        }

        void OnDestroy() => GameSettings.Changed -= Apply;

        public static float Volume(Bus b) => GameSettings.Master * (b switch
        {
            Bus.Music => GameSettings.Music,
            Bus.Ambience => GameSettings.Ambience,
            _ => GameSettings.Effects,
        });

        /// <summary>Registers a source; its volume is then base × bus × master. Call SetBase to change the base later.</summary>
        public static void Register(AudioSource s, Bus bus, float baseVolume)
        {
            var me = Instance;
            me._sources.RemoveAll(e => e.Source == null || e.Source == s);
            me._sources.Add(new Entry { Source = s, Bus = bus, Base = baseVolume });
            s.volume = baseVolume * Volume(bus);
        }

        public static void SetBase(AudioSource s, float baseVolume)
        {
            if (_instance == null || s == null) return;
            foreach (var e in _instance._sources)
                if (e.Source == s) { e.Base = baseVolume; s.volume = baseVolume * Volume(e.Bus); return; }
        }

        void Apply()
        {
            _sources.RemoveAll(e => e.Source == null);
            foreach (var e in _sources) e.Source.volume = e.Base * Volume(e.Bus);
        }

        /// <summary>A clip by name (e.g. "SFX/gear_clank"); with variations "name_1", "name_2" … one is picked at random.</summary>
        public static AudioClip Clip(string path)
        {
            if (!_clips.TryGetValue(path, out var set))
            {
                var list = new List<AudioClip>();
                var one = Resources.Load<AudioClip>("Audio/" + path);
                if (one != null) list.Add(one);
                for (int i = 1; i <= 12; i++)
                {
                    var v = Resources.Load<AudioClip>($"Audio/{path}_{i}");
                    if (v == null) { if (i > 1) break; continue; }
                    list.Add(v);
                }
                set = list.ToArray();
                _clips[path] = set;
            }
            return set.Length == 0 ? null : set[Random.Range(0, set.Length)];
        }

        /// <summary>UI sound (click, confirm, back, open, toast), unaffected by pause.</summary>
        public static void Ui(string name, float volume = 0.7f)
        {
            var c = Clip("UI/" + name);
            if (c != null) Instance._ui.PlayOneShot(c, volume * Volume(Bus.Ui));
        }

        /// <summary>A one-shot effect in the world (3D) or flat (position null).</summary>
        public static void Play(string path, Vector3? at, float volume = 1f, float pitchJitter = 0.06f, float maxDistance = 60f)
        {
            var c = Clip(path);
            if (c == null) return;
            var go = new GameObject("sfx " + path);
            if (at.HasValue) go.transform.position = at.Value;
            var s = go.AddComponent<AudioSource>();
            s.clip = c;
            s.spatialBlend = at.HasValue ? 1f : 0f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 3f;
            s.maxDistance = maxDistance;
            s.dopplerLevel = 0;
            s.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            s.volume = volume * Volume(Bus.Effects);
            s.Play();
            Destroy(go, c.length / Mathf.Max(0.5f, s.pitch) + 0.2f);
        }

        /// <summary>A looping source for ambience, music or a held sound.</summary>
        public static AudioSource Loop(GameObject host, string path, Bus bus, float baseVolume, bool spatial = false, float maxDistance = 80f)
        {
            var s = host.AddComponent<AudioSource>();
            s.clip = Clip(path);
            s.loop = true;
            s.playOnAwake = false;
            s.spatialBlend = spatial ? 1f : 0f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 4f;
            s.maxDistance = maxDistance;
            s.dopplerLevel = 0;
            Register(s, bus, baseVolume);
            if (s.clip != null)
            {
                s.time = Random.Range(0f, s.clip.length * 0.9f);    // loops don't all start in phase
                s.Play();
            }
            return s;
        }
    }
}
