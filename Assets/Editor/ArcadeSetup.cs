using System.IO;
using PokretArena.Arcade;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PokretArena.EditorTools
{
    /// <summary>
    /// Builds the arcade games: the base materials in Resources/Arcade, the menu and one scene per game,
    /// and puts them in the build. The scenes hold only the camera and the systems; the games build the rest in code.
    /// </summary>
    public static class ArcadeSetup
    {
        const string Folder = "Assets/Resources/Arcade";

        /// <summary>Scene name and the game's component; the menu shows a tile for each game in <see cref="ArcadeMenu.Games"/>.</summary>
        static readonly (string scene, System.Type game)[] Scenes =
        {
            ("MainMenu", typeof(ArcadeMenu)),
            ("Rez", typeof(SliceGame)),
            ("Boks", typeof(BoxGame)),
            ("Zid", typeof(WallGame)),
            ("Ritam", typeof(RhythmGame)),
            ("Tenis", typeof(TennisGame)),
        };

        [MenuItem("Pokret Arena/Složi igre (izbornik i arkade)")]
        public static void BuildAll()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Arcade] Stop Play mode first");
                return;
            }
            MakeMaterials();
            var list = new EditorBuildSettingsScene[Scenes.Length];
            for (int i = 0; i < Scenes.Length; i++)
            {
                string path = $"Assets/Scenes/{Scenes[i].scene}.unity";
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                GameSetup.BuildCamera(new Vector3(0f, 1.45f, -3.3f), new Vector3(0f, 1.25f, 1f), 52f);
                GameSetup.AddSystems();
                new GameObject(Scenes[i].scene).AddComponent(Scenes[i].game);
                EditorSceneManager.SaveScene(scene, path);
                list[i] = new EditorBuildSettingsScene(path, true);
            }
            EditorBuildSettings.scenes = list;
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
            Debug.Log("[Arcade] Menu and games built: " + string.Join(", ", System.Array.ConvertAll(Scenes, s => s.scene)));
        }

        static void MakeMaterials()
        {
            Directory.CreateDirectory(Folder);
            Save("Glow", "Universal Render Pipeline/Unlit", m => { });
            Save("Fade", "Universal Render Pipeline/Unlit", m => Transparent(m, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, 0f));
            Save("Additive", "Universal Render Pipeline/Particles/Unlit", m =>
            {
                Transparent(m, BlendMode.SrcAlpha, BlendMode.One, 2f);
                m.SetFloat("_Cull", (float)CullMode.Off);
            });
            Save("Lit", "Universal Render Pipeline/Lit", m =>
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                m.SetFloat("_Smoothness", 0.85f);
            });
        }

        static void Transparent(Material m, BlendMode source, BlendMode target, float blend)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", blend);
            m.SetFloat("_SrcBlend", (float)source);
            m.SetFloat("_DstBlend", (float)target);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)target);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        static void Save(string name, string shader, System.Action<Material> setup)
        {
            string path = $"{Folder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find(shader)) { name = name };
                setup(material);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = Shader.Find(shader);
                setup(material);
                EditorUtility.SetDirty(material);
            }
        }

        [MenuItem("Pokret Arena/Test: arkada Rez (simulirani igrač)")]
        static void TestSlice() => StartTest("Rez");

        [MenuItem("Pokret Arena/Test: arkada Boks (simulirani igrač)")]
        static void TestBox() => StartTest("Boks");

        [MenuItem("Pokret Arena/Test: arkada Zid (simulirani igrač)")]
        static void TestWall() => StartTest("Zid");

        [MenuItem("Pokret Arena/Test: arkada Zid2 (simulirani igrač)")]
        static void TestWallTwo() => StartTest("Zid", true);

        [MenuItem("Pokret Arena/Test: arkada Ritam (simulirani igrač)")]
        static void TestRhythm() => StartTest("Ritam");

        [MenuItem("Pokret Arena/Test: arkada Tenis (simulirani igrač)")]
        static void TestTennis() => StartTest("Tenis");

        [MenuItem("Pokret Arena/Test: arkada RitamMiran (simulirani igrač)")]
        static void TestRhythmIdle() => StartTest("Ritam", false, true);

        [MenuItem("Pokret Arena/Test: arkada ZidMiran (simulirani igrač)")]
        static void TestWallIdle() => StartTest("Zid", false, true);

        static void StartTest(string scene, bool two = false, bool idle = false)
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[Arcade] Turn on the simulated player, press Play, then run the test");
                return;
            }
            var test = new GameObject("Arcade Test").AddComponent<ArcadeTest>();
            test.scene = scene;
            test.twoPlayers = two;
            test.idle = idle;
        }
    }
}
