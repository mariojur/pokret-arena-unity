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
            if (PoseTracker.Instance != null && !PoseTracker.Instance.Simulated && PoseTracker.Instance.CameraName != "test")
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

/// <summary>Puts the simulated hand at the point written in Temp/hand-point.txt as "x y", 0..1 from the bottom left.</summary>
        [MenuItem("Pokret Arena/Test: ruka na točku iz datoteke")]
        static void PointFromFile()
        {
            var parts = File.ReadAllText("Temp/hand-point.txt").Trim().Split(' ');
            if (HandCursor.Instance != null)
                HandCursor.Instance.SimulatedPoint = new Vector2(float.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
        }

                [MenuItem("Pokret Arena/Test: ruka na gumbu Penali")]
        static void PointAtPlay()
        {
            if (HandCursor.Instance != null) HandCursor.Instance.SimulatedPoint = new Vector2(0.2f, 0.6f);
        }

        /// <summary>
        /// Renders a person with the right hand raised into Temp/pose-test.png. While that file exists, Play uses it
        /// instead of the camera, which tests the tracking without anybody in front of the camera.
        /// </summary>
        [MenuItem("Pokret Arena/Test: napravi sliku osobe")]
        static void MakeTestPicture()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Game] Stop Play mode first");
                return;
            }
            string previous = EditorSceneManager.GetActiveScene().path;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var library = AssetDatabase.LoadAllAssetsAtPath(LookTestSetup.Models + "/Animations/UAL1_Standard.fbx").OfType<AnimationClip>().ToDictionary(clip => clip.name);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(LookTestSetup.Models + "/Characters/Superhero_Male_FullBody.fbx");
            var person = LookTestSetup.BuildPlayer("Keeper", model, "MaleDark", "T_Superhero_Male_Dark", "Hair_Buzzed", new Color(0.07f, 0.05f, 0.04f), "Keeper",
                new Color(0.08f, 0.1f, 0.14f), new Color(0.66f, 0.85f, 0.1f), new Color(1f, 0.45f, 0.1f));
            library["Idle_Loop"].SampleAnimation(person.gameObject, 0.5f);

            // The person faces -z, so their right is at -x. The right arm goes up and a little outwards.
            var upper = person.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var hand = person.GetBoneTransform(HumanBodyBones.RightHand);
            upper.rotation = Quaternion.FromToRotation(hand.position - upper.position, new Vector3(-0.3f, 1f, -0.1f)) * upper.rotation;

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = Vector3.one * 3f;
            ground.GetComponent<Renderer>().sharedMaterial = new MaterialSource(LookTestSetup.Materials).Get("Test Floor", new Color(0.45f, 0.42f, 0.38f), 0.1f);
            var light = new GameObject("Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            light.transform.rotation = Quaternion.Euler(35f, 20f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.6f);

            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.62f, 0.66f, 0.7f);
            camera.fieldOfView = 55f;
            camera.transform.position = new Vector3(0f, 1.1f, -3.8f);
            camera.transform.LookAt(new Vector3(0f, 1.05f, 0f));
            var target = new RenderTexture(640, 480, 24);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var picture = new Texture2D(640, 480, TextureFormat.RGBA32, false);
            picture.ReadPixels(new Rect(0, 0, 640, 480), 0, 0);
            picture.Apply();
            RenderTexture.active = null;
            byte[] png = picture.EncodeToPNG();
            File.WriteAllBytes("Temp/pose-test.png", png);
            Directory.CreateDirectory("Screenshots");
            File.WriteAllBytes("Screenshots/Test_osoba.png", png);
            camera.targetTexture = null;
            Object.DestroyImmediate(target);

            if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
            Debug.Log("[Game] Test picture saved to Temp/pose-test.png; Play now uses it instead of the camera");
        }

/// <summary>
        /// Renders the test person moving (see <see cref="TestMotion"/>) into Temp/pose-video. The keeper test plays it to
        /// the tracking as if it came from the camera.
        /// </summary>
        [MenuItem("Pokret Arena/Test: napravi video osobe")]
        static void MakeTestVideo()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Game] Stop Play mode first");
                return;
            }
            string previous = EditorSceneManager.GetActiveScene().path;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var library = AssetDatabase.LoadAllAssetsAtPath(LookTestSetup.Models + "/Animations/UAL1_Standard.fbx").OfType<AnimationClip>().ToDictionary(clip => clip.name);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(LookTestSetup.Models + "/Characters/Superhero_Male_FullBody.fbx");
            var person = LookTestSetup.BuildPlayer("Keeper", model, "MaleDark", "T_Superhero_Male_Dark", "Hair_Buzzed", new Color(0.07f, 0.05f, 0.04f), "Keeper",
                new Color(0.08f, 0.1f, 0.14f), new Color(0.66f, 0.85f, 0.1f), new Color(1f, 0.45f, 0.1f));
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = Vector3.one * 3f;
            ground.GetComponent<Renderer>().sharedMaterial = new MaterialSource(LookTestSetup.Materials).Get("Test Floor", new Color(0.45f, 0.42f, 0.38f), 0.1f);
            var light = new GameObject("Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            light.transform.rotation = Quaternion.Euler(35f, 20f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.6f);
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.62f, 0.66f, 0.7f);
            camera.fieldOfView = 60f;
            camera.transform.position = new Vector3(0f, 1.1f, -3.8f);
            camera.transform.LookAt(new Vector3(0f, 1.1f, 0f));
            var target = new RenderTexture(640, 480, 24);
            camera.targetTexture = target;
            var picture = new Texture2D(640, 480, TextureFormat.RGBA32, false);
            string folder = "Temp/pose-video";
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);

            // In the editor the skinned meshes keep their first pose unless told to follow the bones at every render.
            foreach (var skin in person.GetComponentsInChildren<SkinnedMeshRenderer>()) skin.forceMatrixRecalculationPerRender = true;
            var upper = person.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var hand = person.GetBoneTransform(HumanBodyBones.RightHand);
            for (int frame = 0; frame < TestMotion.FrameCount; frame++)
            {
                float t = frame / TestMotion.Fps;
                person.transform.position = Vector3.zero;
                library["Idle_Loop"].SampleAnimation(person.gameObject, 0.5f);
                // The person faces -z: their left is +x, their right -x.
                person.transform.position = new Vector3(TestMotion.X(t), TestMotion.Lift(t), 0f);
                float up = TestMotion.RightArmUp(t);
                if (up > 0f)
                {
                    Vector3 down = (hand.position - upper.position).normalized;
                    Vector3 raised = Vector3.Slerp(down, new Vector3(-0.3f, 1f, -0.1f).normalized, up);
                    upper.rotation = Quaternion.FromToRotation(down, raised) * upper.rotation;
                }
                camera.Render();
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, 640, 480), 0, 0);
                picture.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes($"{folder}/{frame:000}.png", picture.EncodeToPNG());
            }
            camera.targetTexture = null;
            Object.DestroyImmediate(target);
            if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
            Debug.Log($"[Game] Test video saved to {folder} ({TestMotion.FrameCount} frames)");
        }

        [MenuItem("Pokret Arena/Test: golman prati video osobe")]
        static void TestKeeperWithVideo()
        {
            if (!Application.isPlaying || PoseTracker.Instance == null || !Directory.Exists("Temp/pose-video"))
            {
                Debug.LogWarning("[Game] Make the test video and the test picture, then start Play mode");
                return;
            }
            new GameObject("Keeper Test").AddComponent<KeeperMotionTest>();
        }

                [MenuItem("Pokret Arena/Test: makni sliku osobe (koristi kameru)")]
        static void RemoveTestPicture()
        {
            File.Delete("Temp/pose-test.png");
            File.Delete("Temp/pose-test-orientation.txt");
            Debug.Log("[Game] Test picture removed; Play uses the camera again");
        }

[MenuItem("Pokret Arena/Test: otpornost praćenja (slika)")]
        static void TestRobustness() => StartRobustnessTest(false);

        [MenuItem("Pokret Arena/Test: kamere (prava kamera)")]
        static void TestCameras() => StartRobustnessTest(true);

        static void StartRobustnessTest(bool camera)
        {
            if (!Application.isPlaying || PoseTracker.Instance == null)
            {
                Debug.LogWarning("[Game] Start Play mode first");
                return;
            }
            new GameObject("Robustness Test").AddComponent<TrackerRobustnessTest>().useCamera = camera;
        }

                [MenuItem("Pokret Arena/Test: orijentacija (8 slučajeva)")]
        static void TestOrientations()
        {
            if (!Application.isPlaying || PoseTracker.Instance == null || !File.Exists("Temp/pose-test.png"))
            {
                Debug.LogWarning("[Game] Make the test picture, then start Play mode");
                return;
            }
            new GameObject("Orientation Test").AddComponent<OrientationTest>();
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
