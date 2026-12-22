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
            RenderSettings.ambientSkyColor = new Color(0.27f, 0.29f, 0.35f);
            RenderSettings.ambientEquatorColor = new Color(0.27f, 0.27f, 0.3f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.24f, 0.28f);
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
            key.intensity = 1.1f;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.8f;
            key.transform.rotation = Quaternion.Euler(72f, -20f, 0f);
            RenderSettings.sun = key;
            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.transform.SetParent(transform, false);
            fill.type = LightType.Directional;
            fill.color = new Color(0.7f, 0.8f, 1f);
            fill.intensity = 0.55f;
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(25f, 150f, 0f);
            // Two spotlights on the ring canvas, for the bright pool of light under the truss.
            foreach (float x in new[] { -2.5f, 2.5f })
            {
                var spot = new GameObject("Spot").AddComponent<Light>();
                spot.transform.SetParent(transform, false);
                spot.type = LightType.Spot;
                spot.color = new Color(1f, 0.93f, 0.82f);
                spot.intensity = 60f;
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

        void Stands()
        {
            var random = new System.Random(11);
            var concrete = Outdoor.Paint(new Color(0.16f, 0.16f, 0.19f), 0.2f);
            var seat = Outdoor.Paint(new Color(0.2f, 0.08f, 0.1f), 0.35f);
            // Six groups, each one mesh that bounces on its own beat.
            var crowds = new Crowd[6];
            for (int i = 0; i < crowds.Length; i++) crowds[i] = new Crowd(20 + i, 1);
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
                        crowds[random.Next(crowds.Length)].Add(at + Vector3.up * 0.27f + facing * 0.03f, turn, row > 3 || GraphicsLevel.Level == 0);
                    }
                }
            }
            Block(new Vector3(-6.5f, 0.1f, -2f), Vector3.forward, Vector3.left * 1.05f, 18, 7);
            Block(new Vector3(6.5f, 0.1f, 8.8f), Vector3.back, Vector3.right * 1.05f, 18, 7);
            Block(new Vector3(6f, 0.1f, 8.5f), Vector3.left, Vector3.forward * 1.05f, 20, 7);

            Group("Seats", seats, seat);
            for (int i = 0; i < crowds.Length; i++)
            {
                _groups.Add(crowds[i].Make(transform));
                _phase.Add(i * 0.9f);
            }
        }

        void Group(string name, List<CombineInstance> parts, Material material)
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
        internal static void Label(Transform banner, string text, Font font, float size, Color color)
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
            go.GetComponent<MeshRenderer>().sharedMaterial = DepthTested(font);
        }

        static readonly Dictionary<Font, Material> _labelMaterials = new Dictionary<Font, Material>();

        // The built-in text shader draws over everything (it is made for screen text), so a
        // board behind a desk showed its letters through the desk: our own shader tests depth.
        static bool _watching;

        static Material DepthTested(Font font)
        {
            if (_labelMaterials.TryGetValue(font, out var m) && m != null) return m;
            var shader = Resources.Load<Shader>("Arcade/Text3D");
            if (shader == null) return font.material;
            m = new Material(shader) { name = font.name + " (3D)", mainTexture = font.material.mainTexture };
            _labelMaterials[font] = m;
            if (!_watching)
            {
                // A dynamic font makes a new texture when it needs more letters.
                _watching = true;
                Font.textureRebuilt += f =>
                {
                    if (_labelMaterials.TryGetValue(f, out var mm) && mm != null) mm.mainTexture = f.material.mainTexture;
                };
            }
            return m;
        }
    }
}
