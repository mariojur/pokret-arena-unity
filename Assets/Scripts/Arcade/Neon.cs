using System.Collections.Generic;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The look of the arcade games: glowing colours, materials and simple meshes made in code.
    /// The base materials live in Resources/Arcade so that their shaders are part of the build.
    /// Colours brighter than 1 glow through the bloom of the camera.
    /// </summary>
    public static class Neon
    {
        public static readonly Color Cyan = new Color(0.1f, 0.85f, 1f);
        public static readonly Color Magenta = new Color(1f, 0.15f, 0.75f);
        public static readonly Color Lime = new Color(0.55f, 1f, 0.15f);
        public static readonly Color Orange = new Color(1f, 0.5f, 0.08f);
        public static readonly Color Yellow = new Color(1f, 0.88f, 0.15f);
        public static readonly Color Violet = new Color(0.55f, 0.3f, 1f);
        public static readonly Color Red = new Color(1f, 0.12f, 0.15f);
        public static readonly Color Night = new Color(0.015f, 0.01f, 0.05f);
        public static readonly Color[] Palette = { Cyan, Magenta, Lime, Orange, Yellow, Violet };

        static Material _glow, _additive, _lit, _fade;
        static readonly Dictionary<(Color, float), Material> GlowCache = new Dictionary<(Color, float), Material>();
        static readonly Dictionary<(Color, float), Material> AdditiveCache = new Dictionary<(Color, float), Material>();
        static Texture2D _dot;
        static Mesh _gem, _ring, _thinRing, _spike;

        static Material Base(ref Material slot, string name, string fallbackShader)
        {
            if (slot != null) return slot;
            slot = Resources.Load<Material>("Arcade/" + name);
            if (slot == null) slot = new Material(Shader.Find(fallbackShader));
            return slot;
        }

        /// <summary>
        /// The sunny look: glowing materials become bright painted ones that the sun lights, and added light
        /// becomes soft see-through colour. Set by the stage before a game builds its things.
        /// </summary>
        public static bool Daylight
        {
            get => _daylight;
            set
            {
                if (_daylight == value) return;
                _daylight = value;
                GlowCache.Clear();
                AdditiveCache.Clear();
            }
        }
        static bool _daylight;

        static Shader _painted;
        static bool _grainSet;

        /// <summary>
        /// Moves a lit material to the painted shader (URP Lit with a fine and a coarse grain in world space in colour,
        /// shine and bumps), so walls, stands and posts are not flat plastic. The grain is made once in code.
        /// </summary>
        public static void Painted(Material material)
        {
            if (_painted == null) _painted = Shader.Find("Pokret/Painted Lit");
            if (_painted == null || !_painted.isSupported) return;
            if (!_grainSet)
            {
                _grainSet = true;
                Shader.SetGlobalTexture("_PokretGrain", Grain());
                Shader.SetGlobalFloat("_PokretGrainScale", 1.6f);
                Shader.SetGlobalFloat("_PokretGrainStrength", 0.22f);
                Shader.SetGlobalFloat("_PokretGrainBump", 0.012f);
            }
            material.shader = _painted;
        }

        /// <summary>Tileable noise: red a fine grain (several octaves), green big soft blotches.</summary>
        static Texture2D Grain()
        {
            const int Size = 256;
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true) { name = "Paint Grain", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var pixels = new Color32[Size * Size];
            float Tile(float x, float y, int period, int seed)
            {
                // Value noise that repeats every period cells.
                int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
                float fx = x - x0, fy = y - y0;
                fx = fx * fx * (3f - 2f * fx);
                fy = fy * fy * (3f - 2f * fy);
                float Hash(int i, int j)
                {
                    i = ((i % period) + period) % period;
                    j = ((j % period) + period) % period;
                    uint h = (uint)(i * 374761393 + j * 668265263 + seed * 2147483647);
                    h = (h ^ (h >> 13)) * 1274126177u;
                    return (h ^ (h >> 16)) / 4294967295f;
                }
                return Mathf.Lerp(Mathf.Lerp(Hash(x0, y0), Hash(x0 + 1, y0), fx), Mathf.Lerp(Hash(x0, y0 + 1), Hash(x0 + 1, y0 + 1), fx), fy);
            }
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float u = x / (float)Size, v = y / (float)Size, fine = 0f, amp = 0.5f, total = 0f;
                    for (int o = 0, period = 16; o < 4; o++, period *= 2, amp *= 0.55f)
                    {
                        fine += Tile(u * period, v * period, period, o + 1) * amp;
                        total += amp;
                    }
                    fine /= total;
                    float blotch = (Tile(u * 4f, v * 4f, 4, 11) * 0.65f + Tile(u * 8f, v * 8f, 8, 12) * 0.35f);
                    pixels[y * Size + x] = new Color32((byte)(Mathf.Clamp01(fine) * 255f), (byte)(Mathf.Clamp01(blotch) * 255f), 128, 255);
                }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        /// <summary>A flat colour that ignores the lights. Brightness above 1 glows. In daylight: a bright painted surface.</summary>
        public static Material Glow(Color color, float brightness = 1f)
        {
            if (GlowCache.TryGetValue((color, brightness), out var cached) && cached != null) return cached;
            Material material;
            if (Daylight)
            {
                material = new Material(Base(ref _lit, "Lit", "Universal Render Pipeline/Lit"));
                Painted(material);
                var paint = Color.Lerp(color, Color.white, 0.08f) * Mathf.Min(brightness, 1f);
                paint.a = 1f;
                material.SetColor("_BaseColor", paint);
                // Painted, a little satin; only a trace of light of its own, so the sun, the sky and the contact
                // shading model it (a strong glow made everything look flat, like a phone game).
                material.SetFloat("_Smoothness", 0.36f);
                material.SetFloat("_Metallic", 0f);
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", paint * 0.06f);
            }
            else
            {
                material = new Material(Base(ref _glow, "Glow", "Universal Render Pipeline/Unlit"));
                material.SetColor("_BaseColor", Bright(color, brightness));
            }
            GlowCache[(color, brightness)] = material;
            return material;
        }

        /// <summary>Light that adds to what is behind it, for sparks, trails and halos. Uses a soft round dot.</summary>
        public static Material Additive(Color color, float brightness = 1f, Texture texture = null)
        {
            if (texture == null && AdditiveCache.TryGetValue((color, brightness), out var cached) && cached != null) return cached;
            Material material;
            if (Daylight)
            {
                // Added light would vanish against a bright sky: soft see-through colour instead.
                material = new Material(Base(ref _fade, "Fade", "Universal Render Pipeline/Unlit"));
                var soft = Color.Lerp(color, Color.white, 0.25f);
                soft.a = Mathf.Clamp01(0.3f * brightness);
                material.SetColor("_BaseColor", soft);
            }
            else
            {
                material = new Material(Base(ref _additive, "Additive", "Universal Render Pipeline/Particles/Unlit"));
                material.SetColor("_BaseColor", Bright(color, brightness));
            }
            material.SetTexture("_BaseMap", texture != null ? texture : Dot);
            if (texture == null) AdditiveCache[(color, brightness)] = material;
            return material;
        }

        /// <summary>
        /// Material for particles that keep their own colour: added light at night, see-through colour by day
        /// (a plain unlit material would ignore the particle colours and paint every spark white).
        /// </summary>
        public static Material Particles() => Particles(new Color(1f, 1f, 1f, 0.85f));

        public static Material Particles(Color tint)
        {
            var material = new Material(Base(ref _additive, "Additive", "Universal Render Pipeline/Particles/Unlit"));
            material.SetTexture("_BaseMap", Dot);
            if (!Daylight)
            {
                material.SetColor("_BaseColor", Bright(Color.white, 3f));
                return material;
            }
            material.SetColor("_BaseColor", tint);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.DisableKeyword("_BLENDMODE_ADD");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            return material;
        }

        /// <summary>A shiny solid that is lit by the scene and glows a little by itself.</summary>
        public static Material Solid(Color color, float glow = 0.6f, float smoothness = 0.85f)
        {
            var material = new Material(Base(ref _lit, "Lit", "Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0.1f);
            material.EnableKeyword("_EMISSION");
            // In daylight the glow is mostly the sun's job.
            material.SetColor("_EmissionColor", color * glow * (Daylight ? 0.25f : 1f));
            return material;
        }

        /// <summary>See-through flat colour, for panels and shapes that fade.</summary>
        public static Material Fade(Color color, Texture texture = null)
        {
            var material = new Material(Base(ref _fade, "Fade", "Universal Render Pipeline/Unlit"));
            material.SetColor("_BaseColor", color);
            if (texture != null) material.SetTexture("_BaseMap", texture);
            return material;
        }

        /// <summary>
        /// Changes a material's colour and brightness while it lives (fades, pulses). In daylight see-through
        /// materials fade by their alpha and painted ones stay within normal colours.
        /// </summary>
        public static void Tint(Material material, Color color, float brightness)
        {
            if (!Daylight)
            {
                material.SetColor("_BaseColor", Bright(color, brightness));
                return;
            }
            bool clear = material.HasProperty("_Surface") && material.GetFloat("_Surface") > 0.5f;
            if (clear)
            {
                var soft = Color.Lerp(color, Color.white, 0.25f);
                soft.a = Mathf.Clamp01(brightness * 0.35f);
                material.SetColor("_BaseColor", soft);
            }
            else
            {
                var paint = Color.Lerp(Color.Lerp(color, Color.white, 0.08f) * 0.55f, Color.Lerp(color, Color.white, 0.35f), Mathf.Clamp01(brightness / 2.5f));
                paint.a = 1f;
                material.SetColor("_BaseColor", paint);
                if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", paint * 0.22f);
            }
        }

        public static Color Bright(Color color, float brightness) => new Color(color.r * brightness, color.g * brightness, color.b * brightness, color.a);

        public static Texture2D Dot => _dot != null ? _dot : _dot = MakeDot(64);

        static Texture2D MakeDot(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "Soft Dot" };
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r)) / r;
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (0.6f + 0.4f * a);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            texture.Apply();
            return texture;
        }

        /// <summary>A vertical gradient from <paramref name="bottom"/> to <paramref name="top"/>, brightest just above the bottom.</summary>
        public static Texture2D Gradient(Color bottom, Color middle, Color top, int height = 256)
        {
            var texture = new Texture2D(4, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Gradient" };
            for (int y = 0; y < height; y++)
            {
                float t = y / (height - 1f);
                Color c = t < 0.25f ? Color.Lerp(bottom, middle, t / 0.25f) : Color.Lerp(middle, top, Mathf.Pow((t - 0.25f) / 0.75f, 0.6f));
                for (int x = 0; x < 4; x++) texture.SetPixel(x, y, c);
            }
            texture.Apply();
            return texture;
        }

        /// <summary>A grid of glowing lines that fades out in the distance (v towards 1).</summary>
        public static Texture2D Grid(int cellsAcross, int cellsDeep, int width = 512, int height = 1024)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "Grid", anisoLevel = 8, filterMode = FilterMode.Trilinear };
            var pixels = new Color32[width * height];
            float cellW = width / (float)cellsAcross, cellH = height / (float)cellsDeep;
            for (int y = 0; y < height; y++)
            {
                float fade = Mathf.Pow(1f - y / (float)height, 1.6f);
                float ly = Mathf.Abs(Mathf.Repeat(y + cellH * 0.5f, cellH) - cellH * 0.5f);
                for (int x = 0; x < width; x++)
                {
                    float lx = Mathf.Abs(Mathf.Repeat(x + cellW * 0.5f, cellW) - cellW * 0.5f);
                    float line = Mathf.Max(Mathf.Clamp01(1.6f - lx), Mathf.Clamp01(1.6f - ly));
                    float glow = Mathf.Max(Mathf.Clamp01(1f - lx / 5f), Mathf.Clamp01(1f - ly / 5f)) * 0.25f;
                    float v = Mathf.Clamp01(line + glow) * fade;
                    byte b = (byte)(v * 255f);
                    pixels[y * width + x] = new Color32(b, b, b, 255);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(true);
            return texture;
        }

        /// <summary>A cut gem: eight-sided double pyramid with flat faces, about one unit tall.</summary>
        public static Mesh Gem => _gem != null ? _gem : _gem = MakeGem();
        /// <summary>A flat ring in the XY plane, radius 1.</summary>
        public static Mesh Ring => _ring != null ? _ring : _ring = MakeRing(0.86f, 64);
        public static Mesh ThinRing => _thinRing != null ? _thinRing : _thinRing = MakeRing(0.95f, 96);
        /// <summary>A ball with cones, for things that must not be touched.</summary>
        public static Mesh Spike => _spike != null ? _spike : _spike = MakeSpike();

        static Mesh MakeGem()
        {
            const int sides = 8;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            Vector3 top = new Vector3(0f, 0.55f, 0f), bottom = new Vector3(0f, -0.5f, 0f);
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * 0.42f, 0.12f, Mathf.Sin(a0) * 0.42f);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * 0.42f, 0.12f, Mathf.Sin(a1) * 0.42f);
                Face(vertices, triangles, top, p1, p0);
                Face(vertices, triangles, bottom, p0, p1);
            }
            var mesh = new Mesh { name = "Gem" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static void Face(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c)
        {
            int start = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
        }

        static Mesh MakeRing(float inner, int segments)
        {
            var vertices = new Vector3[segments * 2];
            var uv = new Vector2[segments * 2];
            var triangles = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                vertices[i * 2] = dir * inner;
                vertices[i * 2 + 1] = dir;
                uv[i * 2] = new Vector2(i / (float)segments, 0f);
                uv[i * 2 + 1] = new Vector2(i / (float)segments, 1f);
                int n = (i + 1) % segments, t = i * 6;
                triangles[t] = i * 2;
                triangles[t + 1] = n * 2;
                triangles[t + 2] = i * 2 + 1;
                triangles[t + 3] = n * 2;
                triangles[t + 4] = n * 2 + 1;
                triangles[t + 5] = i * 2 + 1;
            }
            var mesh = new Mesh { name = "Ring", vertices = vertices, uv = uv, triangles = triangles };
            // Both sides are visible: the back faces are a copy turned around.
            var both = new int[triangles.Length * 2];
            triangles.CopyTo(both, 0);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                both[triangles.Length + i] = triangles[i];
                both[triangles.Length + i + 1] = triangles[i + 2];
                both[triangles.Length + i + 2] = triangles[i + 1];
            }
            mesh.triangles = both;
            // Both sides share the vertices, so worked-out normals would cancel to nothing and lit materials
            // would light it with NaN (a white blob under bloom). All normals face the player instead.
            var normals = new Vector3[vertices.Length];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.back;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh MakeSpike()
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            // An icosahedron-like ball from a low sphere, with a cone on each of 12 directions.
            var directions = new List<Vector3>();
            float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
            foreach (var v in new[]
            {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
                new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
                new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
            }) directions.Add(v.normalized);
            int[] faces =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            for (int i = 0; i < faces.Length; i += 3)
                Face(vertices, triangles, directions[faces[i]] * 0.38f, directions[faces[i + 2]] * 0.38f, directions[faces[i + 1]] * 0.38f);
            foreach (var d in directions)
            {
                Vector3 side = Vector3.Cross(d, Mathf.Abs(d.y) < 0.9f ? Vector3.up : Vector3.right).normalized * 0.09f;
                Vector3 other = Vector3.Cross(d, side).normalized * 0.09f;
                Vector3 tip = d * 0.62f, baseCentre = d * 0.3f;
                for (int k = 0; k < 4; k++)
                {
                    float a0 = k * Mathf.PI * 0.5f, a1 = (k + 1) * Mathf.PI * 0.5f;
                    Vector3 b0 = baseCentre + side * Mathf.Cos(a0) + other * Mathf.Sin(a0);
                    Vector3 b1 = baseCentre + side * Mathf.Cos(a1) + other * Mathf.Sin(a1);
                    Face(vertices, triangles, tip, b0, b1);
                }
            }
            var mesh = new Mesh { name = "Spike Ball" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>An object with a mesh and a material and nothing else.</summary>
        public static GameObject Shape(string name, Mesh mesh, Material material, Transform parent = null)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            if (parent != null) go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }

        static Mesh _cube, _sphere, _cylinder, _quad;

        public static Mesh Cube => _cube != null ? _cube : _cube = Builtin(PrimitiveType.Cube);
        public static Mesh Sphere => _sphere != null ? _sphere : _sphere = Builtin(PrimitiveType.Sphere);
        public static Mesh Cylinder => _cylinder != null ? _cylinder : _cylinder = Builtin(PrimitiveType.Cylinder);
        public static Mesh Quad => _quad != null ? _quad : _quad = Builtin(PrimitiveType.Quad);
        static Mesh _capsule;
        public static Mesh Capsule => _capsule != null ? _capsule : _capsule = Builtin(PrimitiveType.Capsule);

        static Mesh Builtin(PrimitiveType type)
        {
            var go = GameObject.CreatePrimitive(type);
            var mesh = go.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(go);
            return mesh;
        }
    }
}
