using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PokretArena.Arcade
{
    /// <summary>
    /// How a player's character looks, from their profile: body (man or woman, two characters in every scene), skin
    /// tone, hair style and colour, shirt, shorts, shoes and sports gear. Some choices open at higher levels.
    /// Colours go on through property blocks, so the shared materials are never changed.
    /// </summary>
    public static class CharacterStyle
    {
        public struct Option
        {
            public string name;
            public Color color;
            public int level;
            public Option(string name, Color color, int level = 1) { this.name = name; this.color = color; this.level = level; }
        }

        public static readonly Option[] Skins =
        {
            new Option("SVIJETLA", new Color(1f, 0.96f, 0.93f)),
            new Option("SREDNJA", new Color(0.94f, 0.8f, 0.68f)),
            new Option("MASLINASTA", new Color(0.8f, 0.63f, 0.48f)),
            new Option("SMEĐA", new Color(0.6f, 0.43f, 0.32f)),
            new Option("TAMNA", new Color(0.42f, 0.29f, 0.21f)),
        };

        /// <summary>Hair styles: which hair parts show (scene characters carry all of them, named "Hair:...").</summary>
        public static readonly (string name, string[] parts, int level)[] Hairs =
        {
            ("BEZ KOSE", new string[0], 2),
            ("KRATKA", new[] { "short04" }, 1),
            ("GUSTA KRATKA", new[] { "short02" }, 1),
            ("REP", new[] { "ponytail01" }, 1),
            ("PAŽ", new[] { "bob01" }, 3),
            ("AFRO", new[] { "afro01" }, 4),
        };

        public static readonly Option[] HairColors =
        {
            new Option("CRNA", new Color(0.06f, 0.05f, 0.045f)),
            new Option("SMEĐA", new Color(0.28f, 0.17f, 0.09f)),
            new Option("KESTENJASTA", new Color(0.42f, 0.2f, 0.1f)),
            new Option("PLAVA", new Color(0.78f, 0.62f, 0.36f)),
            new Option("RIĐA", new Color(0.62f, 0.26f, 0.1f), 2),
            new Option("SIJEDA", new Color(0.7f, 0.7f, 0.68f), 3),
        };

        public static readonly Option[] Cloth =
        {
            new Option("TIRKIZNA", new Color(0.12f, 0.6f, 0.55f)),
            new Option("KORALJNA", new Color(1f, 0.5f, 0.4f)),
            new Option("MORNARSKA", new Color(0.13f, 0.2f, 0.38f)),
            new Option("BIJELA", new Color(0.95f, 0.95f, 0.95f)),
            new Option("CRNA", new Color(0.12f, 0.12f, 0.14f)),
            new Option("ŽUTA", new Color(0.98f, 0.78f, 0.2f), 2),
            new Option("ZELENA", new Color(0.3f, 0.62f, 0.3f), 2),
            new Option("LJUBIČASTA", new Color(0.45f, 0.3f, 0.65f), 3),
            new Option("CRVENA", new Color(0.8f, 0.15f, 0.15f), 3),
            new Option("NARANČASTA", new Color(0.98f, 0.55f, 0.15f), 4),
            new Option("NEBESKA", new Color(0.45f, 0.7f, 0.95f), 5),
            new Option("RUŽIČASTA", new Color(0.95f, 0.55f, 0.7f), 6),
        };

        public static readonly Option[] Shoes =
        {
            new Option("BIJELE", new Color(0.95f, 0.95f, 0.95f)),
            new Option("CRNE", new Color(0.12f, 0.12f, 0.14f)),
            new Option("KORALJNE", new Color(1f, 0.5f, 0.4f)),
            new Option("TIRKIZNE", new Color(0.12f, 0.6f, 0.55f), 2),
            new Option("ŽUTE", new Color(0.98f, 0.78f, 0.2f), 3),
            new Option("CRVENE", new Color(0.8f, 0.15f, 0.15f), 4),
        };

        public static readonly (string name, int level)[] Gear =
        {
            ("BEZ OPREME", 1),
            ("ZNOJNICA", 2),
            ("NARUKVICE", 3),
            ("KAPA", 4),
            ("SUNČANE NAOČALE", 5),
            ("ZNOJNICA I NARUKVICE", 6),
        };

        /// <summary>From this skin tone on, the realistic people wear the picture of dark skin.</summary>
        public const int FirstDarkSkin = 3;

        /// <summary>The colour over the skin picture; the dark picture is only lightened a little for the brown tone.</summary>
        public static Color SkinTint(int tone) => tone < FirstDarkSkin ? Skins[Mathf.Max(0, tone)].color
            : tone == FirstDarkSkin ? new Color(1.5f, 1.62f, 1.6f) : new Color(1.05f, 1.05f, 1.05f);

        public static bool Open(int level, Profiles.Profile profile) => profile.Level >= level;

        static MaterialPropertyBlock _block;

        static void Paint(Renderer renderer, Color color)
        {
            _block ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(_block);
            _block.SetColor("_BaseColor", color);
            renderer.SetPropertyBlock(_block);
        }

        /// <summary>The scene's character for player 1 or 2 with the profile's body; the other body is switched off.</summary>
        public static GameObject TakePlayer(int player, Profiles.Profile profile)
        {
            string name = player == 0 ? "Player Character" : "Player Character 2";
            var main = GameObject.Find(name);
            var alternative = GameObject.Find(name + " Alt");
            if (main == null) return null;
            if (alternative == null) return main;
            // Player 1's main character is a man, player 2's a woman; the "Alt" ones are the other.
            bool mainFemale = player == 1;
            var chosen = profile.female == mainFemale ? main : alternative;
            var other = chosen == main ? alternative : main;
            other.SetActive(false);
            // The games look for the player's character by name.
            other.name = name + " (unused)";
            chosen.name = name;
            return chosen;
        }

        /// <summary>Dresses a character from a profile; <paramref name="shirt"/> replaces the shirt colour (the player's colour in rounds for two).</summary>
        public static void Apply(GameObject character, Profiles.Profile profile, Color? shirt = null)
        {
            if (character == null || profile == null) return;
            var hairParts = Hairs[Mathf.Clamp(profile.hair, 0, Hairs.Length - 1)].parts;
            Color skin = Skins[Mathf.Clamp(profile.skin, 0, Skins.Length - 1)].color;
            var pictures = character.GetComponent<PersonSkins>();
            Texture2D skinPicture = pictures == null ? null : profile.skin >= FirstDarkSkin ? pictures.dark : pictures.light;
            if (skinPicture != null) skin = SkinTint(profile.skin);
            Color hair = HairColors[Mathf.Clamp(profile.hairColor, 0, HairColors.Length - 1)].color * 2.2f;
            Color top = shirt ?? Cloth[Mathf.Clamp(profile.shirt, 0, Cloth.Length - 1)].color;
            Color bottom = Cloth[Mathf.Clamp(profile.shorts, 0, Cloth.Length - 1)].color;
            Color feet = Shoes[Mathf.Clamp(profile.shoes, 0, Shoes.Length - 1)].color;
            foreach (var part in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string n = part.name;
                if (n.StartsWith("Hair:"))
                {
                    part.gameObject.SetActive(System.Array.IndexOf(hairParts, n.Substring(5)) >= 0);
                    Paint(part, hair);
                }
                else if (n == "Eyebrows") Paint(part, hair);
                else if (n == "Jersey") Paint(part, top);
                else if (n == "Shorts") Paint(part, bottom);
                else if (n == "Boots") Paint(part, feet);
                else if (n == "Socks") Paint(part, Color.Lerp(feet, Color.white, 0.6f));
                else if (n != "Eyes" && n != "Lashes")
                {
                    Paint(part, skin);
                    if (skinPicture == null) continue;
                    part.GetPropertyBlock(_block);
                    _block.SetTexture("_BaseMap", skinPicture);
                    part.SetPropertyBlock(_block);
                }
            }
            DressGear(character, profile.gear, top);
        }

        // ---------- Sports gear, made in code and held by the bones ----------

        static void DressGear(GameObject character, int gear, Color color)
        {
            var old = character.transform.Find("Gear");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            if (gear <= 0) return;
            var animator = character.GetComponent<Animator>();
            if (animator == null || !animator.isHuman) return;
            var root = new GameObject("Gear").transform;
            root.SetParent(character.transform, false);
            var cloth = Outdoor.Paint(color, 0.25f, true);
            var white = Outdoor.Paint(new Color(0.96f, 0.96f, 0.96f), 0.25f, true);
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            Vector3 up = character.transform.up, forward = character.transform.forward;
            // The head's middle, a little above the head bone; its size from the neck.
            float scale = neck != null ? Mathf.Clamp(Vector3.Distance(neck.position, head.position) / 0.09f, 0.8f, 1.3f) : 1f;
            Vector3 middle = head.position + up * 0.1f * scale;

            void Band(Transform bone, Vector3 at, Vector3 axis, float radius, float width, Material material)
            {
                var band = Piece("Band", Tube, material, root, at, Quaternion.FromToRotation(Vector3.up, axis), new Vector3(radius * 2f, width, radius * 2f));
                band.SetParent(bone, true);
            }
            bool headband = gear == 1 || gear == 5, wrist = gear == 2 || gear == 5;
            if (headband) Band(head, middle + up * 0.025f * scale + forward * 0.005f, up, 0.104f * scale, 0.035f, white);
            if (wrist)
                foreach (var (lower, hand) in new[] { (HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand), (HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand) })
                {
                    Transform elbow = animator.GetBoneTransform(lower), wristBone = animator.GetBoneTransform(hand);
                    Vector3 along = (wristBone.position - elbow.position).normalized;
                    Band(elbow, Vector3.Lerp(elbow.position, wristBone.position, 0.82f), along, 0.042f, 0.07f, white);
                }
            if (gear == 3)
            {
                // A cap: a dome in the shirt colour and a peak at the front.
                var dome = Piece("Cap", Dome, cloth, root, middle + up * 0.015f * scale, Quaternion.LookRotation(forward, up), new Vector3(0.235f, 0.15f, 0.25f) * scale);
                dome.SetParent(head, true);
                var peak = Piece("Peak", Neon.Cube, cloth, root, middle + up * 0.02f * scale + forward * 0.15f * scale, Quaternion.LookRotation(forward, up) * Quaternion.Euler(-8f, 0f, 0f), new Vector3(0.19f, 0.012f, 0.11f) * scale);
                peak.SetParent(head, true);
            }
            if (gear == 4)
            {
                // Sunglasses: two dark lenses and a bridge in front of the eyes.
                var dark = Outdoor.Paint(new Color(0.05f, 0.05f, 0.06f), 0.9f);
                Vector3 eyes = head.position + up * 0.085f * scale + forward * 0.1f * scale;
                Vector3 right = Vector3.Cross(up, forward);
                foreach (float side in new[] { -1f, 1f })
                    Piece("Lens", Neon.Sphere, dark, root, eyes + right * side * 0.034f * scale, Quaternion.LookRotation(forward, up), new Vector3(0.05f, 0.036f, 0.012f) * scale).SetParent(head, true);
                Piece("Bridge", Neon.Cube, dark, root, eyes, Quaternion.LookRotation(forward, up), new Vector3(0.11f, 0.008f, 0.008f) * scale).SetParent(head, true);
            }
        }

        static Transform Piece(string name, Mesh mesh, Material material, Transform parent, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return go.transform;
        }

        static Mesh _tube, _dome;

        /// <summary>An open band one unit wide and one unit high, round the y axis.</summary>
        static Mesh Tube => _tube != null ? _tube : _tube = MakeTube(24);

        /// <summary>The upper half of a sphere of diameter one.</summary>
        static Mesh Dome => _dome != null ? _dome : _dome = MakeDome(20, 8);

        static Mesh MakeTube(int sides)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i <= sides; i++)
            {
                float a = Mathf.PI * 2f * i / sides;
                var n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                vertices.Add(n * 0.5f + Vector3.down * 0.5f);
                vertices.Add(n * 0.5f + Vector3.up * 0.5f);
                normals.Add(n);
                normals.Add(n);
            }
            for (int i = 0; i < sides; i++)
            {
                int a = i * 2;
                triangles.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
            }
            var mesh = new Mesh { name = "Band" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh MakeDome(int around, int up)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            for (int j = 0; j <= up; j++)
            {
                float v = Mathf.PI * 0.5f * j / up;
                for (int i = 0; i <= around; i++)
                {
                    float u = Mathf.PI * 2f * i / around;
                    var n = new Vector3(Mathf.Cos(v) * Mathf.Cos(u), Mathf.Sin(v), Mathf.Cos(v) * Mathf.Sin(u));
                    vertices.Add(n * 0.5f);
                    normals.Add(n);
                }
            }
            for (int j = 0; j < up; j++)
                for (int i = 0; i < around; i++)
                {
                    int a = j * (around + 1) + i, b = a + around + 1;
                    triangles.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            var mesh = new Mesh { name = "Dome" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
