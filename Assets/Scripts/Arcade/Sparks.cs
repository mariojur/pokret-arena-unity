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

        static ParticleSystem _dust, _drops;

        static ParticleSystem Make(string name, float gravity, bool stretched, AnimationCurve grow)
        {
            var go = new GameObject(name);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, grow);
            var fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.35f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Soft();
            renderer.renderMode = stretched ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            renderer.velocityScale = 0.03f;
            renderer.lengthScale = 1f;
            system.Play();
            return system;
        }

        static Material _soft;

        /// <summary>A soft round puff, blended and not added, so sand and water do not shine.</summary>
        static Material Soft()
        {
            if (_soft != null) return _soft;
            const int n = 64;
            var texture = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Puff", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x - n * 0.5f + 0.5f, y - n * 0.5f + 0.5f).magnitude / (n * 0.5f);
                    float cloud = 0.65f + 0.35f * Mathf.PerlinNoise(x * 0.13f, y * 0.13f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(1f, 0f, r) * cloud));
                }
            texture.Apply(true);
            _soft = new Material(Neon.Particles()) { name = "Soft Puff" };
            _soft.SetTexture("_BaseMap", texture);
            _soft.SetFloat("_Blend", 0f);
            _soft.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _soft.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _soft.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            return _soft;
        }

        /// <summary>Sand or dust thrown up from the ground: low puffs that spread and settle, and grains that fly.</summary>
        public static void Dust(Vector3 position, Color color, float strength = 1f)
        {
            if (_dust == null) _dust = Make("Dust", 0.04f, false, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(1f, 1f)));
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            int count = Mathf.Max(4, Mathf.RoundToInt(14f * strength * GraphicsLevel.Particles));
            for (int i = 0; i < count; i++)
            {
                Vector2 out2 = Random.insideUnitCircle * strength;
                emit.position = position + new Vector3(out2.x, 0f, out2.y) * 0.15f;
                emit.velocity = new Vector3(out2.x * 0.9f, Random.Range(0.2f, 0.8f) * strength, out2.y * 0.9f);
                emit.startColor = new Color(color.r, color.g, color.b, Random.Range(0.18f, 0.4f));
                emit.startSize = Random.Range(0.3f, 0.65f) * strength;
                emit.startLifetime = Random.Range(0.6f, 1.2f);
                emit.rotation = Random.Range(0f, 360f);
                _dust.Emit(emit, 1);
            }
            Drops(position, color, Mathf.RoundToInt(22f * strength), 2.4f * strength, 0.025f);
        }

        /// <summary>Heavy little drops that fly up and fall: water, juice, sweat, grains of sand.</summary>
        public static void Drops(Vector3 position, Color color, int count, float speed, float size = 0.035f)
        {
            if (_drops == null) _drops = Make("Drops", 1f, true, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.6f)));
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            count = Mathf.Max(4, Mathf.RoundToInt(count * GraphicsLevel.Particles));
            for (int i = 0; i < count; i++)
            {
                Vector3 way = Random.onUnitSphere;
                way.y = Mathf.Abs(way.y) + 0.35f;
                emit.position = position;
                emit.velocity = way * (speed * Random.Range(0.35f, 1f));
                emit.startColor = Color.Lerp(color, Color.white, Random.Range(0f, 0.2f));
                emit.startSize = size * Random.Range(0.6f, 1.6f);
                emit.startLifetime = Random.Range(0.4f, 0.9f);
                _drops.Emit(emit, 1);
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
