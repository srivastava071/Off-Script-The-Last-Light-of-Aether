using UnityEngine;

namespace OffScript.Environment
{
    /// <summary>
    /// Rain that only exists around the camera (a 50 m box that follows it), so it costs the same anywhere on the
    /// island. <see cref="Amount"/> 0..1 sets how hard it falls; the storm controller drives it.
    /// </summary>
    public class RainController : MonoBehaviour
    {
        public Material rainMaterial;
        public int maxParticles = 3500;
        public float maxRate = 2600f;

        public float Amount { get; set; }

        ParticleSystem _ps;
        Transform _cam;

        void Start()
        {
            var go = new GameObject("RainParticles");
            go.transform.SetParent(transform, false);
            _ps = go.AddComponent<ParticleSystem>();
            _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = _ps.main;
            main.loop = true;
            main.startLifetime = 1.4f;
            main.startSpeed = 0;
            main.startSize3D = true;
            main.startSizeX = 0.035f; main.startSizeY = 0.9f; main.startSizeZ = 0.035f;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(0.8f, 0.85f, 0.95f, 0.35f);

            var shape = _ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(50, 1, 50);
            shape.position = new Vector3(0, 18, 0);

            var vel = _ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-2.5f, -1.5f);
            vel.y = new ParticleSystem.MinMaxCurve(-22f, -18f);
            vel.z = new ParticleSystem.MinMaxCurve(-1.5f, -0.5f);

            var emission = _ps.emission;
            emission.rateOverTime = 0;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.035f;
            r.lengthScale = 1.5f;
            r.sharedMaterial = rainMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            _ps.Play();
        }

        void LateUpdate()
        {
            if (_ps == null) return;
            if (_cam == null && Camera.main != null) _cam = Camera.main.transform;
            if (_cam != null) _ps.transform.position = _cam.position;
            var emission = _ps.emission;
            emission.rateOverTime = Amount <= 0.02f ? 0 : maxRate * Amount;
        }
    }
}
