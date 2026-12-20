using System.Collections.Generic;
using System.IO;
using System.Linq;
using PokretArena.Arcade;
using UnityEditor.Animations;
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

        /// <summary>Scene name and the game's component; the menu shows a tile for each game in <see cref="GameCatalog.Games"/>.</summary>
        static readonly (string scene, System.Type game)[] Scenes =
        {
            ("MainMenu", typeof(ArcadeMenu)),
            ("Rez", typeof(SliceGame)),
            ("Boks", typeof(BoxGame)),
            ("Zid", typeof(WallGame)),
            ("Ritam", typeof(RhythmGame)),
            ("Tenis", typeof(TennisGame)),
            ("Mjehurici", typeof(BubbleGame)),
            ("Sprint", typeof(SprintGame)),
            ("Skok", typeof(JumpGame)),
            ("Odbojka", typeof(VolleyGame)),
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
            PolyHavenImport.MakeMaterials();
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>();
            for (int i = 0; i < Scenes.Length; i++)
            {
                string path = $"Assets/Scenes/{Scenes[i].scene}.unity";
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                GameSetup.BuildCamera(new Vector3(0f, 1.45f, -3.3f), new Vector3(0f, 1.25f, 1f), 52f);
                GameSetup.AddSystems();
                new GameObject(Scenes[i].scene).AddComponent(Scenes[i].game);
                if (Scenes[i].scene == "MainMenu") MenuPeople();
                // Two real players where two can play with characters: the wall, the sprint lanes and the boxing match.
                if (Scenes[i].scene is "Zid" or "Ritam" or "Sprint" or "Skok" or "Boks") PlayerCharacters(Scenes[i].scene is "Zid" or "Sprint" or "Boks" ? 2 : 1);
                if (Scenes[i].scene is "Sprint" or "Odbojka" or "Boks" or "Ritam" or "Tenis") Opponents(Scenes[i].scene);
                EditorSceneManager.SaveScene(scene, path);
                // Only the menu and the games it shows go into the build (GameCatalog.Games); the hidden ones stay out.
                if (Scenes[i].scene == "MainMenu" || GameCatalog.Find(Scenes[i].scene) >= 0) list.Add(new EditorBuildSettingsScene(path, true));
            }
            EditorBuildSettings.scenes = list.ToArray();
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
            Debug.Log("[Arcade] Menu and games built: " + string.Join(", ", System.Array.ConvertAll(Scenes, s => s.scene)));
        }

        /// <summary>Two cheerful people on the beach behind the menu: one dances, one shadow-boxes.</summary>
        static void MenuPeople()
        {
            var library = AssetDatabase.LoadAllAssetsAtPath(LookTestSetup.Models + "/Animations/UAL1_Standard.fbx").OfType<AnimationClip>().ToDictionary(clip => clip.name);
            var root = new GameObject("Menu People").transform;

            var female = AssetDatabase.LoadAssetAtPath<GameObject>(LookTestSetup.Models + "/Characters/Superhero_Female_FullBody.fbx");
            var dancer = LookTestSetup.BuildPlayer("Menu Dancer", female, "Female", "T_Superhero_Female_Light_BaseColor", "Hair_Buns", new Color(0.35f, 0.2f, 0.1f), "None",
                new Color(0.12f, 0.42f, 0.36f), Color.white, new Color(0.95f, 0.45f, 0.3f));
            Shirt(dancer, new Color(1f, 0.55f, 0.35f));
            dancer.runtimeAnimatorController = LookTestSetup.BuildController("MenuDancer", new Dictionary<string, AnimationClip> { ["Dance"] = library["Dance_Loop"] });
            dancer.transform.SetParent(root, false);
            dancer.transform.localPosition = new Vector3(-4.5f, 0f, 2.6f);
            dancer.transform.localRotation = Quaternion.Euler(0f, -25f, 0f);

            var male = AssetDatabase.LoadAssetAtPath<GameObject>(LookTestSetup.Models + "/Characters/Superhero_Male_FullBody.fbx");
            var boxer = LookTestSetup.BuildPlayer("Menu Boxer", male, "MaleDark", "T_Superhero_Male_Dark", "Hair_Buzzed", new Color(0.07f, 0.05f, 0.04f), "None",
                new Color(0.15f, 0.2f, 0.3f), Color.white, new Color(0.2f, 0.7f, 0.55f));
            Shirt(boxer, new Color(0.2f, 0.65f, 0.55f));
            // Jab, cross, a moment of rest, and again.
            var controller = LookTestSetup.BuildController("MenuBoxer", new Dictionary<string, AnimationClip>
            {
                ["Jab"] = library["Punch_Jab"],
                ["Cross"] = library["Punch_Cross"],
                ["Rest"] = library["Idle_Loop"],
            });
            var states = controller.layers[0].stateMachine.states.ToDictionary(s => s.state.name, s => s.state);
            void Then(string from, string to, float exit)
            {
                var move = states[from].AddTransition(states[to]);
                move.hasExitTime = true;
                move.exitTime = exit;
                move.duration = 0.15f;
            }
            Then("Jab", "Cross", 0.8f);
            Then("Cross", "Rest", 0.85f);
            Then("Rest", "Jab", 0.35f);
            controller.layers[0].stateMachine.defaultState = states["Jab"];
            boxer.runtimeAnimatorController = controller;
            boxer.transform.SetParent(root, false);
            boxer.transform.localPosition = new Vector3(4.5f, 0f, 2.6f);
            boxer.transform.localRotation = Quaternion.Euler(0f, 25f, 0f);
        }

        /// <summary>A plain coloured shirt instead of the football jersey picture.</summary>
        /// <summary>
        /// The real 3D players the pose moves (<see cref="PoseCharacter"/>): dressed Quaternius characters standing
        /// in an idle loop, named "Player Character" and "Player Character 2"; the game takes them over.
        /// </summary>
        static void PlayerCharacters(int count)
        {
            var library = AssetDatabase.LoadAllAssetsAtPath(LookTestSetup.Models + "/Animations/UAL1_Standard.fbx").OfType<AnimationClip>().ToDictionary(clip => clip.name);
            for (int i = 0; i < count; i++)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(LookTestSetup.Models + (i == 0 ? "/Characters/Superhero_Male_FullBody.fbx" : "/Characters/Superhero_Female_FullBody.fbx"));
                var person = i == 0
                    ? LookTestSetup.BuildPlayer("Player Character", model, "Male", "T_Superhero_Male_Ligh", "Hair_Buzzed", new Color(0.3f, 0.2f, 0.12f), "None",
                        new Color(0.15f, 0.2f, 0.3f), Color.white, new Color(0.95f, 0.95f, 0.95f), "Kit Male")
                    : LookTestSetup.BuildPlayer("Player Character 2", model, "Female", "T_Superhero_Female_Light_BaseColor", "Hair_Buns", new Color(0.35f, 0.2f, 0.1f), "None",
                        new Color(0.15f, 0.2f, 0.3f), Color.white, new Color(0.95f, 0.95f, 0.95f), "Kit Female");
                Shirt(person, i == 0 ? new Color(0.25f, 0.6f, 0.95f) : new Color(1f, 0.5f, 0.4f));
                person.runtimeAnimatorController = LookTestSetup.BuildController("PlayerIdle", new Dictionary<string, AnimationClip> { ["Idle"] = library["Idle_Loop"] });
                person.transform.position = new Vector3(i * 3f, 0f, 0f);
            }
        }

        /// <summary>
        /// Real people for the rivals: runners for the sprint, two volleyball players, the sparring partner, and a
        /// dancer to copy in the rhythm game ("Opponent 1", "Opponent 2"; the game moves and animates them).
        /// </summary>
        static void Opponents(string scene)
        {
            var library = AssetDatabase.LoadAllAssetsAtPath(LookTestSetup.Models + "/Animations/UAL1_Standard.fbx").OfType<AnimationClip>().ToDictionary(clip => clip.name);
            var male = AssetDatabase.LoadAssetAtPath<GameObject>(LookTestSetup.Models + "/Characters/Superhero_Male_FullBody.fbx");
            var female = AssetDatabase.LoadAssetAtPath<GameObject>(LookTestSetup.Models + "/Characters/Superhero_Female_FullBody.fbx");
            string Clip(params string[] names) { foreach (var n in names) if (library.ContainsKey(n)) return n; return "Idle_Loop"; }
            var clips = scene switch
            {
                "Sprint" => new[] { Clip("Sprint_Loop", "Jog_Fwd_Loop", "Walk_Loop") },
                "Odbojka" => new[] { Clip("Idle_Loop"), Clip("Idle_Loop") },
                "Boks" => new[] { Clip("Idle_Loop") },
                "Tenis" => new[] { Clip("Idle_Loop") },
                _ => new[] { Clip("Idle_Loop"), Clip("Idle_Loop"), Clip("Idle_Loop"), Clip("Idle_Loop"), Clip("Idle_Loop") },
            };
            for (int i = 0; i < clips.Length; i++)
            {
                bool woman = i % 2 == (scene is "Odbojka" or "Ritam" or "Tenis" ? 0 : 1);
                var person = woman
                    ? LookTestSetup.BuildPlayer($"{scene} Opponent {i + 1}", female, "Female", "T_Superhero_Female_Light_BaseColor", "Hair_Buns", new Color(0.1f, 0.07f, 0.05f), "None",
                        new Color(0.2f, 0.2f, 0.25f), Color.white, new Color(0.95f, 0.45f, 0.3f), "Kit Female")
                    : LookTestSetup.BuildPlayer($"{scene} Opponent {i + 1}", male, "MaleDark", "T_Superhero_Male_Dark", "Hair_Buzzed", new Color(0.07f, 0.05f, 0.04f), "None",
                        new Color(0.2f, 0.2f, 0.25f), Color.white, new Color(0.95f, 0.45f, 0.3f), "Kit Male");
                Shirt(person, scene == "Sprint" ? new Color(0.95f, 0.75f, 0.2f) : new Color(0.95f, 0.45f, 0.3f));
                person.runtimeAnimatorController = LookTestSetup.BuildController($"{scene}Opponent{i}", new Dictionary<string, AnimationClip> { ["Move"] = library[clips[i]] });
                person.name = "Opponent " + (i + 1);
                person.transform.position = new Vector3(-3f - i * 2f, 0f, 8f);
            }
        }

        static void Shirt(Animator person, Color color)
        {
            foreach (var part in person.GetComponentsInChildren<SkinnedMeshRenderer>())
                if (part.name == "Jersey")
                {
                    var material = part.sharedMaterial;
                    material.SetTexture("_BaseMap", null);
                    material.SetColor("_BaseColor", color);
                    EditorUtility.SetDirty(material);
                }
        }

        static void MakeMaterials()
        {
            Directory.CreateDirectory(Folder);
            var sky = AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/ThirdParty/PolyHaven/kloofendal_43d_clear_puresky_2k.hdr");
            Save("Sky", "Skybox/Cubemap", m =>
            {
                m.SetTexture("_Tex", sky);
                m.SetFloat("_Exposure", 1.1f);
                m.SetFloat("_Rotation", 200f);
            });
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

        [MenuItem("Pokret Arena/Test: izbornik (slike svih stranica)")]
        static void TourMenu()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[Arcade] Press Play in the menu first"); return; }
            new GameObject("Menu Tour").AddComponent<MenuTour>();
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

        [MenuItem("Pokret Arena/Test: arkada Mjehurici (simulirani igrač)")]
        static void TestBubbles() => StartTest("Mjehurici");

        [MenuItem("Pokret Arena/Test: arkada MjehuriciMiran (simulirani igrač)")]
        static void TestBubblesIdle() => StartTest("Mjehurici", false, true);

        [MenuItem("Pokret Arena/Test: arkada Sprint (simulirani igrač)")]
        static void TestSprint() => StartTest("Sprint");

        [MenuItem("Pokret Arena/Test: arkada Skok (simulirani igrač)")]
        static void TestJump() => StartTest("Skok");

        [MenuItem("Pokret Arena/Test: arkada Odbojka (simulirani igrač)")]
        static void TestVolley() => StartTest("Odbojka");

        [MenuItem("Pokret Arena/Test: arkada RitamMiran (simulirani igrač)")]
        static void TestRhythmIdle() => StartTest("Ritam", false, true);

        [MenuItem("Pokret Arena/Test: arkada Boks2 (dva simulirana igrača)")]
        static void TestBoxTwo() => StartTest("Boks", true);

        [MenuItem("Pokret Arena/Test: arkada Rez2 (dva simulirana igrača)")]
        static void TestSliceTwo() => StartTest("Rez", true);

        [MenuItem("Pokret Arena/Test: arkada Sprint2 (dva simulirana igrača)")]
        static void TestSprintTwo() => StartTest("Sprint", true);

        [MenuItem("Pokret Arena/Test: praćenje dvoje (redoslijed, prolazak, odlazak)")]
        static void TestPeople()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[Arcade] Turn on the simulated player, press Play, then run the test"); return; }
            new GameObject("People Test").AddComponent<PeopleTest>();
        }

        [MenuItem("Pokret Arena/Test: arkada RezMiran (simulirani igrač)")]
        static void TestSliceIdle() => StartTest("Rez", false, true);

        [MenuItem("Pokret Arena/Test: arkada ZidMiran (simulirani igrač)")]
        static void TestWallIdle() => StartTest("Zid", false, true);

        [MenuItem("Pokret Arena/Test: geste (obje ruke, desna ruka, pauza, šaka)")]
        static void TestGestures()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[Arcade] Turn on the simulated player, press Play, then run the test"); return; }
            new GameObject("Gesture Test").AddComponent<GestureTest>();
        }

        /// <summary>
        /// Plays a recording from the phone (pokret-snimka-*.json, from Files > Na mom iPhoneu > Pokret Arena) into the game
        /// that is running, so the games can be tuned on the player's real movement. Needs the simulated player and Play.
        /// </summary>
        [MenuItem("Pokret Arena/Test: reproduciraj snimku pokreta…")]
        static void Replay()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[Arcade] Turn on the simulated player, press Play (in any game), then choose the recording"); return; }
            string path = EditorUtility.OpenFilePanel("Snimka pokreta", "Temp", "json");
            if (string.IsNullOrEmpty(path)) return;
            ArcadeGame.AutoStart = true;
            PokretArena.Pose.PoseReplay.Play(path);
        }

        /// <summary>For scripts: plays Temp/pose-replay.json.</summary>
        [MenuItem("Pokret Arena/Test: reproduciraj Temp-pose-replay.json")]
        static void ReplayFixed()
        {
            if (!Application.isPlaying) return;
            ArcadeGame.AutoStart = true;
            PokretArena.Pose.PoseReplay.Play("Temp/pose-replay.json");
        }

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
