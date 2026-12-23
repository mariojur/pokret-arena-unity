using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Seated spectators made in code. Everyone differs in height, build, lean, arms, hair and clothes, yet all of
    /// them share one material: every colour is a cell of one small palette picture. Add people, then Make one mesh.
    /// </summary>
    public sealed class Crowd
    {
        static readonly Color[] Palette =
        {
            // Skin (0-3), hair (4-7), then clothes (8-15): bright and festive, as at a family sports day.
            new Color(0.78f, 0.58f, 0.46f), new Color(0.68f, 0.48f, 0.36f), new Color(0.48f, 0.32f, 0.23f), new Color(0.29f, 0.19f, 0.14f),
            new Color(0.05f, 0.04f, 0.035f), new Color(0.17f, 0.1f, 0.06f), new Color(0.42f, 0.3f, 0.17f), new Color(0.45f, 0.44f, 0.42f),
            new Color(0.16f, 0.2f, 0.32f), new Color(0.92f, 0.92f, 0.9f), new Color(0.25f, 0.27f, 0.3f), new Color(0.95f, 0.75f, 0.12f),
            new Color(0.9f, 0.22f, 0.2f), new Color(0.12f, 0.5f, 0.9f), new Color(0.1f, 0.68f, 0.58f), new Color(0.98f, 0.48f, 0.2f),
            // Everyday clothes (16-23), so a full stand reads as real people and not as a box of crayons.
            new Color(0.36f, 0.38f, 0.26f), new Color(0.45f, 0.14f, 0.17f), new Color(0.6f, 0.6f, 0.6f), new Color(0.3f, 0.4f, 0.55f),
            new Color(0.76f, 0.68f, 0.55f), new Color(0.16f, 0.3f, 0.22f), new Color(0.62f, 0.75f, 0.86f), new Color(0.1f, 0.1f, 0.11f),
        };
        static Material _material;
        static Material Shared
        {
            get
            {
                if (_material != null) return _material;
                var texture = Scenery.Texture("Crowd", Palette.Length * 4, 4, (u, v) => Palette[Mathf.Min((int)(u * Palette.Length), Palette.Length - 1)]);
                texture.filterMode = FilterMode.Point;
                return _material = Outdoor.Painted(texture, Color.white, 0.12f);
            }
        }

        /// <summary>The people are shared out over a few meshes, so groups of them can bounce on their own beat.</summary>
        sealed class Part
        {
            public readonly List<Vector3> vertices = new List<Vector3>(), normals = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> triangles = new List<int>();
        }

        readonly Part[] _parts;
        Part _part;
        List<Vector3> _vertices => _part.vertices;
        List<Vector3> _normals => _part.normals;
        List<Vector2> _uv => _part.uv;
        List<int> _triangles => _part.triangles;
        readonly System.Random _random;
        public int Count { get; private set; }

        /// <param name="groups">How many groups bounce apart (1: one still mesh, moved by its owner).</param>
        public Crowd(int seed, int groups = 4)
        {
            _random = new System.Random(seed);
            _parts = new Part[Mathf.Max(1, groups)];
            for (int i = 0; i < _parts.Length; i++) _parts[i] = new Part();
            _part = _parts[0];
        }

        float R(float a, float b) => a + (float)_random.NextDouble() * (b - a);

        /// <summary>Someone sitting at a place (the top of the seat); <paramref name="simple"/> leaves out arms and legs, for far away.</summary>
        public void Add(Vector3 seat, Quaternion facing, bool simple)
        {
            _part = _parts[_random.Next(_parts.Length)];
            Count++;
            int skin = _random.Next(4), hair = 4 + _random.Next(4), shirt = _random.NextDouble() < 0.55 ? 16 + _random.Next(8) : 8 + _random.Next(8), trousers = _random.NextDouble() < 0.5 ? 8 + _random.Next(3) : new[] { 16, 18, 19, 20, 23 }[_random.Next(5)];
            float size = R(0.88f, 1.08f), wide = R(0.88f, 1.2f);
            var turn = facing * Quaternion.Euler(R(-4f, 14f), R(-22f, 22f), R(-4f, 4f));
            Vector3 At(float x, float y, float z) => seat + turn * (new Vector3(x * wide, y, z) * size);
            // The body: hips, chest, shoulders and neck as one tapered tube.
            Tube(shirt, turn, simple ? 6 : 8, (At(0f, 0f, 0f), 0.17f, 0.12f), (At(0f, 0.3f, 0.01f), 0.17f, 0.115f), (At(0f, 0.46f, 0f), 0.2f, 0.1f), (At(0f, 0.54f, 0f), 0.07f, 0.06f));
            var look = turn * Quaternion.Euler(R(-8f, 8f), R(-25f, 25f), 0f);
            Vector3 head = At(0f, 0.69f, 0.03f);
            Ball(skin, head, look, new Vector3(0.078f, 0.115f, 0.095f) * size, simple ? 6 : 8, simple ? 4 : 6);
            if (_random.NextDouble() < 0.92) Ball(hair, head + look * new Vector3(0f, 0.028f, -0.018f) * size, look, new Vector3(0.088f, 0.105f, 0.1f) * size, simple ? 6 : 8, simple ? 4 : 6);
            if (simple) return;
            // Knees forward, hands in the lap, clapping, or an arm in the air.
            bool up = _random.NextDouble() < 0.1, clap = _random.NextDouble() < 0.35;
            foreach (float s in new[] { -1f, 1f })
            {
                Limb(trousers, At(s * 0.09f, 0.06f, 0.02f), At(s * 0.12f, 0.07f, 0.42f), 0.075f, 0.055f);
                Limb(trousers, At(s * 0.12f, 0.07f, 0.42f), At(s * 0.12f, -0.36f, 0.45f), 0.055f, 0.04f);
                Vector3 shoulder = At(s * 0.2f, 0.45f, 0f);
                Vector3 elbow = up && s > 0f ? At(0.3f, 0.66f, 0.06f) : At(s * 0.27f, 0.2f, clap ? 0.14f : 0.06f);
                Vector3 hand = up && s > 0f ? At(0.24f, 0.95f, 0.08f) : clap ? At(s * 0.04f, 0.34f, 0.32f) : At(s * 0.08f, 0.13f, 0.27f);
                Limb(shirt, shoulder, elbow, 0.05f, 0.04f);
                Limb(skin, elbow, hand, 0.036f, 0.03f);
            }
        }

        /// <summary>One object with everyone added so far.</summary>
        public Transform Make(Transform parent)
        {
            if (_parts.Length == 1) return Piece(_parts[0], parent);
            var root = new GameObject("Crowd").transform;
            root.SetParent(parent, false);
            foreach (var part in _parts) if (part.vertices.Count > 0) Piece(part, root);
            root.gameObject.AddComponent<CrowdMotion>();
            return root;
        }

        static Transform Piece(Part part, Transform parent)
        {
            var mesh = new Mesh { name = "Crowd", indexFormat = part.vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(part.vertices);
            mesh.SetNormals(part.normals);
            mesh.SetUVs(0, part.uv);
            mesh.SetTriangles(part.triangles, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return Outdoor.Solid("Crowd", mesh, Shared, parent, Vector3.zero, Vector3.one, null, false).transform;
        }

        void Vertex(int colour, Vector3 at, Vector3 normal)
        {
            _vertices.Add(at);
            _normals.Add(normal);
            _uv.Add(new Vector2((colour + 0.5f) / Palette.Length, 0.5f));
        }

        void Grid(int start, int rows, int columns)
        {
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < columns; i++)
                {
                    int a = start + j * (columns + 1) + i, b = a + columns + 1;
                    _triangles.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
        }

        void Tube(int colour, Quaternion turn, int around, params (Vector3 at, float x, float z)[] rings)
        {
            int start = _vertices.Count;
            foreach (var ring in rings)
                for (int i = 0; i <= around; i++)
                {
                    float a = i * Mathf.PI * 2f / around;
                    Vector3 n = turn * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vertex(colour, ring.at + turn * new Vector3(Mathf.Cos(a) * ring.x, 0f, Mathf.Sin(a) * ring.z), n);
                }
            Grid(start, rings.Length - 1, around);
        }

        void Limb(int colour, Vector3 from, Vector3 to, float thick, float thin)
        {
            Tube(colour, Quaternion.FromToRotation(Vector3.up, to - from), 5, (from, thick, thick), (to, thin, thin));
        }

        void Ball(int colour, Vector3 at, Quaternion turn, Vector3 size, int around, int up)
        {
            int start = _vertices.Count;
            for (int j = 0; j <= up; j++)
            {
                float v = Mathf.PI * (1f - j / (float)up);
                for (int i = 0; i <= around; i++)
                {
                    float u = Mathf.PI * 2f * i / around;
                    var n = new Vector3(Mathf.Sin(v) * Mathf.Cos(u), Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(u));
                    Vertex(colour, at + turn * Vector3.Scale(n, size), turn * n);
                }
            }
            Grid(start, up, around);
        }
    }
}

namespace PokretArena.Arcade
{
    /// <summary>Makes the groups of a crowd bounce, each on its own beat; they jump up and cheer on a big moment.</summary>
    public sealed class CrowdMotion : MonoBehaviour
    {
        static float _excitement;
        Transform[] _groups;
        float[] _phase, _speed;

        /// <summary>
        /// Static batching for a built place, leaving out the crowds that move (a batched mesh no longer follows its
        /// object). Use this instead of StaticBatchingUtility.Combine for anything that may hold a crowd.
        /// </summary>
        public static void Batch(GameObject root)
        {
            var parts = new System.Collections.Generic.List<GameObject>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                if (r.GetComponentInParent<CrowdMotion>(true) == null && r.GetComponentInParent<Surf>(true) == null) parts.Add(r.gameObject);
            StaticBatchingUtility.Combine(parts.ToArray(), root);
        }

        /// <summary>Every crowd gets excited (0 to 1); it calms down by itself.</summary>
        public static void Excite(float amount) => _excitement = Mathf.Clamp01(Mathf.Max(_excitement, amount));

        void Start()
        {
            _groups = new Transform[transform.childCount];
            _phase = new float[_groups.Length];
            _speed = new float[_groups.Length];
            for (int i = 0; i < _groups.Length; i++)
            {
                _groups[i] = transform.GetChild(i);
                _phase[i] = i * 1.7f + Random.value;
                _speed[i] = Random.Range(2.6f, 3.6f);
            }
        }

        void Update()
        {
            if (_groups == null) return;
            // One crowd lowers the shared excitement; with several it only goes a little faster.
            _excitement = Mathf.MoveTowards(_excitement, 0f, Time.deltaTime * 0.12f);
            for (int i = 0; i < _groups.Length; i++)
            {
                float beat = Time.time * (_speed[i] + _excitement * 4f) + _phase[i];
                float bounce = Mathf.Abs(Mathf.Sin(beat)) * (0.012f + _excitement * 0.14f);
                float sway = Mathf.Sin(beat * 0.5f) * (0.006f + _excitement * 0.02f);
                _groups[i].localPosition = new Vector3(sway, bounce, 0f);
            }
        }
    }
}
