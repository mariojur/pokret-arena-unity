using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Paper confetti for wins, strikes, goals and finishes: small bright rectangles that spin, flutter and drift down
    /// slowly. One particle system for the whole scene; each burst is a single emit call, so it stays cheap on a phone.
    /// </summary>
    public static class Confetti
    {
        static ParticleSystem _system;
        static readonly Color[] Colors =
        {
            new Color(1f, 0.32f, 0.36f), new Color(1f, 0.78f, 0.15f), new Color(0.2f, 0.78f, 0.45f),
            new Color(0.22f, 0.58f, 1f), new Color(0.75f, 0.4f, 1f), new Color(1f, 0.55f, 0.15f), Color.white,
        };

        static ParticleSystem System
        {
            get
            {
                if (_system != null) return _system;
                var go = new GameObject("Confetti");
                _system = go.AddComponent<ParticleSystem>();
                _system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = _system.main;
                main.loop = false;
                main.playOnAwake = false;
                main.maxParticles = GraphicsLevel.Level == 0 ? 400 : 1200;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.gravityModifier = 0.12f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(2.8f, 4.2f);
                main.startRotation3D = true;
                main.useUnscaledTime = true;
                var emission = _system.emission;
                emission.enabled = false;
                var shape = _system.shape;
                shape.enabled = false;
                // Paper falls slowly and wobbles: air drag and a little turbulence.
                var limit = _system.limitVelocityOverLifetime;
                limit.enabled = true;
                limit.dampen = 0.12f;
                limit.limit = 1.1f;
                var noise = _system.noise;
                noise.enabled = true;
                noise.strength = 0.7f;
                noise.frequency = 0.6f;
                noise.scrollSpeed = 0.4f;
                var spin = _system.rotationOverLifetime;
                spin.enabled = true;
                spin.separateAxes = true;
                spin.x = new ParticleSystem.MinMaxCurve(-9f, 9f);
                spin.y = new ParticleSystem.MinMaxCurve(-6f, 6f);
                spin.z = new ParticleSystem.MinMaxCurve(-4f, 4f);
                var fade = _system.colorOverLifetime;
                fade.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
                fade.color = gradient;
                var renderer = go.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = Neon.Particles();
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = Neon.Quad;
                renderer.alignment = ParticleSystemRenderSpace.World;
                _system.Play();
                return _system;
            }
        }

        /// <summary>A shower of confetti from <paramref name="at"/>, thrown up and out, then falling over the scene.</summary>
        public static void Burst(Vector3 at, int count = 160, float spread = 3.5f, float up = 6f)
        {
            var system = System;
            if (GraphicsLevel.Level == 0) count /= 2;
            var p = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                var flat = Random.insideUnitCircle * spread;
                p.position = at + new Vector3(Random.Range(-0.3f, 0.3f), Random.Range(-0.1f, 0.3f), Random.Range(-0.3f, 0.3f));
                p.velocity = new Vector3(flat.x, up * Random.Range(0.6f, 1.15f), flat.y);
                p.startColor = Colors[Random.Range(0, Colors.Length)];
                p.startSize3D = new Vector3(Random.Range(0.05f, 0.08f), Random.Range(0.025f, 0.04f), 1f);
                p.rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f));
                system.Emit(p, 1);
            }
        }

        /// <summary>Two cannons, left and right of a place, firing across it: for a winner.</summary>
        public static void Cannons(Vector3 middle, float apart = 3f)
        {
            Burst(middle + Vector3.left * apart + Vector3.up * 0.5f, 140, 2f, 7f);
            Burst(middle + Vector3.right * apart + Vector3.up * 0.5f, 140, 2f, 7f);
        }
    }
}
