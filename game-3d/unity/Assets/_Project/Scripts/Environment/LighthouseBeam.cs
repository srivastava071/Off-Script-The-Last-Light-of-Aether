using UnityEngine;

namespace OffScript.Environment
{
    /// <summary>The lighthouse's sweeping beams and lamp light. Fades in when <see cref="On"/> (the beacon is lit).</summary>
    public class LighthouseBeam : MonoBehaviour
    {
        public Renderer[] beams;
        public Light lamp;
        public Renderer lampGlass;
        public float degreesPerSecond = 24f;
        public float beamIntensity = 2.4f;

        public bool On { get; set; }

        float _level;
        MaterialPropertyBlock _mpb;
        static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        void Awake() => _mpb = new MaterialPropertyBlock();

        void Update()
        {
            _level = Mathf.MoveTowards(_level, On ? 1 : 0, Time.deltaTime / 2.5f);
            transform.Rotate(0, degreesPerSecond * Time.deltaTime, 0, Space.World);
            foreach (var b in beams)
            {
                if (b == null) continue;
                b.enabled = _level > 0.01f;
                b.GetPropertyBlock(_mpb);
                _mpb.SetFloat(IntensityId, beamIntensity * _level);
                b.SetPropertyBlock(_mpb);
            }
            if (lamp != null) { lamp.enabled = _level > 0.01f; lamp.intensity = 12f * _level; }
            if (lampGlass != null)
            {
                lampGlass.GetPropertyBlock(_mpb);
                _mpb.SetColor(EmissionId, Color.Lerp(new Color(0.05f, 0.07f, 0.08f), new Color(4f, 3.2f, 1.8f), _level));
                lampGlass.SetPropertyBlock(_mpb);
            }
        }
    }
}
