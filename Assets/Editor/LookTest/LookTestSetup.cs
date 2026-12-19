using System.Collections.Generic;
using System.Linq;
using PokretArena.LookTest;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PokretArena.EditorTools
{
    /// <summary>Builds the LookTest scene, which shows how the finished game could look.</summary>
    public static class LookTestSetup
    {
        const string ScenePath = "Assets/Scenes/LookTest.unity";
        internal const string Models = "Assets/ThirdParty/Quaternius";
        const string SkyPath = "Assets/ThirdParty/PolyHaven/kloofendal_43d_clear_puresky_2k.hdr";
        internal const string Materials = "Assets/Materials/LookTest", Meshes = "Assets/Meshes/LookTest", Animations = "Assets/Animations/Football";
        const string Rendering = "Assets/Settings/Rendering";

        [MenuItem("Pokret Arena/Složi LookTest scenu")]
        public static void Build()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[LookTest] Stop Play mode first");
                return;
            }
            foreach (string folder in new[] { Materials, Meshes, Animations }) System.IO.Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();

            var library = AssetDatabase.LoadAllAssetsAtPath(Models + "/Animations/UAL1_Standard.fbx").OfType<AnimationClip>().ToDictionary(clip => clip.name);
            var male = AssetDatabase.LoadAssetAtPath<GameObject>(Models + "/Characters/Superhero_Male_FullBody.fbx");
            FootballClips.BuildAll(male, library["Idle_Loop"], Animations);

            ImproveRendering();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildLighting();
            StadiumBuilder.Build(Materials, Meshes);

            var shooter = BuildShooter(male, library);
            var keeper = BuildKeeper(library);
            var ball = BuildBall();
            BuildDirector(shooter, keeper, ball);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[LookTest] Scene built");
        }

        [MenuItem("Pokret Arena/Snimi LookTest slike")]
        public static void Capture()
        {
            var director = Object.FindAnyObjectByType<LookTestDirector>();
            if (Application.isPlaying && director != null) director.CaptureShots();
            else Debug.LogWarning("[LookTest] Start Play mode in the LookTest scene first");
        }

        /// <summary>Better shadows, and contact shading in corners.</summary>
        internal static void ImproveRendering()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Rendering + "/PokretArena_URP.asset");
            var settings = new SerializedObject(pipeline);
            settings.FindProperty("m_MainLightShadowmapResolution").intValue = 2048;
            settings.FindProperty("m_SoftShadowsSupported").boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
            pipeline.shadowDistance = 45f;
            pipeline.shadowCascadeCount = 2;
            EditorUtility.SetDirty(pipeline);

            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Rendering + "/PokretArena_Renderer.asset");
            if (renderer.rendererFeatures.Any(feature => feature is ScreenSpaceAmbientOcclusion)) return;
            var occlusion = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
            occlusion.name = "Ambient Occlusion";
            AssetDatabase.AddObjectToAsset(occlusion, renderer);
            renderer.rendererFeatures.Add(occlusion);
            renderer.SetDirty();
            EditorUtility.SetDirty(renderer);
            AssetDatabase.SaveAssets();
        }

        internal static void BuildLighting()
        {
            var sky = AssetDatabase.LoadAssetAtPath<Cubemap>(SkyPath);
            string skyPath = Materials + "/Sky.mat";
            var skybox = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
            if (skybox == null)
            {
                skybox = new Material(Shader.Find("Skybox/Cubemap"));
                AssetDatabase.CreateAsset(skybox, skyPath);
            }
            skybox.SetTexture("_Tex", sky);
            skybox.SetFloat("_Exposure", 1.05f);
            RenderSettings.skybox = skybox;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.6f, 0.74f, 0.95f);
            RenderSettings.ambientEquatorColor = new Color(0.52f, 0.56f, 0.62f);
            RenderSettings.ambientGroundColor = new Color(0.26f, 0.34f, 0.2f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = sky;
            RenderSettings.reflectionIntensity = 0.7f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.68f, 0.8f, 0.94f);
            RenderSettings.fogStartDistance = 40f;
            RenderSettings.fogEndDistance = 480f;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.94f, 0.82f);
            sun.intensity = 2f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.82f;
            sun.transform.rotation = Quaternion.Euler(44f, 38f, 0f);

            // Lifts the shaded side of the players. It stands for light bounced off the pitch and the stands.
            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.85f, 0.92f, 1f);
            fill.intensity = 0.75f;
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(18f, 205f, 0f);
            RenderSettings.sun = sun;

            string profilePath = Rendering + "/LookTest_Volume.asset";
            AssetDatabase.DeleteAsset(profilePath);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, profilePath);
            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(1.15f);
            bloom.intensity.Override(0.35f);
            profile.Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);
            var grade = profile.Add<ColorAdjustments>();
            grade.contrast.Override(14f);
            grade.saturation.Override(12f);
            profile.Add<Vignette>().intensity.Override(0.2f);
            foreach (var component in profile.components) AssetDatabase.AddObjectToAsset(component, profile);
            EditorUtility.SetDirty(profile);
            var volume = new GameObject("Post Processing").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        internal static Animator BuildShooter(GameObject model, Dictionary<string, AnimationClip> library)
        {
            var player = BuildPlayer("Shooter", model, "Male", "T_Superhero_Male_Ligh", "Hair_SimpleParted", new Color(0.3f, 0.17f, 0.09f), "Home",
                Color.white, new Color(0.82f, 0.1f, 0.15f), new Color(0.05f, 0.06f, 0.1f));
            // The models face -z and the goal is at +z.
            player.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            player.runtimeAnimatorController = BuildController("Shooter", new Dictionary<string, AnimationClip>
            {
                ["Idle"] = library["Idle_Loop"],
                ["Jog"] = library["Jog_Fwd_Loop"],
                ["Kick"] = AssetDatabase.LoadAssetAtPath<AnimationClip>(Animations + "/Kick.anim"),
            });
            return player;
        }

        static Animator BuildKeeper(Dictionary<string, AnimationClip> library)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Models + "/Characters/Superhero_Male_FullBody.fbx");
            var player = BuildPlayer("Keeper", model, "MaleDark", "T_Superhero_Male_Dark", "Hair_Buzzed", new Color(0.07f, 0.05f, 0.04f), "Keeper",
                new Color(0.08f, 0.1f, 0.14f), new Color(0.66f, 0.85f, 0.1f), new Color(1f, 0.45f, 0.1f));
            player.transform.position = new Vector3(0f, 0f, -0.35f);
            player.runtimeAnimatorController = BuildController("Keeper", new Dictionary<string, AnimationClip>
            {
                ["Ready"] = AssetDatabase.LoadAssetAtPath<AnimationClip>(Animations + "/KeeperReady.anim"),
                ["Dive"] = AssetDatabase.LoadAssetAtPath<AnimationClip>(Animations + "/KeeperDive.anim"),
            });
            return player;
        }

        internal static Animator BuildPlayer(string name, GameObject model, string skinName, string skinTexture, string hair, Color hairColour, string jersey, Color shorts, Color socks, Color boots, string kit = null)
        {
            Texture2D Load(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Models}/Textures/{file}.png");
            var materials = new MaterialSource(Materials);
            var character = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(character, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            character.name = name;

            var skin = materials.Get("Skin " + skinName, Color.white, 0.32f, Load(skinTexture), null, Load("T_Superhero_Male_Normal"));
            var eyes = materials.Get("Eyes", Color.white, 0.8f, Load("T_Eye_Brown"), null, Load("T_Eye_Normal"));
            var hairMaterial = materials.Get("Hair " + name, hairColour * 2.2f, 0.35f, Load("T_Hair_1_BaseColor"), null, Load("T_Hair_1_Normal"));
            foreach (var part in character.GetComponentsInChildren<SkinnedMeshRenderer>())
                part.sharedMaterial = part.name == "Eyes" ? eyes : part.name == "Eyebrows" ? hairMaterial : skin;

            // The sky's sun would show up as white dots, even in the shade.
            foreach (var material in new[] { skin, hairMaterial }) WithoutReflections(material);
            Material Cloth(string part, Color colour, float smoothness, Texture texture = null)
            {
                var material = materials.Get($"{name} {part}", colour, smoothness, texture);
                material.SetFloat("_Cull", (float)CullMode.Off); // The inside shows at the sleeves and hems.
                WithoutReflections(material);
                return material;
            }
            var shirt = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/LookTest/Jersey_{jersey}.png");
            // The clothes' meshes; characters of the same model can share them (kit), only the materials differ.
            string meshes = $"{Meshes}/{kit ?? name}";
            System.IO.Directory.CreateDirectory(meshes);
            AssetDatabase.Refresh();
            KitBuilder.Dress(character, new KitBuilder.Kit
            {
                jersey = Cloth("Jersey", Color.white, 0.22f, shirt),
                shorts = Cloth("Shorts", shorts, 0.22f),
                socks = Cloth("Socks", socks, 0.15f),
                boots = Cloth("Boots", boots, 0.65f),
            }, meshes);
            KitBuilder.AddHair(character, $"{Models}/Hair/{hair}.fbx", hairMaterial);

            var animator = character.GetComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return animator;
        }

        static void WithoutReflections(Material material)
        {
            material.SetFloat("_EnvironmentReflections", 0f);
            material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        }

        internal static AnimatorController BuildController(string name, Dictionary<string, AnimationClip> clips)
        {
            string path = $"{Animations}/{name}.controller";
            AssetDatabase.DeleteAsset(path);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            foreach (var pair in clips) controller.layers[0].stateMachine.AddState(pair.Key).motion = pair.Value;
            return controller;
        }

        internal static Transform BuildBall()
        {
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(ball.GetComponent<Collider>());
            ball.name = "Ball";
            ball.transform.localScale = Vector3.one * 0.22f;
            ball.GetComponent<Renderer>().sharedMaterial = new MaterialSource(Materials).Get("Ball", Color.white, 0.6f, StadiumBuilder.BallTexture());
            return ball.transform;
        }

        /// <summary>Where the shooter has to stand for the foot to be at the ball at the moment of contact.</summary>
        internal static Vector3 KickSpot(Animator shooter, Vector3 ball)
        {
            var model = Object.Instantiate(shooter.gameObject, Vector3.zero, shooter.transform.rotation);
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Animations + "/Kick.anim");
            clip.SampleAnimation(model, FootballClips.KickContact);
            model.transform.SetPositionAndRotation(Vector3.zero, shooter.transform.rotation);
            Vector3 toes = model.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.RightToes).position;
            Object.DestroyImmediate(model);
            Debug.Log($"[LookTest] Toes at contact: {toes}");
            return new Vector3(ball.x - toes.x, 0f, ball.z - 0.15f - toes.z);
        }

        static void BuildDirector(Animator shooter, Animator keeper, Transform ball)
        {
            var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            camera.tag = "MainCamera";
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 400f;
            camera.fieldOfView = 42f;
            camera.transform.position = new Vector3(1.9f, 2.1f, -17.6f);
            camera.transform.LookAt(new Vector3(0f, 1.35f, 0f));
            var view = camera.GetUniversalAdditionalCameraData();
            view.renderPostProcessing = true;
            view.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            Vector3 ballSpot = new Vector3(0f, 0.11f, -11f);
            Vector3 kick = KickSpot(shooter, ballSpot), start = kick + new Vector3(-0.55f, 0f, -2.75f);
            float contact = 2f + Vector3.Distance(start, kick) / 3.4f + FootballClips.KickContact;
            new GameObject("Director").AddComponent<LookTestDirector>().Assign(shooter, keeper, ball, start, kick, ballSpot, new Vector3(2.75f, 1.75f, 1.2f), FootballClips.KickContact, new[]
            {
                new LookTestDirector.Shot { name = "1_Stadion", time = 1.2f, position = new Vector3(1.9f, 2.1f, -17.6f), lookAt = new Vector3(0f, 1.6f, 0f), fieldOfView = 46f },
                new LookTestDirector.Shot { name = "2_Igrac", time = 1f, position = new Vector3(0.35f, 1.5f, -11.7f), lookAt = new Vector3(-0.75f, 1.05f, -14.2f), fieldOfView = 44f },
                new LookTestDirector.Shot { name = "3_Trcanje", time = 2.5f, position = new Vector3(2.6f, 1f, -11.6f), lookAt = new Vector3(-0.5f, 0.95f, -12.9f), fieldOfView = 44f },
                new LookTestDirector.Shot { name = "4_Udarac", time = contact - 0.03f, position = new Vector3(2.4f, 0.7f, -9.7f), lookAt = new Vector3(-0.1f, 0.85f, -11.3f), fieldOfView = 46f },
                new LookTestDirector.Shot { name = "4b_Zamah", time = contact + 0.14f, position = new Vector3(-2.6f, 0.9f, -9.4f), lookAt = new Vector3(0f, 1f, -11.2f), fieldOfView = 50f },
                new LookTestDirector.Shot { name = "5_Golman", time = contact + 0.48f, position = new Vector3(-1.6f, 1.2f, -8.2f), lookAt = new Vector3(1f, 1.25f, 0f), fieldOfView = 46f },
            });
        }
    }
}
