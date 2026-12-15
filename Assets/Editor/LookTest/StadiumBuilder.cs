using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PokretArena.EditorTools
{
    /// <summary>
    /// Builds a football stadium from code. The goal line runs along x at z = 0 and the pitch extends
    /// towards -z. Everything that does not move is merged into a few meshes.
    /// </summary>
    static class StadiumBuilder
    {
        const float PitchHalfWidth = 34f, PitchLength = 105f, GoalHalfWidth = 3.66f, GoalHeight = 2.44f, GoalDepth = 2f;
        const string TextureFolder = "Assets/Textures/LookTest";

        /// <summary>Colours of the static meshes. Each one is a cell of a small palette texture.</summary>
        enum Swatch { Concrete, DarkConcrete, SeatBlue, SeatNavy, Steel, White, Dark, Skin1, Skin2, Skin3, Hair1, Hair2, Red, Orange, Yellow, Green, Cyan, Blue, Purple, Grey }

        static readonly Color32[] SwatchColors =
        {
            new Color32(150, 156, 168, 255), new Color32(74, 82, 98, 255), new Color32(30, 92, 200, 255), new Color32(20, 48, 120, 255),
            new Color32(196, 204, 216, 255), new Color32(240, 243, 248, 255), new Color32(26, 30, 40, 255), new Color32(236, 188, 152, 255),
            new Color32(198, 138, 98, 255), new Color32(118, 76, 52, 255), new Color32(52, 34, 24, 255), new Color32(150, 104, 50, 255),
            new Color32(220, 40, 48, 255), new Color32(248, 128, 36, 255), new Color32(250, 208, 52, 255), new Color32(48, 170, 92, 255),
            new Color32(40, 190, 224, 255), new Color32(44, 96, 214, 255), new Color32(140, 70, 190, 255), new Color32(128, 136, 150, 255),
        };

        // Mostly the home team's red and white, so the crowd reads as supporters.
        static readonly Swatch[] Shirts = { Swatch.Red, Swatch.Red, Swatch.Red, Swatch.Red, Swatch.Red, Swatch.White, Swatch.White, Swatch.White, Swatch.White, Swatch.Dark, Swatch.Grey, Swatch.Blue, Swatch.Yellow, Swatch.Orange };

        public static void Build(string materialFolder, string meshFolder)
        {
            var root = new GameObject("Stadium").transform;
            Directory(TextureFolder);
            var lit = new MaterialSource(materialFolder);

            BuildPitch(root, lit, meshFolder);
            BuildGoal(root, lit, meshFolder);

            var palette = lit.Get("Palette", Color.white, 0.15f, PaletteTexture());
            var stands = new MeshWriter();
            var crowd = new MeshWriter();
            var random = new System.Random(7);
            // Behind the goal, then both long sides, then the far end.
            AddStand(stands, crowd, random, new Vector3(0f, 0f, 9f), Quaternion.identity, 92f, 20);
            AddStand(stands, crowd, random, new Vector3(43f, 0f, -48f), Quaternion.Euler(0f, 90f, 0f), 112f, 20);
            AddStand(stands, crowd, random, new Vector3(-43f, 0f, -48f), Quaternion.Euler(0f, -90f, 0f), 112f, 20);
            AddStand(stands, crowd, random, new Vector3(0f, 0f, -114f), Quaternion.Euler(0f, 180f, 0f), 92f, 14);
            AddFloodlights(stands, root, lit);
            stands.Create(root, "Stands", palette, meshFolder);
            crowd.Create(root, "Crowd", palette, meshFolder);

            BuildBoards(root, lit, meshFolder);
        }

        static void BuildPitch(Transform root, MaterialSource lit, string meshFolder)
        {
            var grass = GrassTexture();
            var light = lit.Get("Grass Light", new Color(0.66f, 0.78f, 0.5f), 0.05f, grass);
            var dark = lit.Get("Grass Dark", new Color(0.5f, 0.65f, 0.4f), 0.05f, grass);
            var writers = new[] { new MeshWriter(), new MeshWriter() };
            const float stripe = 5.5f, tile = 2.5f;
            int index = 0;
            for (float z = 11f; z > -120f; z -= stripe, index++)
                writers[index & 1].AddQuad(
                    new Vector3(-46f, 0f, z - stripe), new Vector3(-46f, 0f, z), new Vector3(46f, 0f, z), new Vector3(46f, 0f, z - stripe),
                    new Rect(0f, 0f, 92f / tile, stripe / tile));
            writers[0].Create(root, "Grass Light", light, meshFolder);
            writers[1].Create(root, "Grass Dark", dark, meshFolder);

            var lines = new MeshWriter();
            const float w = 0.12f;
            void Line(float x0, float z0, float x1, float z1)
            {
                // Lines lie along an axis, so a rectangle grown by half the line width is enough.
                float minX = Mathf.Min(x0, x1) - w / 2f, maxX = Mathf.Max(x0, x1) + w / 2f;
                float minZ = Mathf.Min(z0, z1) - w / 2f, maxZ = Mathf.Max(z0, z1) + w / 2f;
                lines.AddQuad(new Vector3(minX, 0.012f, minZ), new Vector3(minX, 0.012f, maxZ), new Vector3(maxX, 0.012f, maxZ), new Vector3(maxX, 0.012f, minZ), new Rect(0f, 0f, 1f, 1f));
            }
            void Arc(Vector3 centre, float radius, float from, float to)
            {
                int steps = Mathf.CeilToInt((to - from) / 4f);
                for (int i = 0; i < steps; i++)
                {
                    Vector3 a = Quaternion.Euler(0f, Mathf.Lerp(from, to, (float)i / steps), 0f) * Vector3.forward;
                    Vector3 b = Quaternion.Euler(0f, Mathf.Lerp(from, to, (i + 1f) / steps), 0f) * Vector3.forward;
                    Vector3 up = Vector3.up * 0.012f;
                    lines.AddQuad(centre + a * (radius - w / 2f) + up, centre + a * (radius + w / 2f) + up, centre + b * (radius + w / 2f) + up, centre + b * (radius - w / 2f) + up, new Rect(0f, 0f, 1f, 1f));
                }
            }
            void Box(float halfWidth, float depth, float goalLine, float direction)
            {
                Line(-halfWidth, goalLine, -halfWidth, goalLine + direction * depth);
                Line(halfWidth, goalLine, halfWidth, goalLine + direction * depth);
                Line(-halfWidth, goalLine + direction * depth, halfWidth, goalLine + direction * depth);
            }
            Line(-PitchHalfWidth, 0f, PitchHalfWidth, 0f);
            Line(-PitchHalfWidth, -PitchLength, PitchHalfWidth, -PitchLength);
            Line(-PitchHalfWidth, 0f, -PitchHalfWidth, -PitchLength);
            Line(PitchHalfWidth, 0f, PitchHalfWidth, -PitchLength);
            Line(-PitchHalfWidth, -PitchLength / 2f, PitchHalfWidth, -PitchLength / 2f);
            Arc(new Vector3(0f, 0f, -PitchLength / 2f), 9.15f, 0f, 360f);
            Box(20.16f, 16.5f, 0f, -1f);
            Box(9.16f, 5.5f, 0f, -1f);
            Box(20.16f, 16.5f, -PitchLength, 1f);
            Box(9.16f, 5.5f, -PitchLength, 1f);
            Arc(new Vector3(0f, 0f, -11f), 9.15f, 127f, 233f);
            Arc(new Vector3(0f, 0f, -11f), 0.05f, 0f, 360f);
            lines.Create(root, "Lines", lit.Get("Line Paint", new Color(0.95f, 0.97f, 0.95f), 0.1f), meshFolder).shadowCastingMode = ShadowCastingMode.Off;
        }

        static void BuildGoal(Transform root, MaterialSource lit, string meshFolder)
        {
            var goal = new GameObject("Goal").transform;
            goal.SetParent(root, false);
            var white = lit.Get("Goal Frame", new Color(0.96f, 0.97f, 1f), 0.7f);
            void Pole(Vector3 from, Vector3 to, float radius)
            {
                var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.DestroyImmediate(pole.GetComponent<Collider>());
                pole.name = "Pole";
                pole.transform.SetParent(goal, false);
                pole.transform.SetPositionAndRotation((from + to) / 2f, Quaternion.FromToRotation(Vector3.up, to - from));
                pole.transform.localScale = new Vector3(radius * 2f, (to - from).magnitude / 2f, radius * 2f);
                pole.GetComponent<Renderer>().sharedMaterial = white;
            }
            const float x = GoalHalfWidth + 0.06f, y = GoalHeight + 0.06f, back = GoalDepth, topBack = 0.9f;
            Pole(new Vector3(-x, 0f, 0f), new Vector3(-x, y + 0.06f, 0f), 0.06f);
            Pole(new Vector3(x, 0f, 0f), new Vector3(x, y + 0.06f, 0f), 0.06f);
            Pole(new Vector3(-x, y, 0f), new Vector3(x, y, 0f), 0.06f);
            Pole(new Vector3(-x, 0.03f, back), new Vector3(x, 0.03f, back), 0.03f);
            foreach (float side in new[] { -x, x })
            {
                Pole(new Vector3(side, y, 0f), new Vector3(side, y, topBack), 0.025f);
                Pole(new Vector3(side, y, topBack), new Vector3(side, 0.03f, back), 0.025f);
                Pole(new Vector3(side, 0.03f, 0f), new Vector3(side, 0.03f, back), 0.025f);
            }

            var net = new MeshWriter();
            const float cell = 0.13f;
            float slope = Mathf.Sqrt(y * y + (back - topBack) * (back - topBack));
            net.AddQuad(new Vector3(-x, y, 0f), new Vector3(-x, y, topBack), new Vector3(x, y, topBack), new Vector3(x, y, 0f), new Rect(0f, 0f, 2f * x / cell, topBack / cell));
            net.AddQuad(new Vector3(-x, 0f, back), new Vector3(-x, y, topBack), new Vector3(x, y, topBack), new Vector3(x, 0f, back), new Rect(0f, 0f, 2f * x / cell, slope / cell));
            foreach (float side in new[] { -x, x })
            {
                // A panel with a slanted back edge. The texture is projected from the side to keep the cells square.
                var corners = new[] { new Vector3(side, 0f, 0f), new Vector3(side, y, 0f), new Vector3(side, y, topBack), new Vector3(side, 0f, back) };
                net.AddPolygon(corners, corner => new Vector2(corner.z / cell, corner.y / cell));
            }
            var material = lit.Get("Net", Color.white, 0.1f, NetTexture());
            MakeTransparent(material);
            material.SetFloat("_Cull", (float)CullMode.Off);
            net.Create(goal, "Net", material, meshFolder).shadowCastingMode = ShadowCastingMode.Off;
        }

        static void MakeTransparent(Material material)
        {
            material.SetFloat("_Surface", 1f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
        }

        /// <summary>A stand with rows rising away from the pitch. Locally the pitch is at -z.</summary>
        static void AddStand(MeshWriter stands, MeshWriter crowd, System.Random random, Vector3 position, Quaternion rotation, float length, int rows)
        {
            const float baseHeight = 1.6f, rise = 0.46f, depth = 0.85f, spacing = 0.62f;
            var place = Matrix4x4.TRS(position, rotation, Vector3.one);
            float half = length / 2f;
            stands.AddBox(place, new Vector3(0f, baseHeight / 2f, 0.15f), new Vector3(length, baseHeight, 0.3f), Swatch.DarkConcrete);

            for (int row = 0; row < rows; row++)
            {
                // A wider gangway halfway up splits the stand into two tiers.
                float tier = row >= rows / 2 ? 1f : 0f;
                float y = baseHeight + row * rise + tier * 1.3f, z = 0.3f + row * depth + tier * 1.4f;
                stands.AddBox(place, new Vector3(0f, y / 2f, z + depth / 2f), new Vector3(length, y, depth), Swatch.Concrete);
                if (tier > 0f && row == rows / 2)
                    stands.AddBox(place, new Vector3(0f, y - 0.1f, z - 0.06f), new Vector3(length, 1.5f, 0.12f), Swatch.SeatNavy);

                for (float x = -half + 0.5f; x < half - 0.4f; x += spacing)
                {
                    if (Mathf.Repeat(x + 1000f, 14f) < 1.3f) continue; // Stairs
                    var seat = row % 4 < 2 ? Swatch.SeatBlue : Swatch.SeatNavy;
                    stands.AddBox(place, new Vector3(x, y + 0.32f, z + 0.62f), new Vector3(0.46f, 0.5f, 0.06f), seat, true);
                    if (random.NextDouble() < 0.1) continue;
                    AddSpectator(crowd, random, place, new Vector3(x, y, z + 0.4f));
                }
            }

            float top = baseHeight + rows * rise + 1.3f, rear = 0.3f + rows * depth + 1.4f;
            stands.AddBox(place, new Vector3(0f, (top + 5f) / 2f, rear + 0.2f), new Vector3(length, top + 5f, 0.4f), Swatch.SeatNavy);
            stands.AddBox(place, new Vector3(0f, top + 5.3f, rear - 6.4f), new Vector3(length + 2f, 0.35f, 14f), Swatch.White);
            stands.AddBox(place, new Vector3(0f, top + 5.25f, rear - 13.5f), new Vector3(length + 2f, 0.9f, 0.25f), Swatch.SeatBlue);
            for (float x = -half + 4f; x < half; x += 12f)
            {
                stands.AddBox(place, new Vector3(x, top + 4.9f, rear - 6.4f), new Vector3(0.3f, 0.6f, 13.4f), Swatch.Steel);
                stands.AddBox(place, new Vector3(x, (top + 5f) / 2f, rear - 0.3f), new Vector3(0.45f, top + 5f, 0.45f), Swatch.Steel);
            }
        }

        static void AddSpectator(MeshWriter crowd, System.Random random, Matrix4x4 place, Vector3 seat)
        {
            float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
            var shirt = Shirts[random.Next(Shirts.Length)];
            var skin = Swatch.Skin1 + random.Next(3);
            bool standing = random.NextDouble() < 0.35;
            float height = standing ? Range(1.0f, 1.2f) : Range(0.72f, 0.85f);
            Vector3 foot = seat + new Vector3(Range(-0.06f, 0.06f), standing ? 0.3f : 0.25f, Range(-0.05f, 0.05f));
            float shoulder = height * 0.72f;
            crowd.AddColumn(place, foot, foot + Vector3.up * shoulder, 0.19f, 0.21f, shirt);
            Vector3 head = foot + Vector3.up * (shoulder + 0.17f);
            crowd.AddBlob(place, head, 0.135f, skin, random.NextDouble() < 0.25 ? shirt : Swatch.Hair1 + random.Next(2));
            if (!standing || random.NextDouble() < 0.4) return;
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 from = foot + new Vector3(0.2f * side, shoulder * 0.92f, 0f);
                crowd.AddColumn(place, from, from + new Vector3(Range(0.05f, 0.22f) * side, Range(0.45f, 0.6f), -0.1f), 0.05f, 0.045f, skin, 4);
            }
        }

        static void AddFloodlights(MeshWriter stands, Transform root, MaterialSource lit)
        {
            var glow = lit.Get("Floodlight", Color.white, 0.5f, null, new Color(3.2f, 3.1f, 2.8f));
            foreach (var corner in new[] { new Vector3(-52f, 0f, 18f), new Vector3(52f, 0f, 18f), new Vector3(-52f, 0f, -118f), new Vector3(52f, 0f, -118f) })
            {
                var place = Matrix4x4.TRS(corner, Quaternion.LookRotation(new Vector3(0f, 0f, -50f) - corner), Vector3.one);
                stands.AddBox(place, new Vector3(0f, 16f, 0f), new Vector3(1f, 32f, 1f), Swatch.Steel);
                stands.AddBox(place, new Vector3(0f, 34f, 0f), new Vector3(9.4f, 6f, 0.6f), Swatch.Dark);
                for (int row = 0; row < 3; row++)
                    for (int column = 0; column < 5; column++)
                    {
                        var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        Object.DestroyImmediate(lamp.GetComponent<Collider>());
                        lamp.name = "Lamp";
                        lamp.transform.SetParent(root, false);
                        lamp.transform.SetPositionAndRotation(place.MultiplyPoint(new Vector3((column - 2) * 1.8f, 32.2f + row * 1.8f, 0.35f)), place.rotation);
                        lamp.transform.localScale = new Vector3(1.4f, 1.4f, 0.3f);
                        var renderer = lamp.GetComponent<Renderer>();
                        renderer.sharedMaterial = glow;
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                    }
            }
        }

        static void BuildBoards(Transform root, MaterialSource lit, string meshFolder)
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TextureFolder + "/AdBoards.png");
            var material = lit.Get("Ad Boards", new Color(0.55f, 0.55f, 0.55f), 0.5f, texture, new Color(0.6f, 0.6f, 0.6f));
            material.SetTexture("_EmissionMap", texture);
            var boards = new MeshWriter();
            const float width = 8f, height = 1f;
            int index = 0;
            void Row(Vector3 start, Vector3 direction, int count)
            {
                for (int i = 0; i < count; i++, index++)
                {
                    Vector3 a = start + direction * (i * width) + Vector3.up * 0.08f, b = a + direction * (width - 0.04f);
                    var uv = new Rect(0f, 0.75f - index % 4 * 0.25f, 1f, 0.25f);
                    boards.AddQuad(a, a + Vector3.up * height, b + Vector3.up * height, b, uv);
                }
            }
            // Seen from the pitch, text runs from left to right.
            Row(new Vector3(-36f, 0f, 5.5f), Vector3.right, 9);
            Row(new Vector3(38.5f, 0f, 4f), Vector3.back, 14);
            Row(new Vector3(-38.5f, 0f, -108f), Vector3.forward, 14);
            boards.Create(root, "Ad Boards", material, meshFolder);
        }

        static Texture2D PaletteTexture()
        {
            var texture = new Texture2D(32, 1, TextureFormat.RGBA32, false);
            var pixels = new Color32[32];
            SwatchColors.CopyTo(pixels, 0);
            texture.SetPixels32(pixels);
            return SaveTexture(texture, "Palette", importer =>
            {
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.wrapMode = TextureWrapMode.Clamp;
            });
        }

        /// <summary>A tile of short blades of grass, drawn back to front in varying greens.</summary>
        static Texture2D GrassTexture()
        {
            const int size = 1024;
            var random = new System.Random(3);
            var pixels = new Color[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color(0.2f, 0.36f, 0.12f);
            for (int blade = 0; blade < 60000; blade++)
            {
                float x = (float)random.NextDouble() * size, y = (float)random.NextDouble() * size;
                float lean = (float)random.NextDouble() * 1.4f - 0.7f, shade = (float)random.NextDouble();
                int length = 10 + random.Next(16);
                Color colour = Color.Lerp(new Color(0.3f, 0.5f, 0.16f), new Color(0.62f, 0.82f, 0.36f), shade * shade);
                for (int step = 0; step < length; step++)
                {
                    float along = (float)step / length;
                    int px = ((int)(x + lean * step) % size + size) % size, py = (int)(y + step) % size;
                    Color tone = colour * Mathf.Lerp(0.65f, 1.1f, along);
                    pixels[py * size + px] = tone;
                    if (along < 0.6f) pixels[py * size + (px + 1) % size] = tone * 0.92f;
                }
            }
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false);
            texture.SetPixels(pixels);
            return SaveTexture(texture, "Grass", importer => importer.anisoLevel = 8);
        }

        static Texture2D NetTexture()
        {
            const int size = 64, line = 5;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, x < line || y < line ? 0.95f : 0f));
            return SaveTexture(texture, "Net", importer =>
            {
                importer.alphaIsTransparency = true;
                importer.anisoLevel = 8;
            });
        }

        /// <summary>The classic ball of 12 dark pentagons and 20 white hexagons, mapped by longitude and latitude.</summary>
        public static Texture2D BallTexture()
        {
            float phi = (1f + Mathf.Sqrt(5f)) / 2f;
            var pentagons = new List<Vector3>();
            foreach (float a in new[] { -1f, 1f })
                foreach (float b in new[] { -phi, phi })
                {
                    pentagons.Add(new Vector3(0f, a, b).normalized);
                    pentagons.Add(new Vector3(a, b, 0f).normalized);
                    pentagons.Add(new Vector3(b, 0f, a).normalized);
                }
            var hexagons = new List<Vector3>();
            for (int i = 0; i < 12; i++)
                for (int j = i + 1; j < 12; j++)
                    for (int k = j + 1; k < 12; k++)
                        if (Vector3.Dot(pentagons[i], pentagons[j]) > 0.4f && Vector3.Dot(pentagons[j], pentagons[k]) > 0.4f && Vector3.Dot(pentagons[i], pentagons[k]) > 0.4f)
                            hexagons.Add((pentagons[i] + pentagons[j] + pentagons[k]).normalized);

            const int width = 1024, height = 512;
            // Distances of the two kinds of faces from the centre of a truncated icosahedron.
            const float pentagonDistance = 0.9393f, hexagonDistance = 0.9150f;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float longitude = (x + 0.5f) / width * 2f * Mathf.PI, latitude = ((y + 0.5f) / height - 0.5f) * Mathf.PI;
                    var direction = new Vector3(Mathf.Cos(latitude) * Mathf.Cos(longitude), Mathf.Sin(latitude), Mathf.Cos(latitude) * Mathf.Sin(longitude));
                    float best = 0f, second = 0f;
                    bool dark = false;
                    void Try(float value, bool isDark)
                    {
                        if (value > best) { second = best; best = value; dark = isDark; }
                        else if (value > second) second = value;
                    }
                    foreach (var face in pentagons) Try(Vector3.Dot(direction, face) / pentagonDistance, true);
                    foreach (var face in hexagons) Try(Vector3.Dot(direction, face) / hexagonDistance, false);
                    float seam = Mathf.InverseLerp(0.004f, 0.014f, best - second);
                    Color colour = dark ? new Color(0.06f, 0.07f, 0.1f) : new Color(0.96f, 0.97f, 0.98f);
                    texture.SetPixel(x, y, Color.Lerp(new Color(0.3f, 0.32f, 0.36f), colour, seam));
                }
            return SaveTexture(texture, "Ball", importer => importer.anisoLevel = 4);
        }

        static Texture2D SaveTexture(Texture2D texture, string name, System.Action<TextureImporter> configure)
        {
            Directory(TextureFolder);
            string path = $"{TextureFolder}/{name}.png";
            System.IO.File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            configure(importer);
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void Directory(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            System.IO.Directory.CreateDirectory(path);
            AssetDatabase.Refresh();
        }

        /// <summary>Collects geometry and turns it into one static mesh.</summary>
        sealed class MeshWriter
        {
            readonly List<Vector3> _vertices = new List<Vector3>();
            readonly List<Vector3> _normals = new List<Vector3>();
            readonly List<Vector2> _uvs = new List<Vector2>();
            readonly List<int> _triangles = new List<int>();

            static Vector2 Uv(Swatch swatch) => new Vector2(((int)swatch + 0.5f) / 32f, 0.5f);

            /// <summary>Corners clockwise as seen from the visible side, starting at the bottom left.</summary>
            public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Rect uv)
            {
                int start = _vertices.Count;
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                _vertices.AddRange(new[] { a, b, c, d });
                for (int i = 0; i < 4; i++) _normals.Add(normal);
                _uvs.AddRange(new[] { uv.min, new Vector2(uv.xMin, uv.yMax), uv.max, new Vector2(uv.xMax, uv.yMin) });
                _triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }

            public void AddPolygon(Vector3[] corners, System.Func<Vector3, Vector2> uv)
            {
                int start = _vertices.Count;
                Vector3 normal = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]).normalized;
                foreach (var corner in corners)
                {
                    _vertices.Add(corner);
                    _normals.Add(normal);
                    _uvs.Add(uv(corner));
                }
                for (int i = 2; i < corners.Length; i++) _triangles.AddRange(new[] { start, start + i - 1, start + i });
            }

            public void AddBox(Matrix4x4 place, Vector3 centre, Vector3 size, Swatch swatch, bool frontAndTopOnly = false)
            {
                Vector3 h = size / 2f;
                Vector3 P(float x, float y, float z) => place.MultiplyPoint3x4(centre + new Vector3(x * h.x, y * h.y, z * h.z));
                var uv = new Rect(Uv(swatch), Vector2.zero);
                AddQuad(P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1), uv);
                AddQuad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), uv);
                if (frontAndTopOnly) return;
                AddQuad(P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), P(-1, -1, 1), uv);
                AddQuad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), uv);
                AddQuad(P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1), uv);
                AddQuad(P(-1, -1, 1), P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), uv);
            }

            /// <summary>A round column with soft shading and a slightly domed top.</summary>
            public void AddColumn(Matrix4x4 place, Vector3 from, Vector3 to, float bottomRadius, float topRadius, Swatch swatch, int sides = 6)
            {
                int start = _vertices.Count;
                Vector3 axis = (to - from).normalized;
                Vector3 right = Vector3.Cross(axis, Vector3.forward).normalized, forward = Vector3.Cross(right, axis);
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * 2f * Mathf.PI / sides;
                    Vector3 side = right * Mathf.Cos(angle) + forward * (Mathf.Sin(angle) * 0.75f);
                    Add(place, from + side * bottomRadius, side, swatch);
                    Add(place, to + side * topRadius, side + axis * 0.6f, swatch);
                }
                Add(place, to + axis * (topRadius * 0.35f), axis, swatch);
                for (int i = 0; i < sides; i++)
                {
                    int a = start + i * 2, b = start + (i + 1) % sides * 2, top = start + sides * 2;
                    _triangles.AddRange(new[] { a, a + 1, b + 1, a, b + 1, b, a + 1, top, b + 1 });
                }
                FixWinding(start, place.MultiplyPoint3x4((from + to) / 2f), sides * 9);
            }

            /// <summary>A low-detail head: the top half in the hair colour and the bottom half in the skin colour.</summary>
            public void AddBlob(Matrix4x4 place, Vector3 centre, float radius, Swatch skin, Swatch hair)
            {
                int start = _vertices.Count;
                const int sides = 6;
                void Cap(Swatch swatch, float edge, float pole, float tip)
                {
                    int first = _vertices.Count;
                    for (int i = 0; i < sides; i++)
                    {
                        float angle = i * 2f * Mathf.PI / sides;
                        var side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                        Add(place, centre + side * radius + Vector3.up * edge, side, swatch);
                        Add(place, centre + side * (radius * 0.72f) + Vector3.up * pole, side + Vector3.up * Mathf.Sign(pole), swatch);
                    }
                    Add(place, centre + Vector3.up * tip, Vector3.up * Mathf.Sign(tip), swatch);
                    for (int i = 0; i < sides; i++)
                    {
                        int a = first + i * 2, b = first + (i + 1) % sides * 2, top = first + sides * 2;
                        _triangles.AddRange(new[] { a, a + 1, b + 1, a, b + 1, b, a + 1, top, b + 1 });
                    }
                }
                Cap(skin, radius * 0.25f, -radius * 0.75f, -radius * 1.1f);
                Cap(hair, radius * 0.25f, radius * 0.85f, radius * 1.15f);
                FixWinding(start, place.MultiplyPoint3x4(centre), sides * 9 * 2);
            }

            void Add(Matrix4x4 place, Vector3 position, Vector3 normal, Swatch swatch)
            {
                _vertices.Add(place.MultiplyPoint3x4(position));
                _normals.Add(place.MultiplyVector(normal).normalized);
                _uvs.Add(Uv(swatch));
            }

            /// <summary>Turns the last triangles so that they face away from the centre of their convex shape.</summary>
            void FixWinding(int firstVertex, Vector3 centre, int indexCount)
            {
                for (int i = _triangles.Count - indexCount; i < _triangles.Count; i += 3)
                {
                    Vector3 a = _vertices[_triangles[i]], b = _vertices[_triangles[i + 1]], c = _vertices[_triangles[i + 2]];
                    if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - centre) < 0f)
                        (_triangles[i + 1], _triangles[i + 2]) = (_triangles[i + 2], _triangles[i + 1]);
                }
            }

            public MeshRenderer Create(Transform parent, string name, Material material, string meshFolder)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(_vertices);
                mesh.SetNormals(_normals);
                mesh.SetUVs(0, _uvs);
                mesh.SetTriangles(_triangles, 0);
                MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Medium);
                MeshUtility.Optimize(mesh);
                mesh.RecalculateBounds();
                string path = $"{meshFolder}/{name}.asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(mesh, path);

                var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                part.transform.SetParent(parent, false);
                part.isStatic = true;
                part.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = part.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                return renderer;
            }
        }
    }

    /// <summary>Creates URP Lit materials, or updates them when they exist already.</summary>
    sealed class MaterialSource
    {
        readonly string _folder;

        public MaterialSource(string folder) => _folder = folder;

        public Material Get(string name, Color colour, float smoothness, Texture texture = null, Color? emission = null, Texture normal = null)
        {
            string path = $"{_folder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", colour);
            material.SetFloat("_Smoothness", smoothness);
            material.SetTexture("_BaseMap", texture);
            if (normal != null)
            {
                material.SetTexture("_BumpMap", normal);
                material.EnableKeyword("_NORMALMAP");
            }
            if (emission.HasValue)
            {
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                material.SetColor("_EmissionColor", emission.Value);
                material.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
