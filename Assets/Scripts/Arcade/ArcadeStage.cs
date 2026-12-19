using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The place where the arcade games happen, built in code: a dark sky that glows at the horizon, a grid floor,
    /// glowing gates going into the distance, floating sparks, the camera behind the player and the bloom.
    /// </summary>
    public sealed class ArcadeStage : MonoBehaviour
    {
        public struct Theme
        {
            public Color sky, horizon, floor, gateA, gateB;
            /// <summary>A sunny outdoor place instead of the neon stage.</summary>
            public bool outdoor;
            public Outdoor.Place place;

            public static Theme Sunny(Outdoor.Place place) => new Theme { outdoor = true, place = place, gateA = Neon.Orange, gateB = Neon.Cyan };

            public static Theme Default => new Theme
            {
                sky = new Color(0.01f, 0.01f, 0.05f),
                horizon = new Color(0.55f, 0.08f, 0.55f),
                floor = Neon.Cyan,
                gateA = Neon.Magenta,
                gateB = Neon.Cyan,
            };
        }

        public Camera View { get; private set; }
        public float Pulse { get; set; }

        readonly List<(Transform gate, float z)> _gates = new List<(Transform, float)>();
        readonly List<Material> _gateMaterials = new List<Material>();
        readonly List<Color> _gateColors = new List<Color>();
        Transform _ring;
        float _speed = 2.5f;

        /// <summary>How fast the gates move towards the player, in metres per second.</summary>
        public float Speed { get => _speed; set => _speed = value; }

        /// <summary>Builds a stage around <paramref name="origin"/>; a second stage for a second player goes beside the first.</summary>
        public static ArcadeStage Build(Theme theme, Camera view = null, Vector3 origin = default, bool effects = true)
        {
            var stage = new GameObject("Stage").AddComponent<ArcadeStage>();
            stage.Create(theme, view, effects);
            stage.transform.position = origin;
            stage.View.transform.position += origin;
            return stage;
        }

        void Create(Theme theme, Camera view, bool effects)
        {
            Neon.Daylight = theme.outdoor;
            View = view != null ? view : Camera.main;
            if (View == null) View = new GameObject("Main Camera", typeof(Camera)).GetComponent<Camera>();
            View.clearFlags = CameraClearFlags.SolidColor;
            View.backgroundColor = theme.sky;
            View.fieldOfView = 52f;
            View.nearClipPlane = 0.1f;
            View.farClipPlane = 120f;
            View.transform.position = new Vector3(0f, 1.45f, -3.3f);
            View.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 1.25f, 1f) - View.transform.position);
            var data = View.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.None;
            if (theme.outdoor)
            {
                data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                Outdoor.Build(transform, theme.place, View, effects);
                if (effects) AddGrade();
                return;
            }
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.35f, 0.3f, 0.5f);

            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(transform, false);
            light.type = LightType.Directional;
            light.color = new Color(0.9f, 0.85f, 1f);
            light.intensity = 1.3f;
            light.shadows = LightShadows.None;
            light.transform.rotation = Quaternion.Euler(40f, -25f, 0f);

            // The sky: a big wall far away, glowing at the horizon.
            var sky = Neon.Shape("Sky", Neon.Quad, Neon.Fade(Color.white, Neon.Gradient(theme.horizon * 1.4f, theme.horizon * 0.6f, theme.sky)), transform);
            sky.transform.position = new Vector3(0f, 22f, 70f);
            sky.transform.localScale = new Vector3(260f, 50f, 1f);

            _ring = Neon.Shape("Horizon Ring", Neon.Ring, Neon.Glow(theme.gateA, 2.4f), transform).transform;
            _ring.position = new Vector3(0f, 13f, 66f);
            _ring.localScale = Vector3.one * 14f;
            var inner = Neon.Shape("Inner Ring", Neon.ThinRing, Neon.Glow(theme.gateB, 2f), _ring);
            inner.transform.localScale = Vector3.one * 0.8f;

            // The floor: a grid that fades into the distance.
            var floor = Neon.Shape("Floor", Neon.Quad, Neon.Glow(theme.floor, 1.3f), transform);
            floor.GetComponent<Renderer>().sharedMaterial.SetTexture("_BaseMap", Neon.Grid(30, 60));
            floor.transform.position = new Vector3(0f, 0f, 26f);
            floor.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            floor.transform.localScale = new Vector3(30f, 60f, 1f);

            // Gates: frames of light that come slowly towards the player and start again in the distance.
            for (int i = 0; i < 8; i++)
            {
                var color = i % 2 == 0 ? theme.gateA : theme.gateB;
                // Light that adds up: when it fades near the player, it disappears instead of turning into dark poles.
                var material = Neon.Additive(color, 2f, Texture2D.whiteTexture);
                _gateMaterials.Add(material);
                _gateColors.Add(color);
                var gate = new GameObject("Gate").transform;
                gate.SetParent(transform, false);
                Bar(gate, material, new Vector3(-3.6f, 2.4f, 0f), new Vector3(0.08f, 4.8f, 0.08f));
                Bar(gate, material, new Vector3(3.6f, 2.4f, 0f), new Vector3(0.08f, 4.8f, 0.08f));
                Bar(gate, material, new Vector3(0f, 4.8f, 0f), new Vector3(7.28f, 0.08f, 0.08f));
                float z = 4f + i * 7f;
                _gates.Add((gate, z));
            }

            Sparks(theme);
            if (effects) AddBloom();
        }

        static void Bar(Transform parent, Material material, Vector3 position, Vector3 size)
        {
            var bar = Neon.Shape("Bar", Neon.Cube, material, parent).transform;
            bar.localPosition = position;
            bar.localScale = size;
        }

        void Sparks(Theme theme)
        {
            var go = new GameObject("Sparks");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(0f, 2f, 18f);
            var particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.loop = true;
            main.startLifetime = 9f;
            main.startSpeed = 0.25f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
            main.startColor = new ParticleSystem.MinMaxGradient(theme.gateA, theme.gateB);
            main.maxParticles = 160;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.prewarm = true;
            var emission = particles.emission;
            emission.rateOverTime = 16f;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(14f, 4f, 30f);
            var velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.05f, 0.3f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
            velocity.space = ParticleSystemSimulationSpace.World;
            var colour = particles.colorOverLifetime;
            colour.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            colour.color = fade;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Neon.Additive(Color.white, 2f);
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            particles.Play();
        }

        void AddBloom()
        {
            var go = new GameObject("Glow Effects");
            go.transform.SetParent(transform, false);
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.9f);
            bloom.intensity.Override(1.6f);
            bloom.scatter.Override(0.72f);
            bloom.highQualityFiltering.Override(false);
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.Neutral);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.32f);
            vignette.smoothness.Override(0.5f);
            var colour = profile.Add<ColorAdjustments>(true);
            colour.saturation.Override(12f);
            colour.contrast.Override(8f);
            volume.sharedProfile = profile;
        }

        /// <summary>Light post-processing for the sunny places: a little bloom on the brightest spots, warm colours, a soft vignette.</summary>
        void AddGrade()
        {
            var go = new GameObject("Colour Grading");
            go.transform.SetParent(transform, false);
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.45f);
            bloom.scatter.Override(0.6f);
            bloom.highQualityFiltering.Override(false);
            profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.Neutral);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.16f);
            vignette.smoothness.Override(0.5f);
            var colour = profile.Add<ColorAdjustments>(true);
            colour.saturation.Override(14f);
            colour.contrast.Override(10f);
            colour.postExposure.Override(0.15f);
            var white = profile.Add<WhiteBalance>(true);
            white.temperature.Override(6f);
            volume.sharedProfile = profile;
        }

        /// <summary>A short flash of the gates, for example on a hit or on the beat.</summary>
        public void Flash(float amount = 1f) => Pulse = Mathf.Max(Pulse, amount);

        void Update()
        {
            float dt = Time.deltaTime;
            Pulse = Mathf.MoveTowards(Pulse, 0f, dt * 3f);
            for (int i = 0; i < _gates.Count; i++)
            {
                var (gate, z) = _gates[i];
                z -= _speed * dt;
                if (z < 1.5f) z += _gates.Count * 7f;
                _gates[i] = (gate, z);
                gate.localPosition = new Vector3(0f, 0f, z);
                // Near the player the gates fade, so that they do not cover the game.
                float near = Mathf.Clamp01((z - 1.5f) / 4f);
                float far = Mathf.Clamp01(1f - (z - 40f) / 16f);
                Neon.Tint(_gateMaterials[i], _gateColors[i], (1.6f + Pulse * 2.5f) * near * far);
            }
            if (_ring != null) _ring.Rotate(0f, 0f, dt * 6f, Space.Self);
        }
    }
}
