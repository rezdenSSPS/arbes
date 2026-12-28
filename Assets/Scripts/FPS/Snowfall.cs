using UnityEngine;

namespace AirsoftFPS
{
    // Falling snow of an outdoor winter map (placed in the scene by AirsoftBlenderMapBuilder). One particle
    // system follows whatever camera is drawing the match, so only the air around the player holds flakes.
    // They drift with the match's wind and stop on roofs (the static colliders), so it doesn't snow indoors.
    // Local and cosmetic: nothing is networked.
    public class Snowfall : MonoBehaviour
    {
        [Tooltip("Material of a flake (made by the map builder)")]
        public Material flake;
        [Tooltip("Flakes per second")]
        public float rate = 150f;

        const float Half = 15f;       // half side of the snowy box around the camera
        const float Above = 8f;       // the flakes start this far above the camera
        const float Fall = 1.7f;      // m/s

        ParticleSystem ps;
        Vector3 wind = new Vector3(float.NaN, 0f, 0f);

        void Start()
        {
            var go = new GameObject("SnowParticles");
            go.transform.SetParent(transform, false);
            ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.duration = 8f;
            main.prewarm = false;
            main.startLifetime = (Above + 4f) / Fall;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.055f);
            main.startColor = new Color(1f, 1f, 1f, 1f);
            main.maxParticles = 1400;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.rateOverTime = rate;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(Half * 2f, 5f, Half * 2f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 0.25f;
            noise.quality = ParticleSystemNoiseQuality.Low;

            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.quality = ParticleSystemCollisionQuality.Medium;   // cached, static colliders only
            col.enableDynamicColliders = false;
            col.lifetimeLoss = 1f;
            col.bounce = 0f;
            col.dampen = 1f;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = flake;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            SetWind();
            Follow();
            ps.Play();
        }

        void LateUpdate()
        {
            if (ps == null) return;
            if (BBBallistics.Wind != wind) SetWind();
            Follow();
        }

        void SetWind()
        {
            wind = BBBallistics.Wind;
            var v = ps.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.World;
            v.x = wind.x * 0.6f;
            v.y = -Fall;
            v.z = wind.z * 0.6f;
        }

        void Follow()
        {
            var cam = Camera.main;
            if (cam == null) return;
            // start upwind, so the flakes pass the camera on their way down
            Vector3 drift = new Vector3(wind.x, 0f, wind.z) * (0.6f * Above / Fall * 0.5f);
            ps.transform.position = cam.transform.position + Vector3.up * Above - drift;
        }
    }
}
