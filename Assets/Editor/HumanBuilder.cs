using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using PokretArena.Arcade;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PokretArena.EditorTools
{
    /// <summary>
    /// Makes the two realistic people (Assets/Models/People) from MakeHuman's CC0 data: body shape from the shape
    /// targets, a humanoid skeleton of the bones the games need, clothes, shoes and hair fitted to the body, and
    /// textures without any logo. Needs the raw files in Library/MakeHuman (not in git; where they come from is
    /// written in Assets/Models/People/README.md). The results are in git, so nobody has to run this again.
    /// </summary>
    static class HumanBuilder
    {
        const string Raw = "Library/MakeHuman/", Out = "Assets/Models/People/";

        /// <summary>
        /// Skin and clothes on the painted shader: light wrapping through the skin, a sheen on fabric
        /// (see PaintedForward.hlsl). Eyes, hair, brows and lashes stay plain.
        /// </summary>
        public static void PeopleLook(Material material)
        {
            string name = material.name;
            bool skin = name.EndsWith(" Skin") || name.Contains("Hand");
            bool cloth = name.EndsWith(" Jersey") || name.EndsWith(" Shorts") || name.EndsWith(" Socks");
            if (!skin && !cloth) return;
            var painted = Shader.Find("Pokret/Painted Lit");
            if (painted == null) return;
            if (material.shader != painted) material.shader = painted;
            material.DisableKeyword(skin ? "_POKRET_CLOTH" : "_POKRET_SKIN");
            material.EnableKeyword(skin ? "_POKRET_SKIN" : "_POKRET_CLOTH");
            if (skin) material.SetFloat("_Smoothness", 0.42f);
            EditorUtility.SetDirty(material);
        }

        [MenuItem("Pokret Arena/Ljudi: koža i tkanina")]
        public static void PeopleLookAll()
        {
            int count = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { Out + "Materials", "Assets/Resources/Arcade" }))
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (material == null) continue;
                var before = material.shader;
                PeopleLook(material);
                if (material.shader != before || material.IsKeywordEnabled("_POKRET_SKIN") || material.IsKeywordEnabled("_POKRET_CLOTH")) count++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[People] skin and cloth look on {count} materials");
        }

        [MenuItem("Pokret Arena/Složi realistične ljude (MakeHuman)")]
        public static void Build()
        {
            if (!File.Exists(Raw + "3dobjs/base.obj")) { Debug.LogError("[People] No raw files in " + Raw); return; }
            foreach (string d in new[] { "", "Meshes", "Materials", "Textures" }) Directory.CreateDirectory(Out + d);
            AssetDatabase.Refresh();
            var hands = new GameObject("Hands").AddComponent<RealHands>();
            new Person(false).Make(hands);
            new Person(true).Make(hands);
            PrefabUtility.SaveAsPrefabAsset(hands.gameObject, "Assets/Resources/Arcade/Hands.prefab");
            Object.DestroyImmediate(hands.gameObject);
            AssetDatabase.SaveAssets();
            Debug.Log("[People] Built");
        }

        static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        sealed class Obj
        {
            public readonly List<Vector3> points = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<(int v, int t)[]> faces = new List<(int v, int t)[]>();

            public Obj(string path, string onlyGroup = null)
            {
                string group = "";
                foreach (string line in File.ReadLines(path))
                {
                    var p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length < 2) continue;
                    if (p[0] == "v") points.Add(new Vector3(F(p[1]), F(p[2]), F(p[3])));
                    else if (p[0] == "vt") uv.Add(new Vector2(F(p[1]), F(p[2])));
                    else if (p[0] == "g") group = p[1];
                    else if (p[0] == "f" && (onlyGroup == null || group == onlyGroup)) faces.Add(p.Skip(1).Select(Corner).ToArray());
                }
            }

            static (int v, int t) Corner(string text)
            {
                var i = text.Split('/');
                return (int.Parse(i[0]) - 1, i.Length > 1 && i[1] != "" ? int.Parse(i[1]) - 1 : -1);
            }
        }

        /// <summary>A mesh part in the making: points in metres in Unity's axes, with the weights of the kept bones.</summary>
        sealed class Part
        {
            public Vector3[] points;
            public Dictionary<int, float>[] weights;
            public List<Vector2> uv;
            public List<(int v, int t)[]> faces;
        }

        sealed class Person
        {
            readonly bool _female;
            readonly string _name;
            Vector3[] _body; // MakeHuman's units (decimetres) and axes
            Dictionary<int, float>[] _weights;
            float _ground;
            readonly List<Transform> _bones = new List<Transform>();
            readonly Dictionary<string, Vector3> _joints = new Dictionary<string, Vector3>();
            Matrix4x4[] _bind;
            GameObject _root;

            // The kept bones: MakeHuman's name, the humanoid name, the parent.
            static readonly List<(string bone, string human, string parent)> Kept = MakeKept();

            static List<(string bone, string human, string parent)> MakeKept()
            {
                var list = new List<(string bone, string human, string parent)>
                {
                    ("root", "Hips", null), ("spine04", "Spine", "root"), ("spine02", "Chest", "spine04"), ("spine01", "UpperChest", "spine02"),
                    ("neck01", "Neck", "spine01"), ("head", "Head", "neck01"),
                };
                foreach (var (s, side) in new[] { (".L", "Left"), (".R", "Right") })
                {
                    list.Add(("clavicle" + s, side + "Shoulder", "spine01"));
                    list.Add(("upperarm01" + s, side + "UpperArm", "clavicle" + s));
                    list.Add(("lowerarm01" + s, side + "LowerArm", "upperarm01" + s));
                    list.Add(("wrist" + s, side + "Hand", "lowerarm01" + s));
                    string[] fingers = { "Thumb", "Index", "Middle", "Ring", "Little" }, parts = { "Proximal", "Intermediate", "Distal" };
                    for (int f = 0; f < 5; f++)
                        for (int k = 0; k < 3; k++)
                            list.Add(($"finger{f + 1}-{k + 1}{s}", $"{side} {fingers[f]} {parts[k]}", k == 0 ? "wrist" + s : $"finger{f + 1}-{k}{s}"));
                    list.Add(("upperleg01" + s, side + "UpperLeg", "root"));
                    list.Add(("lowerleg01" + s, side + "LowerLeg", "upperleg01" + s));
                    list.Add(("foot" + s, side + "Foot", "lowerleg01" + s));
                    list.Add(("toe1-1" + s, side + "Toes", "foot" + s));
                }
                return list;
            }

            public Person(bool female) { _female = female; _name = female ? "Female" : "Male"; }

            Vector3 ToUnity(Vector3 p) => new Vector3(-p.x * 0.1f, p.y * 0.1f - _ground, p.z * 0.1f);

            public void Make(RealHands hands)
            {
                var basis = new Obj(Raw + "3dobjs/base.obj", "body");
                _body = basis.points.ToArray();
                string sex = _female ? "female" : "male", macro = Raw + "targets/macrodetails/";
                Shape(macro + $"caucasian-{sex}-young.target", 1f);
                // Fit but not a bodybuilder.
                Shape(macro + $"universal-{sex}-young-averagemuscle-averageweight.target", 0.75f);
                Shape(macro + $"universal-{sex}-young-maxmuscle-averageweight.target", _female ? 0.2f : 0.25f);
                Shape(macro + $"proportions/{sex}-young-averagemuscle-averageweight-idealproportions.target", 0.5f);
                Skeleton();

                var shoes = Cloth("clothes/shoes02/shoes02", out var underShoes);
                _ground = shoes.points.Min(p => p.y);
                for (int i = 0; i < shoes.points.Length; i++) shoes.points[i].y -= _ground;
                string suitPath = _female ? "clothes/female_casualsuit02/female_casualsuit02" : "clothes/male_casualsuit06/male_casualsuit06";
                var suit = Cloth(suitPath, out var underSuit);

                _root = new GameObject("Realistic " + _name);
                Bones();
                Vector3 J(string bone) => ToUnity(_joints[bone]);
                float hip = J("upperleg01.L").y, knee = J("lowerleg01.L").y;
                float hem = Mathf.Lerp(knee, hip, 0.3f);

                var skin = new Part { points = _body.Select(ToUnity).ToArray(), weights = _weights, uv = basis.uv };
                // The skin under the clothes is left out, but not where the trousers were cut to shorts.
                bool Hidden(int v) => underShoes.Contains(v) || underSuit.Contains(v) && (_female || skin.points[v].y > hem + 0.05f);
                skin.faces = basis.faces.Where(f => !f.All(c => Hidden(c.v))).ToList();

                var pieces = Pieces(suit, points => points.Average(p => p.y) < hip + 0.02f || points.Count < 60);
                var shorts = With(suit, suit.faces.Where(f => pieces(f[0].v)));
                var shirt = With(suit, suit.faces.Where(f => !pieces(f[0].v)));
                if (!_female) CutLegs(shorts, hem, hip, J("upperleg01.L"), J("upperleg01.R"));
                TuckIn(skin, shirt);
                TuckIn(skin, shorts);
                bool Sock((int v, int t)[] f) => f.All(c => shoes.uv[c.t].x > 0.74f && shoes.uv[c.t].y < 0.17f);
                var socks = With(shoes, shoes.faces.Where(Sock));
                var boots = With(shoes, shoes.faces.Where(f => !Sock(f)));

                var fabric = Picture($"{_name}_Clothes", suitPath + "_ao.png", 1024, false, c =>
                {
                    float a = Mathf.Lerp(0.45f, 1f, Mathf.Min(c.r, Mathf.Min(c.g, c.b)));
                    return new Color(a, a, a, 1f);
                });
                var folds = Picture($"{_name}_Clothes_Normal", suitPath + "_normal.png", 1024, true, null);
                var shoe = Picture("Shoes", "clothes/shoes02/shoes02_diffuse.png", 1024, false, c =>
                {
                    float g = Mathf.Clamp01(0.35f + c.grayscale * 1.35f);
                    return new Color(g, g, g, 1f);
                });

                string SkinPicture(string folder, string file) => $"skins/young_{folder}_{sex}/young_{file}_{sex}_diffuse.png";
                var light = Picture($"{_name}_Skin_Light", SkinPicture("caucasian", "lightskinned"), 2048, false, null);
                var dark = Picture($"{_name}_Skin_Dark", SkinPicture("african", "darkskinned"), 2048, false, null);
                Add("Body", skin, Surface($"{_name} Skin", light, null, 0.36f));
                Add("Eyes", Cloth("eyes/low-poly/low-poly", out _), Surface("Eyes", Picture("Eyes", "eyes/materials/brown_eye.png", 512, false, null), null, 0.85f));
                string brow = _female ? "eyebrow002" : "eyebrow001";
                Add("Eyebrows", Cloth($"eyebrows/{brow}/{brow}", out _),
                    Surface($"{_name} Eyebrows", Picture($"{_name}_Eyebrows", $"eyebrows/{brow}/{brow}.png", 512, false, Grey, 0.45f), null, 0.1f, 0.2f));
                Add("Lashes", Cloth("eyelashes/eyelashes01/eyelashes01", out _),
                    Surface("Lashes", Picture("Lashes", "eyelashes/eyelashes01/eyelashes01.png", 512, false, c => new Color(0.05f, 0.04f, 0.04f, c.a)), null, 0.1f, 0.3f));
                Add("Jersey", shirt, Surface($"{_name} Jersey", fabric, folds, 0.12f, 0f, true));
                Add("Shorts", shorts, Surface($"{_name} Shorts", fabric, folds, 0.16f, 0f, true));
                Add("Socks", socks, Surface($"{_name} Socks", null, null, 0.05f, 0f, true));
                Add("Boots", boots, Surface($"{_name} Boots", shoe, null, 0.35f, 0f, true));
                foreach (string hair in new[] { "short04", "short02", "ponytail01", "bob01", "afro01" })
                {
                    string picture = Directory.GetFiles(Raw + "hair/" + hair, "*_diffuse.png")[0].Replace('\\', '/').Substring(Raw.Length);
                    Add("Hair:" + hair, Cloth($"hair/{hair}/{hair}", out _), Surface("Hair " + hair, Picture("Hair_" + hair, picture, 1024, false, Grey, 0.4f), null, 0.32f, 0.35f));
                }

                var skins = _root.AddComponent<PersonSkins>();
                skins.light = light;
                skins.dark = dark;
                Pose();
                Hands(hands, light, dark);
                // The animation clips turn a person's back to +z; the resting pose must look the same way, because the
                // games turn people round by their resting pose (PoseCharacter.FaceForward).
                _bones[0].Rotate(0f, 180f, 0f, Space.World);
                PrefabUtility.SaveAsPrefabAsset(_root, $"{Out}{_name}.prefab");
                // Its text may be the same as before, but the loaded prefab still points at the old avatar.
                AssetDatabase.ImportAsset($"{Out}{_name}.prefab", ImportAssetOptions.ForceUpdate);
                int triangles = _root.GetComponentsInChildren<SkinnedMeshRenderer>().Sum(r => r.sharedMesh.triangles.Length / 3);
                var avatar = _root.GetComponent<Animator>().avatar;
                Debug.Log($"[People] {_name}: {triangles} triangles with one hair style, hips {hip:0.00} m, head {J("head").y:0.00} m, human {avatar.isHuman}, valid {avatar.isValid}");
                Object.DestroyImmediate(_root);
            }

            static Color Grey(Color c)
            {
                float g = c.grayscale;
                return new Color(g, g, g, c.a);
            }

            void Shape(string path, float amount)
            {
                foreach (string line in File.ReadLines(path))
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    var p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length == 4) _body[int.Parse(p[0])] += new Vector3(F(p[1]), F(p[2]), F(p[3])) * amount;
                }
            }

            void Skeleton()
            {
                var rig = JObject.Parse(File.ReadAllText(Raw + "rigs/default.mhskel"));
                var bones = (JObject)rig["bones"];
                var joints = (JObject)rig["joints"];
                Vector3 Joint(string name)
                {
                    var around = ((JArray)joints[name]).Select(i => _body[(int)i]).ToList();
                    return around.Aggregate(Vector3.zero, (a, b) => a + b) / around.Count;
                }
                foreach (var kept in Kept) _joints[kept.bone] = Joint((string)bones[kept.bone]["head"]);
                // The games take the hips as the middle between the tops of the legs.
                _joints["root"] = (_joints["upperleg01.L"] + _joints["upperleg01.R"]) * 0.5f;

                // Every other bone gives its weights to the nearest kept one above it.
                var index = new Dictionary<string, int>();
                for (int i = 0; i < Kept.Count; i++) index[Kept[i].bone] = i;
                int Nearest(string bone)
                {
                    if (bone.StartsWith("toe")) return index["toe1-1" + bone.Substring(bone.Length - 2)];
                    while (!index.ContainsKey(bone)) bone = (string)bones[bone]["parent"];
                    return index[bone];
                }
                _weights = _body.Select(_ => new Dictionary<int, float>()).ToArray();
                foreach (var pair in (JObject)JObject.Parse(File.ReadAllText(Raw + "rigs/default_weights.mhw"))["weights"])
                {
                    if (!bones.ContainsKey(pair.Key)) continue;
                    int to = Nearest(pair.Key);
                    foreach (var entry in (JArray)pair.Value)
                    {
                        var w = _weights[(int)entry[0]];
                        w.TryGetValue(to, out float sum);
                        w[to] = sum + (float)entry[1];
                    }
                }
            }

            Transform BoneOf(string bone) => _bones[Kept.FindIndex(k => k.bone == bone)];

            void Bones()
            {
                foreach (var kept in Kept)
                {
                    var t = new GameObject(kept.bone).transform;
                    t.SetParent(kept.parent == null ? _root.transform : BoneOf(kept.parent), false);
                    t.position = ToUnity(_joints[kept.bone]);
                    _bones.Add(t);
                }
                _bind = _bones.Select(b => b.worldToLocalMatrix).ToArray();
            }

            /// <summary>Straightens arms and legs into the T-pose the humanoid avatar is measured in.</summary>
            void Pose()
            {
                void Aim(string bone, string child, Vector3 way)
                {
                    var b = BoneOf(bone);
                    b.rotation = Quaternion.FromToRotation(BoneOf(child).position - b.position, way) * b.rotation;
                }
                foreach (var (s, x) in new[] { (".L", Vector3.left), (".R", Vector3.right) })
                {
                    Aim("upperarm01" + s, "lowerarm01" + s, x);
                    Aim("lowerarm01" + s, "wrist" + s, x);
                    Aim("wrist" + s, "finger3-1" + s, x);
                    Aim("upperleg01" + s, "lowerleg01" + s, Vector3.down);
                    Aim("lowerleg01" + s, "foot" + s, Vector3.down);
                }
                var description = new HumanDescription
                {
                    human = Kept.Select(k => new HumanBone { boneName = k.bone, humanName = k.human, limit = new HumanLimit { useDefaultValues = true } }).ToArray(),
                    skeleton = new[] { _root.transform }.Concat(_bones)
                        .Select(t => new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray(),
                    upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f, armStretch = 0.05f, legStretch = 0.05f,
                };
                var avatar = AvatarBuilder.BuildHumanAvatar(_root, description);
                avatar.name = _name + " Avatar";
                string path = $"{Out}{_name}_Avatar.asset";
                // Written over the old file, whose id stays the same for prefabs and scenes, and read back:
                // an avatar changed in memory only stays empty until the editor restarts.
                AssetDatabase.CreateAsset(avatar, path);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                avatar = AssetDatabase.LoadAssetAtPath<Avatar>(path);
                var animator = _root.AddComponent<Animator>();
                animator.avatar = avatar;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            /// <summary>Cuts both hands from the body, open and closed round a handle, for the games seen through the player's eyes.</summary>
            void Hands(RealHands hands, Texture2D light, Texture2D dark)
            {
                int at = _female ? 1 : 0;
                hands.light[at] = light;
                hands.dark[at] = dark;
                var body = _root.transform.Find("Body").GetComponent<SkinnedMeshRenderer>();
                hands.skin = body.sharedMaterial;
                var weights = body.sharedMesh.boneWeights;
                for (int side = 0; side < 2; side++)
                {
                    string s = side == 0 ? ".L" : ".R";
                    Transform wrist = BoneOf("wrist" + s);
                    Vector3 up = (BoneOf("finger3-1" + s).position - wrist.position).normalized;
                    Vector3 thumbSide = Vector3.ProjectOnPlane(BoneOf("finger2-1" + s).position - BoneOf("finger5-1" + s).position, up).normalized;
                    Vector3 palm = Vector3.Cross(side == 0 ? thumbSide : -thumbSide, up);
                    var toHand = Matrix4x4.TRS(wrist.position, Quaternion.LookRotation(palm, up), Vector3.one).inverse;
                    var own = new HashSet<int>();
                    for (int b = 0; b < Kept.Count; b++) if (Kept[b].bone == "wrist" + s || Kept[b].bone.StartsWith("finger") && Kept[b].bone.EndsWith(s)) own.Add(b);
                    int forearm = Kept.FindIndex(k => k.bone == "lowerarm01" + s);
                    var before = _bones.Select(b => b.localRotation).ToArray();
                    foreach (bool closed in new[] { false, true })
                    {
                        // Relaxed fingers, or curled round a handle with the thumb over them.
                        float[] curl = closed ? new[] { 68f, 88f, 50f } : new[] { 6f, 10f, 8f };
                        for (int f = 2; f <= 5; f++)
                            for (int k = 0; k < 3; k++)
                                BoneOf($"finger{f}-{k + 1}{s}").Rotate(Vector3.Cross(up, palm), curl[k], Space.World);
                        if (closed)
                        {
                            BoneOf("finger1-1" + s).Rotate(Vector3.Cross(thumbSide, palm), 40f, Space.World);
                            foreach (string joint in new[] { "finger1-2", "finger1-3" })
                                BoneOf(joint + s).Rotate(Vector3.Cross(up, -thumbSide), 38f, Space.World);
                        }
                        var baked = new Mesh();
                        body.BakeMesh(baked);
                        var points = baked.vertices;
                        var normals = baked.normals;
                        var uv = baked.uv;
                        bool Belongs(int v)
                        {
                            if (own.Contains(weights[v].boneIndex0)) return true;
                            return weights[v].boneIndex0 == forearm && toHand.MultiplyPoint3x4(points[v]).y > -0.085f;
                        }
                        var index = new Dictionary<int, int>();
                        var order = new List<int>();
                        var triangles = new List<int>();
                        var all = baked.triangles;
                        for (int t = 0; t < all.Length; t += 3)
                        {
                            if (!Belongs(all[t]) || !Belongs(all[t + 1]) || !Belongs(all[t + 2])) continue;
                            for (int k = 0; k < 3; k++)
                            {
                                int v = all[t + k];
                                if (!index.TryGetValue(v, out int i)) { index[v] = i = order.Count; order.Add(v); }
                                triangles.Add(i);
                            }
                        }
                        var mesh = new Mesh { name = $"{_name} Hand {(side == 0 ? "Left" : "Right")} {(closed ? "Closed" : "Open")}" };
                        mesh.SetVertices(order.Select(v => toHand.MultiplyPoint3x4(points[v])).ToList());
                        mesh.SetNormals(order.Select(v => toHand.MultiplyVector(normals[v]).normalized).ToList());
                        mesh.SetUVs(0, order.Select(v => uv[v]).ToList());
                        mesh.SetTriangles(triangles, 0);
                        mesh.RecalculateBounds();
                        Object.DestroyImmediate(baked);
                        (closed ? hands.fist : hands.open)[at * 2 + side] = SaveMesh(mesh);
                        for (int b = 0; b < _bones.Count; b++) _bones[b].localRotation = before[b];
                    }
                }
            }

            /// <summary>Overwritten in place: scenes and prefabs hold on to these meshes.</summary>
            static Mesh SaveMesh(Mesh mesh)
            {
                MeshUtility.Optimize(mesh);
                string path = $"{Out}Meshes/{mesh.name}.asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing == null)
                {
                    AssetDatabase.CreateAsset(mesh, path);
                    return mesh;
                }
                EditorUtility.CopySerialized(mesh, existing);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            /// <summary>Clothes, hair or eyes fitted to this body: every point hangs on a triangle of the body.</summary>
            Part Cloth(string path, out HashSet<int> hides)
            {
                hides = new HashSet<int>();
                var obj = new Obj(Raw + path + ".obj");
                var points = new List<Vector3>();
                var weights = new List<Dictionary<int, float>>();
                Vector3 scale = Vector3.one;
                string mode = "";
                foreach (string line in File.ReadLines(Raw + path + ".mhclo"))
                {
                    if (line.StartsWith("#")) continue;
                    var p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length == 0) continue;
                    if (p[0] == "x_scale" || p[0] == "y_scale" || p[0] == "z_scale")
                    {
                        int axis = p[0][0] - 'x';
                        scale[axis] = Mathf.Abs(_body[int.Parse(p[1])][axis] - _body[int.Parse(p[2])][axis]) / F(p[3]);
                    }
                    else if (p[0] == "verts" || p[0] == "delete_verts") mode = p[0];
                    else if (!char.IsDigit(p[0][0]) || mode == "verts" && points.Count == obj.points.Count) continue;
                    else if (mode == "verts" && p.Length >= 6)
                    {
                        var at = Vector3.zero;
                        var mix = new Dictionary<int, float>();
                        for (int k = 0; k < 3; k++)
                        {
                            int v = int.Parse(p[k]);
                            float share = F(p[3 + k]);
                            at += _body[v] * share;
                            foreach (var w in _weights[v])
                            {
                                mix.TryGetValue(w.Key, out float sum);
                                mix[w.Key] = sum + w.Value * share;
                            }
                        }
                        if (p.Length >= 9) at += Vector3.Scale(new Vector3(F(p[6]), F(p[7]), F(p[8])), scale);
                        points.Add(ToUnity(at));
                        weights.Add(mix);
                    }
                    else if (mode == "verts")
                    {
                        int v = int.Parse(p[0]);
                        points.Add(ToUnity(_body[v]));
                        weights.Add(_weights[v]);
                    }
                    else if (mode == "delete_verts")
                        for (int k = 0; k < p.Length; k++)
                        {
                            if (p[k] != "-") hides.Add(int.Parse(p[k]));
                            else for (int v = int.Parse(p[k - 1]); v <= int.Parse(p[k + 1]); v++) hides.Add(v);
                        }
                }
                if (points.Count != obj.points.Count) Debug.LogError($"[People] {path}: {points.Count} fitted points for {obj.points.Count}");
                return new Part { points = points.ToArray(), weights = weights.ToArray(), uv = obj.uv, faces = obj.faces };
            }

            static Part With(Part part, IEnumerable<(int v, int t)[]> faces) => new Part { points = part.points, weights = part.weights, uv = part.uv, faces = faces.ToList() };

            /// <summary>For every point: whether the separate piece of cloth it belongs to passes the test.</summary>
            static Func<int, bool> Pieces(Part part, Func<List<Vector3>, bool> test)
            {
                var up = Enumerable.Range(0, part.points.Length).ToArray();
                int Find(int i)
                {
                    while (up[i] != i) i = up[i] = up[up[i]];
                    return i;
                }
                foreach (var f in part.faces) foreach (var c in f) up[Find(c.v)] = Find(f[0].v);
                var passed = Enumerable.Range(0, up.Length).GroupBy(Find).ToDictionary(g => g.Key, g => test(g.Select(i => part.points[i]).ToList()));
                return v => passed[Find(v)];
            }

            /// <summary>Pushes the skin that is left near a garment under its surface, so it never shows through when the body bends.</summary>
            static void TuckIn(Part skin, Part cloth)
            {
                const float cell = 0.036f, under = 0.018f;
                Vector3Int Cell(Vector3 p) => Vector3Int.FloorToInt(p / cell);
                var normals = PointNormals(cloth);
                var near = new Dictionary<Vector3Int, List<int>>();
                foreach (int v in cloth.faces.SelectMany(f => f).Select(c => c.v).Distinct())
                {
                    var key = Cell(cloth.points[v]);
                    if (!near.TryGetValue(key, out var list)) near[key] = list = new List<int>();
                    list.Add(v);
                }
                foreach (int v in skin.faces.SelectMany(f => f).Select(c => c.v).Distinct().ToList())
                {
                    Vector3 p = skin.points[v];
                    var key = Cell(p);
                    float best = 0.035f;
                    int at = -1;
                    for (int x = -1; x <= 1; x++)
                        for (int y = -1; y <= 1; y++)
                            for (int z = -1; z <= 1; z++)
                                if (near.TryGetValue(key + new Vector3Int(x, y, z), out var list))
                                    foreach (int c in list)
                                    {
                                        float d = Vector3.Distance(cloth.points[c], p);
                                        if (d < best) { best = d; at = c; }
                                    }
                    if (at < 0) continue;
                    float over = Vector3.Dot(p - cloth.points[at], normals[at]) + under;
                    // Less at the edge of what counts as near, so the skin has no step there.
                    if (over > 0f) skin.points[v] = p - normals[at] * (Mathf.Min(over, 0.026f) * Mathf.Clamp01((0.035f - best) / 0.01f));
                }
            }

            static Vector3[] PointNormals(Part part)
            {
                // Mirrored into Unity's axes, the faces turn round too.
                var normals = new Vector3[part.points.Length];
                foreach (var f in part.faces)
                {
                    Vector3 n = Vector3.Cross(part.points[f[2].v] - part.points[f[0].v], part.points[f[1].v] - part.points[f[0].v]) * 1e6f; // or tiny faces round to nothing
                    foreach (var c in f) normals[c.v] += n;
                }
                for (int i = 0; i < normals.Length; i++) normals[i].Normalize();
                return normals;
            }

            /// <summary>Trousers to sports shorts: cut above the knee along a straight hem, and wider towards it.</summary>
            static void CutLegs(Part part, float hem, float hip, Vector3 left, Vector3 right)
            {
                part.points = (Vector3[])part.points.Clone();
                part.faces = part.faces.Where(f => f.Any(c => part.points[c.v].y > hem)).ToList();
                foreach (int v in part.faces.SelectMany(f => f).Select(c => c.v).Distinct().ToList())
                {
                    Vector3 p = part.points[v];
                    float down = Mathf.InverseLerp(hip - 0.05f, hem, p.y);
                    Vector3 axis = p.x < 0f == left.x < 0f ? left : right;
                    var away = new Vector3(p.x - axis.x, 0f, p.z - axis.z);
                    // Not across the middle, where the legs would meet.
                    float inner = Mathf.Clamp01(Mathf.Abs(p.x) / 0.05f);
                    p += away.normalized * (0.02f * down * inner);
                    p.y = Mathf.Max(p.y, hem);
                    part.points[v] = p;
                }
            }

            void Add(string name, Part part, Material material)
            {
                // Smooth normals are worked out per point, before points are split at the seams of the picture.
                var normals = PointNormals(part);
                var index = new Dictionary<(int v, int t), int>();
                var order = new List<(int v, int t)>();
                var triangles = new List<int>();
                int At((int v, int t) c)
                {
                    if (index.TryGetValue(c, out int i)) return i;
                    index[c] = i = order.Count;
                    order.Add(c);
                    return i;
                }
                foreach (var f in part.faces)
                    for (int k = 2; k < f.Length; k++) triangles.AddRange(new[] { At(f[0]), At(f[k]), At(f[k - 1]) });
                var mesh = new Mesh { name = $"{_name} {name.Replace(":", " ")}" };
                mesh.SetVertices(order.Select(c => part.points[c.v]).ToList());
                mesh.SetNormals(order.Select(c => normals[c.v]).ToList());
                mesh.SetUVs(0, order.Select(c => c.t >= 0 ? part.uv[c.t] : Vector2.zero).ToList());
                mesh.boneWeights = order.Select(c => Four(part.weights[c.v])).ToArray();
                mesh.bindposes = _bind;
                mesh.SetTriangles(triangles, 0);
                if (material.GetTexture("_BumpMap") != null) mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                mesh = SaveMesh(mesh);

                var skinned = new GameObject(name).AddComponent<SkinnedMeshRenderer>();
                skinned.transform.SetParent(_root.transform, false);
                skinned.sharedMesh = mesh;
                skinned.bones = _bones.ToArray();
                skinned.rootBone = _bones[0];
                skinned.localBounds = new Bounds(Vector3.zero, new Vector3(2.2f, 2.4f, 2.2f));
                skinned.sharedMaterial = material;
                if (name.StartsWith("Hair:")) skinned.gameObject.SetActive(name == (_female ? "Hair:ponytail01" : "Hair:short02"));
            }

            static BoneWeight Four(Dictionary<int, float> all)
            {
                var top = all.OrderByDescending(w => w.Value).Take(4).ToList();
                float sum = Mathf.Max(1e-5f, top.Sum(w => w.Value));
                while (top.Count < 4) top.Add(new KeyValuePair<int, float>(0, 0f));
                return new BoneWeight
                {
                    boneIndex0 = top[0].Key, weight0 = top[0].Value / sum, boneIndex1 = top[1].Key, weight1 = top[1].Value / sum,
                    boneIndex2 = top[2].Key, weight2 = top[2].Value / sum, boneIndex3 = top[3].Key, weight3 = top[3].Value / sum,
                };
            }

            // ---------- Pictures and materials ----------

            /// <summary>A picture made smaller and changed; <paramref name="average"/> over 0 also evens out its brightness, so a colour can go over it.</summary>
            static Texture2D Picture(string name, string from, int size, bool normal, Func<Color, Color> change, float average = 0f)
            {
                var source = new Texture2D(2, 2, TextureFormat.RGBA32, true, normal);
                source.LoadImage(File.ReadAllBytes(Raw + from));
                source.filterMode = FilterMode.Trilinear;
                size = Mathf.Min(size, source.width);
                var target = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, normal ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
                Graphics.Blit(source, target);
                var small = new Texture2D(size, size, TextureFormat.RGBA32, false, normal);
                var before = RenderTexture.active;
                RenderTexture.active = target;
                small.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(target);
                var pixels = small.GetPixels();
                if (change != null) for (int i = 0; i < pixels.Length; i++) pixels[i] = change(pixels[i]);
                if (average > 0f)
                {
                    float seen = pixels.Where(p => p.a > 0.5f).Select(p => p.r).DefaultIfEmpty(0.5f).Average();
                    float gain = Mathf.Min(1.6f, average / Mathf.Max(seen, 0.02f));
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        float g = Mathf.Clamp01(average + (pixels[i].r - seen) * gain);
                        pixels[i] = new Color(g, g, g, pixels[i].a);
                    }
                }
                bool alpha = pixels.Any(p => p.a < 0.9f), png = alpha || normal;
                small.SetPixels(pixels);
                string path = $"{Out}Textures/{name}{(png ? ".png" : ".jpg")}";
                File.WriteAllBytes(path, png ? small.EncodeToPNG() : small.EncodeToJPG(90));
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(small);
                AssetDatabase.ImportAsset(path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.alphaIsTransparency = alpha && !normal;
                importer.mipMapsPreserveCoverage = alpha && !normal;
                importer.alphaTestReferenceValue = 0.35f;
                importer.maxTextureSize = size;
                importer.anisoLevel = 4;
                importer.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }

            static Material Surface(string name, Texture picture, Texture folds, float smoothness, float cut = 0f, bool twoSided = false)
            {
                string path = $"{Out}Materials/{name}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    AssetDatabase.CreateAsset(material, path);
                }
                material.SetTexture("_BaseMap", picture);
                material.SetColor("_BaseColor", Color.white);
                material.SetFloat("_Smoothness", smoothness);
                material.SetFloat("_Metallic", 0f);
                material.SetTexture("_BumpMap", folds);
                if (folds != null) material.EnableKeyword("_NORMALMAP");
                if (name != "Eyes")
                {
                    material.SetFloat("_EnvironmentReflections", 0f);
                    material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                }
                if (cut > 0f)
                {
                    material.SetFloat("_AlphaClip", 1f);
                    material.SetFloat("_Cutoff", cut);
                    material.SetFloat("_AlphaToMask", 1f);
                    material.EnableKeyword("_ALPHATEST_ON");
                    material.renderQueue = (int)RenderQueue.AlphaTest;
                }
                if (cut > 0f || twoSided) material.SetFloat("_Cull", (float)CullMode.Off);
                PeopleLook(material);
                EditorUtility.SetDirty(material);
                return material;
            }
        }
    }
}
