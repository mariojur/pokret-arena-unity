using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The place where the games happen, built in code: a sunny outdoor place (<see cref="Outdoor"/>) in natural
    /// daylight with soft shadows, the camera behind the player, and gentle colour grading without glow.
    /// </summary>
    public sealed class ArcadeStage : MonoBehaviour
    {
        public struct Theme
        {
            public Outdoor.Place place;
            public static Theme Sunny(Outdoor.Place place) => new Theme { place = place };
        }

        public Camera View { get; private set; }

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
            Neon.Daylight = true;
            View = view != null ? view : Camera.main;
            if (View == null) View = new GameObject("Main Camera", typeof(Camera)).GetComponent<Camera>();
            View.clearFlags = CameraClearFlags.SolidColor;
            View.fieldOfView = 52f;
            View.nearClipPlane = 0.05f;
            View.farClipPlane = 900f;
            View.transform.position = new Vector3(0f, 1.45f, -3.3f);
            View.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 1.25f, 1f) - View.transform.position);
            var data = View.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            Outdoor.Build(transform, theme.place, View, effects);
            if (effects) BroadcastCamera.On(View);
            if (effects)
            {
                AddGrade(theme.place);
                AddReflections();
            }
        }

        /// <summary>
        /// The place's own reflections: a probe drawn once, shortly after the place is built, so every shiny surface
        /// (gloves, the track, the sea, skin, the stands) mirrors this place's sky and buildings instead of nothing.
        /// The light from the sky is taken from the sky picture too.
        /// </summary>
        void AddReflections()
        {
            var go = new GameObject("Place Reflections");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 2f, 6f);
            var probe = go.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            probe.resolution = GraphicsLevel.Level == 0 ? 64 : 128;
            probe.size = new Vector3(400f, 200f, 400f);
            probe.hdr = true;
            probe.importance = 0;
            probe.backgroundColor = View.backgroundColor;
            probe.clearFlags = RenderSettings.skybox != null ? ReflectionProbeClearFlags.Skybox : ReflectionProbeClearFlags.SolidColor;
            probe.farClipPlane = 500f;
            probe.shadowDistance = 0f;
            StartCoroutine(DrawReflections(probe));
        }

        System.Collections.IEnumerator DrawReflections(ReflectionProbe probe)
        {
            // After the place has been batched and the people dressed.
            yield return null;
            yield return null;
            if (RenderSettings.skybox != null) DynamicGI.UpdateEnvironment();
            if (probe != null) probe.RenderProbe();
        }

        /// <summary>Light post-processing for the sunny places: natural daylight colours, a soft vignette, no glow.</summary>
        void AddGrade(Outdoor.Place place)
        {
            var go = new GameObject("Colour Grading");
            go.transform.SetParent(transform, false);
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.ACES);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.16f);
            vignette.smoothness.Override(0.5f);
            var colour = profile.Add<ColorAdjustments>(true);
            colour.saturation.Override(8f);
            colour.contrast.Override(10f);
            colour.postExposure.Override(0.3f);
            var white = profile.Add<WhiteBalance>(true);
            white.temperature.Override(3f);
            // A broadcast look: shadows a touch cooler and deeper, highlights warm, like sport on TV on a sunny day.
            var tones = profile.Add<ShadowsMidtonesHighlights>(true);
            tones.shadows.Override(new Vector4(0.96f, 0.99f, 1.06f, -0.04f));
            tones.highlights.Override(new Vector4(1.04f, 1.01f, 0.96f, 0.02f));
            var curves = profile.Add<LiftGammaGain>(true);
            curves.gamma.Override(new Vector4(1f, 1f, 1f, -0.03f));
            // A soft background behind the players, like a TV camera's lens, only on the high setting.
            if (GraphicsLevel.Level == 2)
            {
                var focus = profile.Add<DepthOfField>(true);
                focus.mode.Override(DepthOfFieldMode.Gaussian);
                bool near = place == Outdoor.Place.Arena || place == Outdoor.Place.Alley;
                focus.gaussianStart.Override(near ? 16f : 40f);
                focus.gaussianEnd.Override(near ? 60f : 160f);
                focus.gaussianMaxRadius.Override(0.6f);
                focus.highQualitySampling.Override(false);
            }
            volume.sharedProfile = profile;
        }

        /// <summary>Kept for the games that mark a hit or a beat; the daylight stage has nothing to flash.</summary>
        public void Flash(float amount = 1f) { }
    }
}
