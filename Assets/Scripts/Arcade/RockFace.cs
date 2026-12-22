using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// A natural rock face for climbing, made in code: one bumpy mesh with ledges, cracks and bulges, a sandstone
    /// texture with layers, cracks and moss in the hollows, and a normal map from the same heights. The face lies
    /// in the x-y plane looking towards -z; <see cref="Depth"/> says where its surface is, so holds sit on it.
    /// </summary>
    public sealed class RockFace
    {
        readonly float _left, _bottom, _width, _height, _front;
        readonly int _seed;
        /// <summary>How much of the relief to keep at an x (0..1): calmer where people climb, so holds stay in reach.</summary>
        public System.Func<float, float> Calm;

        public RockFace(float left, float bottom, float width, float height, float front, int seed = 7)
        {
            _left = left;
            _bottom = bottom;
            _width = width;
            _height = height;
            _front = front;
            _seed = seed;
        }

        /// <summary>How far back the rock is at a point (0 = the front line, more = further back), in metres.</summary>
        public float Back(float x, float y)
        {
            float s = _seed * 13.1f;
            // Big bulges, then ledges (stronger in y, so they run sideways), then small knobs.
            float big = Mathf.PerlinNoise(x * 0.18f + s, y * 0.14f + s) * 0.3f;
            float ledges = Mathf.Pow(Mathf.PerlinNoise(x * 0.25f + s * 2f, y * 0.75f), 2f) * 0.22f;
            float knobs = Mathf.PerlinNoise(x * 1.9f + s, y * 1.7f + s) * 0.06f;
            // The face leans back a little near the top, as real cliffs do.
            float lean = Mathf.Clamp01((y - _bottom) / _height) * 0.1f;
            float keep = Calm != null ? Calm(x) : 1f;
            return (big + ledges) * keep + knobs + lean;
        }

        /// <summary>The z of the rock's surface at a point.</summary>
        public float Depth(float x, float y) => _front + Back(x, y);

        public GameObject Build(Transform parent)
        {
            int nx = Mathf.Clamp(Mathf.RoundToInt(_width * 4f), 8, 120), ny = Mathf.Clamp(Mathf.RoundToInt(_height * 4f), 8, 120);
            var vertices = new Vector3[(nx + 1) * (ny + 1)];
            var uv = new Vector2[vertices.Length];
            for (int j = 0; j <= ny; j++)
                for (int i = 0; i <= nx; i++)
                {
                    float x = _left + _width * i / nx, y = _bottom + _height * j / ny;
                    vertices[j * (nx + 1) + i] = new Vector3(x, y, Depth(x, y));
                    uv[j * (nx + 1) + i] = new Vector2(x / 4.5f, y / 4.5f);
                }
            var triangles = new int[nx * ny * 6];
            for (int j = 0, k = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    int a = j * (nx + 1) + i, b = a + 1, c = a + nx + 1, d = c + 1;
                    triangles[k++] = a; triangles[k++] = c; triangles[k++] = b;
                    triangles[k++] = b; triangles[k++] = c; triangles[k++] = d;
                }
            var mesh = new Mesh { name = "Rock Face", indexFormat = vertices.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            var go = Neon.Shape("Rock Face", mesh, Material(), parent);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one;
            return go;
        }

        static Material _material;

        /// <summary>Warm sandstone with darker layers, cracks, lichen and moss in the hollows; with its normal map.</summary>
        public static Material Material()
        {
            if (_material != null) return _material;
            const int size = 256;
            var height = new float[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size;
                    height[y * size + x] = Height(u, v);
                }
            float H(int x, int y) => height[((y + size) % size) * size + (x + size) % size];

            var albedo = new Color32[size * size];
            var normal = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size, h = H(x, y);
                    // Hollows: lower than around them.
                    float around = (H(x - 3, y) + H(x + 3, y) + H(x, y - 3) + H(x, y + 3)) * 0.25f;
                    float hollow = Mathf.Clamp01((around - h) * 9f);
                    float layer = Tile(u, v, 1, 7, 2, 1f) * 0.5f + 0.5f;
                    float grain = Tile(u, v, 24, 24, 2, 2f);
                    // Limestone: grey and warm beige in layers, with darker water streaks running down.
                    var stone = Color.Lerp(new Color(0.6f, 0.56f, 0.5f), new Color(0.8f, 0.74f, 0.64f), layer);
                    stone = Color.Lerp(stone, new Color(0.66f, 0.66f, 0.64f), Mathf.Clamp01(Tile(u, v, 3, 3, 2, 3f) * 1.6f + 0.2f) * 0.7f);
                    float streak = Mathf.Clamp01(Tile(u, v, 16, 1, 2, 9f) * 2f - 0.4f);
                    stone *= 1f - streak * 0.18f;
                    stone *= 0.9f + grain * 0.18f + h * 0.12f;
                    // Cracks are dark lines where the height drops sharply.
                    // Hollows lie in shade (a painted ambient occlusion), knobs catch the light.
                    stone *= Mathf.Lerp(1.08f, 0.62f, hollow);
                    // Moss grows in the hollows and on ledges in patches; lichen as pale spots.
                    float patch = Mathf.Clamp01(Tile(u, v, 4, 4, 3, 4f) * 2.2f - 0.55f);
                    float moss = Mathf.Clamp01(patch * (0.35f + hollow * 1.4f)) * (0.85f + grain * 0.3f);
                    stone = Color.Lerp(stone, Color.Lerp(new Color(0.24f, 0.42f, 0.12f), new Color(0.42f, 0.58f, 0.2f), grain * 0.5f + 0.5f), moss);
                    float lichen = Mathf.Clamp01(Tile(u, v, 14, 14, 1, 5f) * 4f - 2.4f);
                    stone = Color.Lerp(stone, new Color(0.84f, 0.84f, 0.7f), lichen * 0.5f);
                    albedo[y * size + x] = stone;

                    // The normal from the slope of the height; moss is softer, so flatter.
                    float strength = 4f * (1f - moss * 0.6f);
                    float dx = (H(x + 1, y) - H(x - 1, y)) * strength * size / 64f, dy = (H(x, y + 1) - H(x, y - 1)) * strength * size / 64f;
                    var n = new Vector3(-dx, -dy, 1f).normalized;
                    normal[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            var baseMap = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Rock Albedo", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            baseMap.SetPixels32(albedo);
            baseMap.Apply(true, true);
            var bump = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "Rock Normal", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            bump.SetPixels32(normal);
            bump.Apply(true, true);

            _material = Outdoor.Painted(baseMap, Color.white, 0.12f);
            _material.SetTexture("_BumpMap", bump);
            _material.SetFloat("_BumpScale", 1f);
            _material.EnableKeyword("_NORMALMAP");
            return _material;
        }

        static float Height(float u, float v)
        {
            float h = Tile(u, v, 2, 2, 4, 6f) * 0.6f + Tile(u, v, 8, 5, 3, 7f) * 0.3f;
            // Sharp cracks: valleys of a ridged noise.
            // Blocks broken along a few soft joints.
            float ridge = 1f - Mathf.Abs(Tile(u, v, 2, 3, 2, 8f));
            h -= Mathf.SmoothStep(0.86f, 1f, ridge) * 0.25f;
            // Horizontal bedding planes, as in layered limestone.
            h += Mathf.Sin(v * Mathf.PI * 2f * 6f + Tile(u, v, 2, 1, 2, 10f) * 2f) * 0.06f;
            return h;
        }

        /// <summary>
        /// Seamless noise on the unit square, in about -1..1: <paramref name="fx"/> and <paramref name="fy"/> are whole
        /// numbers of bumps across it, and each point mixes four copies of Perlin noise shifted by one period, weighted
        /// by where it is on the square, so the left edge meets the right and the top the bottom.
        /// </summary>
        static float Tile(float u, float v, int fx, int fy, int octaves, float seed)
        {
            float sum = 0f, amplitude = 1f, total = 0f;
            for (int o = 0; o < octaves; o++)
            {
                float px = fx << o, py = fy << o, x = u * px + seed * 17.3f, y = v * py + seed * 5.7f;
                float a = Mathf.PerlinNoise(x, y), b = Mathf.PerlinNoise(x - px, y);
                float c = Mathf.PerlinNoise(x, y - py), d = Mathf.PerlinNoise(x - px, y - py);
                float n = Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
                // Mixing flattens the middle; stretch it back.
                sum += (n * 2f - 1f) * 1.6f * amplitude;
                total += amplitude;
                amplitude *= 0.5f;
            }
            return sum / total;
        }
    }
}
