using System.Collections.Generic;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The larger natural things of the outdoor places, made in code as single meshes so they cost few draw calls:
    /// water (own shader: waves, the sky mirrored in it, sun glitter), palms with ringed bark and feathered fronds,
    /// rocks, and mountain ridges that fade into the haze.
    /// </summary>
    public static class Scenery
    {
        static readonly System.Func<float, float, float> Perlin = (x, y) => Mathf.PerlinNoise(x + 100f, y + 100f);

        // ---------- Water ----------

        /// <summary>Water that mirrors the sky of the scene. <paramref name="shore"/>: from this z, over the given width, shallow turns to deep.</summary>
        public static Material Water(Color shallow, Color deep, Vector2 shore, Vector2 flow, float size = 1f, float strength = 0.12f)
        {
            var shader = Resources.Load<Shader>("Arcade/Water");
            if (shader == null || !shader.isSupported) return Outdoor.Paint(Color.Lerp(shallow, deep, 0.5f), 0.9f);
            var material = new Material(shader) { name = "Water" };
            material.SetColor("_Shallow", shallow);
            material.SetColor("_Deep", deep);
            material.SetVector("_Shore", new Vector4(shore.x, Mathf.Max(0.01f, shore.y), 0f, 0f));
            material.SetVector("_Flow", new Vector4(flow.x, flow.y, 0f, 0f));
            material.SetFloat("_Size", size);
            material.SetFloat("_Strength", strength);
            var sky = RenderSettings.skybox;
            if (sky != null && sky.HasProperty("_Tex"))
            {
                material.SetTexture("_SkyTex", sky.GetTexture("_Tex"));
                material.SetFloat("_SkyTurn", sky.GetFloat("_Rotation"));
                material.SetFloat("_SkyLight", sky.GetFloat("_Exposure"));
            }
            return material;
        }

        /// <summary>A flat ribbon along z that follows a bend: a river, or the sloping bank beside it.</summary>
        public static Mesh Ribbon(System.Func<float, float> middle, float from, float to, float step, float left, float right, float leftY, float rightY)
        {
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (float z = from; z <= to; z += step)
            {
                float x = middle(z);
                // A ragged edge where the ribbon touches the grass.
                float ragged = (Perlin(z * 0.6f, left) - 0.5f) * 0.35f;
                vertices.Add(new Vector3(x + left + (leftY > rightY ? ragged : 0f), leftY, z));
                vertices.Add(new Vector3(x + right + (rightY > leftY ? ragged : 0f), rightY, z));
                uv.Add(new Vector2(0f, z * 0.5f));
                uv.Add(new Vector2((right - left) * 0.5f, z * 0.5f));
                int n = vertices.Count;
                if (n >= 4) triangles.AddRange(new[] { n - 4, n - 2, n - 3, n - 3, n - 2, n - 1 });
            }
            return Finish("Ribbon", vertices, uv, triangles);
        }

        // ---------- Palms ----------

        static readonly Mesh[] Trunks = new Mesh[3], Crowns = new Mesh[3];
        static readonly Vector3[] Tops = new Vector3[3];
        static Material _bark, _leaf;

        /// <summary>A coconut palm: three shapes shared by all, turned and scaled so no two look alike.</summary>
        public static Transform Palm(Transform root, Vector3 at, float height, float lean, float turn)
        {
            int shape = Mathf.Abs(Mathf.RoundToInt(at.x * 3f + at.z * 7f)) % 3;
            if (Trunks[shape] == null) MakePalm(shape);
            if (_bark == null) _bark = Outdoor.Painted(BarkTexture(), Color.white, 0.08f);
            if (_leaf == null) _leaf = Outdoor.Painted(LeafTexture(), Color.white, 0.28f);
            _leaf.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            var palm = new GameObject("Palm").transform;
            palm.SetParent(root, false);
            palm.localPosition = at;
            // The mesh leans towards +x; the sign of the lean keeps the crown away from the play area.
            palm.localRotation = Quaternion.Euler(0f, (lean < 0f ? 180f : 0f) + (turn % 70f - 35f), 0f);
            palm.localScale = Vector3.one * (height / 6f);
            Outdoor.Solid("Trunk", Trunks[shape], _bark, palm, Vector3.zero, Vector3.one);
            Outdoor.Solid("Crown", Crowns[shape], _leaf, palm, Tops[shape], Vector3.one, Quaternion.Euler(0f, turn, 0f));
            return palm;
        }

        static void MakePalm(int shape)
        {
            var random = new System.Random(31 + shape);
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            // The trunk: a 6 m tube that swells at the foot, leans, straightens up, and has a ridge at every old leaf scar.
            const int around = 9, rings = 46;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            float bend = 0.7f + shape * 0.45f;
            Vector3 Middle(float t) => new Vector3(bend * (t * 1.5f - t * t * 0.6f), 6f * t, Mathf.Sin(t * 3f + shape) * 0.12f);
            for (int j = 0; j <= rings; j++)
            {
                float t = j / (float)rings;
                float radius = Mathf.Lerp(0.15f, 0.095f, t) + 0.12f * Mathf.Exp(-t * 14f) + (j % 2 == 0 ? 0.009f : 0f);
                Vector3 middle = Middle(t);
                var tilt = Quaternion.FromToRotation(Vector3.up, Middle(t + 0.01f) - Middle(t - 0.01f));
                for (int i = 0; i <= around; i++)
                {
                    float a = i * Mathf.PI * 2f / around;
                    vertices.Add(middle + tilt * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius);
                    uv.Add(new Vector2(i / (float)around, t * 6f));
                }
            }
            for (int j = 0; j < rings; j++)
                for (int i = 0; i < around; i++)
                {
                    int a = j * (around + 1) + i, b = a + around + 1;
                    triangles.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            Trunks[shape] = Finish("Palm Trunk", vertices, uv, triangles);
            Tops[shape] = Middle(1f);

            // The crown: young fronds stand up, old ones hang; every frond is a rib with narrow leaflets on both sides.
            vertices = new List<Vector3>();
            uv = new List<Vector2>();
            triangles = new List<int>();
            const int fronds = 19, leaflets = 26;
            for (int f = 0; f < fronds; f++)
            {
                float age = f / (fronds - 1f), length = R(2.3f, 2.9f) * Mathf.Lerp(0.8f, 1f, age);
                float rise = Mathf.Lerp(1.15f, -0.25f, age), droop = Mathf.Lerp(0.9f, 1.25f, age);
                var turn = Quaternion.Euler(0f, f * 137.5f + R(-8f, 8f), 0f);
                // Old fronds are drier: the texture runs from fresh green to yellow-brown.
                float dry = Mathf.Clamp01(age * 0.55f + R(0f, 0.18f) + (f == fronds - 1 ? 0.35f : 0f));
                Vector3 Rib(float t) => turn * (new Vector3(t, rise * t - droop * t * t * 0.75f, Mathf.Sin(t * 2f + f) * 0.05f) * length);
                for (int k = 0; k < leaflets; k++)
                {
                    float t = 0.1f + 0.9f * k / leaflets;
                    Vector3 a = Rib(t), b = Rib(t + 0.028f), along = (Rib(t + 0.03f) - a).normalized;
                    Vector3 across = Vector3.Cross(along, Vector3.up).normalized;
                    float reach = length * 0.27f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Lerp(0.16f, 0.97f, t)), 0.7f) * R(0.85f, 1.1f);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Vector3 mid = a + across * (side * reach * 0.55f) + along * reach * 0.3f + Vector3.down * reach * 0.1f;
                        Vector3 tip = a + across * (side * reach * 0.9f) + along * reach * 0.62f + Vector3.down * reach * R(0.38f, 0.6f);
                        int s = vertices.Count;
                        vertices.AddRange(new[] { a, b, mid + along * 0.022f, mid - along * 0.022f, tip });
                        for (int q = 0; q < 5; q++) uv.Add(new Vector2(dry, q < 2 ? 0f : q < 4 ? 0.55f : 1f));
                        triangles.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3, s + 3, s + 2, s + 4 });
                    }
                }
            }
            var crown = Finish("Palm Crown", vertices, uv, triangles);
            // Leaves are lit as a round crown, not each by its own flat side: softer and no dark flicker.
            var normals = new Vector3[vertices.Count];
            for (int i = 0; i < normals.Length; i++) normals[i] = (vertices[i].normalized * 0.6f + Vector3.up * 0.8f).normalized;
            crown.normals = normals;
            Crowns[shape] = crown;
        }

        static Texture2D BarkTexture()
        {
            return Texture("Bark", 64, 128, (u, v) =>
            {
                float ring = Mathf.Abs(Mathf.Repeat(v * 8f + Perlin(u * 3f, v * 2f) * 0.35f, 1f) - 0.5f) * 2f;
                float grain = Perlin(u * 38f, v * 9f);
                Color c = Color.Lerp(new Color(0.42f, 0.36f, 0.29f), new Color(0.6f, 0.54f, 0.45f), grain);
                return c * Mathf.Lerp(0.6f, 1.05f, Mathf.SmoothStep(0f, 0.35f, ring));
            });
        }

        static Texture2D LeafTexture()
        {
            return Texture("Leaf", 32, 32, (u, v) =>
            {
                Color fresh = Color.Lerp(new Color(0.16f, 0.27f, 0.08f), new Color(0.3f, 0.42f, 0.13f), v);
                Color old = Color.Lerp(new Color(0.32f, 0.32f, 0.12f), new Color(0.55f, 0.45f, 0.22f), v);
                return Color.Lerp(fresh, old, u * u);
            }, TextureWrapMode.Clamp);
        }

        // ---------- Leaves ----------

        static readonly Mesh[] Foliages = new Mesh[4];
        static Texture2D _leafTexture;
        static readonly System.Collections.Generic.Dictionary<Color, Material> LeafMaterials = new();

        /// <summary>
        /// A tree crown or bush about one unit across: a cluster of rounded leaf clumps with a flatter underside,
        /// instead of a smooth ball. Four shapes; the normals are softened so the clumps read in sunlight without
        /// looking faceted.
        /// </summary>
        public static Mesh Foliage(int shape)
        {
            shape = Mathf.Abs(shape) % Foliages.Length;
            if (Foliages[shape] != null) return Foliages[shape];
            var random = new System.Random(31 + shape * 17);
            var lobes = new Vector3[9];
            for (int i = 0; i < lobes.Length; i++)
            {
                var d = new Vector3((float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 1.4f - 0.4f, (float)random.NextDouble() * 2f - 1f);
                lobes[i] = d.sqrMagnitude < 1e-3f ? Vector3.up : d.normalized;
            }
            var mesh = Object.Instantiate(Neon.Sphere);
            var vertices = mesh.vertices;
            var rounded = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 n = vertices[i].normalized;
                float clump = 0f;
                foreach (var lobe in lobes) clump = Mathf.Max(clump, Mathf.Pow(Mathf.Max(0f, Vector3.Dot(n, lobe)), 5f));
                float leaves = Perlin(n.x * 6f + shape * 3f, n.y * 6f + n.z * 4f) - 0.5f;
                float r = 0.36f + clump * 0.14f + leaves * 0.05f;
                Vector3 p = n * r;
                if (p.y < -0.16f) p.y = Mathf.Lerp(p.y, -0.16f, 0.6f);
                vertices[i] = p;
                rounded[i] = n;
            }
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            var normals = mesh.normals;
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.Slerp(normals[i], rounded[i], 0.45f).normalized;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            mesh.name = "Foliage";
            return Foliages[shape] = mesh;
        }

        /// <summary>A leaf material of this green: speckled light and dark like a mass of leaves seen from afar.</summary>
        public static Material Leaves(Color green)
        {
            if (LeafMaterials.TryGetValue(green, out var material) && material != null) return material;
            _leafTexture ??= Texture("Leaves", 128, 128, (u, v) =>
            {
                float big = Perlin(u * 8f, v * 8f), fine = Perlin(u * 40f, v * 40f), finest = Perlin(u * 90f + 3f, v * 90f);
                float k = big * 0.35f + fine * 0.4f + finest * 0.25f;
                // Gaps between leaves go dark, sunlit leaf tips a little yellow.
                Color c = Color.Lerp(new Color(0.55f, 0.6f, 0.5f), new Color(1.12f, 1.1f, 0.9f), k);
                return finest > 0.68f ? c * 0.7f : c;
            });
            material = Outdoor.Painted(_leafTexture, green, 0.18f, 2f);
            return LeafMaterials[green] = material;
        }

        // ---------- Rocks ----------

        static readonly Mesh[] Stones = new Mesh[4];
        static Material _stone;

        /// <summary>A weathered stone about one unit across; four shapes.</summary>
        public static Mesh Stone(int shape)
        {
            shape = Mathf.Abs(shape) % Stones.Length;
            if (Stones[shape] != null) return Stones[shape];
            var mesh = Object.Instantiate(Neon.Sphere);
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 n = vertices[i].normalized;
                float big = Perlin(n.x * 1.3f + shape * 7f, n.y * 1.3f + n.z * 1.7f), small = Perlin(n.x * 5f + n.z * 3f, n.y * 5f + shape);
                Vector3 p = n * (0.34f + big * 0.26f + small * 0.05f);
                // Broken faces: cut flat on a few sides.
                for (int c = 0; c < 4; c++)
                {
                    Vector3 cut = Quaternion.Euler(c * 57f + shape * 40f, c * 101f + shape * 63f, 0f) * Vector3.forward;
                    float over = Vector3.Dot(p, cut) - 0.36f;
                    if (over > 0f) p -= cut * over * 0.85f;
                }
                vertices[i] = p;
            }
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.name = "Stone";
            return Stones[shape] = mesh;
        }

        public static Material StoneMaterial => _stone != null ? _stone : _stone = Outdoor.Painted(Texture("Stone", 128, 128, (u, v) =>
        {
            float a = Perlin(u * 6f, v * 6f), b = Perlin(u * 27f, v * 27f), c = Perlin(u * 70f, v * 70f);
            Color stone = Color.Lerp(new Color(0.33f, 0.32f, 0.3f), new Color(0.56f, 0.54f, 0.5f), a * 0.5f + b * 0.3f + c * 0.2f);
            return b > 0.62f && a > 0.45f ? Color.Lerp(stone, new Color(0.4f, 0.42f, 0.26f), 0.45f) : stone;
        }), Color.white, 0.12f);

        // ---------- The horizon ----------

        /// <summary>
        /// A mountain ridge across the whole horizon: a strip of folded slopes. Forest below, bare rock above, and
        /// snow over <paramref name="snow"/> of its height (1 for none). Fog does the haze.
        /// </summary>
        public static GameObject Ridge(Transform root, float z, float width, float height, float seed, Color low, Color high, float snow = 1f, bool island = false)
        {
            const int across = 110, up = 14;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (int i = 0; i <= across; i++)
            {
                float x = (i / (float)across - 0.5f) * width, w = x / width * 9f + seed;
                float top = height * (0.35f + 0.5f * Perlin(w, seed) + 0.22f * (1f - Mathf.Abs(Perlin(w * 3.1f, seed + 5f) * 2f - 1f)) + 0.08f * Perlin(w * 11f, seed));
                // An island comes down to the water at both ends instead of being cut off.
                if (island) top *= Mathf.Pow(Mathf.Clamp01(Mathf.Sin(Mathf.PI * i / across)), 0.55f);
                for (int j = 0; j <= up; j++)
                {
                    float t = j / (float)up;
                    float fold = (Perlin(w * 7f, t * 2f + seed) - 0.5f) * height * 0.5f * (1f - t);
                    vertices.Add(new Vector3(x + fold * 0.4f, top * Mathf.Pow(t, 0.85f) - 1f, -(1f - t) * height * 1.3f + fold));
                    uv.Add(new Vector2(x / height * 0.7f, top * t / height));
                }
            }
            for (int i = 0; i < across; i++)
                for (int j = 0; j < up; j++)
                {
                    int a = i * (up + 1) + j, b = a + up + 1;
                    triangles.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                }
            var texture = Texture("Ridge", 256, 128, (u, v) =>
            {
                float n = Perlin(u * 22f, v * 14f) * 0.6f + Perlin(u * 60f, v * 40f) * 0.4f;
                Color c = Color.Lerp(low, high, Mathf.SmoothStep(0f, 1f, (v - 0.35f) * 2.2f + (n - 0.5f) * 0.9f)) * Mathf.Lerp(0.72f, 1.12f, n);
                return Color.Lerp(c, new Color(0.92f, 0.94f, 0.97f), Mathf.SmoothStep(0f, 1f, (v - snow) * 9f + (n - 0.5f) * 2.4f));
            });
            texture.wrapModeV = TextureWrapMode.Clamp;
            return Outdoor.Solid("Ridge", Finish("Ridge", vertices, uv, triangles), Outdoor.Painted(texture, Color.white, 0.03f), root, new Vector3(0f, 0f, z), Vector3.one, null, false);
        }

        // ---------- Helpers ----------

        /// <summary>A texture from a function of u and v (0 to 1).</summary>
        public static Texture2D Texture(string name, int width, int height, System.Func<float, float, Color> colour, TextureWrapMode wrap = TextureWrapMode.Repeat)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true) { name = name, wrapMode = wrap, anisoLevel = 4 };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    Color c = colour(x / (float)width, y / (float)height);
                    c.a = 1f;
                    pixels[y * width + x] = c;
                }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        static Mesh Finish(string name, List<Vector3> vertices, List<Vector2> uv, List<int> triangles)
        {
            var mesh = new Mesh { name = name, indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
