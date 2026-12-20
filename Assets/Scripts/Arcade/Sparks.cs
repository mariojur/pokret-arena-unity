using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>One particle system for all bursts of sparks in a scene; each burst gives its own colour.</summary>
    public static class Sparks
    {
        static ParticleSystem _system;

        static ParticleSystem System
        {
            get
            {
                if (_system != null) return _system;
                var go = new GameObject("Sparks");
                _system = go.AddComponent<ParticleSystem>();
                _system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = _system.main;
                main.loop = false;
                main.playOnAwake = false;
                main.maxParticles = 1500;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.gravityModifier = 0.5f;
                main.startLifetime = 0.7f;
                var emission = _system.emission;
                emission.enabled = false;
                var shape = _system.shape;
                shape.enabled = false;
                var size = _system.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f)));
                var limit = _system.limitVelocityOverLifetime;
                limit.enabled = true;
                limit.dampen = 0.08f;
                limit.limit = 0.5f;
                var renderer = go.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = Neon.Particles();
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.06f;
                renderer.lengthScale = 1f;
                _system.Play();
                return _system;
            }
        }

        public static void Burst(Vector3 position, Color color, int count = 24, float speed = 3f, float size = 0.09f)
        {
            count = Mathf.Max(3, Mathf.RoundToInt(count * GraphicsLevel.Particles));
            var system = System;
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                emit.position = position;
                emit.velocity = Random.onUnitSphere * speed * Random.Range(0.4f, 1f);
                emit.startColor = Color.Lerp(color, Color.white, Random.Range(0f, Neon.Daylight ? 0.15f : 0.35f));
                emit.startSize = size * Random.Range(0.6f, 1.3f);
                emit.startLifetime = Random.Range(0.35f, 0.8f);
                system.Emit(emit, 1);
            }
        }
    }
}
