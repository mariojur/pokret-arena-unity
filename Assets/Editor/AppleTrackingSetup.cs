using System.IO;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.XR.Management;

namespace PokretArena.EditorTools
{
    /// <summary>
    /// Sets up Apple's body tracking for the iPhone build: the ARKit provider in XR Plug-in Management, not started
    /// with the app (the tracker starts it only when Apple's tracking is chosen, because MediaPipe needs the camera otherwise).
    /// Runs by itself after scripts load, and from the menu.
    /// </summary>
    public static class AppleTrackingSetup
    {
        const string Folder = "Assets/XR";
        const string Loader = "UnityEngine.XR.ARKit.ARKitLoader";

        [InitializeOnLoadMethod]
        static void OnLoad() => EditorApplication.delayCall += () => Apply(false);

        [MenuItem("Pokret Arena/Apple praćenje tijela: postavi")]
        static void ApplyFromMenu() => Apply(true);

        public static void Apply(bool log)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget);
            if (perTarget == null)
            {
                var found = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget");
                if (found.Length > 0) perTarget = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(AssetDatabase.GUIDToAssetPath(found[0]));
            }
            if (perTarget == null)
            {
                Directory.CreateDirectory(Folder);
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perTarget, $"{Folder}/XRGeneralSettingsPerBuildTarget.asset");
                AssetDatabase.SaveAssets();
            }
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);

            bool changed = false;
            if (!perTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.iOS))
            {
                perTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.iOS);
                changed = true;
            }
            var settings = perTarget.SettingsForBuildTarget(BuildTargetGroup.iOS);
            if (settings.InitManagerOnStart)
            {
                settings.InitManagerOnStart = false;
                EditorUtility.SetDirty(settings);
                changed = true;
            }
            bool has = false;
            foreach (var loader in settings.Manager.activeLoaders)
                if (loader != null && loader.GetType().FullName == Loader) has = true;
            if (!has)
            {
                XRPackageMetadataStore.AssignLoader(settings.Manager, Loader, BuildTargetGroup.iOS);
                changed = true;
            }
            if (changed)
            {
                EditorUtility.SetDirty(perTarget);
                AssetDatabase.SaveAssets();
            }
            if (log || changed) Debug.Log($"[AppleTracking] iOS XR settings: ARKit provider {(has ? "already set" : "set")}, started by the game only");
        }
    }
}
