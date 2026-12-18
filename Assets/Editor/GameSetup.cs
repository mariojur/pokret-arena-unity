using System.Collections.Generic;
using System.IO;
using System.Linq;
using PokretArena.Game;
using PokretArena.Pose;
using PokretArena.UI;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PokretArena.EditorTools
{
    /// <summary>Builds the scenes of the game itself, the main menu and the penalties, and puts them in the build.</summary>
    public static class GameSetup
    {
        const string MenuPath = "Assets/Scenes/MainMenu.unity", PenaltyPath = "Assets/Scenes/Penali.unity";
        const string SimulateFlag = "Temp/pose-simulate.flag";

        [MenuItem("Pokret Arena/Složi igru (izbornik i Penali)")]
        public static void BuildAll()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Game] Stop Play mode first");
                return;
            }
            var library = AssetDatabase.LoadAllAssetsAtPath(LookTestSetup.Models + "/Animations/UAL1_Standard.fbx").OfType<AnimationClip>().ToDictionary(clip => clip.name);
            var male = AssetDatabase.LoadAssetAtPath<GameObject>(LookTestSetup.Models + "/Characters/Superhero_Male_FullBody.fbx");
            FootballClips.BuildAll(male, library["Idle_Loop"], LookTestSetup.Animations);
            LookTestSetup.ImproveRendering();

            BuildMenu(library);
            BuildPenalties(library, male);

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MenuPath, true), new EditorBuildSettingsScene(PenaltyPath, true) };
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(MenuPath);
            Debug.Log("[Game] Main menu and penalty scenes built");
        }

        [MenuItem("Pokret Arena/Test: simulirani igrač (bez kamere)")]
        static void ToggleSimulation()
        {
            bool on = !File.Exists(SimulateFlag);
            if (on) File.WriteAllText(SimulateFlag, "on");
            else File.Delete(SimulateFlag);
            Debug.Log($"[Game] Simulated player {(on ? "on" : "off")}; it applies from the next Play");
        }

        [MenuItem("Pokret Arena/Test: simulirani igrač (bez kamere)", true)]
        static bool ToggleSimulationCheck()
        {
            Menu.SetChecked("Pokret Arena/Test: simulirani igrač (bez kamere)", File.Exists(SimulateFlag));
            return true;
        }

        [MenuItem("Pokret Arena/Snimi sliku igre")]
        static void Capture()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[Game] Start Play mode first");
                return;
            }
            if (PoseTracker.Instance != null && !PoseTracker.Instance.Simulated)
            {
                // The picture would show the camera image of the room.
                Debug.LogWarning("[Game] Screenshots are taken only with the simulated player");
                return;
            }
            Directory.CreateDirectory("Screenshots");
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            string path = $"Screenshots/Igra_{scene}_{System.DateTime.Now:HHmmss}.png";
            ScreenCapture.CaptureScreenshot(path);
            Debug.Log("[Game] Screenshot " + path);
        }

        [MenuItem("Pokret Arena/Test: ruka na gumbu Penali")]
        static void PointAtPlay()
        {
            if (HandCursor.Instance != null) HandCursor.Instance.SimulatedPoint = new Vector2(0.2f, 0.6f);
        }

        static void BuildMenu(Dictionary<string, AnimationClip> library)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            LookTestSetup.BuildLighting();
            StadiumBuilder.Build(LookTestSetup.Materials, LookTestSetup.Meshes);

            // The keeper waits in goal and the ball lies on the spot, as a hint of the game.
            var keeper = BuildKeeper(library, false);
            keeper.transform.position = new Vector3(0f, 0f, -0.35f);
            LookTestSetup.BuildBall().position = new Vector3(0f, 0.11f, -11f);

            var camera = BuildCamera(new Vector3(20f, 14f, -30f), new Vector3(0f, 2f, -20f), 50f);
            AddSystems();
            new GameObject("Main Menu").AddComponent<MainMenu>().Assign(camera);
            EditorSceneManager.SaveScene(scene, MenuPath);
        }

        static void BuildPenalties(Dictionary<string, AnimationClip> library, GameObject male)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            LookTestSetup.BuildLighting();
            StadiumBuilder.Build(LookTestSetup.Materials, LookTestSetup.Meshes);

            var shooter = LookTestSetup.BuildShooter(male, library);
            var keeper = BuildKeeper(library, true);
            keeper.transform.position = new Vector3(0f, 0f, -0.45f);
            var rig = keeper.gameObject.AddComponent<KeeperRig>();
            var ball = LookTestSetup.BuildBall();

            Vector3 ballSpot = new Vector3(0f, 0.11f, -11f);
            Vector3 kick = LookTestSetup.KickSpot(shooter, ballSpot), start = kick + new Vector3(-0.55f, 0f, -2.75f);
            shooter.transform.position = start;
            ball.position = ballSpot;

            // Behind and above the keeper: the player sees the keeper from behind and the shooter above the keeper's head.
            var camera = BuildCamera(new Vector3(0f, 5f, 7f), new Vector3(0f, 0f, -5.4f), 44f);
            // The net would cover the whole view from behind the goal. The ball still stops where the net is.
            const int hidden = 1;
            GameObject.Find("Stadium/Goal/Net").layer = hidden;
            camera.cullingMask &= ~(1 << hidden);
            AddSystems();
            var crowd = GameObject.Find("Stadium/Crowd").transform;
            new GameObject("Penalty Game").AddComponent<PenaltyGame>().Assign(shooter, rig, ball, crowd, camera, ballSpot, kick, start, FootballClips.KickContact);
            EditorSceneManager.SaveScene(scene, PenaltyPath);
        }

        static Animator BuildKeeper(Dictionary<string, AnimationClip> library, bool driven)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(LookTestSetup.Models + "/Characters/Superhero_Male_FullBody.fbx");
            var keeper = LookTestSetup.BuildPlayer("Keeper", model, "MaleDark", "T_Superhero_Male_Dark", "Hair_Buzzed", new Color(0.07f, 0.05f, 0.04f), "Keeper",
                new Color(0.08f, 0.1f, 0.14f), new Color(0.66f, 0.85f, 0.1f), new Color(1f, 0.45f, 0.1f));
            var controller = LookTestSetup.BuildController(driven ? "KeeperPlayer" : "KeeperMenu", new Dictionary<string, AnimationClip>
            {
                ["Ready"] = AssetDatabase.LoadAssetAtPath<AnimationClip>(LookTestSetup.Animations + "/KeeperReady.anim"),
            });
            if (driven)
            {
                // The player's arms are applied on top of the ready stance.
                var layers = controller.layers;
                layers[0].iKPass = true;
                controller.layers = layers;
            }
            keeper.runtimeAnimatorController = controller;
            return keeper;
        }

        static Camera BuildCamera(Vector3 position, Vector3 lookAt, float fieldOfView)
        {
            var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            camera.tag = "MainCamera";
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 400f;
            camera.fieldOfView = fieldOfView;
            camera.transform.position = position;
            camera.transform.LookAt(lookAt);
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            return camera;
        }

        /// <summary>The camera tracker, which stays from scene to scene, and the hand pointer.</summary>
        static void AddSystems()
        {
            new GameObject("Pose Tracker").AddComponent<PoseTracker>();
            new GameObject("Hand Cursor").AddComponent<HandCursor>();
        }
    }
}
