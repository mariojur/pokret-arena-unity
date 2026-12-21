using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// A real-size tennis court in the stadium: blue hard court with white lines, green run-off, a net with posts,
    /// an umpire's chair, and stands with people behind both ends, so either player's camera has something to look at.
    /// </summary>
    static class TennisCourt
    {
        const float Doubles = 5.485f;

        public static void Build(Transform root)
        {
            const float middle = TennisAthlete.NetZ, half = TennisAthlete.HalfWidth, length = TennisAthlete.Length;
            var green = Outdoor.Painted(Outdoor.Noise(new Color(0.16f, 0.42f, 0.32f), new Color(0.14f, 0.38f, 0.29f), 0.6f), Color.white, 0.12f, 10f);
            var blue = Outdoor.Painted(Outdoor.Noise(new Color(0.14f, 0.34f, 0.58f), new Color(0.125f, 0.31f, 0.54f), 0.6f), Color.white, 0.14f, 8f);
            Outdoor.Solid("Run-off", Neon.Cube, green, root, new Vector3(0f, -0.02f, middle), new Vector3(16.6f, 0.08f, 48f), null, false);
            Outdoor.Solid("Court", Neon.Cube, blue, root, new Vector3(0f, -0.015f, middle), new Vector3(Doubles * 2f, 0.08f, length), null, false);

            var white = Outdoor.Paint(new Color(0.96f, 0.96f, 0.95f), 0.2f);
            void Line(float x, float z, float wide, float deep) => Outdoor.Solid("Line", Neon.Cube, white, root, new Vector3(x, 0.027f, z), new Vector3(wide, 0.004f, deep), null, false);
            foreach (float s in new[] { -1f, 1f })
            {
                Line(s * half, middle, 0.05f, length);
                Line(s * Doubles, middle, 0.05f, length);
                Line(0f, middle + s * middle, Doubles * 2f, 0.1f);
                Line(0f, middle + s * TennisAthlete.ServiceZ, half * 2f, 0.05f);
                Line(0f, middle + s * (middle - 0.1f), 0.05f, 0.2f);
            }
            Line(0f, middle, 0.05f, TennisAthlete.ServiceZ * 2f);

            // The net, its white band and strap, and the posts.
            var mesh = Neon.Fade(new Color(0.06f, 0.07f, 0.08f, 0.62f), Neon.Grid(90, 9));
            foreach (float turn in new[] { 0f, 180f })
                Outdoor.Solid("Net", Neon.Quad, mesh, root, new Vector3(0f, 0.47f, middle), new Vector3(Doubles * 2f + 1.8f, 0.94f, 1f), Quaternion.Euler(0f, turn, 0f), false);
            Outdoor.Solid("Band", Neon.Cube, white, root, new Vector3(0f, 0.93f, middle), new Vector3(Doubles * 2f + 1.8f, 0.06f, 0.03f), null, false);
            Outdoor.Solid("Strap", Neon.Cube, white, root, new Vector3(0f, 0.46f, middle), new Vector3(0.05f, 0.92f, 0.035f), null, false);
            var steel = Outdoor.Paint(new Color(0.2f, 0.24f, 0.24f), 0.5f);
            foreach (float s in new[] { -1f, 1f })
                Outdoor.Solid("Post", Neon.Cylinder, steel, root, new Vector3(s * (Doubles + 0.92f), 0.53f, middle), new Vector3(0.08f, 0.53f, 0.08f));

            // The umpire's chair.
            var wood = Outdoor.Paint(new Color(0.82f, 0.84f, 0.84f), 0.4f);
            Vector3 chair = new Vector3(-7.4f, 0f, middle);
            foreach (float x in new[] { -0.3f, 0.3f })
                foreach (float z in new[] { -0.32f, 0.32f })
                    Outdoor.Solid("Leg", Neon.Cylinder, wood, root, chair + new Vector3(x, 0.85f, z), new Vector3(0.05f, 0.85f, 0.05f));
            Outdoor.Solid("Seat", Neon.Cube, wood, root, chair + new Vector3(0f, 1.72f, 0f), new Vector3(0.7f, 0.06f, 0.74f));
            Outdoor.Solid("Back", Neon.Cube, wood, root, chair + new Vector3(-0.33f, 2.1f, 0f), new Vector3(0.05f, 0.7f, 0.74f));

            // Behind each baseline: a dark wall with our name, and steps of seats with people.
            var wall = Outdoor.Paint(new Color(0.06f, 0.2f, 0.24f), 0.25f);
            var concrete = Outdoor.Paint(new Color(0.62f, 0.64f, 0.66f), 0.1f);
            for (int end = 0; end < 2; end++)
            {
                float s = end == 0 ? -1f : 1f, z = middle + s * 23.6f;
                Outdoor.Solid("Back Wall", Neon.Cube, wall, root, new Vector3(0f, 1.1f, z), new Vector3(17f, 2.3f, 0.2f), null, false);
                Outdoor.Solid("Wall Rail", Neon.Cube, white, root, new Vector3(0f, 2.28f, z), new Vector3(17f, 0.06f, 0.24f), null, false);
                var facing = Quaternion.Euler(0f, s > 0f ? 180f : 0f, 0f);
                var crowd = new Crowd(31 + end);
                var random = new System.Random(17 + end);
                float full = GraphicsLevel.Level == 0 ? 0.25f : GraphicsLevel.Level == 1 ? 0.5f : 0.75f;
                for (int step = 0; step < 6; step++)
                {
                    float y = 2.1f + step * 0.75f, back = z + s * (0.9f + step * 1f);
                    Outdoor.Solid("Stand", Neon.Cube, concrete, root, new Vector3(0f, y * 0.5f - 0.35f, back), new Vector3(17f, y - 0.1f, 1f), null, false);
                    for (int seat = 0; seat < 26; seat++)
                        if (random.NextDouble() < full) crowd.Add(new Vector3(-8f + seat * 0.64f, y - 0.2f, back), facing, true);
                }
                crowd.Make(root);
                // What is behind the stands stays out of sight.
                Outdoor.Solid("Stand Back", Neon.Cube, wall, root, new Vector3(0f, 4f, z + s * 7f), new Vector3(17f, 8f, 0.3f), null, false);
                Sign("POKRET ARENA", root, new Vector3(0f, 1.2f, z - s * 0.12f), s > 0f ? 0f : 180f);
            }
        }

        static void Sign(string text, Transform root, Vector3 at, float yaw)
        {
            var sign = new GameObject("Sign").AddComponent<TextMesh>();
            sign.transform.SetParent(root, false);
            sign.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            sign.font = UI.Look.Heavy;
            sign.GetComponent<MeshRenderer>().sharedMaterial = sign.font.material;
            sign.text = text;
            sign.fontSize = 90;
            sign.characterSize = 0.13f;
            sign.anchor = TextAnchor.MiddleCenter;
            sign.color = new Color(0.9f, 0.95f, 0.94f);
        }
    }
}
