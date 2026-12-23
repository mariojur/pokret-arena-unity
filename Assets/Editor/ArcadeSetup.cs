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
            ("Kuglanje", typeof(BowlingGame)),
            ("Jetski", typeof(RaceGame)),
            ("Penjanje", typeof(ClimbGame)),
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
                    or "SkokVis" or "Prepone" or "Nogomet" or "Refleksi" or "Staza" or "Rijeka" or "Tenis" or "Kuglanje" or "Jetski" or "Penjanje") PlayerCharacters(2);
                if (Scenes[i].scene is "Sprint" or "Odbojka" or "Boks" or "Ritam" or "Tenis" or "Prepone" or "Nogomet" or "StolniTenis" or "Kuglanje" or "Jetski" or "Penjanje" or "Gadanje") Opponents(Scenes[i].scene);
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

            var dancer = Person("Menu Dancer", true, 0, 3, 2, 1, 0, 2);
            dancer.runtimeAnimatorController = LookTestSetup.BuildController("MenuDancer", new Dictionary<string, AnimationClip> { ["Dance"] = library["Dance_Loop"] });
            dancer.transform.SetParent(root, false);
            dancer.transform.localPosition = new Vector3(-4.5f, 0f, 2.6f);
            dancer.transform.localRotation = Quaternion.Euler(0f, -25f, 0f);

            var boxer = Person("Menu Boxer", false, 4, 1, 0, 0, 2, 0);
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

        /// <summary>
        /// The real 3D players the pose moves (<see cref="PoseCharacter"/>): realistic people (<see cref="HumanBuilder"/>) standing
        /// in an idle loop, named "Player Character" and "Player Character 2"; the game takes them over.
        /// </summary>
        static AnimatorController _idle;

        /// <summary>A realistic person in the scene. With a look given they put it on themselves; a player gets theirs from the profile.</summary>
        static Animator Person(string name, bool female, int skin = -1, int hair = 0, int hairColor = 0, int shirt = 0, int shorts = 0, int shoes = 0)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/People/{(female ? "Female" : "Male")}.prefab");
            var person = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            person.name = name;
            var look = person.GetComponent<PersonSkins>();
            look.dressed = skin >= 0;
            (look.skin, look.hair, look.hairColor, look.shirt, look.shorts, look.shoes) = (Mathf.Max(0, skin), hair, hairColor, shirt, shorts, shoes);
            return person.GetComponent<Animator>();
        }

        /// <summary>
        /// Per player two bodies, a man and a woman ("Player Character" and "Player Character Alt"; player 2's main one
        /// is the woman), each with every hair style on it, named "Hair:..."; the profile picks the body, hair and
        /// colours when the game starts (<see cref="CharacterStyle"/>).
        /// </summary>
        static void PlayerCharacters(int count, Vector3 origin = default)
        {
            var library = AssetDatabase.LoadAllAssetsAtPath(LookTestSetup.Models + "/Animations/UAL1_Standard.fbx").OfType<AnimationClip>().ToDictionary(clip => clip.name);
            for (int i = 0; i < count; i++)
                foreach (bool alternative in new[] { false, true })
                {
                    bool female = (i == 1) != alternative;
                    string name = (i == 0 ? "Player Character" : "Player Character 2") + (alternative ? " Alt" : "");
                    var person = Person(name, female);
                    // One controller for all: building it again would delete the one the characters before hold.
                    if (_idle == null) _idle = LookTestSetup.BuildController("PlayerIdle", new Dictionary<string, AnimationClip> { ["Idle"] = library["Idle_Loop"] });
                    person.runtimeAnimatorController = _idle;
                    person.transform.position = origin + new Vector3(i * 3f + (alternative ? 1.5f : 0f), 0f, alternative ? -30f : 0f);
                }
        }

        /// <summary>
        /// Real people for the rivals: runners for the sprint, two volleyball players, the sparring partner, and a
        /// dancer to copy in the rhythm game ("Opponent 1", "Opponent 2"; the game moves and animates them).
        /// </summary>
        static void Opponents(string scene)
        {
            var library = AssetDatabase.LoadAllAssetsAtPath(LookTestSetup.Models + "/Animations/UAL1_Standard.fbx").OfType<AnimationClip>().ToDictionary(clip => clip.name);
            string Clip(params string[] names) { foreach (var n in names) if (library.ContainsKey(n)) return n; return "Idle_Loop"; }
            var clips = scene switch
            {
                "Sprint" or "Prepone" => new[] { Clip("Sprint_Loop", "Jog_Fwd_Loop", "Walk_Loop") },
                "Nogomet" => new[] { Clip("Idle_Loop"), Clip("Idle_Loop") },
                "StolniTenis" => new[] { Clip("Idle_Loop") },
                "Odbojka" => new[] { Clip("Idle_Loop"), Clip("Idle_Loop") },
                "Boks" => new[] { Clip("Idle_Loop") },
                "Tenis" => new[] { Clip("Idle_Loop") },
                "Gadanje" => new[] { Clip("Idle_Loop") },
                "Penjanje" => new[] { Clip("Idle_Loop"), Clip("Idle_Loop"), Clip("Idle_Loop") },
                "Jetski" => new[] { Clip("Idle_Loop"), Clip("Idle_Loop"), Clip("Idle_Loop") },
                "Kuglanje" => new[] { Clip("Idle_Loop"), Clip("Idle_Loop"), Clip("Idle_Loop") },
                _ => new[] { Clip("Idle_Loop"), Clip("Idle_Loop"), Clip("Idle_Loop"), Clip("Idle_Loop"), Clip("Idle_Loop") },
            };
            for (int i = 0; i < clips.Length; i++)
            {
                bool woman = i % 2 == (scene is "Odbojka" or "Ritam" or "Tenis" ? 0 : 1);
                // Not all alike: skin, hair and its colour go round; the shirt says which side they are on.
                int look = i + scene.Length;
                var person = Person("Opponent " + (i + 1), woman, new[] { 1, 4, 0, 3, 2 }[look % 5], woman ? 3 + look % 3 : 1 + look % 2, new[] { 1, 0, 3, 0, 2 }[look % 5],
                    scene == "Sprint" ? 5 : 1, 4, look % 3);
                person.runtimeAnimatorController = LookTestSetup.BuildController($"{scene}Opponent{i}", new Dictionary<string, AnimationClip> { ["Move"] = library[clips[i]] });
                person.transform.position = new Vector3(-3f - i * 2f, 0f, 8f);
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

        [MenuItem("Pokret Arena/Test: arkada BoksMiran (simulirani igrač)")]
        static void TestBoxIdle() => StartTest("Boks", false, true);

        [MenuItem("Pokret Arena/Test: arkada BoksGard (simulirani igrač)")]
        static void TestBoxGuard()
        {
            StartTest("Boks");
            var test = Object.FindAnyObjectByType<ArcadeTest>();
            if (test != null) test.guard = true;
        }

        [MenuItem("Pokret Arena/Test: arkada BoksUdarci (simulirani igrač)")]
        static void TestBoxPunches()
        {
            StartTest("Boks");
            var test = Object.FindAnyObjectByType<ArcadeTest>();
            if (test != null) test.punches = true;
        }

        [MenuItem("Pokret Arena/Test: arkada Cekanje (simulirani igrač)")]
        static void TestJoin()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[Arcade] Turn on the simulated player, press Play, then run the test"); return; }
            new GameObject("Join Test").AddComponent<JoinTest>();
        }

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

        [MenuItem("Pokret Arena/Test: arkada SprintMiran (simulirani igrač)")]
        static void TestSprintIdle() => StartTest("Sprint", false, true);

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

        [MenuItem("Pokret Arena/Test: arkada Penjanje (simulirani igrač)")]
        static void TestClimb() => StartTest("Penjanje");

        [MenuItem("Pokret Arena/Test: arkada Penjanje2 (dva simulirana igrača)")]
        static void TestClimbTwo() => StartTest("Penjanje", true);

        [MenuItem("Pokret Arena/Test: arkada PenjanjeMiran (simulirani igrač)")]
        static void TestClimbIdle() => StartTest("Penjanje", false, true);

        [MenuItem("Pokret Arena/Test: arkada Jetski (simulirani igrač)")]
        static void TestRace() => StartTest("Jetski");

        [MenuItem("Pokret Arena/Test: arkada Jetski2 (dva simulirana igrača)")]
        static void TestRaceTwo() => StartTest("Jetski", true);

        [MenuItem("Pokret Arena/Test: arkada JetskiMiran (simulirani igrač)")]
        static void TestRaceIdle() => StartTest("Jetski", false, true);

        [MenuItem("Pokret Arena/Test: arkada Kuglanje (simulirani igrač)")]
        static void TestBowling() => StartTest("Kuglanje");

        [MenuItem("Pokret Arena/Test: arkada Kuglanje2 (dva simulirana igrača)")]
        static void TestBowlingTwo() => StartTest("Kuglanje", true);

        [MenuItem("Pokret Arena/Test: arkada KuglanjeMiran (simulirani igrač)")]
        static void TestBowlingIdle() => StartTest("Kuglanje", false, true);

        /// <summary>How many pins fall for each place the ball comes in, to check the pins against real bowling.</summary>
        [MenuItem("Pokret Arena/Test: čunjevi (tablica)")]
        static void PinTable()
        {
            var text = new System.Text.StringBuilder("[Pins] place: average, strikes\n");
            for (float x = 0f; x < 0.56f; x += 0.04f)
                foreach (float speed in new[] { 6f, 8.5f })
                {
                    int sum = 0, strikes = 0;
                    for (int i = 0; i < 200; i++)
                    {
                        var deck = new PinDeck(i * 7 + 1);
                        deck.Throw(x + (i % 10 - 4.5f) * 0.004f, -0.25f, speed);
                        deck.Run(2f);
                        int fell = 10 - deck.Standing;
                        sum += fell;
                        if (fell == 10) strikes++;
                    }
                    text.AppendLine($"{x:0.00} m at {speed:0.0} m/s: {sum / 200f:0.0}, {strikes / 2}%");
                }
            File.WriteAllText("Temp/pins.txt", text.ToString());
            Debug.Log(text);
        }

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
