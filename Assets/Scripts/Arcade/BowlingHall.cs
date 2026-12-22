using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PokretArena.Arcade
{
    /// <summary>A bright bowling hall built in code: four lanes of real size with gutters, pin decks under a painted wall, ball returns and benches.</summary>
    public static class BowlingHall
    {
        public const int Lanes = 4;
        public const float Apart = 2.1f, HeadPin = 18.29f, LaneWidth = 1.06f, Gutter = 0.24f, LaneEnd = HeadPin + 1.45f;

        public static float LaneX(int lane) => (lane - (Lanes - 1) * 0.5f) * Apart;

        public static void Build(Transform root, Camera view)
        {
            var approach = Outdoor.Painted(Wood("Approach Wood", new Color(0.72f, 0.5f, 0.3f), new Color(0.62f, 0.41f, 0.23f), 10), Color.white, 0.55f, 1f);
            approach.SetTextureScale("_BaseMap", new Vector2(5f, 2f));
            var lane = Outdoor.Painted(Wood("Lane Wood", new Color(0.93f, 0.76f, 0.5f), new Color(0.86f, 0.67f, 0.41f), 13), Color.white, 0.9f, 1f);
            lane.SetTextureScale("_BaseMap", new Vector2(1f, 5f));
            // Freshly oiled lanes shine: they mirror the pavilion and the sky (from a probe drawn once at the start).
            lane.SetFloat("_EnvironmentReflections", 1f);
            lane.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            approach.SetFloat("_EnvironmentReflections", 1f);
            approach.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            var gutter = Outdoor.Paint(new Color(0.2f, 0.23f, 0.28f), 0.5f);
            var edge = Outdoor.Paint(new Color(0.12f, 0.42f, 0.42f), 0.45f);
            var mark = Outdoor.Paint(new Color(0.36f, 0.2f, 0.1f), 0.5f);
            var dark = Outdoor.Paint(new Color(0.07f, 0.08f, 0.1f), 0.2f);
            var wall = Outdoor.Paint(new Color(0.93f, 0.9f, 0.84f), 0.15f);
            var teal = Outdoor.Paint(new Color(0.1f, 0.5f, 0.47f), 0.3f);
            var orange = Outdoor.Paint(new Color(0.96f, 0.55f, 0.2f), 0.35f);
            float width = Lanes * Apart, wide = width + 7f;

            GameObject Box(string name, Material m, Vector3 at, Vector3 size, bool shadow = false) => Outdoor.Solid(name, Neon.Cube, m, root, at, size, null, shadow);

            Box("Approach", approach, new Vector3(0f, -0.05f, -3.2f), new Vector3(wide, 0.1f, 6.4f));
            Box("Carpet", Outdoor.Paint(new Color(0.16f, 0.3f, 0.36f)), new Vector3(0f, -0.06f, -9f), new Vector3(wide, 0.1f, 5.4f));
            for (int i = 0; i < Lanes; i++)
            {
                float x = LaneX(i);
                Box("Lane", lane, new Vector3(x, -0.05f, LaneEnd * 0.5f), new Vector3(LaneWidth, 0.1f, LaneEnd));
                Box("Foul Line", dark, new Vector3(x, 0.002f, 0.02f), new Vector3(LaneWidth + Gutter * 2f, 0.004f, 0.04f));
                foreach (float side in new[] { -1f, 1f })
                    Box("Gutter", gutter, new Vector3(x + side * (LaneWidth + Gutter) * 0.5f, -0.12f, LaneEnd * 0.5f), new Vector3(Gutter, 0.1f, LaneEnd));
                // Seven aiming arrows, and dots at the line.
                for (int a = -3; a <= 3; a++)
                {
                    Outdoor.Solid("Arrow", Outdoor.Cone, mark, root, new Vector3(x + a * 0.13f, 0.003f, 4.75f - Mathf.Abs(a) * 0.2f), new Vector3(0.035f, 0.16f, 0.002f), Quaternion.Euler(90f, 0f, 0f), false);
                    Outdoor.Solid("Dot", Neon.Cylinder, mark, root, new Vector3(x + a * 0.13f, 0.001f, 2f), new Vector3(0.025f, 0.002f, 0.025f), null, false);
                    Outdoor.Solid("Dot", Neon.Cylinder, mark, root, new Vector3(x + a * 0.13f, 0.001f, -0.9f), new Vector3(0.025f, 0.002f, 0.025f), null, false);
                }
                // The dark room behind the pins and the walls beside them.
                Box("Pin Pit", dark, new Vector3(x, 0.35f, LaneEnd + 0.35f), new Vector3(Apart, 1f, 0.1f));
                foreach (float side in new[] { -1f, 1f })
                    Box("Kickback", wall, new Vector3(x + side * 0.82f, 0.32f, HeadPin + 0.5f), new Vector3(0.05f, 0.75f, 1.9f));
            }
            // Between the lanes: a flat divider, and a ball return on the approach.
            for (int i = 0; i <= Lanes; i++)
            {
                float x = LaneX(i) - Apart * 0.5f;
                Box("Divider", edge, new Vector3(x, -0.03f, LaneEnd * 0.5f), new Vector3(Apart - LaneWidth - Gutter * 2f, 0.1f, LaneEnd));
                if (i == 0 || i == Lanes) continue;
                Box("Ball Return", teal, new Vector3(x, 0.24f, -2.6f), new Vector3(0.34f, 0.48f, 1.5f), true);
                Box("Return Top", orange, new Vector3(x, 0.5f, -2.6f), new Vector3(0.38f, 0.05f, 1.56f), true);
                var colours = new[] { new Color(0.85f, 0.22f, 0.25f), new Color(0.2f, 0.45f, 0.85f), new Color(0.96f, 0.75f, 0.2f), new Color(0.3f, 0.65f, 0.4f) };
                for (int b = 0; b < 4; b++) Outdoor.Solid("Spare Ball", Neon.Sphere, Outdoor.Paint(colours[(b + i) % 4], 0.85f), root, new Vector3(x, 0.63f, -3.15f + b * 0.3f), Vector3.one * 0.216f);
            }

            // The painted wall over the pins, with our own name.
            Box("Masking", teal, new Vector3(0f, 1.75f, HeadPin - 0.45f), new Vector3(wide, 1.9f, 0.1f));
            Box("Masking Edge", orange, new Vector3(0f, 0.83f, HeadPin - 0.47f), new Vector3(wide, 0.09f, 0.14f));
            Box("Masking Edge", orange, new Vector3(0f, 2.68f, HeadPin - 0.47f), new Vector3(wide, 0.09f, 0.14f));
            var banner = new GameObject("Name").transform;
            banner.SetParent(root, false);
            banner.localPosition = new Vector3(0f, 1.76f, HeadPin - 0.52f);
            Arena.Label(banner, "POKRET  KUGLANA", UI.Look.Heavy, 0.085f, new Color(1f, 0.95f, 0.82f));
            var pinWhite = Outdoor.Paint(new Color(0.97f, 0.96f, 0.92f), 0.6f);
            foreach (float x in new[] { -5.6f, 5.6f })
                for (int k = -1; k <= 1; k++)
                    Outdoor.Solid("Painted Pin", Pin, pinWhite, root, new Vector3(x + k * 0.42f, 1.2f + (k == 0 ? 0.1f : 0f), HeadPin - 0.56f), new Vector3(3f, 3f, 0.4f), Quaternion.Euler(0f, 0f, -k * 12f), false);

            // Only the room behind the pins is closed; above the painted wall the sky and the palms show.
            Box("Back Wall", wall, new Vector3(0f, 1.4f, LaneEnd + 0.8f), new Vector3(wide, 2.9f, 0.2f));
            Box("Pit Roof", wall, new Vector3(0f, 2.75f, LaneEnd + 0.15f), new Vector3(wide, 0.1f, 1.4f));
            // A light pavilion roof on white columns, open at the sides.
            var white = Outdoor.Paint(new Color(0.97f, 0.97f, 0.95f), 0.35f);
            var roof = Outdoor.Paint(new Color(0.98f, 0.96f, 0.9f), 0.2f, true);
            var wood = Outdoor.Paint(new Color(0.55f, 0.36f, 0.2f), 0.3f);
            for (int z = 0; z < 6; z++)
                foreach (float side in new[] { -1f, 1f })
                    Outdoor.Solid("Column", Neon.Cylinder, white, root, new Vector3(side * (wide * 0.5f + 0.2f), 2.6f, -4f + z * 4.6f), new Vector3(0.24f, 2.6f, 0.24f), null, false);
            foreach (float side in new[] { -1f, 1f })
                Box("Roof", roof, new Vector3(side * wide * 0.27f, 5.55f, 7.5f), new Vector3(wide * 0.56f, 0.08f, 25f), true).transform.localRotation = Quaternion.Euler(0f, 0f, side * 8f);
            for (int z = 0; z < 9; z++) Box("Beam", wood, new Vector3(0f, 5.3f, -4f + z * 2.9f), new Vector3(wide + 0.6f, 0.14f, 0.14f));
            // Strings of round lamps under the roof.
            var lamp = Outdoor.Paint(new Color(1f, 0.92f, 0.7f), 0.8f);
            for (int z = 0; z < 9; z++)
                for (int k = 0; k < 9; k++)
                    Outdoor.Solid("Lamp", Neon.Sphere, lamp, root, new Vector3(-wide * 0.45f + k * wide * 0.1125f, 5.05f - Mathf.Sin(k / 8f * Mathf.PI) * 0.25f, -4f + z * 2.9f), Vector3.one * 0.1f, null, false);

            // Stands on both sides, full of people in bright clothes, with made-up sponsor boards along the front.
            var step = Outdoor.Paint(new Color(0.88f, 0.88f, 0.86f), 0.2f);
            var seatColors = new[] { Outdoor.Paint(new Color(0.1f, 0.55f, 0.75f), 0.4f), Outdoor.Paint(new Color(0.96f, 0.55f, 0.2f), 0.4f) };
            var crowd = new Crowd(5);
            var random = new System.Random(9);
            bool simple = GraphicsLevel.Level == 0;
            string[] boards = { "SUNČANI OTOK", "KOKOS · SOK", "MORSKI VAL", "POKRET KUGLANA" };
            Color[] boardColors = { new Color(0.1f, 0.5f, 0.47f), new Color(0.96f, 0.55f, 0.2f), new Color(0.2f, 0.45f, 0.85f), new Color(0.85f, 0.22f, 0.25f) };
            foreach (float side in new[] { -1f, 1f })
            {
                float inner = wide * 0.5f + 0.7f;
                var facing = Quaternion.LookRotation(new Vector3(-side, 0f, 0.35f));
                for (int r = 0; r < 7; r++)
                {
                    float x = side * (inner + r * 0.9f), y = r * 0.42f;
                    Box("Step", step, new Vector3(x, y * 0.5f + 0.05f, 6f), new Vector3(0.9f, y + 0.22f, 22f));
                    Box("Seats", seatColors[r % 2], new Vector3(x, y + 0.36f, 6f), new Vector3(0.46f, 0.1f, 21.6f));
                    for (int k = 0; k < 36; k++)
                    {
                        if (random.NextDouble() < 0.1) continue;
                        crowd.Add(new Vector3(x, y + 0.42f, -4.4f + k * 0.6f), facing, simple || r > 2 || k > 20);
                    }
                }
                for (int b = 0; b < 4; b++)
                {
                    var sign = Box("Board", Outdoor.Paint(boardColors[(b + (side > 0f ? 2 : 0)) % 4], 0.35f), new Vector3(side * (inner - 0.48f), 0.4f, -2.5f + b * 5.2f), new Vector3(0.06f, 0.7f, 5f));
                    var label = new GameObject("Board Name").transform;
                    label.SetParent(root, false);
                    label.localPosition = new Vector3(side * (inner - 0.52f), 0.4f, -2.5f + b * 5.2f);
                    label.localRotation = Quaternion.Euler(0f, side * 90f, 0f);
                    Arena.Label(label, boards[(b + (side > 0f ? 1 : 0)) % 4], UI.Look.Heavy, 0.04f, Color.white);
                }
            }
            crowd.Make(root);
            // The probe that the shiny lanes mirror, drawn once when the hall stands.
            var probe = new GameObject("Lane Reflections").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(root, false);
            probe.transform.localPosition = new Vector3(0f, 1.2f, 6f);
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.size = new Vector3(wide + 14f, 12f, 40f);
            probe.boxProjection = true;
            probe.resolution = GraphicsLevel.Level == 0 ? 64 : 128;
            probe.importance = 1;
            probe.gameObject.AddComponent<DrawProbeOnce>();
            // Nothing here moves: one draw for each material instead of one for each part.
            CrowdMotion.Batch(root.gameObject);
        }

        /// <summary>Draws a realtime reflection probe once, a moment after the scene is built.</summary>
        sealed class DrawProbeOnce : MonoBehaviour
        {
            System.Collections.IEnumerator Start()
            {
                yield return null;
                GetComponent<ReflectionProbe>().RenderProbe();
            }
        }

        static void Lights(Transform root, Camera view)
        {
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(0.75f, 0.73f, 0.68f);
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.6f, 0.57f);
            RenderSettings.ambientEquatorColor = new Color(0.52f, 0.5f, 0.48f);
            RenderSettings.ambientGroundColor = new Color(0.45f, 0.36f, 0.27f);
            RenderSettings.fog = false;
            var key = new GameObject("Hall Light").AddComponent<Light>();
            key.transform.SetParent(root, false);
            key.type = LightType.Directional;
            key.color = new Color(1f, 0.95f, 0.86f);
            key.intensity = 1.25f;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.6f;
            key.transform.rotation = Quaternion.Euler(68f, 18f, 0f);
            RenderSettings.sun = key;
            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.transform.SetParent(root, false);
            fill.type = LightType.Directional;
            fill.color = new Color(0.85f, 0.92f, 1f);
            fill.intensity = 0.45f;
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(18f, -8f, 0f);
        }

        static Texture2D Wood(string name, Color light, Color dark, int boards) => Scenery.Texture(name, 256, 256, (u, v) =>
        {
            float board = u * boards;
            int n = Mathf.FloorToInt(board);
            // Boards of different shades, with grain along them and a thin dark joint.
            float shade = Mathf.PerlinNoise(n * 7.31f, Mathf.Floor(v * 2f + n * 0.37f) * 3.1f) * 0.7f + Mathf.PerlinNoise(u * 90f, v * 5f) * 0.3f;
            float joint = Mathf.Min(board - n, 1f - (board - n)) < 0.03f ? 0.82f : 1f;
            return Color.Lerp(dark, light, shade) * joint;
        });

        static Mesh _pin;
        /// <summary>A bowling pin of real size standing on the origin; the neck stripes are the second part.</summary>
        public static Mesh Pin
        {
            get
            {
                if (_pin != null) return _pin;
                var outline = new[]
                {
                    new Vector2(0.026f, 0f), new Vector2(0.036f, 0.02f), new Vector2(0.05f, 0.06f), new Vector2(0.0605f, 0.115f), new Vector2(0.057f, 0.16f), new Vector2(0.044f, 0.205f),
                    new Vector2(0.031f, 0.238f), new Vector2(0.0255f, 0.258f), new Vector2(0.0235f, 0.275f), new Vector2(0.0245f, 0.29f), new Vector2(0.028f, 0.31f), new Vector2(0.032f, 0.338f),
                    new Vector2(0.029f, 0.36f), new Vector2(0.018f, 0.376f), new Vector2(0f, 0.381f),
                };
                const int Around = 14;
                var points = new List<Vector3>();
                List<int> white = new List<int>(), red = new List<int>();
                for (int i = 0; i < outline.Length; i++)
                    for (int k = 0; k <= Around; k++)
                    {
                        float a = k * Mathf.PI * 2f / Around;
                        points.Add(new Vector3(Mathf.Cos(a) * outline[i].x, outline[i].y, Mathf.Sin(a) * outline[i].x));
                    }
                for (int i = 0; i + 1 < outline.Length; i++)
                    for (int k = 0; k < Around; k++)
                    {
                        int a = i * (Around + 1) + k, b = a + Around + 1;
                        (i == 6 || i == 9 ? red : white).AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                    }
                _pin = new Mesh { name = "Pin", subMeshCount = 2 };
                _pin.SetVertices(points);
                _pin.SetTriangles(white, 0);
                _pin.SetTriangles(red, 1);
                _pin.RecalculateNormals();
                _pin.RecalculateBounds();
                return _pin;
            }
        }
    }
}
