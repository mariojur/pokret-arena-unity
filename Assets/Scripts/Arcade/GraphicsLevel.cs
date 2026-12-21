using PokretArena.Pose;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The graphics setting: NISKA (low), SREDNJA (medium), VISOKA (high). Low draws fewer pixels and no shadows,
    /// medium keeps the sun's shadows only for the players, high keeps everything. Applied when a game or the menu
    /// starts; on the phone medium is the default, in the editor high.
    /// </summary>
    public static class GraphicsLevel
    {
        public static int Level
        {
            get => _forced >= 0 ? _forced : Mathf.Clamp(PlayerPrefs.GetInt("set.graphics", Application.isMobilePlatform ? 1 : 2), 0, 2);
            set { PlayerPrefs.SetInt("set.graphics", Mathf.Clamp(value, 0, 2)); PlayerPrefs.Save(); Apply(); }
        }

        static int _forced = -1;
        /// <summary>For the tests: a level for this run only, without touching the player's setting; -1 for none.</summary>
        public static void Force(int level) => _forced = level;

        public static string Name(int level) => level == 0 ? "NISKA" : level == 2 ? "VISOKA" : "SREDNJA";

        /// <summary>Sparks and bursts: fewer on low.</summary>
        public static float Particles => Level == 0 ? 0.4f : Level == 1 ? 0.75f : 1f;

        public static void Apply()
        {
            int level = Level;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
            {
                pipeline.renderScale = level == 0 ? 0.72f : level == 1 ? 0.88f : 1f;
                pipeline.shadowDistance = level == 0 ? 0f : level == 1 ? 22f : 40f;
                pipeline.msaaSampleCount = level == 2 ? 4 : level == 1 ? 2 : 1;
            }
            // Contact shading in corners costs a full-screen pass: only on high.
            foreach (var feature in Resources.FindObjectsOfTypeAll<ScreenSpaceAmbientOcclusion>()) feature.SetActive(level == 2);
            QualitySettings.skinWeights = level >= 1 ? SkinWeights.FourBones : SkinWeights.TwoBones;
            int off = 0;
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional && light.shadows != LightShadows.None || light.name == "Sun")
                    light.shadows = level == 0 ? LightShadows.None : level == 1 ? LightShadows.Hard : LightShadows.Soft;
            foreach (var skin in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                bool player = skin.transform.root.name.StartsWith("Player Character");
                bool cast = level == 2 || level == 1 && player;
                skin.shadowCastingMode = cast ? ShadowCastingMode.On : ShadowCastingMode.Off;
                skin.skinnedMotionVectors = false;
                if (!cast) off++;
            }
            FileLog.Write($"[Arcade] Graphics {Name(level)}: render scale {(level == 0 ? 0.72f : level == 1 ? 0.88f : 1f)}, shadows off on {off} skinned meshes");
        }
    }
}
