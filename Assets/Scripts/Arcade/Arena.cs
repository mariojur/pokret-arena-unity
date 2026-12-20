using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PokretArena.Arcade
{
    /// <summary>
    /// An indoor boxing arena built in code: a dark hall with tiered seats full of people on three sides, a lighting
    /// truss over the ring with spotlights, and hanging banners with our own name. No daylight; the ring is lit
    /// brightly and the hall is dim but not black, so it still reads well on a phone mirrored to a TV.
    /// The crowd is a few combined meshes (one per colour), so it costs little; it bounces when the crowd cheers.
    /// </summary>
    public sealed class Arena : MonoBehaviour
    {
        static Arena _current;
        readonly List<Transform> _groups = new List<Transform>();
        readonly List<float> _phase = new List<float>();
        float _excitement;

        /// <summary>The crowd gets excited (0 to 1); it calms down by itself.</summary>
        public static void Excite(float amount)
        {
            if (_current != null) _current._excitement = Mathf.Clamp01(Mathf.Max(_current._excitement, amount));
        }

        public static void Build(Transform root, Camera view)
        {
            var arena = new GameObject("Arena").AddComponent<Arena>();
            arena.transform.SetParent(root, false);
            _current = arena;
            arena.Lights(view);
            arena.Hall();
            arena.Stands();
            arena.Truss();
            arena.Banners();
        }

        void OnDestroy()
        {
            if (_current == this) _current = null;
        }

        void Update()
        {
            _excitement = Mathf.MoveTowards(_excitement, 0f, Time.deltaTime * 0.35f);
            // Each group of people bounces on its own beat; more when the crowd is excited.
            for (int i = 0; i < _groups.Count; i++)
            {
                float bounce = Mathf.Abs(Mathf.Sin(Time.time * (3f + _excitement * 4f) + _phase[i])) * (0.015f + _excitement * 0.12f);
                var p = _groups[i].localPosition;
                _groups[i].localPosition = new Vector3(p.x, bounce, p.z);
            }
        }

        void Lights(Camera view)
        {
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(0.05f, 0.055f, 0.08f);
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.44f, 0.52f);
            RenderSettings.ambientEquatorColor = new Color(0.34f, 0.33f, 0.36f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.19f, 0.2f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.06f, 0.065f, 0.09f);
            RenderSettings.fogStartDistance = 14f;
            RenderSettings.fogEndDistance = 40f;

            // The ring lights: a strong warm key from above (with shadows) and a cool fill from the side.
            var key = new GameObject("Ring Light").AddComponent<Light>();
            key.transform.SetParent(transform, false);
            key.type = LightType.Directional;
            key.color = new Color(1f, 0.96f, 0.88f);
            key.intensity = 1.6f;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.7f;
            key.transform.rotation = Quaternion.Euler(72f, -20f, 0f);
            RenderSettings.sun = key;
            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.transform.SetParent(transform, false);
            fill.type = LightType.Directional;
            fill.color = new Color(0.7f, 0.8f, 1f);
            fill.intensity = 0.45f;
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(25f, 150f, 0f);
            // Two spotlights on the ring canvas, for the bright pool of light under the truss.
            foreach (float x in new[] { -2.5f, 2.5f })
            {
                var spot = new GameObject("Spot").AddComponent<Light>();
                spot.transform.SetParent(transform, false);
                spot.type = LightType.Spot;
                spot.color = new Color(1f, 0.93f, 0.82f);
                spot.intensity = 9f;
                spot.range = 14f;
                spot.spotAngle = 60f;
                spot.shadows = LightShadows.None;
                spot.transform.position = new Vector3(x, 7f, 2.2f);
                spot.transform.rotation = Quaternion.LookRotation(new Vector3(-x * 0.3f, -7f, 0f));
            }
        }

        void Hall()
        {
            var floor = Outdoor.Paint(new Color(0.13f, 0.13f, 0.16f), 0.45f);
            Outdoor.Solid("Floor", Neon.Quad, floor, transform, new Vector3(0f, -0.01f, 4f), new Vector3(60f, 60f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            // A dark skirt round the ring platform, with a red line at the top.
            var skirt = Outdoor.Paint(new Color(0.08f, 0.12f, 0.25f), 0.3f);
            Outdoor.Solid("Skirt", Neon.Cube, skirt, transform, new Vector3(0f, -0.25f, 2.2f), new Vector3(7.9f, 0.5f, 7.9f), null, false);
            var wall = Outdoor.Paint(new Color(0.1f, 0.1f, 0.13f), 0.2f);
            Outdoor.Solid("Back Wall", Neon.Cube, wall, transform, new Vector3(0f, 7f, 22f), new Vector3(60f, 14f, 0.5f), null, false);
            foreach (float side in new[] { -1f, 1f })
                Outdoor.Solid("Side Wall", Neon.Cube, wall, transform, new Vector3(side * 22f, 7f, 4f), new Vector3(0.5f, 14f, 50f), null, false);
            Outdoor.Solid("Ceiling", Neon.Cube, Outdoor.Paint(new Color(0.06f, 0.06f, 0.08f)), transform, new Vector3(0f, 13f, 4f), new Vector3(60f, 0.4f, 50f), null, false);
        }

        // ---------- The crowd ----------

        static readonly Color[] Shirts =
        {
            new Color(0.85f, 0.2f, 0.2f), new Color(0.2f, 0.45f, 0.9f), new Color(0.95f, 0.95f, 0.95f),
            new Color(0.15f, 0.15f, 0.18f), new Color(0.95f, 0.7f, 0.15f), new Color(0.2f, 0.65f, 0.45f),
        };
        static readonly Color[] Skins = { new Color(0.93f, 0.76f, 0.62f), new Color(0.72f, 0.52f, 0.38f), new Color(0.45f, 0.3f, 0.22f) };

        void Stands()
        {
            var random = new System.Random(11);
            var concrete = Outdoor.Paint(new Color(0.16f, 0.16f, 0.19f), 0.2f);
            var seat = Outdoor.Paint(new Color(0.2f, 0.08f, 0.1f), 0.35f);
            // Per colour: the bodies and the heads of everyone in it, as one mesh each.
            var bodies = new List<CombineInstance>[Shirts.Length];
            var heads = new List<CombineInstance>[Skins.Length];
            for (int i = 0; i < bodies.Length; i++) bodies[i] = new List<CombineInstance>();
            for (int i = 0; i < heads.Length; i++) heads[i] = new List<CombineInstance>();
            var seats = new List<CombineInstance>();

            // Three blocks of seats: left, right and behind the ring (none behind the camera).
            void Block(Vector3 start, Vector3 along, Vector3 back, int seatsPerRow, int rows)
            {
                Vector3 facing = -back.normalized;
                var turn = Quaternion.LookRotation(facing);
                for (int row = 0; row < rows; row++)
                {
                    Vector3 rowStart = start + back * row + Vector3.up * (row * 0.45f);
                    // The step under the row.
                    Vector3 middle = rowStart + along * (seatsPerRow * 0.5f * 0.6f);
                    float length = seatsPerRow * 0.6f, depth = back.magnitude;
                    Vector3 size = Mathf.Abs(along.x) > 0.5f ? new Vector3(length, 0.5f, depth) : new Vector3(depth, 0.5f, length);
                    Outdoor.Solid("Step", Neon.Cube, concrete, transform, middle + Vector3.down * 0.25f + back * 0.4f, size, null, false);
                    for (int k = 0; k < seatsPerRow; k++)
                    {
                        Vector3 at = rowStart + along * (k * 0.6f + 0.3f);
                        seats.Add(new CombineInstance { mesh = Neon.Cube, transform = Matrix4x4.TRS(at + Vector3.up * 0.22f, turn, new Vector3(0.48f, 0.08f, 0.45f)) });
                        seats.Add(new CombineInstance { mesh = Neon.Cube, transform = Matrix4x4.TRS(at + Vector3.up * 0.45f - facing * 0.22f, turn, new Vector3(0.48f, 0.45f, 0.06f)) });
                        // Most seats are taken.
                        if (random.NextDouble() < 0.18) continue;
                        float height = 0.95f + (float)random.NextDouble() * 0.2f;
                        Vector3 sit = at + Vector3.up * 0.25f + facing * 0.05f;
                        int shirt = random.Next(Shirts.Length), skin = random.Next(Skins.Length);
                        // A slim body with round shoulders, a neck and a head: a person, not a bottle.
                        float body = height * 0.5f;
                        bodies[shirt].Add(new CombineInstance { mesh = Neon.Cylinder, transform = Matrix4x4.TRS(sit + Vector3.up * body * 0.5f, turn, new Vector3(0.3f, body * 0.5f, 0.2f)) });
                        bodies[shirt].Add(new CombineInstance { mesh = LowSphere, transform = Matrix4x4.TRS(sit + Vector3.up * body, turn, new Vector3(0.42f, 0.16f, 0.22f)) });
                        heads[skin].Add(new CombineInstance { mesh = Neon.Cylinder, transform = Matrix4x4.TRS(sit + Vector3.up * (body + 0.08f), turn, new Vector3(0.08f, 0.05f, 0.08f)) });
                        heads[skin].Add(new CombineInstance { mesh = LowSphere, transform = Matrix4x4.TRS(sit + Vector3.up * (body + 0.2f), turn, new Vector3(0.18f, 0.22f, 0.2f)) });
                    }
                }
            }
            Block(new Vector3(-6.5f, 0.1f, -2f), Vector3.forward, Vector3.left * 1.05f, 18, 7);
            Block(new Vector3(6.5f, 0.1f, 8.8f), Vector3.back, Vector3.right * 1.05f, 18, 7);
            Block(new Vector3(6f, 0.1f, 8.5f), Vector3.left, Vector3.forward * 1.05f, 20, 7);

            Group("Seats", seats, seat, false);
            for (int i = 0; i < bodies.Length; i++) Group("Crowd", bodies[i], Outdoor.Paint(Shirts[i], 0.25f), true);
            for (int i = 0; i < heads.Length; i++) Group("Heads", heads[i], Outdoor.Paint(Skins[i], 0.3f), true, i);
        }

        void Group(string name, List<CombineInstance> parts, Material material, bool bounce, int headOf = -1)
        {
            if (parts.Count == 0) return;
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            var group = new GameObject(name).transform;
            group.SetParent(transform, false);
            var filter = group.gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = group.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            if (!bounce) return;
            _groups.Add(group);
            // Heads bounce with their bodies' groups only roughly; nobody looks close enough to tell.
            _phase.Add(headOf >= 0 ? headOf * 1.3f : _groups.Count * 0.9f);
        }

        static Mesh _lowSphere;

        /// <summary>A small round mesh (8 x 6), enough for a head in the crowd.</summary>
        static Mesh LowSphere => _lowSphere != null ? _lowSphere : _lowSphere = MakeLowSphere(8, 6);

        static Mesh MakeLowSphere(int around, int up)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            for (int j = 0; j <= up; j++)
            {
                float v = Mathf.PI * j / up;
                for (int i = 0; i <= around; i++)
                {
                    float u = Mathf.PI * 2f * i / around;
                    var n = new Vector3(Mathf.Sin(v) * Mathf.Cos(u), Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(u));
                    vertices.Add(n * 0.5f);
                    normals.Add(n);
                }
            }
            for (int j = 0; j < up; j++)
                for (int i = 0; i < around; i++)
                {
                    int a = j * (around + 1) + i, b = a + around + 1;
                    triangles.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
                }
            var mesh = new Mesh { name = "Low Sphere" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------- Lights over the ring and banners ----------

        void Truss()
        {
            var metal = Outdoor.Paint(new Color(0.22f, 0.22f, 0.25f), 0.6f);
            var lens = Outdoor.Paint(new Color(1f, 0.95f, 0.8f), 0.9f);
            lens.EnableKeyword("_EMISSION");
            lens.SetColor("_EmissionColor", new Color(1f, 0.9f, 0.7f) * 2.2f);
            const float y = 6.5f, half = 4.2f, z = 2.2f;
            // A square of beams over the ring, hanging from four cables.
            foreach (float s in new[] { -1f, 1f })
            {
                Outdoor.Solid("Truss", Neon.Cube, metal, transform, new Vector3(0f, y, z + s * half), new Vector3(half * 2f + 0.3f, 0.3f, 0.3f), null, false);
                Outdoor.Solid("Truss", Neon.Cube, metal, transform, new Vector3(s * half, y, z), new Vector3(0.3f, 0.3f, half * 2f), null, false);
            }
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    Outdoor.Solid("Cable", Neon.Cylinder, metal, transform, new Vector3(sx * half, (y + 13f) * 0.5f, z + sz * half), new Vector3(0.04f, (13f - y) * 0.5f, 0.04f), null, false);
            // Lamps along the beams, pointing down at the ring: a dark can with a glowing face.
            for (int i = 0; i < 4; i++)
                foreach (float s in new[] { -1f, 1f })
                {
                    float along = -half + 1.1f + i * (2f * half - 2.2f) / 3f;
                    foreach (var at in new[] { new Vector3(along, y - 0.35f, z + s * half), new Vector3(s * half, y - 0.35f, z + along) })
                    {
                        var can = Outdoor.Solid("Lamp", Neon.Cylinder, metal, transform, at, new Vector3(0.32f, 0.22f, 0.32f), null, false);
                        Outdoor.Solid("Lens", Neon.Cylinder, lens, can.transform, new Vector3(0f, -1.02f, 0f), new Vector3(0.85f, 0.05f, 0.85f), null, false);
                    }
                }
        }

        void Banners()
        {
            var cloth = Outdoor.Paint(new Color(0.75f, 0.12f, 0.15f), 0.2f, true);
            var cloth2 = Outdoor.Paint(new Color(0.1f, 0.2f, 0.5f), 0.2f, true);
            var font = UI.Look.Heavy;
            // Long banners hanging over the back seats, and a wide one along the back wall.
            float[] xs = { -7f, -2.4f, 2.4f, 7f };
            for (int i = 0; i < xs.Length; i++)
            {
                var banner = Outdoor.Solid("Banner", Neon.Quad, i % 2 == 0 ? cloth : cloth2, transform, new Vector3(xs[i], 9.6f, 15.5f), new Vector3(2f, 5f, 1f), null, false);
                Label(banner.transform, i % 2 == 0 ? "POKRET\nARENA" : "BOKS\nMEČ", font, 0.075f, Color.white);
            }
            var wide = Outdoor.Solid("Back Banner", Neon.Quad, cloth2, transform, new Vector3(0f, 5.6f, 21.6f), new Vector3(18f, 1.6f, 1f), null, false);
            Label(wide.transform, "POKRET ARENA  ·  VELIKI MEČ", font, 0.13f, new Color(1f, 0.85f, 0.35f));
        }

        /// <summary>Text on a banner (a quad facing -z, towards the camera).</summary>
        static void Label(Transform banner, string text, Font font, float size, Color color)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(banner, false);
            go.transform.localPosition = new Vector3(0f, 0f, -0.01f);
            // The quad's own scale stretches the text: undo it so the letters keep their shape.
            Vector3 s = banner.localScale;
            go.transform.localScale = new Vector3(size / s.x, size / s.y, 1f);
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = text;
            mesh.font = font;
            mesh.fontSize = 120;
            mesh.characterSize = 1f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = color;
            mesh.lineSpacing = 0.9f;
            go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        }
    }
}
