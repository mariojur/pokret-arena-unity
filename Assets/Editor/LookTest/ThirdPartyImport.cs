using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PokretArena.EditorTools
{
    /// <summary>Import settings for the downloaded models, so that a fresh clone imports them the same way.</summary>
    sealed class ThirdPartyImport : AssetPostprocessor
    {
        const string Root = "Assets/ThirdParty/Quaternius/";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Root)) return;
            var importer = (ModelImporter)assetImporter;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importCameras = importer.importLights = false;
            bool animations = assetPath.Contains("/Animations/");
            importer.importAnimation = animations;
            importer.isReadable = !animations; // The kit builder reads the body meshes.
            importer.animationType = assetPath.Contains("/Hair/") ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.Human;
        }

        void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(Root)) return;
            var importer = (ModelImporter)assetImporter;
            importer.clipAnimations = importer.defaultClipAnimations.Select(clip =>
            {
                clip.name = clip.name.Split('|').Last();
                clip.loopTime = clip.name.EndsWith("_Loop");
                clip.lockRootRotation = clip.lockRootHeightY = clip.lockRootPositionXZ = true;
                clip.keepOriginalOrientation = clip.keepOriginalPositionY = clip.keepOriginalPositionXZ = true;
                return clip;
            }).ToArray();
        }

        void OnPreprocessTexture()
        {
            var importer = (TextureImporter)assetImporter;
            if (assetPath.StartsWith(Root))
            {
                importer.maxTextureSize = 1024;
                if (assetPath.Contains("_Normal")) importer.textureType = TextureImporterType.NormalMap;
            }
            else if (assetPath.StartsWith("Assets/ThirdParty/PolyHaven/"))
            {
                importer.textureShape = TextureImporterShape.TextureCube;
                // Blurs the smaller mipmaps, so that rough surfaces do not mirror the sun as white dots.
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
                importer.SetTextureSettings(settings);
                importer.maxTextureSize = 1024;
            }
        }
    }
}
