using System.IO;
using PokretArena.Pose;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace PokretArena.EditorTools
{
    /// <summary>Applies the project's graphics settings and builds the pose test scene from code.</summary>
    public static class PoseTestSetup
    {
        const string ScenePath = "Assets/Scenes/PoseTest.unity";
        const string RenderingFolder = "Assets/Settings/Rendering";
        const string MaterialFolder = "Assets/Materials/PoseTest";

        [MenuItem("Pokret Arena/Postavi projekt i scenu")]
        public static void SetUpAll()
        {
            ConfigureProject();
            BuildScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[PoseTestSetup] Done");
        }

        [MenuItem("Pokret Arena/Snimi sliku i mjerenja")]
        public static void CaptureGameView()
        {
            var hud = Object.FindAnyObjectByType<PoseTestHud>();
            if (!Application.isPlaying || hud == null)
            {
                Debug.LogWarning("[PoseTest] Start Play mode in the PoseTest scene first");
                return;
            }
            Debug.Log($"[PoseTest] {hud.Summary.Replace("\n", " | ")} | {hud.Capture()}");
        }

        static void ConfigureProject()
        {
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = true;
            PlayerSettings.companyName = "Pokret Arena";
            PlayerSettings.productName = "Pokret Arena";
            PlayerSettings.iOS.cameraUsageDescription = "Kamera prati pokrete tijela za upravljanje igrom.";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.pokretarena.game");
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneOnly;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;

            var player = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            player.FindProperty("activeInputHandler").intValue = 2; // Both
            player.ApplyModifiedPropertiesWithoutUndo();

            Directory.CreateDirectory(RenderingFolder);
            AssetDatabase.Refresh();
            string rendererPath = RenderingFolder + "/PokretArena_Renderer.asset";
            string pipelinePath = RenderingFolder + "/PokretArena_URP.asset";

            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                    "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                AssetDatabase.CreateAsset(renderer, rendererPath);
                ResourceReloader.ReloadAllNullIn(renderer, UniversalRenderPipelineAsset.packagePath);
            }

            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, pipelinePath);
            }
            pipeline.supportsHDR = true;
            pipeline.msaaSampleCount = 4;
            pipeline.shadowDistance = 15f;
            EditorUtility.SetDirty(pipeline);

            GraphicsSettings.defaultRenderPipeline = pipeline;
            int level = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(level, false);
        }

        static void BuildScene()
        {
            Directory.CreateDirectory("Assets/Scenes");
            Directory.CreateDirectory(MaterialFolder);
            AssetDatabase.Refresh();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildStage();
            var tracker = new GameObject("PoseTracker").AddComponent<PoseTracker>();
            BuildAvatar(tracker);
            BuildHud(tracker);

            EditorSceneManager.SaveScene(scene, ScenePath);
            // The game scenes are set in the build by GameSetup; PoseTest stays a tool for the editor.
        }

        static void BuildStage()
        {
            var background = new Color(0.035f, 0.05f, 0.11f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.35f, 0.42f, 0.6f);
            RenderSettings.ambientEquatorColor = new Color(0.2f, 0.22f, 0.34f);
            RenderSettings.ambientGroundColor = new Color(0.08f, 0.08f, 0.12f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = background;
            RenderSettings.fogStartDistance = 5f;
            RenderSettings.fogEndDistance = 16f;

            var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = background;
            camera.fieldOfView = 38f;
            camera.transform.SetPositionAndRotation(new Vector3(0f, 1.25f, -3.6f), Quaternion.Euler(5f, 0f, 0f));
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            AddLight("Key Light", LightType.Directional, new Vector3(40f, 30f, 0f), Vector3.zero, new Color(1f, 0.95f, 0.86f), 1.5f)
                .shadows = LightShadows.Soft;
            AddLight("Rim Light", LightType.Spot, new Vector3(35f, 200f, 0f), new Vector3(0.9f, 3f, 2.6f), new Color(0.3f, 0.6f, 1f), 40f);

            var stage = new GameObject("Stage").transform;
            AddPart(stage, PrimitiveType.Plane, "Floor", GetMaterial("Floor", new Color(0.07f, 0.09f, 0.17f), 0.75f), new Vector3(4f, 1f, 4f))
                .localPosition = new Vector3(0f, -0.12f, 0f);
            AddPart(stage, PrimitiveType.Cylinder, "Glow Ring", GetMaterial("Ring", Color.black, 0.5f, new Color(0f, 1.6f, 2.4f)), new Vector3(2.9f, 0.04f, 2.9f))
                .localPosition = new Vector3(0f, -0.065f, 0f);
            AddPart(stage, PrimitiveType.Cylinder, "Platform", GetMaterial("Platform", new Color(0.14f, 0.17f, 0.28f), 0.6f), new Vector3(2.8f, 0.05f, 2.8f))
                .localPosition = new Vector3(0f, -0.05f, 0f);

            var volume = new GameObject("Post Processing").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = GetVolumeProfile();
        }

        static VolumeProfile GetVolumeProfile()
        {
            string path = RenderingFolder + "/PoseTest_Volume.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile != null) return profile;

            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var bloom = profile.Add<Bloom>();
            bloom.intensity.Override(0.6f);
            bloom.threshold.Override(1.1f);
            profile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
            profile.Add<Vignette>().intensity.Override(0.28f);
            foreach (var component in profile.components) AssetDatabase.AddObjectToAsset(component, profile);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        static Light AddLight(string name, LightType type, Vector3 rotation, Vector3 position, Color color, float intensity)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.type = type;
            light.color = color;
            light.intensity = intensity;
            light.range = 12f;
            light.spotAngle = 70f;
            light.transform.SetPositionAndRotation(position, Quaternion.Euler(rotation));
            return light;
        }

        static void BuildAvatar(PoseTracker tracker)
        {
            var skin = GetMaterial("Skin", new Color(0.86f, 0.6f, 0.45f), 0.35f);
            var shirt = GetMaterial("Shirt", new Color(0.9f, 0.13f, 0.16f), 0.3f);
            var shorts = GetMaterial("Shorts", new Color(0.93f, 0.94f, 0.97f), 0.3f);
            var socks = GetMaterial("Socks", new Color(0.1f, 0.25f, 0.7f), 0.3f);
            var shoes = GetMaterial("Shoes", new Color(0.05f, 0.05f, 0.07f), 0.7f);
            var hair = GetMaterial("Hair", new Color(0.12f, 0.07f, 0.04f), 0.45f);

            var root = new GameObject("Avatar").transform;
            const PrimitiveType sphere = PrimitiveType.Sphere, capsule = PrimitiveType.Capsule;

            // The head is an empty holder at scale one, so its details are not distorted.
            var head = new GameObject("Head").transform;
            head.SetParent(root);
            AddPart(head, sphere, "Skull", skin, new Vector3(0.21f, 0.26f, 0.23f));
            AddPart(head, sphere, "Hair", hair, new Vector3(0.225f, 0.2f, 0.235f)).localPosition = new Vector3(0f, 0.055f, -0.022f);
            AddPart(head, sphere, "Nose", skin, new Vector3(0.03f, 0.04f, 0.04f)).localPosition = new Vector3(0f, -0.01f, 0.115f);
            foreach (float side in new[] { -1f, 1f })
            {
                AddPart(head, sphere, "Eye", shorts, Vector3.one * 0.036f).localPosition = new Vector3(0.042f * side, 0.022f, 0.096f);
                AddPart(head, sphere, "Pupil", shoes, Vector3.one * 0.02f).localPosition = new Vector3(0.042f * side, 0.022f, 0.108f);
                AddPart(head, sphere, "Ear", skin, new Vector3(0.03f, 0.06f, 0.04f)).localPosition = new Vector3(0.105f * side, 0f, 0f);
            }

            var body = new[]
            {
                AddPart(root, sphere, "Pelvis", shorts, new Vector3(0.33f, 0.25f, 0.24f)),
                AddPart(root, sphere, "Abdomen", shirt, new Vector3(0.31f, 0.36f, 0.22f)),
                AddPart(root, sphere, "Chest", shirt, new Vector3(0.38f, 0.36f, 0.25f)),
                AddPart(root, capsule, "Neck", skin, new Vector3(0.1f, 0.1f, 0.1f)),
                head,
                AddPart(root, capsule, "Shoulders", shirt, new Vector3(0.14f, 0.2f, 0.14f)),
            };
            var limbs = new[]
            {
                AddArm(root, "Left Arm", shirt, skin),
                AddArm(root, "Right Arm", shirt, skin),
                AddLeg(root, "Left Leg", shorts, skin, socks, shoes),
                AddLeg(root, "Right Leg", shorts, skin, socks, shoes),
            };
            root.gameObject.AddComponent<MirrorAvatar>().Assign(tracker, body, limbs);
        }

        static MirrorAvatar.Limb AddArm(Transform root, string name, Material sleeve, Material skin) => new MirrorAvatar.Limb
        {
            upper = AddPart(root, PrimitiveType.Capsule, name + " Upper", sleeve, new Vector3(0.115f, 0.14f, 0.115f)),
            lower = AddPart(root, PrimitiveType.Capsule, name + " Lower", skin, new Vector3(0.082f, 0.12f, 0.082f)),
            middleJoint = AddPart(root, PrimitiveType.Sphere, name + " Elbow", skin, Vector3.one * 0.092f),
            endJoint = AddPart(root, PrimitiveType.Sphere, name + " Wrist", skin, Vector3.one * 0.075f),
            end = AddPart(root, PrimitiveType.Sphere, name + " Hand", skin, new Vector3(0.095f, 0.14f, 0.07f)),
        };

        static MirrorAvatar.Limb AddLeg(Transform root, string name, Material shorts, Material skin, Material sock, Material shoe) => new MirrorAvatar.Limb
        {
            upper = AddPart(root, PrimitiveType.Capsule, name + " Upper", shorts, new Vector3(0.165f, 0.2f, 0.165f)),
            lower = AddPart(root, PrimitiveType.Capsule, name + " Lower", sock, new Vector3(0.115f, 0.2f, 0.115f)),
            middleJoint = AddPart(root, PrimitiveType.Sphere, name + " Knee", skin, Vector3.one * 0.135f),
            endJoint = AddPart(root, PrimitiveType.Sphere, name + " Ankle", sock, Vector3.one * 0.1f),
            end = AddPart(root, PrimitiveType.Sphere, name + " Shoe", shoe, new Vector3(0.11f, 0.095f, 0.27f)),
        };

        static Transform AddPart(Transform parent, PrimitiveType type, string name, Material material, Vector3 scale)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.GetComponent<Renderer>().sharedMaterial = material;
            part.transform.SetParent(parent, false);
            part.transform.localScale = scale;
            return part.transform;
        }

        static Material GetMaterial(string name, Color color, float smoothness, Color? emission = null)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                material.SetColor("_EmissionColor", emission.Value);
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        static void BuildHud(PoseTracker tracker)
        {
            var canvas = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(PoseTestHud));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panel = AddPanel(canvas.transform, "Stats", new Vector2(0f, 1f), new Vector2(40f, -40f), new Vector2(460f, 250f));
            var label = new GameObject("Text", typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(panel, false);
            Fill(label.rectTransform, 22f);
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 34;
            label.alignment = TextAnchor.MiddleLeft;
            label.color = Color.white;

            var frame = AddPanel(canvas.transform, "Camera Preview", new Vector2(1f, 0f), new Vector2(-40f, 40f), new Vector2(416f, 316f));
            var area = new GameObject("Area", typeof(RectTransform)).GetComponent<RectTransform>();
            area.SetParent(frame, false);
            Fill(area, 8f);
            var picture = new GameObject("Picture", typeof(RawImage)).GetComponent<RawImage>();
            picture.transform.SetParent(area, false);
            picture.color = Color.black;
            picture.rectTransform.sizeDelta = new Vector2(400f, 300f);

            canvas.GetComponent<PoseTestHud>().Assign(tracker, label, picture);
        }

        static RectTransform AddPanel(Transform parent, string name, Vector2 corner, Vector2 offset, Vector2 size)
        {
            var image = new GameObject(name, typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = new Color(0.02f, 0.03f, 0.08f, 0.75f);
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = corner;
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
            return rect;
        }

        static void Fill(RectTransform rect, float margin)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.one * margin;
            rect.offsetMax = Vector2.one * -margin;
        }
    }
}
