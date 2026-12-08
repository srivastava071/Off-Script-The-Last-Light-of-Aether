using OffScript.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OffScript.Environment
{
    /// <summary>
    /// "The sky is the clock" (DESIGN §7.2). One value, <see cref="Progress"/> (0 = landing at golden hour,
    /// 1 = the last storm), drives sun, sky, fog, ambient light, colour grading, wind, sea, rain, lightning,
    /// the storm wall and the barrier. <see cref="BeaconLit"/> blends everything toward the clearing after
    /// the lighthouse is lit. Phase 6 sets Progress from the story clock; for now it is scrubbed by hand:
    /// [ and ] scrub · F5 play the whole arc in 3 minutes · L light/unlight the beacon.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class StormController : MonoBehaviour
    {
        public static StormController Instance { get; private set; }

        [Range(0, 1)] public float progress;
        public bool beaconLit;
        public bool autoPlay;
        public float autoPlaySeconds = 180f;

        [Header("Scene references")]
        public Light sun;
        public Volume volume;
        public Renderer sea;
        public Renderer stormWall;
        public Renderer barrier;
        public LighthouseBeam beam;
        public RainController rain;
        public Material skyboxTemplate;
        public Vector3 islandCentre = new Vector3(440, 0, 250);

        public float Progress { get => progress; set => progress = Mathf.Clamp01(value); }
        public bool BeaconLit { get => beaconLit; set => beaconLit = value; }
        public float Wind { get; private set; }
        public float RainAmount { get; private set; }
        public string PhaseName { get; private set; }

        struct Look
        {
            public Color sunColor; public float sunIntensity, sunPitch;
            public Color skyTint; public float skyExposure, atmosphere;
            public Color fogColor; public float fogStart, fogEnd;
            public Color ambSky, ambEquator, ambGround;
            public float saturation, contrast, exposure, temperature, vignette, bloom;
            public float wind, rain, waveHeight;
            public Color seaDeep, seaShallow;
            public float wallRadius, wallOpacity, barrier;

            public static Look Lerp(Look a, Look b, float t)
            {
                Look o;
                o.sunColor = Color.Lerp(a.sunColor, b.sunColor, t); o.sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t);
                o.sunPitch = Mathf.Lerp(a.sunPitch, b.sunPitch, t);
                o.skyTint = Color.Lerp(a.skyTint, b.skyTint, t); o.skyExposure = Mathf.Lerp(a.skyExposure, b.skyExposure, t);
                o.atmosphere = Mathf.Lerp(a.atmosphere, b.atmosphere, t);
                o.fogColor = Color.Lerp(a.fogColor, b.fogColor, t); o.fogStart = Mathf.Lerp(a.fogStart, b.fogStart, t);
                o.fogEnd = Mathf.Lerp(a.fogEnd, b.fogEnd, t);
                o.ambSky = Color.Lerp(a.ambSky, b.ambSky, t); o.ambEquator = Color.Lerp(a.ambEquator, b.ambEquator, t);
                o.ambGround = Color.Lerp(a.ambGround, b.ambGround, t);
                o.saturation = Mathf.Lerp(a.saturation, b.saturation, t); o.contrast = Mathf.Lerp(a.contrast, b.contrast, t);
                o.exposure = Mathf.Lerp(a.exposure, b.exposure, t); o.temperature = Mathf.Lerp(a.temperature, b.temperature, t);
                o.vignette = Mathf.Lerp(a.vignette, b.vignette, t); o.bloom = Mathf.Lerp(a.bloom, b.bloom, t);
                o.wind = Mathf.Lerp(a.wind, b.wind, t); o.rain = Mathf.Lerp(a.rain, b.rain, t);
                o.waveHeight = Mathf.Lerp(a.waveHeight, b.waveHeight, t);
                o.seaDeep = Color.Lerp(a.seaDeep, b.seaDeep, t); o.seaShallow = Color.Lerp(a.seaShallow, b.seaShallow, t);
                o.wallRadius = Mathf.Lerp(a.wallRadius, b.wallRadius, t); o.wallOpacity = Mathf.Lerp(a.wallOpacity, b.wallOpacity, t);
                o.barrier = Mathf.Lerp(a.barrier, b.barrier, t);
                return o;
            }
        }

        static Color C(float r, float g, float b, float a = 1) => new Color(r, g, b, a);

        // Story phases: landing (golden hour) → half time (overcast) → lightning at the harbour → last minutes.
        static readonly (float at, string name, Look look)[] Keys =
        {
            (0f, "Golden hour", new Look {
                sunColor = C(1f, 0.84f, 0.64f), sunIntensity = 1.6f, sunPitch = 22,
                skyTint = C(0.55f, 0.58f, 0.68f), skyExposure = 1.25f, atmosphere = 1.3f,
                fogColor = C(0.86f, 0.80f, 0.70f), fogStart = 140, fogEnd = 950,
                ambSky = C(0.70f, 0.68f, 0.66f), ambEquator = C(0.68f, 0.60f, 0.48f), ambGround = C(0.30f, 0.27f, 0.20f),
                saturation = 10, contrast = 8, exposure = 0, temperature = 12, vignette = 0.2f, bloom = 0.6f,
                wind = 0.1f, rain = 0, waveHeight = 0.22f,
                seaDeep = C(0.05f, 0.30f, 0.48f, 0.96f), seaShallow = C(0.32f, 0.80f, 0.78f, 0.55f),
                wallRadius = 1150, wallOpacity = 0.55f, barrier = 0.25f }),
            (0.5f, "Overcast", new Look {
                sunColor = C(0.85f, 0.86f, 0.90f), sunIntensity = 1.0f, sunPitch = 18,
                skyTint = C(0.45f, 0.46f, 0.55f), skyExposure = 0.85f, atmosphere = 2f,
                fogColor = C(0.60f, 0.63f, 0.69f), fogStart = 100, fogEnd = 700,
                ambSky = C(0.50f, 0.53f, 0.60f), ambEquator = C(0.48f, 0.48f, 0.50f), ambGround = C(0.25f, 0.24f, 0.22f),
                saturation = -5, contrast = 10, exposure = -0.2f, temperature = -5, vignette = 0.25f, bloom = 0.5f,
                wind = 0.45f, rain = 0.1f, waveHeight = 0.45f,
                seaDeep = C(0.05f, 0.20f, 0.32f, 0.96f), seaShallow = C(0.25f, 0.55f, 0.58f, 0.6f),
                wallRadius = 800, wallOpacity = 0.9f, barrier = 0.4f }),
            (0.8f, "Storm", new Look {
                sunColor = C(0.60f, 0.68f, 0.66f), sunIntensity = 0.45f, sunPitch = 14,
                skyTint = C(0.30f, 0.32f, 0.34f), skyExposure = 0.45f, atmosphere = 3.2f,
                fogColor = C(0.33f, 0.36f, 0.38f), fogStart = 40, fogEnd = 330,
                ambSky = C(0.32f, 0.35f, 0.38f), ambEquator = C(0.28f, 0.30f, 0.30f), ambGround = C(0.15f, 0.15f, 0.15f),
                saturation = -25, contrast = 18, exposure = -0.5f, temperature = -15, vignette = 0.35f, bloom = 0.4f,
                wind = 0.85f, rain = 0.75f, waveHeight = 0.8f,
                seaDeep = C(0.04f, 0.13f, 0.18f, 0.97f), seaShallow = C(0.20f, 0.38f, 0.40f, 0.7f),
                wallRadius = 560, wallOpacity = 1f, barrier = 0.7f }),
            (1f, "Last storm", new Look {
                // Dark and hopeless, but the player must still see where they are going.
                sunColor = C(0.45f, 0.52f, 0.52f), sunIntensity = 0.32f, sunPitch = 10,
                skyTint = C(0.18f, 0.20f, 0.22f), skyExposure = 0.28f, atmosphere = 4f,
                fogColor = C(0.20f, 0.22f, 0.25f), fogStart = 25, fogEnd = 230,
                ambSky = C(0.27f, 0.29f, 0.33f), ambEquator = C(0.22f, 0.23f, 0.25f), ambGround = C(0.10f, 0.10f, 0.10f),
                saturation = -40, contrast = 20, exposure = -0.6f, temperature = -18, vignette = 0.45f, bloom = 0.3f,
                wind = 1f, rain = 1f, waveHeight = 1.1f,
                seaDeep = C(0.03f, 0.09f, 0.12f, 0.98f), seaShallow = C(0.16f, 0.30f, 0.32f, 0.75f),
                wallRadius = 470, wallOpacity = 1f, barrier = 1f }),
        };

        // After the beacon is lit: the clouds break into a warm dusk, dim enough for the beam to sweep the island.
        static readonly Look Clearing = new Look
        {
            sunColor = C(1f, 0.70f, 0.50f), sunIntensity = 1.0f, sunPitch = 8,
            skyTint = C(0.62f, 0.52f, 0.56f), skyExposure = 0.75f, atmosphere = 1.9f,
            fogColor = C(0.62f, 0.52f, 0.50f), fogStart = 110, fogEnd = 800,
            ambSky = C(0.50f, 0.45f, 0.52f), ambEquator = C(0.54f, 0.44f, 0.38f), ambGround = C(0.22f, 0.19f, 0.15f),
            saturation = 15, contrast = 12, exposure = -0.1f, temperature = 16, vignette = 0.25f, bloom = 0.9f,
            wind = 0.25f, rain = 0, waveHeight = 0.35f,
            seaDeep = C(0.06f, 0.28f, 0.45f, 0.96f), seaShallow = C(0.36f, 0.78f, 0.76f, 0.55f),
            wallRadius = 1400, wallOpacity = 0.5f, barrier = 0.9f,
        };

        Material _sky, _sea, _wall, _barrier;
        ColorAdjustments _color; WhiteBalance _white; Vignette _vignette; Bloom _bloom;
        float _beaconBlend, _flash, _nextFlash = 6f, _flashTimer;
        int _flashPulses;
        static readonly int WindId = Shader.PropertyToID("_OS_Wind");

        void Awake()
        {
            Instance = this;
            if (skyboxTemplate != null) { _sky = new Material(skyboxTemplate); RenderSettings.skybox = _sky; }
            if (sea != null) _sea = sea.material;              // runtime copies: the assets stay untouched
            if (stormWall != null) _wall = stormWall.material;
            if (barrier != null) _barrier = barrier.material;
            if (volume != null)
            {
                var p = volume.profile;                        // runtime instance of the profile
                _color = Get<ColorAdjustments>(p); _white = Get<WhiteBalance>(p);
                _vignette = Get<Vignette>(p); _bloom = Get<Bloom>(p);
            }
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.ambientMode = AmbientMode.Trilight;
        }

        static T Get<T>(VolumeProfile p) where T : VolumeComponent
        {
            if (!p.TryGet(out T c)) c = p.Add<T>(true);
            c.active = true;
            return c;
        }

        void OnDestroy() { if (Instance == this) Instance = null; Shader.SetGlobalFloat(WindId, 0.1f); }

        void Update()
        {
            if (OffScript.World.GreyboxToggles.DebugKeys) HandleDebugKeys();   // off in story runs (L would light the beacon)
            if (autoPlay) Progress += Time.deltaTime / Mathf.Max(1, autoPlaySeconds);
            _beaconBlend = Mathf.MoveTowards(_beaconBlend, beaconLit ? 1 : 0, Time.deltaTime / 6f);
            Apply(Evaluate());
        }

        Look Evaluate()
        {
            int i = 0;
            while (i < Keys.Length - 2 && progress > Keys[i + 1].at) i++;
            float t = Mathf.InverseLerp(Keys[i].at, Keys[i + 1].at, progress);
            var look = Look.Lerp(Keys[i].look, Keys[i + 1].look, Mathf.SmoothStep(0, 1, t));
            PhaseName = _beaconBlend > 0.5f ? "Beacon lit — clearing" : (t < 0.5f ? Keys[i].name : Keys[i + 1].name);
            return _beaconBlend > 0 ? Look.Lerp(look, Clearing, Mathf.SmoothStep(0, 1, _beaconBlend)) : look;
        }

        void Apply(Look l)
        {
            Lightning(l);
            float flash = _flash;

            if (sun != null)
            {
                sun.color = Color.Lerp(l.sunColor, new Color(0.85f, 0.9f, 1f), flash);
                sun.intensity = l.sunIntensity + flash * 2.5f;
                sun.transform.rotation = Quaternion.Euler(l.sunPitch, 110f, 0);
                sun.shadowStrength = Mathf.Lerp(0.45f, 0.85f, Mathf.InverseLerp(0.25f, 1.6f, l.sunIntensity));
            }
            if (_sky != null)
            {
                _sky.SetColor("_SkyTint", l.skyTint);
                _sky.SetFloat("_Exposure", l.skyExposure + flash * 1.2f);
                _sky.SetFloat("_AtmosphereThickness", l.atmosphere);
            }
            RenderSettings.fogColor = Color.Lerp(l.fogColor, new Color(0.7f, 0.75f, 0.85f), flash * 0.6f);
            RenderSettings.fogStartDistance = l.fogStart;
            RenderSettings.fogEndDistance = l.fogEnd;
            RenderSettings.ambientSkyColor = l.ambSky + Color.white * flash * 0.3f;
            RenderSettings.ambientEquatorColor = l.ambEquator;
            RenderSettings.ambientGroundColor = l.ambGround;

            if (_color != null)
            {
                _color.saturation.Override(l.saturation);
                _color.contrast.Override(l.contrast);
                _color.postExposure.Override(l.exposure + flash * 0.6f);
            }
            _white?.temperature.Override(l.temperature);
            _vignette?.intensity.Override(l.vignette);
            _bloom?.intensity.Override(l.bloom);

            Wind = l.wind;
            Shader.SetGlobalFloat(WindId, l.wind);
            RainAmount = l.rain;
            if (rain != null) rain.Amount = l.rain;

            if (_sea != null)
            {
                _sea.SetFloat("_WaveHeight", l.waveHeight);
                _sea.SetColor("_DeepColor", l.seaDeep);
                _sea.SetColor("_ShallowColor", l.seaShallow);
                _sea.SetFloat("_FoamDistance", 1.2f + l.waveHeight);
            }
            if (stormWall != null)
            {
                var c = new Vector3(islandCentre.x, -30, islandCentre.z);
                stormWall.transform.position = c;
                // A thin band on the horizon at landing, towering by the end, sinking again once the beacon is lit.
                float height = Mathf.Lerp(170f, 480f, Mathf.SmoothStep(0, 1, progress)) * (1 - 0.45f * _beaconBlend);
                stormWall.transform.localScale = new Vector3(l.wallRadius, height, l.wallRadius);
                _wall.SetFloat("_Opacity", l.wallOpacity);
                _wall.SetFloat("_Flash", flash);
            }
            if (_barrier != null)
            {
                // The barrier shimmers faintly when calm and flickers harder as it weakens.
                float flicker = 1f;
                float instability = Mathf.Clamp01(progress * 1.3f - 0.2f) * (1 - _beaconBlend);
                if (Mathf.PerlinNoise(Time.time * 3f, 0.5f) < instability * 0.55f) flicker = 0.15f;
                _barrier.SetFloat("_Intensity", l.barrier * 0.22f * flicker);
            }
            if (beam != null) beam.On = beaconLit;
        }

        void Lightning(Look l)
        {
            // Flashes only in real storm (rain above 0.4), more often near the end; none once the beacon is lit.
            bool stormy = l.rain > 0.4f && _beaconBlend < 0.5f;
            if (_flashTimer > 0)
            {
                _flashTimer -= Time.deltaTime;
                _flash = Mathf.MoveTowards(_flash, 0, Time.deltaTime * 8f);
                if (_flashTimer <= 0 && _flashPulses > 0) { _flashPulses--; _flash = 1; _flashTimer = 0.09f + Random.value * 0.12f; }
                return;
            }
            _flash = Mathf.MoveTowards(_flash, 0, Time.deltaTime * 6f);
            if (!stormy) { _nextFlash = Mathf.Max(_nextFlash, 3f); return; }
            _nextFlash -= Time.deltaTime;
            if (_nextFlash > 0) return;
            _flash = 1;
            LightningStruck?.Invoke(Random.Range(0.2f, 1f));
            _flashPulses = Random.value < 0.6f ? 1 : 2;
            _flashTimer = 0.08f;
            _nextFlash = Mathf.Lerp(12f, 3.5f, Mathf.InverseLerp(0.4f, 1f, l.rain)) * (0.6f + Random.value * 0.8f);
        }

        public void TriggerLightning() { _flash = 1; _flashPulses = 1; _flashTimer = 0.08f; LightningStruck?.Invoke(0.3f); }

        /// <summary>A lightning flash; the value is how far away it struck (0 overhead … 1 distant), for the thunder delay.</summary>
        public event System.Action<float> LightningStruck;

        void HandleDebugKeys()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.rightBracketKey.isPressed) Progress += Time.deltaTime * 0.15f;
            if (kb.leftBracketKey.isPressed) Progress -= Time.deltaTime * 0.15f;
            if (kb.f5Key.wasPressedThisFrame) { autoPlay = !autoPlay; if (autoPlay && progress >= 1) progress = 0; }
            if (kb.lKey.wasPressedThisFrame) beaconLit = !beaconLit;
            if (kb.f6Key.wasPressedThisFrame) QualityApplier.Cycle();
        }
    }
}
