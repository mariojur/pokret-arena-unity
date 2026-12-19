using System.Collections.Generic;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Fruit made in code for the slicing game: each kind has a skin, a flesh colour for the cut halves,
    /// a shape and small extras (a leaf, a crown, a stalk). Also the cactus ball that must not be touched.
    /// </summary>
    public static class Fruit
    {
        public enum Kind { Watermelon, Orange, Pineapple, Kiwi, Strawberry, Golden, Cactus, Apple, Lemon, Lime, Pomegranate, Pear }

        /// <summary>The real scanned fruit (Poly Haven, CC0) for a kind, if there is one.</summary>
        static string ModelId(Kind kind) => kind switch
        {
            Kind.Apple => "food_apple_01",
            Kind.Golden => "food_apple_01",
            Kind.Kiwi => "food_kiwi_01",
            Kind.Lemon => "lemon",
            Kind.Lime => "food_lime_01",
            Kind.Pomegranate => "food_pomegranate_01",
            Kind.Pear => "food_pears_asian_01",
            _ => null,
        };

        static Material _gold;

        /// <summary>The scanned model and its material (gold for the golden apple), or null.</summary>
        static (Props.Model model, Material material) Real(Kind kind)
        {
            string id = ModelId(kind);
            var model = id != null ? Props.Get(id) : null;
            if (model == null) return (null, null);
            if (kind != Kind.Golden) return (model, model.material);
            if (_gold == null)
            {
                _gold = new Material(model.material);
                _gold.SetColor("_BaseColor", new Color(1f, 0.8f, 0.25f));
                _gold.SetFloat("_Smoothness", 0.85f);
                _gold.SetFloat("_Metallic", 0.6f);
            }
            return (model, _gold);
        }

        static readonly Dictionary<Kind, (Mesh mesh, Vector2 cut)> Halves = new Dictionary<Kind, (Mesh, Vector2)>();

        public sealed class Look
        {
            public Material skin, flesh;
            public Vector3 scale;
            public Color juice;
            public float radius;
        }

        static readonly Dictionary<Kind, Look> Looks = new Dictionary<Kind, Look>();

        public static Look Of(Kind kind)
        {
            if (Looks.TryGetValue(kind, out var look) && look.flesh != null) return look;
            look = kind switch
            {
                Kind.Watermelon => new Look { skin = Skin(Stripes(new Color(0.2f, 0.55f, 0.2f), new Color(0.12f, 0.38f, 0.14f)), 0.5f), flesh = Flesh(new Color(1f, 0.28f, 0.32f)),
                    scale = new Vector3(0.62f, 0.5f, 0.5f), juice = new Color(1f, 0.3f, 0.35f), radius = 0.3f },
                Kind.Orange => new Look { skin = Skin(Speckle(new Color(1f, 0.58f, 0.1f), new Color(0.95f, 0.5f, 0.05f)), 0.45f), flesh = Flesh(new Color(1f, 0.75f, 0.3f)),
                    scale = Vector3.one * 0.36f, juice = new Color(1f, 0.65f, 0.15f), radius = 0.22f },
                Kind.Pineapple => new Look { skin = Skin(Diamonds(new Color(0.95f, 0.7f, 0.2f), new Color(0.7f, 0.45f, 0.12f)), 0.3f), flesh = Flesh(new Color(1f, 0.92f, 0.45f)),
                    scale = new Vector3(0.36f, 0.5f, 0.36f), juice = new Color(1f, 0.9f, 0.3f), radius = 0.26f },
                Kind.Kiwi => new Look { skin = Skin(Speckle(new Color(0.55f, 0.4f, 0.22f), new Color(0.45f, 0.32f, 0.17f)), 0.1f), flesh = Flesh(new Color(0.55f, 0.85f, 0.25f)),
                    scale = new Vector3(0.3f, 0.36f, 0.3f), juice = new Color(0.55f, 0.9f, 0.3f), radius = 0.2f },
                Kind.Strawberry => new Look { skin = Skin(Seeds(new Color(0.92f, 0.12f, 0.2f), new Color(1f, 0.9f, 0.5f)), 0.55f), flesh = Flesh(new Color(1f, 0.55f, 0.55f)),
                    scale = new Vector3(0.3f, 0.36f, 0.3f), juice = new Color(1f, 0.2f, 0.3f), radius = 0.2f },
                Kind.Golden => new Look { skin = Skin(Speckle(new Color(1f, 0.82f, 0.2f), new Color(1f, 0.92f, 0.45f)), 0.9f, 0.35f), flesh = Flesh(new Color(1f, 0.95f, 0.6f)),
                    scale = Vector3.one * 0.32f, juice = new Color(1f, 0.85f, 0.2f), radius = 0.2f },
                Kind.Apple => Real(Color.white, new Color(1f, 0.95f, 0.8f), new Color(1f, 0.95f, 0.75f), 0.2f),
                Kind.Lemon => Real(Color.white, new Color(1f, 0.95f, 0.55f), new Color(1f, 0.95f, 0.3f), 0.2f),
                Kind.Lime => Real(Color.white, new Color(0.75f, 0.92f, 0.45f), new Color(0.6f, 0.9f, 0.3f), 0.18f),
                Kind.Pomegranate => Real(Color.white, new Color(0.85f, 0.12f, 0.2f), new Color(0.85f, 0.1f, 0.2f), 0.22f),
                Kind.Pear => Real(Color.white, new Color(1f, 0.97f, 0.85f), new Color(0.95f, 0.95f, 0.7f), 0.2f),
                _ => new Look { skin = Skin(Stripes(new Color(0.3f, 0.62f, 0.3f), new Color(0.2f, 0.48f, 0.22f)), 0.3f), flesh = Flesh(new Color(0.7f, 0.85f, 0.5f)),
                    scale = Vector3.one * 0.4f, juice = new Color(0.4f, 0.8f, 0.3f), radius = 0.22f },
            };
            if (kind == Kind.Golden && Real(kind).model != null) look.scale = Vector3.one * 0.4f;
            if (kind == Kind.Kiwi && Real(kind).model != null) look.scale = Vector3.one * 0.36f;
            Looks[kind] = look;
            return look;
        }

        /// <summary>The look of a scanned fruit: its size across, flesh and juice colours.</summary>
        static Look Real(Color unused, Color flesh, Color juice, float radius) => new Look
        {
            skin = null, flesh = Flesh(flesh), scale = Vector3.one * radius * 2f, juice = juice, radius = radius,
        };

        /// <summary>Builds one fruit under a new object; the object's own scale stays 1, so it can spin freely.</summary>
        public static Transform Make(Kind kind, Transform parent)
        {
            var look = Of(kind);
            var root = new GameObject(kind.ToString()).transform;
            root.SetParent(parent, false);
            var (model, material) = Real(kind);
            if (model != null)
            {
                // The scanned fruit, centred, as wide as the look says.
                float scale = look.scale.x / Mathf.Max(model.bounds.size.x, model.bounds.size.z);
                var real = Neon.Shape("Body", model.mesh, material, root);
                real.transform.localScale = Vector3.one * scale;
                real.transform.localPosition = -model.bounds.center * scale;
                real.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                return root;
            }
            var body = Outdoor.Solid("Body", Neon.Sphere, look.skin, root, Vector3.zero, look.scale);
            body.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var leaf = Outdoor.Paint(new Color(0.25f, 0.65f, 0.25f), 0.4f, true);
            switch (kind)
            {
                case Kind.Orange:
                case Kind.Golden:
                    Part(root, Neon.Sphere, leaf, new Vector3(0.05f, look.scale.y * 0.5f, 0f), new Vector3(0.12f, 0.03f, 0.06f), Quaternion.Euler(0f, 0f, 25f));
                    Part(root, Neon.Cylinder, Outdoor.Paint(new Color(0.4f, 0.28f, 0.15f)), new Vector3(0f, look.scale.y * 0.5f, 0f), new Vector3(0.02f, 0.03f, 0.02f));
                    break;
                case Kind.Pineapple:
                    for (int i = 0; i < 7; i++)
                        Part(root, Outdoor.Cone, leaf, new Vector3(0f, look.scale.y * 0.42f, 0f), new Vector3(0.07f, 0.26f, 0.05f),
                            Quaternion.Euler(0f, i * 51f, i == 0 ? 0f : 22f + (i % 2) * 14f));
                    break;
                case Kind.Strawberry:
                    for (int i = 0; i < 5; i++)
                        Part(root, Neon.Sphere, leaf, Quaternion.Euler(0f, i * 72f, 0f) * new Vector3(0.06f, look.scale.y * 0.46f, 0f), new Vector3(0.1f, 0.02f, 0.05f), Quaternion.Euler(0f, i * 72f, -15f));
                    // The point at the bottom.
                    Part(root, Outdoor.Cone, look.skin, new Vector3(0f, -look.scale.y * 0.3f, 0f), new Vector3(0.24f, 0.18f, 0.24f), Quaternion.Euler(180f, 0f, 0f));
                    break;
                case Kind.Cactus:
                    var spikes = Outdoor.Paint(new Color(0.95f, 0.95f, 0.85f), 0.4f);
                    for (int i = 0; i < 18; i++)
                    {
                        var direction = Quaternion.Euler(Random.Range(0f, 360f), Random.Range(0f, 360f), 0f) * Vector3.up;
                        Part(root, Outdoor.Cone, spikes, direction * look.scale.x * 0.45f, new Vector3(0.035f, 0.12f, 0.035f), Quaternion.FromToRotation(Vector3.up, direction));
                    }
                    var flower = Outdoor.Paint(new Color(1f, 0.4f, 0.65f), 0.4f);
                    for (int i = 0; i < 5; i++)
                        Part(root, Neon.Sphere, flower, Quaternion.Euler(0f, i * 72f, 0f) * new Vector3(0.05f, look.scale.y * 0.5f, 0f), new Vector3(0.08f, 0.03f, 0.05f), Quaternion.Euler(0f, i * 72f, 0f));
                    Part(root, Neon.Sphere, Outdoor.Paint(new Color(1f, 0.9f, 0.3f)), new Vector3(0f, look.scale.y * 0.52f, 0f), Vector3.one * 0.04f);
                    break;
            }
            return root;
        }

        static void Part(Transform root, Mesh mesh, Material material, Vector3 position, Vector3 scale, Quaternion? rotation = null)
        {
            var part = Outdoor.Solid("Part", mesh, material, root, position, scale, rotation, false);
        }

        /// <summary>A half fruit: the skin on the round side, the flesh on the flat cut side.</summary>
        public static GameObject Half(Kind kind, Transform parent)
        {
            var look = Of(kind);
            var (model, material) = Real(kind);
            if (model != null)
            {
                // The upper half of the scanned fruit with a flat flesh-coloured cut, at y = 0 facing down.
                if (!Halves.TryGetValue(kind, out var half) || half.mesh == null)
                    Halves[kind] = half = (Props.UpperHalf(model.mesh, out var cut), cut);
                float scale = look.scale.x / Mathf.Max(model.bounds.size.x, model.bounds.size.z);
                var root = new GameObject("Half");
                root.transform.SetParent(parent, false);
                var skin = Neon.Shape("Skin", half.mesh, material, root.transform);
                skin.transform.localScale = Vector3.one * scale;
                var cap = Neon.Shape("Cut", Neon.Cylinder, look.flesh, root.transform);
                cap.transform.localScale = new Vector3(half.cut.x * scale * 0.97f, 0.004f, half.cut.y * scale * 0.97f);
                cap.transform.localPosition = new Vector3(0f, 0.004f, 0f);
                return root;
            }
            var go = Neon.Shape("Half", HalfMesh, look.skin, parent);
            go.GetComponent<MeshRenderer>().sharedMaterials = new[] { look.skin, look.flesh };
            go.transform.localScale = look.scale;
            return go;
        }

        static Mesh _half;

        /// <summary>A half sphere of radius 0.5 with its flat side at y = 0 facing down (second sub-mesh).</summary>
        public static Mesh HalfMesh => _half != null ? _half : _half = MakeHalf(20, 10);

        static Mesh MakeHalf(int around, int rings)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var dome = new List<int>();
            var cap = new List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float lat = Mathf.PI * 0.5f * r / rings;
                for (int a = 0; a <= around; a++)
                {
                    float lon = Mathf.PI * 2f * a / around;
                    var n = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                    vertices.Add(n * 0.5f);
                    normals.Add(n);
                    uvs.Add(new Vector2(a / (float)around, 0.5f + r / (float)rings * 0.5f));
                }
            }
            for (int r = 0; r < rings; r++)
                for (int a = 0; a < around; a++)
                {
                    int i = r * (around + 1) + a, j = i + around + 1;
                    dome.AddRange(new[] { i, j, i + 1, i + 1, j, j + 1 });
                }
            int centre = vertices.Count;
            vertices.Add(Vector3.zero);
            normals.Add(Vector3.down);
            uvs.Add(new Vector2(0.5f, 0.5f));
            for (int a = 0; a <= around; a++)
            {
                float lon = Mathf.PI * 2f * a / around;
                vertices.Add(new Vector3(Mathf.Cos(lon), 0f, Mathf.Sin(lon)) * 0.5f);
                normals.Add(Vector3.down);
                uvs.Add(new Vector2(0.5f + Mathf.Cos(lon) * 0.5f, 0.5f + Mathf.Sin(lon) * 0.5f));
            }
            for (int a = 0; a < around; a++) cap.AddRange(new[] { centre, centre + 1 + a, centre + 2 + a });
            var mesh = new Mesh { name = "Half Fruit", subMeshCount = 2 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(dome, 0);
            mesh.SetTriangles(cap, 1);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------- Materials and textures ----------

        static Material Skin(Texture2D texture, float smoothness, float glow = 0f)
        {
            var material = new Material(Outdoor.Paint(Color.white, smoothness));
            material.SetTexture("_BaseMap", texture);
            if (glow > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", new Color(1f, 0.75f, 0.2f) * glow);
            }
            return material;
        }

        static Material Flesh(Color color)
        {
            var material = new Material(Outdoor.Paint(color, 0.6f));
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 0.2f);
            return material;
        }

        static Texture2D Pattern(System.Func<float, float, Color> paint, int size = 128)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    pixels[y * size + x] = paint(x / (float)size, y / (float)size);
            texture.SetPixels32(pixels);
            texture.Apply(true);
            return texture;
        }

        static Texture2D Stripes(Color light, Color dark) => Pattern((u, v) =>
        {
            float wave = Mathf.Sin((u * 10f + Mathf.Sin(v * 18f) * 0.15f) * Mathf.PI * 2f);
            return Color.Lerp(light, dark, Mathf.SmoothStep(0f, 1f, wave * 0.8f + 0.5f));
        });

        static Texture2D Speckle(Color a, Color b) => Pattern((u, v) =>
            Color.Lerp(a, b, Mathf.PerlinNoise(u * 40f, v * 40f) * 0.8f));

        static Texture2D Diamonds(Color fill, Color line) => Pattern((u, v) =>
        {
            float p = Mathf.Abs(Mathf.Repeat(u * 12f + v * 6f, 1f) - 0.5f), q = Mathf.Abs(Mathf.Repeat(u * 12f - v * 6f, 1f) - 0.5f);
            return Mathf.Min(p, q) < 0.07f ? line : fill;
        });

        static Texture2D Seeds(Color fill, Color seed) => Pattern((u, v) =>
        {
            float x = Mathf.Repeat(u * 14f + Mathf.Floor(v * 10f) * 0.5f, 1f) - 0.5f, y = Mathf.Repeat(v * 10f, 1f) - 0.5f;
            return x * x + y * y < 0.03f ? seed : fill;
        });
    }
}
