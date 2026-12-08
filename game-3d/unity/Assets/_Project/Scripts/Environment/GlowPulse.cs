using UnityEngine;

namespace OffScript.Environment
{
    /// <summary>A slow breathing glow: the Sun Crystal's light and emission.</summary>
    public class GlowPulse : MonoBehaviour
    {
        public Light pulseLight;
        public Renderer emissive;
        public Color emission = new Color(4f, 3f, 1.2f);
        public float baseIntensity = 4f;
        public float amplitude = 0.35f;     // fraction of the base
        public float speed = 1.6f;

        MaterialPropertyBlock _mpb;
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        void Awake() => _mpb = new MaterialPropertyBlock();

        void Update()
        {
            float k = 1 + amplitude * (Mathf.Sin(Time.time * speed) * 0.7f + Mathf.Sin(Time.time * speed * 2.7f) * 0.3f);
            if (pulseLight != null) pulseLight.intensity = baseIntensity * k;
            if (emissive != null)
            {
                emissive.GetPropertyBlock(_mpb);
                _mpb.SetColor(EmissionId, emission * k);
                emissive.SetPropertyBlock(_mpb);
            }
        }
    }
}
