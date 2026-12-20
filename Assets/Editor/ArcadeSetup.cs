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
            ("Izbjegni", typeof(ReflexGame)),
            ("Lava", typeof(LavaGame)),
            ("SkokVis", typeof(HighJumpGame)),
            ("Prepone", typeof(HurdlesGame)),
            ("Nogomet", typeof(FootballGame)),
            ("StolniTenis", typeof(TableTennisGame)),
            ("Gadanje", typeof(TargetGame)),
            ("Refleksi", typeof(LightsGame)),
            ("Staza", typeof(CourseGame)),
            ("Rijeka", typeof(RiverGame)),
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
            _idle = null;
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>();
            for (int i = 0; i < Scenes.Length; i++)
            {
                string path = $"Assets/Scenes/{Scenes[i].scene}.unity";
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                GameSetup.BuildCamera(new Vector3(0f, 1.45f, -3.3f), new Vector3(0f, 1.25f, 1f), 52f);
                GameSetup.AddSystems();
                new GameObject(Scenes[i].scene).AddComponent(Scenes[i].game);
                if (Scenes[i].scene == "MainMenu") { MenuPeople(); PlayerCharacters(1, new Vector3(40f, 0f, 0f)); }
                // Two real players where two can play with characters: the wall, the sprint lanes and the boxing match.
                if (Scenes[i].scene is "Zid" or "Ritam" or "Sprint" or "Skok" or "Boks" or "Izbjegni" or "Lava"
                    or "SkokVis" or "Prepone" or "Nogomet" or "Refleksi" or "Staza" or "Rijeka") PlayerCharacters(2);
                if (Scenes[i].scene is "Sprint" or "Odbojka" or "Boks" or "Ritam" or "Tenis" or "Prepone" or "Nogomet" or "StolniTenis") Opponents(Scenes[i].scene);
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
        static AnimatorController _idle;

        static readonly string[] HairFiles = { "Hair_Buzzed", "Hair_SimpleParted", "Hair_Buns", "Hair_Beard" };

        /// <summary>
        /// Per player two bodies, a man and a woman ("Player Character" and "Player Character Alt"; player 2's main one
        /// is the woman), each with every hair style on it, named "Hair:..."; the profile picks the body, hair and
        /// colours when the game starts (<see cref="CharacterStyle"/>).
        /// </summary>
        static void PlayerCharacters(int count, Vector3 origin = default)
        {
            var library = AssetDatabase.LoadAllAssetsAtPath(LookTestSetup.Models + "/Animations/UAL1_Standard.fbx").OfType<AnimationClip>().ToDictionary(clip => clip.name);
            var maleModel = AssetDatabase.LoadAssetAtPath<GameObject>(LookTestSetup.Models + "/Characters/Superhero_Male_FullBody.fbx");
            var femaleModel = AssetDatabase.LoadAssetAtPath<GameObject>(LookTestSetup.Models + "/Characters/Superhero_Female_FullBody.fbx");
            for (int i = 0; i < count; i++)
                foreach (bool alternative in new[] { false, true })
                {
                    bool female = (i == 1) != alternative;
                    string name = (i == 0 ? "Player Character" : "Player Character 2") + (alternative ? " Alt" : "");
                    string hair = female ? "Hair_Buns" : "Hair_Buzzed";
                    var person = female
                        ? LookTestSetup.BuildPlayer(name, femaleModel, "Female", "T_Superhero_Female_Light_BaseColor", hair, new Color(0.35f, 0.2f, 0.1f), "None",
                            new Color(0.15f, 0.2f, 0.3f), Color.white, new Color(0.95f, 0.95f, 0.95f), "Kit Female")
                        : LookTestSetup.BuildPlayer(name, maleModel, "Male", "T_Superhero_Male_Ligh", hair, new Color(0.3f, 0.2f, 0.12f), "None",
                            new Color(0.15f, 0.2f, 0.3f), Color.white, new Color(0.95f, 0.95f, 0.95f), "Kit Male");
                    AllHair(person.gameObject, name, hair);
                    Shirt(person, i == 0 ? new Color(0.25f, 0.6f, 0.95f) : new Color(1f, 0.5f, 0.4f));
                    // One controller for all: building it again would delete the one the characters before hold.
                    if (_idle == null) _idle = LookTestSetup.BuildController("PlayerIdle", new Dictionary<string, AnimationClip> { ["Idle"] = library["Idle_Loop"] });
                    person.runtimeAnimatorController = _idle;
                    person.transform.position = origin + new Vector3(i * 3f + (alternative ? 1.5f : 0f), 0f, alternative ? -30f : 0f);
                }
        }

        /// <summary>Adds the hair styles the character does not have yet; all are named "Hair:file" and switched by the profile.</summary>
        static void AllHair(GameObject person, string name, string first)
        {
            var current = person.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.sharedMaterial != null && r.sharedMaterial.name == "Hair " + name && r.name != "Eyebrows");
            current.name = "Hair:" + first;
            foreach (string file in HairFiles)
                if (file != first) KitBuilder.AddHair(person, $"{LookTestSetup.Models}/Hair/{file}.fbx", current.sharedMaterial).name = "Hair:" + file;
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
                "Sprint" or "Prepone" => new[] { Clip("Sprint_Loop", "Jog_Fwd_Loop", "Walk_Loop") },
                "Nogomet" => new[] { Clip("Idle_Loop"), Clip("Idle_Loop") },
                "StolniTenis" => new[] { Clip("Idle_Loop") },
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

        [MenuItem("Pokret Arena/Test: načini igre (profili, 1 na 1, suradnja, turnir, party, izazov)")]
        static void TestModes()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[Arcade] Turn on the simulated player, press Play, then run the test"); return; }
            new GameObject("Modes Test").AddComponent<ModesTest>();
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

        [MenuItem("Pokret Arena/Test: arkada Skok2 (dva simulirana igrača)")]
        static void TestJumpTwo() => StartTest("Skok", true);

        [MenuItem("Pokret Arena/Test: arkada Odbojka2 (dva simulirana igrača)")]
        static void TestVolleyTwo() => StartTest("Odbojka", true);

        [MenuItem("Pokret Arena/Test: arkada Tenis2 (dva simulirana igrača)")]
        static void TestTennisTwo() => StartTest("Tenis", true);

        [MenuItem("Pokret Arena/Test: arkada Ritam2 (dva simulirana igrača)")]
        static void TestRhythmTwo() => StartTest("Ritam", true);

        [MenuItem("Pokret Arena/Test: arkada SkokMiran (simulirani igrač)")]
        static void TestJumpIdle() => StartTest("Skok", false, true);

        [MenuItem("Pokret Arena/Test: arkada OdbojkaMiran (simulirani igrač)")]
        static void TestVolleyIdle() => StartTest("Odbojka", false, true);

        [MenuItem("Pokret Arena/Test: arkada TenisMiran (simulirani igrač)")]
        static void TestTennisIdle() => StartTest("Tenis", false, true);

        [MenuItem("Pokret Arena/Test: arkada Izbjegni (simulirani igrač)")]
        static void TestReflex() => StartTest("Izbjegni");

        [MenuItem("Pokret Arena/Test: arkada Izbjegni2 (dva simulirana igrača)")]
        static void TestReflexTwo() => StartTest("Izbjegni", true);

        [MenuItem("Pokret Arena/Test: arkada IzbjegniMiran (simulirani igrač)")]
        static void TestReflexIdle() => StartTest("Izbjegni", false, true);

        [MenuItem("Pokret Arena/Test: arkada Lava (simulirani igrač)")]
        static void TestLava() => StartTest("Lava");

        [MenuItem("Pokret Arena/Test: arkada Lava2 (dva simulirana igrača)")]
        static void TestLavaTwo() => StartTest("Lava", true);

        [MenuItem("Pokret Arena/Test: arkada LavaMiran (simulirani igrač)")]
        static void TestLavaIdle() => StartTest("Lava", false, true);

        [MenuItem("Pokret Arena/Test: arkada SkokVis (simulirani igrač)")]
        static void TestSkokVis() => StartTest("SkokVis");

        [MenuItem("Pokret Arena/Test: arkada SkokVis2 (dva simulirana igrača)")]
        static void TestSkokVisTwo() => StartTest("SkokVis", true);

        [MenuItem("Pokret Arena/Test: arkada SkokVisMiran (simulirani igrač)")]
        static void TestSkokVisIdle() => StartTest("SkokVis", false, true);

        [MenuItem("Pokret Arena/Test: arkada Prepone (simulirani igrač)")]
        static void TestPrepone() => StartTest("Prepone");

        [MenuItem("Pokret Arena/Test: arkada Prepone2 (dva simulirana igrača)")]
        static void TestPreponeTwo() => StartTest("Prepone", true);

        [MenuItem("Pokret Arena/Test: arkada PreponeMiran (simulirani igrač)")]
        static void TestPreponeIdle() => StartTest("Prepone", false, true);

        [MenuItem("Pokret Arena/Test: arkada Nogomet (simulirani igrač)")]
        static void TestNogomet() => StartTest("Nogomet");

        [MenuItem("Pokret Arena/Test: arkada Nogomet2 (dva simulirana igrača)")]
        static void TestNogometTwo() => StartTest("Nogomet", true);

        [MenuItem("Pokret Arena/Test: arkada NogometMiran (simulirani igrač)")]
        static void TestNogometIdle() => StartTest("Nogomet", false, true);

        [MenuItem("Pokret Arena/Test: arkada StolniTenis (simulirani igrač)")]
        static void TestStolniTenis() => StartTest("StolniTenis");

        [MenuItem("Pokret Arena/Test: arkada StolniTenis2 (dva simulirana igrača)")]
        static void TestStolniTenisTwo() => StartTest("StolniTenis", true);

        [MenuItem("Pokret Arena/Test: arkada StolniTenisMiran (simulirani igrač)")]
        static void TestStolniTenisIdle() => StartTest("StolniTenis", false, true);

        [MenuItem("Pokret Arena/Test: arkada Gadanje (simulirani igrač)")]
        static void TestGadanje() => StartTest("Gadanje");

        [MenuItem("Pokret Arena/Test: arkada Gadanje2 (dva simulirana igrača)")]
        static void TestGadanjeTwo() => StartTest("Gadanje", true);

        [MenuItem("Pokret Arena/Test: arkada GadanjeMiran (simulirani igrač)")]
        static void TestGadanjeIdle() => StartTest("Gadanje", false, true);

        [MenuItem("Pokret Arena/Test: arkada Refleksi (simulirani igrač)")]
        static void TestRefleksi() => StartTest("Refleksi");

        [MenuItem("Pokret Arena/Test: arkada Refleksi2 (dva simulirana igrača)")]
        static void TestRefleksiTwo() => StartTest("Refleksi", true);

        [MenuItem("Pokret Arena/Test: arkada RefleksiMiran (simulirani igrač)")]
        static void TestRefleksiIdle() => StartTest("Refleksi", false, true);

        [MenuItem("Pokret Arena/Test: arkada Staza (simulirani igrač)")]
        static void TestStaza() => StartTest("Staza");

        [MenuItem("Pokret Arena/Test: arkada Staza2 (dva simulirana igrača)")]
        static void TestStazaTwo() => StartTest("Staza", true);

        [MenuItem("Pokret Arena/Test: arkada StazaMiran (simulirani igrač)")]
        static void TestStazaIdle() => StartTest("Staza", false, true);

        [MenuItem("Pokret Arena/Test: arkada Rijeka (simulirani igrač)")]
        static void TestRijeka() => StartTest("Rijeka");

        [MenuItem("Pokret Arena/Test: arkada Rijeka2 (dva simulirana igrača)")]
        static void TestRijekaTwo() => StartTest("Rijeka", true);

        [MenuItem("Pokret Arena/Test: arkada RijekaMiran (simulirani igrač)")]
        static void TestRijekaIdle() => StartTest("Rijeka", false, true);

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
