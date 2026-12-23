using System.Collections.Generic;
using UnityEngine;
using PokretArena.UI;
using UnityEngine.Rendering;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Sunny outdoor places for the games, built in code from simple shapes: a beach with the sea and palms,
    /// a garden with a pergola, an athletics track with stands and mountains. The sky is a free photo (Poly Haven).
    /// The player stands at the origin and looks towards +z.
    /// </summary>
    public static class Outdoor
    {
        public enum Place { Beach, Garden, Track, Arena, Park, Court, Alley, Bay, Cliff, Pitch }

        static readonly Dictionary<(Color, float, bool), Material> Matte = new Dictionary<(Color, float, bool), Material>();
        static Material _lit;

        /// <summary>A lit, non-glowing material; shared by colour.</summary>
        public static Material Paint(Color color, float smoothness = 0.15f, bool twoSided = false)
        {
            var key = (color, smoothness, twoSided);
            if (Matte.TryGetValue(key, out var material) && material != null) return material;
            if (_lit == null) _lit = Resources.Load<Material>("Arcade/Lit");
            material = _lit != null ? new Material(_lit) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0f);
            material.SetColor("_EmissionColor", Color.black);
            material.DisableKeyword("_EMISSION");
            material.SetFloat("_EnvironmentReflections", 0f);
            material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (twoSided) material.SetFloat("_Cull", (float)CullMode.Off);
            Matte[key] = material;
            return material;
        }

        /// <summary>A lit see-through material, like coloured glass.</summary>
        public static Material Glass(Color color, float alpha, float smoothness = 0.8f)
        {
            var material = new Material(Paint(color, smoothness));
            color.a = alpha;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", new Color(color.r, color.g, color.b) * 0.1f);
            return material;
        }

        /// <summary>A textured lit material.</summary>
        public static Material Painted(Texture texture, Color tint, float smoothness = 0.1f, float tiles = 1f)
        {
            var material = new Material(Paint(tint, smoothness));
            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", new Vector2(tiles, tiles));
            return material;
        }

        public static GameObject Solid(string name, Mesh mesh, Material material, Transform parent, Vector3 position, Vector3 scale, Quaternion? rotation = null, bool shadow = true)
        {
            var go = Neon.Shape(name, mesh, material, parent);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.transform.localRotation = rotation ?? Quaternion.identity;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            return go;
        }

        /// <summary>Light, sky, fog and the place itself.</summary>
        public static void Build(Transform root, Place place, Camera view, bool lights = true)
        {
            // The boxing arena is indoors: its own hall, lights and crowd.
            if (place == Place.Arena) { Arcade.Arena.Build(root, view); return; }
            if (place == Place.Alley)
            {
                // An open bowling pavilion at a seaside resort: the beach light and sky, the sea behind.
                if (lights) Lights(root, view, Place.Beach);
                Resort(root, new System.Random(5));
                BowlingHall.Build(root, view);
                return;
            }
            if (lights) Lights(root, view, place);
            else if (RenderSettings.skybox != null) view.clearFlags = CameraClearFlags.Skybox;
            var random = new System.Random(7);
            switch (place)
            {
                case Place.Beach: Beach(root, random); break;
                case Place.Garden: Garden(root, random); break;
                case Place.Track: Track(root, random); break;
                // The same stadium with people only along a tennis court.
                case Place.Court: Track(root, random, 34f, 2); break;
                case Place.Park: Park(root, random); break;
                case Place.Pitch: Pitch(root, random); break;
                case Place.Bay:
                    Bay(root);
                    // The sky dome is the sky here: the sky picture would be drawn over it.
                    RenderSettings.skybox = null;
                    view.clearFlags = CameraClearFlags.SolidColor;
                    view.backgroundColor = new Color(0.72f, 0.85f, 0.97f);
                    break;
                // The park, with rocky mountains close behind the climbing walls.
                case Place.Cliff:
                    Park(root, random);
                    Scenery.Ridge(root, 90f, 420f, 60f, 6f, Forest, Rock, 0.55f);
                    break;
            }
            // Everything of the place stands still: drawn in a few big pieces (not the crowds or the surf).
            if (place != Place.Bay) CrowdMotion.Batch(root.gameObject);
        }

        static void Lights(Transform root, Camera view, Place place)
        {
            var sky = Resources.Load<Material>("Arcade/Sky");
            if (sky != null)
            {
                // The picture of the sky is dark at the horizon: lit up to match the sun.
                sky = new Material(sky);
                sky.SetFloat("_Exposure", 1.75f);
                sky.SetColor("_Tint", place == Place.Bay ? new Color(0.44f, 0.52f, 0.62f) : new Color(0.52f, 0.5f, 0.47f));
                RenderSettings.skybox = sky;
                view.clearFlags = CameraClearFlags.Skybox;
            }
            else
            {
                view.clearFlags = CameraClearFlags.SolidColor;
                view.backgroundColor = new Color(0.55f, 0.78f, 0.95f);
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.5f, 0.62f, 0.8f);
            RenderSettings.ambientEquatorColor = new Color(0.5f, 0.52f, 0.52f);
            RenderSettings.ambientGroundColor = place == Place.Beach ? new Color(0.46f, 0.4f, 0.3f) : place == Place.Track ? new Color(0.34f, 0.27f, 0.22f) : new Color(0.27f, 0.31f, 0.18f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.7f, 0.79f, 0.88f);
            RenderSettings.fogStartDistance = 60f;
            RenderSettings.fogEndDistance = 420f;
            if (place == Place.Bay)
            {
                // Out on the open water the horizon is far and the air clear and blue, not a white haze.
                RenderSettings.fogColor = new Color(0.6f, 0.78f, 0.94f);
                RenderSettings.fogStartDistance = 160f;
                RenderSettings.fogEndDistance = 900f;
            }

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(root, false);
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.93f, 0.8f);
            sun.intensity = 2.7f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.transform.rotation = Quaternion.Euler(42f, -38f, 0f);
            RenderSettings.sun = sun;
            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.transform.SetParent(root, false);
            fill.type = LightType.Directional;
            fill.color = new Color(0.8f, 0.9f, 1f);
            fill.intensity = 0.35f;
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(20f, 160f, 0f);
        }

        // ---------- Places ----------

        static void Beach(Transform root, System.Random random)
        {
            var sand = Props.Ground("coast_sand_01", new Vector2(90f, 60f), 3f, new Color(1.08f, 1.02f, 0.92f))
                ?? Painted(Noise(new Color(0.96f, 0.87f, 0.68f), new Color(0.9f, 0.78f, 0.58f), 0.5f), Color.white, 0.05f, 14f);
            Solid("Sand", Neon.Quad, sand, root, new Vector3(0f, 0f, 12f), new Vector3(90f, 60f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            // The sea starts behind the play area and reaches the horizon; it is smooth, so the sun shines in it.
            var sea = Scenery.Water(new Color(0.3f, 0.62f, 0.6f), new Color(0.02f, 0.2f, 0.3f), new Vector2(41f, 26f), new Vector2(0.04f, 0.22f), 1.6f);
            Solid("Sea", Neon.Quad, sea, root, new Vector3(0f, -0.03f, 340f), new Vector3(1400f, 600f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            // Wet sand, then foam that washes up and back.
            Solid("Wet Sand", Neon.Quad, Paint(new Color(0.42f, 0.35f, 0.25f), 0.75f), root, new Vector3(0f, 0.004f, 40.6f), new Vector3(140f, 1.8f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            root.gameObject.AddComponent<Surf>().Build(root, 41.4f);

            // Islands on the horizon.
            Scenery.Ridge(root, 330f, 190f, 26f, 3f, Forest, Rock, island: true).transform.localPosition = new Vector3(-120f, -9f, 330f);
            Scenery.Ridge(root, 390f, 260f, 34f, 8f, Forest, Rock, island: true).transform.localPosition = new Vector3(150f, -13f, 390f);
            Stones(root, random, 16, 7f, 17f, 3f, 39f);

            // Palms on both sides and behind, leaning out of the way of the play area.
            float[] xs = { -7.5f, -10f, -6f, 8f, 10.5f, 6.5f, -14f, 14f };
            float[] zs = { 4f, 12f, 22f, 5f, 14f, 24f, 30f, 32f };
            for (int i = 0; i < xs.Length; i++)
            {
                float lean = Mathf.Sign(xs[i]) * (8f + (float)random.NextDouble() * 10f);
                Palm(root, new Vector3(xs[i], 0f, zs[i]), 4.5f + (float)random.NextDouble() * 2.5f, lean, (float)random.NextDouble() * 360f);
            }
            Bushes(root, random, 10, 6f, 13f, 2f, 26f);
            Umbrella(root, new Vector3(-5.2f, 0f, 9f), new Color(1f, 0.45f, 0.3f));
            Umbrella(root, new Vector3(5.6f, 0f, 16f), new Color(1f, 0.8f, 0.25f));
            Bleachers(root, new Vector3(-9.5f, 0f, 17f), 5.4f, 142f, 61);
            Bleachers(root, new Vector3(9.5f, 0f, 17f), 5.4f, 218f, 62);
        }

        /// <summary>
        /// A small stand of four rows with people in bright clothes and a striped awning, as at a sports day:
        /// <paramref name="front"/> is the middle of its front row, <paramref name="yaw"/> the way the people look.
        /// </summary>
        static void Bleachers(Transform root, Vector3 front, float width, float yaw, int seed, int rows = 4, bool awning = true)
        {
            var stand = new GameObject("Bleachers").transform;
            stand.SetParent(root, false);
            stand.localPosition = front;
            stand.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var random = new System.Random(seed);
            var step = Paint(new Color(0.9f, 0.9f, 0.88f), 0.25f);
            var seat = Paint(seed % 2 == 0 ? new Color(0.1f, 0.55f, 0.75f) : new Color(0.96f, 0.5f, 0.2f), 0.45f);
            var crowd = new Crowd(seed);
            bool simple = GraphicsLevel.Level == 0;
            for (int r = 0; r < rows; r++)
            {
                // In the stand's own space the people look to +z, rows go back to -z and up.
                float z = -r * 0.85f, y = r * 0.42f;
                Solid("Step", Neon.Cube, step, stand, new Vector3(0f, y * 0.5f + 0.1f, z), new Vector3(width, y + 0.2f, 0.85f), null, false);
                Solid("Seat", Neon.Cube, seat, stand, new Vector3(0f, y + 0.32f, z - 0.1f), new Vector3(width - 0.1f, 0.08f, 0.42f), null, false);
                int places = Mathf.FloorToInt(width / 0.58f);
                for (int k = 0; k < places; k++)
                {
                    if (random.NextDouble() < 0.12) continue;
                    crowd.Add(new Vector3(-width * 0.5f + 0.3f + k * 0.58f, y + 0.37f, z - 0.05f), Quaternion.identity, simple || r > 1);
                }
            }
            // The people belong to their stand: a game that hides a stand hides them too.
            if (!awning) { crowd.Make(stand); return; }
            // A striped awning on two posts.
            var postPaint = Paint(new Color(0.95f, 0.95f, 0.95f), 0.4f);
            foreach (float x in new[] { -width * 0.5f, width * 0.5f })
                Solid("Post", Neon.Cylinder, postPaint, stand, new Vector3(x, 1.6f, -3.1f), new Vector3(0.1f, 1.6f, 0.1f), null, false);
            for (int s = 0; s < 6; s++)
                Solid("Awning", Neon.Cube, Paint(s % 2 == 0 ? Color.white : new Color(0.95f, 0.3f, 0.3f), 0.2f, true), stand,
                    new Vector3(-width * 0.5f + (s + 0.5f) * width / 6f, 3.25f, -1.4f), new Vector3(width / 6f, 0.04f, 3.6f), Quaternion.Euler(-12f, 0f, 0f), false);
            crowd.Make(stand);
        }

        /// <summary>Four tall floodlight masts behind the stands, each with a tilted bank of lamps facing the field.</summary>
        static void Floodlights(Transform root) => Floodlights(root, 20f, new[] { 8f, 70f });

        static void Floodlights(Transform root, float apart, float[] zs)
        {
            var steel = Paint(new Color(0.55f, 0.58f, 0.62f), 0.5f);
            var frame = Paint(new Color(0.2f, 0.22f, 0.26f), 0.4f);
            var lamp = Paint(new Color(1f, 0.98f, 0.92f), 0.9f);
            foreach (float side in new[] { -1f, 1f })
                foreach (float z in zs)
                {
                    Vector3 foot = new Vector3(side * apart, 0f, z);
                    Solid("Mast", Neon.Cylinder, steel, root, foot + Vector3.up * 12f, new Vector3(0.6f, 12f, 0.6f), null, false);
                    var bank = new GameObject("Lamp Bank").transform;
                    bank.SetParent(root, false);
                    bank.localPosition = foot + Vector3.up * 24.5f;
                    bank.localRotation = Quaternion.LookRotation(new Vector3(-side, -0.55f, z > zs[0] + 1f ? -0.5f : 0.5f));
                    Solid("Frame", Neon.Cube, frame, bank, Vector3.zero, new Vector3(5f, 3f, 0.3f), null, false).transform.localRotation = Quaternion.identity;
                    for (int r = 0; r < 4; r++)
                        for (int c = 0; c < 6; c++)
                            Solid("Lamp", Neon.Cylinder, lamp, bank, new Vector3(-2f + c * 0.8f, -1.1f + r * 0.73f, -0.18f), new Vector3(0.55f, 0.05f, 0.55f), Quaternion.Euler(90f, 0f, 0f), false);
                }
        }

        /// <summary>
        /// A small football stadium round the penalty area: steep stands full of people on all four sides,
        /// advertising boards round the grass and four floodlight masts in the corners.
        /// </summary>
        static void Pitch(Transform root, System.Random random)
        {
            var grass = Props.Ground("leafy_grass", new Vector2(160f, 160f), 2.5f, new Color(0.62f, 0.86f, 0.5f))
                ?? Painted(Noise(new Color(0.5f, 0.72f, 0.36f), new Color(0.42f, 0.64f, 0.31f), 0.9f), Color.white, 0.05f, 40f);
            Solid("Meadow", Neon.Quad, grass, root, new Vector3(0f, -0.02f, 5f), new Vector3(160f, 160f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            Hills(root, random, 60f);
            // The stands: the people look at the middle of the area (z 5).
            Bleachers(root, new Vector3(0f, 0f, 25f), 36f, 180f, 71, 9, false);
            Bleachers(root, new Vector3(0f, 0f, -15f), 36f, 0f, 72, 9, false);
            Bleachers(root, new Vector3(-17f, 0f, 5f), 34f, 90f, 73, 9, false);
            Bleachers(root, new Vector3(17f, 0f, 5f), 34f, -90f, 74, 9, false);
            // The roofs over the long stands, on thin columns.
            var roof = Paint(new Color(0.93f, 0.94f, 0.96f), 0.5f);
            var column = Paint(new Color(0.2f, 0.26f, 0.4f), 0.4f);
            foreach (float x in new[] { -1f, 1f })
            {
                Solid("Roof", Neon.Cube, roof, root, new Vector3(x * 21.5f, 7.6f, 5f), new Vector3(9f, 0.25f, 36f), Quaternion.Euler(0f, 0f, x * -8f), false);
                for (int c = 0; c < 4; c++)
                    Solid("Column", Neon.Cylinder, column, root, new Vector3(x * 25f, 3.8f, -8f + c * 8.6f), new Vector3(0.3f, 3.8f, 0.3f), null, false);
            }
            // Advertising boards in our own made-up names round the grass.
            string[] names = { "POKRET ARENA", "SUNČANI OTOK", "KOKOS · SOK", "MORSKI VAL", "ZELENI PARK", "POKRET ARENA" };
            Color[] colors = { new Color(0.06f, 0.42f, 0.5f), new Color(0.96f, 0.52f, 0.18f), new Color(0.15f, 0.25f, 0.55f), new Color(0.12f, 0.6f, 0.45f), new Color(0.85f, 0.2f, 0.28f), new Color(0.06f, 0.42f, 0.5f) };
            for (int i = 0; i < 6; i++)
            {
                float x = -15f + i * 6f;
                foreach (float z in new[] { 21.6f, -11.6f })
                {
                    var paint = Paint(colors[i], 0.35f);
                    Solid("Board", Neon.Cube, paint, root, new Vector3(x, 0.45f, z), new Vector3(5.8f, 0.9f, 0.12f), null, false);
                    var face = Solid("Face", Neon.Quad, paint, root, new Vector3(x, 0.45f, z + (z > 0f ? -0.07f : 0.07f)), new Vector3(5.8f, 0.9f, 1f), Quaternion.Euler(0f, z > 0f ? 0f : 180f, 0f), false);
                    Arena.Label(face.transform, names[i], Look.Heavy, 0.05f, Color.white);
                }
            }
            Floodlights(root, 22f, new[] { -12f, 22f });
        }

        /// <summary>Round the bowling pavilion: sand, the sea behind the pins, islands, and palms outside the stands.</summary>
        static void Resort(Transform root, System.Random random)
        {
            var sand = Props.Ground("coast_sand_01", new Vector2(120f, 90f), 3f, new Color(1.08f, 1.02f, 0.92f))
                ?? Painted(Noise(new Color(0.96f, 0.87f, 0.68f), new Color(0.9f, 0.78f, 0.58f), 0.5f), Color.white, 0.05f, 14f);
            Solid("Sand", Neon.Quad, sand, root, new Vector3(0f, -0.12f, 20f), new Vector3(120f, 90f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            var sea = Scenery.Water(new Color(0.3f, 0.62f, 0.6f), new Color(0.02f, 0.2f, 0.3f), new Vector2(41f, 26f), new Vector2(0.04f, 0.22f), 1.6f);
            Solid("Sea", Neon.Quad, sea, root, new Vector3(0f, -0.1f, 360f), new Vector3(1400f, 600f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            Scenery.Ridge(root, 330f, 190f, 26f, 3f, Forest, Rock, island: true).transform.localPosition = new Vector3(-110f, -9f, 330f);
            Scenery.Ridge(root, 390f, 260f, 34f, 8f, Forest, Rock, island: true).transform.localPosition = new Vector3(140f, -13f, 390f);
            // Palms behind the pins and outside the stands, leaning out.
            float[] xs = { -9f, -4f, 3f, 8.5f, -16f, 16f, -19f, 19f, -12f, 12f };
            float[] zs = { 27f, 29f, 28f, 26f, 6f, 8f, 18f, 16f, 30f, 31f };
            for (int i = 0; i < xs.Length; i++)
            {
                float lean = Mathf.Sign(xs[i]) * (6f + (float)random.NextDouble() * 10f);
                Palm(root, new Vector3(xs[i], -0.1f, zs[i]), 6f + (float)random.NextDouble() * 3f, lean, (float)random.NextDouble() * 360f);
            }
        }

        /// <summary>Open water from the near shore to the horizon, mountains round the bay; the race builds the rest.</summary>
        static void Bay(Transform root)
        {
            var sea = Scenery.Water(new Color(0.1f, 0.62f, 0.66f), new Color(0.02f, 0.3f, 0.44f), new Vector2(-300f, -260f), new Vector2(0.05f, 0.18f), 1.2f, 0.1f);
            Solid("Sea", Neon.Quad, sea, root, new Vector3(60f, -0.02f, 60f), new Vector3(1600f, 1600f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            Scenery.Ridge(root, 420f, 1100f, 70f, 2f, Forest, Rock, 0.7f);
            SkyDome.Make(root, new Color(0.72f, 0.85f, 0.97f), new Color(0.26f, 0.52f, 0.9f));
            // High mountains far behind the bay fill the horizon, as round the other places.
            Scenery.Ridge(root, 760f, 1900f, 190f, 21f, new Color(0.3f, 0.4f, 0.52f), new Color(0.55f, 0.6f, 0.68f), 0.62f);
            var west = Scenery.Ridge(root, 0f, 700f, 46f, 5f, Forest, Rock, island: true).transform;
            west.localPosition = new Vector3(-330f, -6f, 60f);
            west.localRotation = Quaternion.Euler(0f, 90f, 0f);
            var east = Scenery.Ridge(root, 0f, 700f, 54f, 9f, Forest, Rock, island: true).transform;
            east.localPosition = new Vector3(450f, -6f, 60f);
            east.localRotation = Quaternion.Euler(0f, -90f, 0f);
            var south = Scenery.Ridge(root, 0f, 900f, 40f, 13f, Forest, Rock, island: true).transform;
            south.localPosition = new Vector3(60f, -6f, -330f);
            south.localRotation = Quaternion.Euler(0f, 180f, 0f);
        }

        static readonly Color Forest = new Color(0.17f, 0.25f, 0.12f), Rock = new Color(0.4f, 0.38f, 0.35f);

        /// <summary>Stones lying about on both sides of the play area, half sunk in the ground.</summary>
        static void Stones(Transform root, System.Random random, int count, float near, float far, float zMin, float zMax)
        {
            for (int i = 0; i < count; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f, size = 0.25f + Mathf.Pow((float)random.NextDouble(), 3f) * 1.3f;
                Solid("Stone", Scenery.Stone(i), Scenery.StoneMaterial, root,
                    new Vector3(side * (near + (float)random.NextDouble() * (far - near)), size * 0.12f, zMin + (float)random.NextDouble() * (zMax - zMin)),
                    new Vector3(size, size * 0.75f, size), Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f));
            }
        }

        static void Garden(Transform root, System.Random random)
        {
            var grass = Props.Ground("leafy_grass", new Vector2(120f, 100f), 2.5f, new Color(0.62f, 0.86f, 0.5f))
                ?? Painted(Noise(new Color(0.52f, 0.72f, 0.38f), new Color(0.42f, 0.62f, 0.31f), 0.9f), Color.white, 0.05f, 20f);
            Solid("Grass", Neon.Quad, grass, root, new Vector3(0f, 0f, 30f), new Vector3(120f, 100f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            Solid("Path", Neon.Quad, Paint(new Color(0.88f, 0.8f, 0.66f)), root, new Vector3(0f, 0.01f, 6f), new Vector3(4.5f, 16f, 1f), Quaternion.Euler(90f, 0f, 0f), false);

            // A wooden pergola over the play area, with leaves on top.
            var wood = Paint(new Color(0.72f, 0.5f, 0.32f), 0.2f);
            foreach (float x in new[] { -3.2f, 3.2f })
                foreach (float z in new[] { 2.5f, 8.5f })
                    Solid("Post", Neon.Cube, wood, root, new Vector3(x, 1.75f, z), new Vector3(0.22f, 3.5f, 0.22f));
            foreach (float z in new[] { 2.5f, 8.5f }) Solid("Beam", Neon.Cube, wood, root, new Vector3(0f, 3.55f, z), new Vector3(7.2f, 0.2f, 0.26f));
            for (int i = 0; i < 8; i++)
                Solid("Slat", Neon.Cube, wood, root, new Vector3(0f, 3.72f, 2.2f + i * 0.9f), new Vector3(7.6f, 0.1f, 0.14f));
            // A garden party: bunting along both beams and down the sides, planters full of flowers at the posts.
            Color[] bright = { new Color(0.96f, 0.3f, 0.32f), new Color(1f, 0.78f, 0.2f), new Color(0.15f, 0.62f, 0.85f), new Color(0.3f, 0.78f, 0.45f), new Color(0.98f, 0.55f, 0.2f), new Color(0.85f, 0.4f, 0.75f) };
            var flags = new Material[bright.Length];
            for (int i = 0; i < bright.Length; i++) flags[i] = Paint(bright[i], 0.2f, true);
            int n = 0;
            foreach (float z in new[] { 2.5f, 8.5f })
                for (int f = 0; f < 14; f++)
                {
                    float u = (f + 0.5f) / 14f, sag = Mathf.Sin(u * Mathf.PI) * 0.45f;
                    Solid("Flag", Cone, flags[n++ % flags.Length], root, new Vector3(-3.2f + u * 6.4f, 3.3f - sag, z - 0.15f), new Vector3(0.2f, 0.28f, 0.02f), Quaternion.Euler(0f, 0f, 180f), false);
                }
            foreach (float x in new[] { -3.2f, 3.2f })
                for (int f = 0; f < 10; f++)
                {
                    float u = (f + 0.5f) / 10f, sag = Mathf.Sin(u * Mathf.PI) * 0.4f;
                    Solid("Flag", Cone, flags[n++ % flags.Length], root, new Vector3(x, 3.3f - sag, 2.5f + u * 6f), new Vector3(0.2f, 0.28f, 0.02f), Quaternion.Euler(0f, 90f, 180f), false);
                }
            var planter = Paint(new Color(0.92f, 0.9f, 0.86f), 0.3f);
            var leaf = Paint(new Color(0.24f, 0.5f, 0.22f), 0.2f);
            foreach (float x in new[] { -3.2f, 3.2f })
                foreach (float z in new[] { 2.5f, 8.5f, 14f, 19.5f })
                {
                    Vector3 at = new Vector3(x + Mathf.Sign(x) * 0.55f, 0f, z);
                    Solid("Planter", Neon.Cube, planter, root, at + Vector3.up * 0.25f, new Vector3(0.7f, 0.5f, 0.7f), null, false);
                    Solid("Leaves", Neon.Sphere, leaf, root, at + Vector3.up * 0.6f, new Vector3(0.75f, 0.4f, 0.75f), null, false);
                    for (int b = 0; b < 6; b++)
                    {
                        float a = b * 60f * Mathf.Deg2Rad + z;
                        Solid("Flower", Neon.Sphere, flags[(b + (int)z) % flags.Length], root, at + new Vector3(Mathf.Cos(a) * 0.24f, 0.78f + (b % 2) * 0.06f, Mathf.Sin(a) * 0.24f), Vector3.one * 0.14f, null, false);
                    }
                }
            // Flowers along the sides; ferns and real shrubs where the models are there.
            for (int i = 0; i < 24; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                Props.Place("fern_02", root, new Vector3(side * (2.6f + (float)random.NextDouble() * 1.5f), 0f, 2f + (float)random.NextDouble() * 22f),
                    0.5f + (float)random.NextDouble() * 0.35f, (float)random.NextDouble() * 360f, false);
            }
            Bushes(root, random, 16, 5f, 14f, 0f, 30f);
            float[] xs = { -9f, 9f, -13f, 12f, -6f, 7f };
            float[] zs = { 10f, 12f, 22f, 24f, 30f, 32f };
            for (int i = 0; i < xs.Length; i++) Palm(root, new Vector3(xs[i], 0f, zs[i]), 5f + i % 3, Mathf.Sign(xs[i]) * 10f, i * 50f);
            Bleachers(root, new Vector3(-8.5f, 0f, 17f), 5.4f, 142f, 65);
            Bleachers(root, new Vector3(8.5f, 0f, 17f), 5.4f, 218f, 66);
            Hills(root, random);
        }

        /// <summary>
        /// An open park: a long meadow with shrubs and palms well to the sides and hills far away, and nothing over
        /// the play area. Long enough (300 m) for the games that move the world: the obstacle course and the river.
        /// </summary>
        static void Park(Transform root, System.Random random)
        {
            var grass = Props.Ground("leafy_grass", new Vector2(160f, 380f), 2.5f, new Color(0.62f, 0.86f, 0.5f))
                ?? Painted(Noise(new Color(0.5f, 0.72f, 0.36f), new Color(0.42f, 0.64f, 0.31f), 0.9f), Color.white, 0.05f, 40f);
            Solid("Meadow", Neon.Quad, grass, root, new Vector3(0f, -0.01f, 160f), new Vector3(160f, 380f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            Bushes(root, random, 44, 9f, 18f, -4f, 300f);
            for (int i = 0; i < 13; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                if (i == 1 || i == 2) continue; // where the stands are
                Palm(root, new Vector3(side * (10f + (float)random.NextDouble() * 5f), 0f, 8f + i * 23f), 5f + (float)random.NextDouble() * 2f, side * 10f, i * 47f);
            }
            Stones(root, random, 40, 7f, 20f, 0f, 300f);
            Hills(root, random, 140f);
            Bleachers(root, new Vector3(-9.5f, 0f, 17f), 5.4f, 142f, 63);
            Bleachers(root, new Vector3(9.5f, 0f, 17f), 5.4f, 218f, 64);
            // Further stands on both sides of the middle, which stays open for the paths into the distance.
            Bleachers(root, new Vector3(-8.5f, 0f, 31f), 9f, 160f, 67, 6);
            Bleachers(root, new Vector3(8.5f, 0f, 31f), 9f, 200f, 68, 6);
            Bleachers(root, new Vector3(-9f, 0f, 52f), 9f, 110f, 69);
            Bleachers(root, new Vector3(9f, 0f, 52f), 9f, 250f, 70);
        }

        static void Track(Transform root, System.Random random, float crowdTo = 140f, int detailedRows = 6)
        {
            var grass = Props.Ground("leafy_grass", new Vector2(200f, 240f), 2.5f, new Color(0.62f, 0.86f, 0.5f))
                ?? Painted(Noise(new Color(0.42f, 0.7f, 0.32f), new Color(0.36f, 0.62f, 0.28f), 0.9f), Color.white, 0.05f, 30f);
            Solid("Field", Neon.Quad, grass, root, new Vector3(0f, -0.01f, 60f), new Vector3(200f, 240f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            // The running track: red lanes with white lines, going straight ahead into the distance.
            var red = Props.Ground("rubberized_track", new Vector2(9.6f, 180f), 2f, new Color(1f, 0.55f, 0.45f))
                ?? Painted(Noise(new Color(0.82f, 0.3f, 0.24f), new Color(0.74f, 0.26f, 0.2f), 0.3f), Color.white, 0.05f, 4f);
            Solid("Track", Neon.Quad, red, root, new Vector3(0f, 0f, 60f), new Vector3(9.6f, 180f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            var line = Paint(Color.white, 0.3f);
            for (int i = 0; i <= 6; i++)
                Solid("Lane", Neon.Quad, line, root, new Vector3(-4.8f + i * 1.6f, 0.005f, 60f), new Vector3(0.06f, 180f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            // Stands on both sides with rows of plastic seats: blue, with a white stripe every few rows.
            var seat = Paint(new Color(0.12f, 0.38f, 0.75f), 0.55f);
            var white = Paint(new Color(0.95f, 0.95f, 0.97f), 0.55f);
            var concrete = Painted(Noise(new Color(0.8f, 0.81f, 0.83f), new Color(0.72f, 0.73f, 0.75f), 0.8f), Color.white, 0.1f, 6f);
            foreach (float side in new[] { -1f, 1f })
            {
                for (int step = 0; step < 6; step++)
                {
                    float x = side * (9f + step * 1.1f);
                    Solid("Stand", Neon.Cube, concrete, root, new Vector3(x, 0.3f + step * 0.6f, 60f), new Vector3(1.1f, 0.6f + step * 1.2f, 160f), null, false);
                    // One long row of seats per step: seat and back, made as one mesh each.
                    var row = step % 3 == 2 ? white : seat;
                    Solid("Seats", SeatRow, row, root, new Vector3(x, 0.6f + step * 1.2f, 60f), Vector3.one, side > 0f ? Quaternion.Euler(0f, 180f, 0f) : null, false);
                }
                // A light steel roof on slim columns, a rail at the front, and people in the seats.
                Solid("Roof", Neon.Cube, Paint(new Color(0.62f, 0.65f, 0.68f), 0.4f), root, new Vector3(side * 14f, 10.6f, 60f), new Vector3(7f, 0.18f, 160f), Quaternion.Euler(0f, 0f, side * 6f), false);
                for (int k = 0; k < 11; k++)
                    Solid("Column", Neon.Cylinder, Paint(new Color(0.5f, 0.52f, 0.55f), 0.5f), root, new Vector3(side * 15.6f, 5.3f, -18f + k * 15.5f), new Vector3(0.22f, 5.3f, 0.22f), null, false);
                Solid("Rail", Neon.Cube, Paint(new Color(0.75f, 0.77f, 0.8f), 0.6f), root, new Vector3(side * 8.35f, 1.15f, 60f), new Vector3(0.05f, 0.05f, 160f), null, false);
                var crowd = new Crowd(side > 0f ? 5 : 9);
                // A full stadium: nearly every seat taken near the player, fewer far away where nobody counts.
                float full = GraphicsLevel.Level == 0 ? 0.2f : GraphicsLevel.Level == 1 ? 0.42f : 0.8f;
                var facing = Quaternion.Euler(0f, side * -90f, 0f);
                for (int step = 0; step < 6; step++)
                    for (int k = 0; k < 320; k++)
                    {
                        // Full near the player and thinner far away, where nobody can count them.
                        float z = -20f + k * 0.5f;
                        if (z > crowdTo) break;
                        if (random.NextDouble() > full * (z < 45f ? 1.3f : 0.6f)) continue;
                        crowd.Add(new Vector3(side * (9f + step * 1.1f), 0.85f + step * 1.2f, z), facing, z > 22f || step >= detailedRows || GraphicsLevel.Level == 0);
                    }
                crowd.Make(root);
            }
            if (detailedRows == 6) Scoreboard(root);
            Floodlights(root);
            Hills(root, random);
        }

        /// <summary>The scoreboard over the far end of the stadium, with our own name.</summary>
        static void Scoreboard(Transform root)
        {
            var steel = Paint(new Color(0.4f, 0.42f, 0.45f), 0.5f);
            foreach (float x in new[] { -5f, 5f }) Solid("Leg", Neon.Cube, steel, root, new Vector3(x, 5f, 142f), new Vector3(0.5f, 10f, 0.5f), null, false);
            Solid("Frame", Neon.Cube, steel, root, new Vector3(0f, 12.2f, 142f), new Vector3(17f, 6.4f, 0.8f), null, false);
            var screen = Solid("Screen", Neon.Quad, Paint(new Color(0.02f, 0.03f, 0.05f), 0.6f), root, new Vector3(0f, 12.2f, 141.5f), new Vector3(16.2f, 5.6f, 1f), null, false);
            Arcade.Arena.Label(screen.transform, "POKRET ARENA", UI.Look.Heavy, 0.17f, new Color(1f, 0.82f, 0.35f));
        }

        /// <summary>Wooded hills behind the place, and snowy mountains behind them.</summary>
        static void Hills(Transform root, System.Random random, float further = 0f)
        {
            float seed = (float)random.NextDouble() * 20f;
            // Fields as far as the hills, so the ground never ends in the air.
            Solid("Fields", Neon.Quad, Paint(new Color(0.24f, 0.31f, 0.13f), 0.02f), root, new Vector3(0f, -0.06f, 250f + further), new Vector3(1400f, 760f, 1f), Quaternion.Euler(90f, 0f, 0f), false);
            Scenery.Ridge(root, 210f + further, 620f, 26f, seed, Forest, Forest * 1.25f);
            Scenery.Ridge(root, 400f + further, 1100f, 120f, seed + 4f, Forest, Rock, 0.62f);
        }

        static Mesh _seatRow;

        /// <summary>160 m of stadium seats (each 0.5 m: a seat and a back), facing +x, as one mesh.</summary>
        static Mesh SeatRow => _seatRow != null ? _seatRow : _seatRow = MakeSeatRow();

        static Mesh MakeSeatRow()
        {
            var cube = Neon.Cube;
            var parts = new List<CombineInstance>();
            for (int k = 0; k < 320; k++)
            {
                float z = -80f + k * 0.5f;
                parts.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(0f, 0.22f, z), Quaternion.identity, new Vector3(0.42f, 0.06f, 0.42f)) });
                parts.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(-0.2f, 0.45f, z), Quaternion.Euler(0f, 0f, -8f), new Vector3(0.05f, 0.42f, 0.42f)) });
            }
            var mesh = new Mesh { name = "Seat Row", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            return mesh;
        }

        static readonly string[] Shrubs = { "shrub_02", "shrub_03", "shrub_04" };

        static void Bushes(Transform root, System.Random random, int count, float near, float far, float zMin, float zMax)
        {
            if (Props.Get(Shrubs[0]) != null)
            {
                for (int i = 0; i < count; i++)
                {
                    float side = i % 2 == 0 ? -1f : 1f;
                    var at = new Vector3(side * (near + (float)random.NextDouble() * (far - near)), 0f, zMin + (float)random.NextDouble() * (zMax - zMin));
                    Props.Place(Shrubs[random.Next(Shrubs.Length)], root, at, 1.1f + (float)random.NextDouble() * 0.9f, (float)random.NextDouble() * 360f);
                }
                return;
            }
            var leaf = Scenery.Leaves(new Color(0.3f, 0.6f, 0.32f));
            var light = Scenery.Leaves(new Color(0.42f, 0.7f, 0.36f));
            for (int i = 0; i < count; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                var at = new Vector3(side * (near + (float)random.NextDouble() * (far - near)), 0f, zMin + (float)random.NextDouble() * (zMax - zMin));
                for (int k = 0; k < 3; k++)
                {
                    float s = 0.8f + (float)random.NextDouble() * 0.7f;
                    Solid("Bush", Scenery.Foliage(k + (int)(at.x * 7f)), k == 1 ? light : leaf, root, at + new Vector3((k - 1) * 0.6f, s * 0.35f, (float)random.NextDouble() * 0.4f), new Vector3(s, s * 0.8f, s), null, true);
                }
            }
        }

        // ---------- Things ----------

        /// <summary>A palm that leans away from the play area.</summary>
        /// <summary>
        /// Round cartoon trees (and, by water, reeds and flowering bushes) on both sides of a path
        /// whose middle is centre(z), between inner and outer metres from it; kept clear of stands.
        /// Combined into a few batches that move with the parent.
        /// </summary>
        public static void Woods(Transform parent, System.Func<float, float> centre, float from, float end, float half, float inner, float outer, int seed, bool waterside)
        {
            var woods = new GameObject("Woods");
            woods.transform.SetParent(parent, false);
            var t = woods.transform;
            var trunk = Paint(new Color(0.42f, 0.28f, 0.17f), 0.1f);
            Material[] leaves =
            {
                Scenery.Leaves(new Color(0.22f, 0.58f, 0.24f)),
                Scenery.Leaves(new Color(0.36f, 0.7f, 0.26f)),
                Scenery.Leaves(new Color(0.16f, 0.48f, 0.3f)),
            };
            var reed = Paint(new Color(0.55f, 0.66f, 0.3f), 0.1f);
            Material[] blossoms = { Paint(new Color(1f, 0.55f, 0.65f), 0.2f), Paint(new Color(1f, 0.85f, 0.3f), 0.2f), Paint(Color.white, 0.2f) };
            var random = new System.Random(seed);
            var stands = new List<Vector3>();
            foreach (var t2 in parent.root.GetComponentsInChildren<Transform>(true))
                if (t2.name == "Bleachers" && t2.gameObject.activeInHierarchy) stands.Add(parent.InverseTransformPoint(t2.position));
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            for (float z = from; z < end; z += R(5f, 8f))
                foreach (float side in new[] { -1f, 1f })
                {
                    float x = centre(z) + side * R(inner, outer);
                    float h = R(2.4f, 4.2f);
                    var at = new Vector3(x, 0f, z + R(-1.5f, 1.5f));
                    bool clear = true;
                    foreach (var st in stands) if (Mathf.Abs(st.x - at.x) < 6f && Mathf.Abs(st.z - at.z) < 5f) clear = false;
                    if (!clear) continue;
                    Solid("Trunk", Neon.Cylinder, trunk, t, at + Vector3.up * h * 0.3f, new Vector3(0.28f, h * 0.3f, 0.28f));
                    var leaf = leaves[random.Next(leaves.Length)];
                    float crown = h * R(0.42f, 0.55f);
                    var spin = Quaternion.Euler(0f, R(0f, 360f), 0f);
                    Solid("Crown", Scenery.Foliage(random.Next(4)), leaf, t, at + Vector3.up * (h * 0.68f), new Vector3(crown * 1.5f, crown * 1.3f, crown * 1.5f), spin);
                    Solid("Crown", Scenery.Foliage(random.Next(4)), leaf, t, at + new Vector3(side * crown * 0.35f, h * 0.86f, R(-0.3f, 0.3f)), Vector3.one * crown, spin, false);
                    if (!waterside) continue;
                    // Reeds at the water's edge, a flowering bush between the trees.
                    float rz = z + R(2f, 3.5f);
                    for (int k = 0; k < 3; k++)
                        Solid("Reed", Neon.Cylinder, reed, t, new Vector3(centre(rz) + side * (half + 0.35f + k * 0.12f), 0.35f, rz + k * 0.18f), new Vector3(0.05f, 0.35f + k * 0.08f, 0.05f), Quaternion.Euler(R(-12f, 12f), 0f, side * R(4f, 14f)), false);
                    if (random.NextDouble() < 0.5)
                    {
                        var bush = new Vector3(centre(rz) + side * (half + R(1.3f, 2f)), 0.3f, rz);
                        Solid("Bush", Scenery.Foliage(random.Next(4)), leaves[1], t, bush, new Vector3(0.9f, 0.65f, 0.9f), null, false);
                        for (int b = 0; b < 5; b++)
                        {
                            float a = b * 1.26f;
                            Solid("Blossom", Neon.Sphere, blossoms[(b + (int)Mathf.Abs(z)) % blossoms.Length], t, bush + new Vector3(Mathf.Cos(a) * 0.32f, 0.2f + (b % 2) * 0.08f, Mathf.Sin(a) * 0.32f), Vector3.one * 0.15f, null, false);
                        }
                    }
                }
            CrowdMotion.Batch(woods);
        }

        public static Transform Palm(Transform root, Vector3 at, float height, float lean, float turn) => Scenery.Palm(root, at, height, lean, turn);

        static void Umbrella(Transform root, Vector3 at, Color color)
        {
            var umbrella = new GameObject("Umbrella").transform;
            umbrella.SetParent(root, false);
            umbrella.localPosition = at;
            Solid("Pole", Neon.Cylinder, Paint(Color.white, 0.4f), umbrella, new Vector3(0f, 1.2f, 0f), new Vector3(0.06f, 1.2f, 0.06f));
            Solid("Shade", Cone, Paint(color, 0.3f, true), umbrella, new Vector3(0f, 2.15f, 0f), new Vector3(2.6f, 0.55f, 2.6f));
        }

        // ---------- Meshes and textures ----------

        static Mesh _frond, _cone;

        /// <summary>A palm frond one unit long: a spine that arches down, with leaflets on both sides.</summary>
        public static Mesh Frond => _frond != null ? _frond : _frond = MakeFrond();
        /// <summary>A cone with its base at y = 0 and its tip at y = 1, radius 0.5.</summary>
        public static Mesh Cone => _cone != null ? _cone : _cone = MakeCone(24);

        static Mesh MakeFrond()
        {
            const int steps = 14;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            Vector3 Spine(float t) => new Vector3(t, 0.35f * t - 0.75f * t * t, 0f);
            for (int i = 0; i < steps; i++)
            {
                float t0 = i / (float)steps, t1 = (i + 1f) / steps;
                Vector3 a = Spine(t0), b = Spine(t1);
                // Leaflets grow longest in the middle and point forward and down.
                float length = 0.32f * Mathf.Sin(Mathf.PI * Mathf.Lerp(0.08f, 1f, t0));
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector3 tip = Vector3.Lerp(a, b, 0.5f) + new Vector3(length * 0.45f, -length * 0.35f, side * length);
                    int start = vertices.Count;
                    vertices.Add(a);
                    vertices.Add(b);
                    vertices.Add(tip);
                    if (side > 0) triangles.AddRange(new[] { start, start + 1, start + 2 });
                    else triangles.AddRange(new[] { start, start + 2, start + 1 });
                }
            }
            var mesh = new Mesh { name = "Frond" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh MakeCone(int sides)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 p0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * 0.5f, p1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * 0.5f;
                int start = vertices.Count;
                vertices.Add(p0);
                vertices.Add(Vector3.up);
                vertices.Add(p1);
                triangles.AddRange(new[] { start, start + 1, start + 2 });
            }
            var mesh = new Mesh { name = "Cone" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A soft speckled texture between two colours, for sand, grass and track.</summary>
        public static Texture2D Noise(Color a, Color b, float grain, int size = 256)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
            var random = new System.Random(size + (int)(grain * 100));
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float soft = Mathf.PerlinNoise(x * 0.04f, y * 0.04f) * 0.6f + Mathf.PerlinNoise(x * 0.15f + 20f, y * 0.15f) * 0.4f;
                    float speck = (float)random.NextDouble() * grain * 0.35f;
                    pixels[y * size + x] = Color.Lerp(a, b, Mathf.Clamp01(soft + speck - grain * 0.15f));
                }
            texture.SetPixels32(pixels);
            texture.Apply(true);
            return texture;
        }
    }
}
