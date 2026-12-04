using UnityEngine;
using UnityEngine.Serialization;

namespace View.Weapons.Tracer
{
    [RequireComponent(typeof(ParticleSystem), typeof(ParticleSystemRenderer))]
    public sealed class ShotSmokeTrail : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float _duration = 3f;
        [SerializeField, FormerlySerializedAs("_initialWidth"), Min(0.01f)] private float _initialSize = 0.3f;
        [SerializeField, FormerlySerializedAs("_finalWidth"), Min(0.01f)] private float _finalSize = 0.7f;
        [SerializeField, Min(0.05f)] private float _spacing = 0.14f;
        [SerializeField, Range(0f, 1f)] private float _opacity = 0.5f;
        [SerializeField, Min(0f)] private float _positionJitter = 0.045f;
        [SerializeField, Min(0f)] private float _turbulence = 0.1f;
        [SerializeField, Min(0f)] private float _riseDistance = 0.28f;

        public void Initialize(Vector3 start, Vector3 end)
        {
            float distance = Vector3.Distance(start, end);
            if (distance <= 0.001f)
            {
                Destroy(gameObject);
                return;
            }

            var particles = GetComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = _duration;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 512;
            main.startDelay = 0f;
            main.gravityModifier = 0f;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var textureSheet = particles.textureSheetAnimation;
            textureSheet.enabled = false;

            var size = particles.sizeOverLifetime;
            size.enabled = true;
            float growth = _finalSize / _initialSize;
            size.size = new ParticleSystem.MinMaxCurve(1f,
                AnimationCurve.EaseInOut(0, 1, 1, growth * 0.85f),
                AnimationCurve.EaseInOut(0, 1, 1, growth * 1.25f));
            var rotation = particles.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);

            var noise = particles.noise;
            noise.enabled = true;
            noise.strength = _turbulence;
            noise.frequency = 0.65f;
            noise.scrollSpeed = 0.3f;
            noise.octaveCount = 2;
            noise.quality = ParticleSystemNoiseQuality.Medium;
            noise.damping = true;

            // Visual variation must not advance the random sequence used for gameplay shots.
            var random = new System.Random();
            float Sample(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
            Vector3 direction = (end - start) / distance;
            Vector3 side = Vector3.Cross(direction, Vector3.up);
            if (side.sqrMagnitude < 0.001f) side = Vector3.right;
            side.Normalize();
            Vector3 vertical = Vector3.Cross(side, direction).normalized;
            int count = Mathf.Clamp(Mathf.CeilToInt(distance / _spacing), 1, main.maxParticles);
            float fadeLength = Mathf.Min(0.5f, distance * 0.25f);
            particles.Play();
            for (int i = 0; i < count; ++i)
            {
                float t = (i + Sample(0.15f, 0.85f)) / count;
                // SmoothStep takes a normalized interpolation factor, not a threshold.
                float envelope = Mathf.SmoothStep(0f, 1f, t * distance / fadeLength)
                    * Mathf.SmoothStep(0f, 1f, (1f - t) * distance / fadeLength);
                Vector3 jitter = (side * Sample(-1, 1) + vertical * Sample(-1, 1)) * (_positionJitter * envelope);
                particles.Emit(new ParticleSystem.EmitParams
                {
                    position = Vector3.Lerp(start, end, t) + jitter,
                    velocity = Vector3.up * (_riseDistance / _duration * Sample(0.55f, 1.35f))
                        + side * Sample(-0.05f, 0.05f),
                    startSize = _initialSize * Sample(0.8f, 1.3f),
                    startLifetime = _duration * Sample(0.75f, 1f),
                    startColor = new Color(1f, 1f, 1f, _opacity * Sample(0.55f, 1f) * envelope),
                    rotation = Sample(0, 360),
                    randomSeed = (uint)random.Next(1, int.MaxValue)
                }, 1);
            }
            // The particle system destroys this independent trail after its last particle dies.
        }
    }
}
