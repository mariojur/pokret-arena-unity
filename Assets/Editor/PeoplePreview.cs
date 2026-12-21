using System.IO;
using System.Linq;
using PokretArena.Arcade;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PokretArena.EditorTools
{
    /// <summary>Pictures of the realistic people outside any game: standing, from behind, the faces, and running (Screenshots/People.png).</summary>
    static class PeoplePreview
    {
        [MenuItem("Pokret Arena/Snimi realistične ljude")]
        static void Capture()
        {
            // What a failed run may have left behind.
            for (var old = GameObject.Find("Preview"); old != null; old = GameObject.Find("Preview")) Object.DestroyImmediate(old);
            var stage = new GameObject("Preview").transform;
            stage.position = new Vector3(500f, 0f, 500f);
            var clips = AssetDatabase.LoadAllAssetsAtPath("Assets/ThirdParty/Quaternius/Animations/UAL1_Standard.fbx").OfType<AnimationClip>().ToDictionary(c => c.name);
            var profiles = new[]
            {
                new Profiles.Profile { female = false, skin = 0, hair = 2, hairColor = 1, shirt = 0, shorts = 2, shoes = 0 },
                new Profiles.Profile { female = true, skin = 1, hair = 3, hairColor = 3, shirt = 1, shorts = 4, shoes = 0 },
                new Profiles.Profile { female = false, skin = 4, hair = 1, hairColor = 0, shirt = 3, shorts = 4, shoes = 2 },
                new Profiles.Profile { female = true, skin = 3, hair = 5, hairColor = 0, shirt = 5, shorts = 2, shoes = 1 },
            };
            string[] poses = { "Idle_Loop", "Idle_Loop", "Sprint_Loop", "Punch_Cross" };
            for (int i = 0; i < 4; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/People/{(profiles[i].female ? "Female" : "Male")}.prefab");
                var person = Object.Instantiate(prefab, stage);
                person.transform.localPosition = new Vector3(i * 1.1f - 1.65f, 0f, 0f);
                person.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                var at = person.transform.localPosition;
                var animator = person.GetComponent<Animator>();
                animator.Rebind();
                clips[poses[i]].SampleAnimation(person, clips[poses[i]].length * 0.3f);
                person.transform.localPosition = at;
                // Turned by its own shoulders to look at +z.
                PoseCharacter.FaceForward(person.GetComponent<Animator>());
                if (i == 2) person.transform.Rotate(0f, 35f, 0f, Space.World);
                CharacterStyle.Apply(person, profiles[i]);
            }
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 2.2f;
            sun.shadows = LightShadows.Soft;
            sun.transform.SetParent(stage);
            sun.transform.rotation = Quaternion.Euler(40f, 25f, 0f);
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.transform.SetParent(stage);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.55f, 0.62f, 0.68f);
            var sheet = new Texture2D(1600, 1800, TextureFormat.RGB24, false);
            void Shot(int row, Vector3 from, Vector3 to, float view)
            {
                var target = new RenderTexture(1600, 600, 24) { antiAliasing = 4 };
                camera.targetTexture = target;
                camera.fieldOfView = view;
                camera.transform.position = stage.position + from;
                camera.transform.LookAt(stage.position + to);
                camera.Render();
                RenderTexture.active = target;
                sheet.ReadPixels(new Rect(0, 0, 1600, 600), 0, 1200 - row * 600);
                RenderTexture.active = null;
                camera.targetTexture = null;
                target.Release();
            }
            Shot(0, new Vector3(0f, 1.1f, -4.6f), new Vector3(0f, 0.88f, 0f), 25f);
            sun.transform.rotation = Quaternion.Euler(40f, 205f, 0f);
            // The heads of the two who stand, side by side.
            stage.GetChild(1).localPosition = new Vector3(-1.2f, 0.12f, 0f);
            Shot(1, new Vector3(-1.4f, 1.58f, 2.4f), new Vector3(-1.4f, 1.6f, 0f), 11f);
            stage.GetChild(1).localPosition = new Vector3(-0.55f, 0f, 0f);
            Shot(2, new Vector3(0f, 1.3f, 4.6f), new Vector3(0f, 0.88f, 0f), 25f);
            sheet.Apply();
            Directory.CreateDirectory("Screenshots");
            File.WriteAllBytes("Screenshots/People.png", sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            Object.DestroyImmediate(stage.gameObject);
            Debug.Log("[People] Pictures taken");
        }
    }
}
