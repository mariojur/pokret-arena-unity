using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PokretArena.EditorTools
{
    /// <summary>
    /// Import settings for the CC0 Poly Haven models and textures in Resources/PolyHaven: normal maps marked as such,
    /// meshes readable (the slicing game cuts fruit in half), no imported materials; and one URP material per model
    /// (Resources/PolyHaven/&lt;id&gt;/&lt;id&gt;.mat), with the leaf cut-out (alpha map) packed into the colour map.
    /// </summary>
    public sealed class PolyHavenImport : AssetPostprocessor
    {
        const string Root = "Assets/Resources/PolyHaven";

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root)) return;
            var importer = (TextureImporter)assetImporter;
            if (assetPath.Contains("_nor_gl")) importer.textureType = TextureImporterType.NormalMap;
            if (assetPath.Contains("_rough") || assetPath.Contains("_alpha")) importer.sRGBTexture = false;
            importer.maxTextureSize = 1024;
        }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Root)) return;
            var importer = (ModelImporter)assetImporter;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.isReadable = true;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
        }

        [MenuItem("Pokret Arena/Poly Haven: materijali")]
        public static void MakeMaterials()
        {
            AssetDatabase.Refresh();
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            foreach (var folder in Directory.GetDirectories(Root))
            {
                string id = Path.GetFileName(folder);
                if (id == "Textures") continue;
                string dir = folder.Replace('\\', '/');
                var diffuse = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{id}_diff_1k.jpg");
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{id}_nor_gl_1k.jpg");
                string alphaPath = $"{dir}/{id}_alpha_1k.jpg", leavesPath = $"{dir}/{id}_leaves.png";
                // Leaves: colour and cut-out packed once into one picture; the two maps are not kept.
                bool leaves = File.Exists(alphaPath) || File.Exists(leavesPath);
                if (leaves) diffuse = PackAlpha($"{dir}/{id}_diff_1k.jpg", alphaPath, leavesPath);

                string path = $"{dir}/{id}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(shader);
                    AssetDatabase.CreateAsset(material, path);
                }
                material.shader = shader;
                material.SetTexture("_BaseMap", diffuse);
                material.SetColor("_BaseColor", Color.white);
                if (normal != null)
                {
                    material.SetTexture("_BumpMap", normal);
                    material.EnableKeyword("_NORMALMAP");
                }
                material.SetFloat("_Smoothness", id.StartsWith("food") || id == "lemon" ? 0.45f : 0.15f);
                material.SetFloat("_EnvironmentReflections", 0f);
                material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                if (leaves)
                {
                    material.SetFloat("_AlphaClip", 1f);
                    material.SetFloat("_Cutoff", 0.45f);
                    material.EnableKeyword("_ALPHATEST_ON");
                    material.SetFloat("_Cull", (float)CullMode.Off);
                    material.renderQueue = (int)RenderQueue.AlphaTest;
                }
                material.enableInstancing = true;
                EditorUtility.SetDirty(material);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[PolyHaven] Materials made");
        }

        /// <summary>Writes the colour map with the alpha map in its alpha channel, for cut-out leaves.</summary>
        static Texture2D PackAlpha(string colourPath, string alphaPath, string outPath)
        {
            if (!File.Exists(outPath))
            {
                var colour = new Texture2D(2, 2);
                colour.LoadImage(File.ReadAllBytes(colourPath));
                var alpha = new Texture2D(2, 2);
                alpha.LoadImage(File.ReadAllBytes(alphaPath));
                var pixels = colour.GetPixels32();
                var mask = alpha.width == colour.width && alpha.height == colour.height ? alpha.GetPixels32() : null;
                for (int i = 0; i < pixels.Length; i++) pixels[i].a = mask != null ? mask[i].r : (byte)255;
                colour.SetPixels32(pixels);
                File.WriteAllBytes(outPath, colour.EncodeToPNG());
                Object.DestroyImmediate(colour);
                Object.DestroyImmediate(alpha);
                AssetDatabase.ImportAsset(outPath);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        }
    }
}
