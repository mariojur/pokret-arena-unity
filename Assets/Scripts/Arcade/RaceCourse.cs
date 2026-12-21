using System.Collections.Generic;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The water race's course: a closed loop round islands in a bay. Places are given as metres along the middle of
    /// the course and metres to its right, so racers, buoys and the computer's drivers all count the same way.
    /// </summary>
    public sealed class RaceCourse
    {
        public const float HalfWidth = 9.5f, Step = 1f;

        static readonly Vector2[] Corners =
        {
            new Vector2(0f, 0f), new Vector2(0f, 48f), new Vector2(2f, 96f), new Vector2(26f, 148f), new Vector2(80f, 162f), new Vector2(122f, 122f), new Vector2(98f, 68f),
            new Vector2(124f, 14f), new Vector2(100f, -48f), new Vector2(48f, -72f), new Vector2(8f, -48f),
        };

        readonly List<Vector3> _points = new List<Vector3>();
        readonly List<float> _bend = new List<float>();
        public float Length { get; }

        public RaceCourse()
        {
            // A smooth curve through the corners, then points one metre apart.
            var fine = new List<Vector2>();
            int n = Corners.Length;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = Corners[(i + n - 1) % n], b = Corners[i], c = Corners[(i + 1) % n], d = Corners[(i + 2) % n];
                for (int k = 0; k < 60; k++)
                {
                    float t = k / 60f;
                    fine.Add(0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t)));
                }
            }
            float rest = 0f;
            for (int i = 0; i < fine.Count; i++)
            {
                Vector2 from = fine[i], to = fine[(i + 1) % fine.Count];
                float length = (to - from).magnitude;
                for (; rest < length; rest += Step)
                {
                    Vector2 p = Vector2.Lerp(from, to, rest / length);
                    _points.Add(new Vector3(p.x, 0f, p.y));
                }
                rest -= length;
            }
            Length = _points.Count * Step;
            for (int i = 0; i < _points.Count; i++)
                _bend.Add(Vector3.SignedAngle(Raw(i) - Raw(i - 6), Raw(i + 6) - Raw(i), Vector3.up) * Mathf.Deg2Rad / 6f);
        }

        Vector3 Raw(int i) => _points[(i % _points.Count + _points.Count) % _points.Count];

        public Vector3 Middle(float s)
        {
            int i = Mathf.FloorToInt(s / Step);
            return Vector3.Lerp(Raw(i), Raw(i + 1), s / Step - i);
        }

        public Vector3 Along(float s) => (Middle(s + 2f) - Middle(s - 2f)).normalized;
        public Vector3 Right(float s) { var a = Along(s); return new Vector3(a.z, 0f, -a.x); }
        public Vector3 At(float s, float right, float up = 0f) => Middle(s) + Right(s) * right + Vector3.up * up;
        /// <summary>One over the radius; positive in a right turn.</summary>
        public float Bend(float s) => _bend[(Mathf.FloorToInt(s / Step) % _bend.Count + _bend.Count) % _bend.Count];

        /// <summary>How near a place is to the middle of the course.</summary>
        public float Distance(Vector3 at)
        {
            float best = 9999f;
            for (int i = 0; i < _points.Count; i += 3) best = Mathf.Min(best, new Vector2(at.x - _points[i].x, at.z - _points[i].z).magnitude);
            return best;
        }

        // ---------- What stands round it ----------

        public void Build(Transform root)
        {
            var red = Outdoor.Paint(new Color(0.93f, 0.3f, 0.2f), 0.6f);
            var yellow = Outdoor.Paint(new Color(1f, 0.8f, 0.2f), 0.6f);
            var white = Outdoor.Paint(new Color(0.96f, 0.96f, 0.94f), 0.5f);
            var wood = Outdoor.Paint(new Color(0.55f, 0.4f, 0.26f), 0.2f);
            // Buoys along both edges, closer together in the bends.
            foreach (float side in new[] { -1f, 1f })
                for (float s = 4f; s < Length - 4f; s += Mathf.Abs(Bend(s)) > 0.012f ? 8f : 15f)
                {
                    bool inside = Mathf.Sign(Bend(s)) == side && Mathf.Abs(Bend(s)) > 0.012f;
                    var buoy = new GameObject("Buoy").transform;
                    buoy.SetParent(root, false);
                    buoy.position = At(s, side * (HalfWidth + 0.7f), 0.1f);
                    Outdoor.Solid("Float", Neon.Sphere, inside ? red : yellow, buoy, new Vector3(0f, 0.2f, 0f), new Vector3(0.95f, 0.8f, 0.95f));
                    Outdoor.Solid("Top", Outdoor.Cone, inside ? red : yellow, buoy, new Vector3(0f, 0.45f, 0f), new Vector3(0.7f, 0.85f, 0.7f));
                    Outdoor.Solid("Ring", Neon.Cylinder, white, buoy, new Vector3(0f, 0.55f, 0f), new Vector3(0.68f, 0.06f, 0.68f), null, false);
                }

            // The start: an arch over the water between two rafts.
            Vector3 start = At(0f, 0f);
            Vector3 right = Right(0f);
            var turn = Quaternion.LookRotation(Along(0f));
            foreach (float side in new[] { -1f, 1f })
                Outdoor.Solid("Arch Post", Neon.Cylinder, red, root, start + right * side * (HalfWidth + 1.4f) + Vector3.up * 3f, new Vector3(0.7f, 3f, 0.7f));
            Outdoor.Solid("Arch", Neon.Cube, red, root, start + Vector3.up * 6.2f, new Vector3(HalfWidth * 2f + 4f, 1.7f, 0.5f), turn);
            var sign = Outdoor.Solid("Sign", Neon.Quad, Outdoor.Paint(new Color(0.06f, 0.4f, 0.42f), 0.3f), root, start + Vector3.up * 6.2f - Along(0f) * 0.27f, new Vector3(HalfWidth * 2f + 2f, 1.3f, 1f), turn, false);
            Arena.Label(sign.transform, "POKRET ARENA  ·  START I CILJ", UI.Look.Heavy, 0.085f, new Color(1f, 0.92f, 0.7f));

            Island(root, new Vector3(50f, 0f, 58f), 33f, 6.5f, 1);
            Island(root, new Vector3(143f, 0f, 66f), 21f, 4.5f, 2);
            Island(root, new Vector3(62f, 0f, 4f), 17f, 3.5f, 3);
            Island(root, new Vector3(-34f, 0f, 118f), 20f, 5f, 4);
            Lighthouse(root, new Vector3(-34f, 4.2f, 118f), white, red);

            // A pier with people beside the start.
            for (int block = 0; block < 2; block++)
            {
                float x = -HalfWidth - 8f, z = 6f + block * 24f;
                Outdoor.Solid("Pier", Neon.Cube, wood, root, new Vector3(x - 2.5f, 0.55f, z + 9f), new Vector3(8f, 0.25f, 20f));
                for (int k = 0; k < 5; k++) foreach (float side in new[] { -1f, 1f })
                    Outdoor.Solid("Pile", Neon.Cylinder, wood, root, new Vector3(x - 2.5f + side * 3.7f, 0f, z + k * 4.5f), new Vector3(0.35f, 0.8f, 0.35f), null, false);
                var crowd = new Crowd(31 + block);
                var facing = Quaternion.LookRotation(Vector3.right);
                for (int row = 0; row < 4; row++)
                {
                    Outdoor.Solid("Bench", Neon.Cube, white, root, new Vector3(x - 0.4f - row * 1.4f, 0.9f + row * 0.45f, z + 9f), new Vector3(0.9f, 0.45f + row * 0.9f, 19f), null, false);
                    for (int k = 0; k < 30; k++)
                        if ((k * 7 + row * 3 + block) % 5 != 0) crowd.Add(new Vector3(x - 0.4f - row * 1.4f, 1.15f + row * 0.9f, z + k * 0.62f), facing, row > 1);
                }
                crowd.Make(root);
            }
            // Boats at anchor away from the course.
            var random = new System.Random(4);
            for (int i = 0, made = 0; i < 80 && made < 9; i++)
            {
                var at = new Vector3((float)random.NextDouble() * 260f - 70f, 0f, (float)random.NextDouble() * 320f - 110f);
                if (Distance(at) < 24f || (at - new Vector3(50f, 0f, 58f)).magnitude < 44f || (at - new Vector3(143f, 0f, 66f)).magnitude < 30f || (at - new Vector3(-34f, 0f, 118f)).magnitude < 30f) continue;
                Sail(root, at, (float)random.NextDouble() * 360f, white, made % 3 == 0 ? red : made % 3 == 1 ? yellow : white, wood);
                made++;
            }
            StaticBatchingUtility.Combine(root.gameObject);
        }

        static void Island(Transform root, Vector3 at, float radius, float height, int seed)
        {
            var random = new System.Random(seed * 31);
            var sand = Outdoor.Paint(new Color(0.9f, 0.8f, 0.58f), 0.05f);
            var green = Outdoor.Paint(new Color(0.3f, 0.47f, 0.2f), 0.05f);
            Outdoor.Solid("Sand", Neon.Sphere, sand, root, at + Vector3.down * 0.35f, new Vector3(radius * 2f, height * 0.55f, radius * 1.8f), null, false);
            Outdoor.Solid("Grass", Neon.Sphere, green, root, at + Vector3.up * 0.1f, new Vector3(radius * 1.45f, height * 1.7f, radius * 1.25f), null, false);
            for (int i = 0; i < 9; i++)
            {
                float a = i * 0.7f + (float)random.NextDouble() * 0.5f, r = radius * (0.35f + 0.38f * (float)random.NextDouble());
                Vector3 p = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r * 0.9f);
                // The ground's height there: the green dome.
                float inside = 1f - p.x * p.x / (radius * radius * 0.526f) - p.z * p.z / (radius * radius * 0.39f);
                p.y = inside > 0f ? 0.1f + height * 0.85f * Mathf.Sqrt(inside) - 0.3f : 0.3f;
                Outdoor.Palm(root, at + p, 5.5f + (float)random.NextDouble() * 3.5f, 6f + (float)random.NextDouble() * 12f, (float)random.NextDouble() * 360f);
            }
            for (int i = 0; i < 14; i++)
            {
                float a = i * 0.45f + (float)random.NextDouble() * 0.3f, size = 1.2f + (float)random.NextDouble() * 2.6f;
                Outdoor.Solid("Rock", Scenery.Stone(i + seed), Scenery.StoneMaterial, root, at + new Vector3(Mathf.Cos(a) * radius * 0.98f, 0f, Mathf.Sin(a) * radius * 0.88f), new Vector3(size, size * 0.8f, size), Quaternion.Euler(0f, i * 50f, 0f), false);
            }
        }

        static void Lighthouse(Transform root, Vector3 at, Material white, Material red)
        {
            for (int i = 0; i < 5; i++)
                Outdoor.Solid("Tower", Neon.Cylinder, i % 2 == 0 ? white : red, root, at + Vector3.up * (1.6f + i * 3.2f), new Vector3(4.4f - i * 0.45f, 1.6f, 4.4f - i * 0.45f), null, false);
            Outdoor.Solid("Gallery", Neon.Cylinder, red, root, at + Vector3.up * 16.2f, new Vector3(3.6f, 0.2f, 3.6f), null, false);
            Outdoor.Solid("Lamp", Neon.Cylinder, Neon.Glow(new Color(1f, 0.95f, 0.75f)), root, at + Vector3.up * 17.3f, new Vector3(1.7f, 1f, 1.7f), null, false);
            Outdoor.Solid("Roof", Outdoor.Cone, red, root, at + Vector3.up * 18.3f, new Vector3(2.8f, 1.6f, 2.8f), null, false);
        }

        static void Sail(Transform root, Vector3 at, float turn, Material hull, Material sail, Material wood)
        {
            var boat = new GameObject("Sailing Boat").transform;
            boat.SetParent(root, false);
            boat.SetPositionAndRotation(at, Quaternion.Euler(0f, turn, 0f));
            Outdoor.Solid("Hull", Neon.Sphere, hull, boat, new Vector3(0f, 0.15f, 0f), new Vector3(2.2f, 1.6f, 7f), null, false);
            Outdoor.Solid("Deck", Neon.Cube, wood, boat, new Vector3(0f, 0.85f, -0.2f), new Vector3(1.3f, 0.12f, 4.4f), null, false);
            Outdoor.Solid("Mast", Neon.Cylinder, wood, boat, new Vector3(0f, 4.8f, 0.6f), new Vector3(0.14f, 4.2f, 0.14f), null, false);
            var cloth = new Mesh { name = "Sail" };
            cloth.vertices = new[] { new Vector3(0f, 1.6f, 0.45f), new Vector3(0f, 8.7f, 0.5f), new Vector3(0.5f, 1.7f, -2.9f), new Vector3(0f, 1.6f, 0.45f), new Vector3(0f, 8.7f, 0.5f), new Vector3(0.5f, 1.7f, -2.9f) };
            cloth.triangles = new[] { 0, 1, 2, 5, 4, 3 };
            cloth.RecalculateNormals();
            Outdoor.Solid("Sail", cloth, sail, boat, Vector3.zero, Vector3.one, null, false);
        }

        // ---------- The craft ----------

        static Mesh _hull;

        /// <summary>A small stand-up water craft pointing along +z, 2.4 m long; the rider stands at the back.</summary>
        public static Transform Craft(Transform root, Color colour)
        {
            var craft = new GameObject("Craft").transform;
            craft.SetParent(root, false);
            var paint = Outdoor.Paint(colour, 0.85f);
            var white = Outdoor.Paint(new Color(0.96f, 0.96f, 0.96f), 0.8f);
            var black = Outdoor.Paint(new Color(0.09f, 0.1f, 0.12f), 0.4f);
            if (_hull == null) _hull = MakeHull();
            Outdoor.Solid("Hull", _hull, white, craft, Vector3.zero, Vector3.one);
            Outdoor.Solid("Bonnet", Neon.Sphere, paint, craft, new Vector3(0f, 0.42f, 0.62f), new Vector3(0.66f, 0.5f, 1.35f));
            Outdoor.Solid("Tray", Neon.Cube, black, craft, new Vector3(0f, 0.3f, -0.62f), new Vector3(0.56f, 0.06f, 1.05f));
            foreach (float side in new[] { -1f, 1f }) Outdoor.Solid("Rail", Neon.Cube, paint, craft, new Vector3(side * 0.35f, 0.38f, -0.55f), new Vector3(0.12f, 0.2f, 1.25f));
            Outdoor.Solid("Stem", Neon.Cube, paint, craft, new Vector3(0f, 0.78f, 0.36f), new Vector3(0.1f, 0.78f, 0.12f), Quaternion.Euler(-22f, 0f, 0f));
            Outdoor.Solid("Bar", Neon.Cylinder, black, craft, new Vector3(0f, 1.13f, 0.2f), new Vector3(0.045f, 0.34f, 0.045f), Quaternion.Euler(0f, 0f, 90f));
            return craft;
        }

        static Mesh MakeHull()
        {
            // Sections from the stern to the bow: half width, height of the deck, depth of the keel.
            var rows = new[] { (-1.2f, 0.4f, 0.32f, -0.12f), (-0.6f, 0.43f, 0.33f, -0.18f), (0f, 0.43f, 0.36f, -0.2f), (0.6f, 0.36f, 0.42f, -0.14f), (1.05f, 0.2f, 0.47f, 0.02f), (1.28f, 0.04f, 0.5f, 0.3f) };
            var points = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var (z, half, top, keel) in rows)
                points.AddRange(new[] { new Vector3(-half, top, z), new Vector3(-half * 0.95f, (top + keel) * 0.4f, z), new Vector3(0f, keel, z), new Vector3(half * 0.95f, (top + keel) * 0.4f, z), new Vector3(half, top, z) });
            for (int r = 0; r + 1 < rows.Length; r++)
                for (int k = 0; k < 5; k++)
                {
                    int a = r * 5 + k, b = r * 5 + (k + 1) % 5, c = a + 5, d = b + 5;
                    triangles.AddRange(new[] { a, b, c, b, d, c });
                }
            triangles.AddRange(new[] { 0, 4, 1, 1, 4, 3, 1, 3, 2 });
            // Flat faces, seen from both sides: no smoothing over the hard edges.
            var flat = new List<Vector3>();
            for (int i = 0; i < triangles.Count; i += 3)
            {
                flat.AddRange(new[] { points[triangles[i]], points[triangles[i + 1]], points[triangles[i + 2]] });
                flat.AddRange(new[] { points[triangles[i]], points[triangles[i + 2]], points[triangles[i + 1]] });
            }
            var order = new int[flat.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            var mesh = new Mesh { name = "Craft Hull" };
            mesh.SetVertices(flat);
            mesh.SetTriangles(order, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
