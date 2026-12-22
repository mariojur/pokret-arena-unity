using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.UI
{
    /// <summary>
    /// Small bright pictures for the game cards and icons, put together from drawn shapes:
    /// a sky, the ground and the game's things (fruit, gloves, a wall with a hole, a racket...).
    /// </summary>
    public static class GameArt
    {
        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        /// <summary>Fills <paramref name="area"/> with the picture for <paramref name="art"/>.</summary>
        public static void Make(RectTransform area, string art, Color accent, bool withBackground = true)
        {
            // A real picture of the game where one was taken (by the game's test in the editor), filling the area.
            var card = Resources.Load<Texture2D>("Arcade/Cards/" + art);
            if (card != null)
            {
                if (area.GetComponent<RectMask2D>() == null) area.gameObject.AddComponent<RectMask2D>();
                var picture = new GameObject("Picture", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
                picture.transform.SetParent(area, false);
                var image = picture.GetComponent<RawImage>();
                image.texture = card;
                image.raycastTarget = false;
                var fit = picture.GetComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = card.width / (float)card.height;
                return;
            }
            if (withBackground)
            {
                var sky = Look.Image(area, "Sky", Look.Gradient(Color.Lerp(accent, Color.white, 0.55f), Color.Lerp(Look.Sky, Color.white, 0.25f)), Color.white);
                UiKit.Fill(sky.rectTransform);
                var sun = Look.Image(area, "Sun", Look.Soft, new Color(1f, 0.97f, 0.8f, 0.9f));
                Put(sun.rectTransform, new Vector2(0.8f, 0.8f), 0.55f);
            }
            switch (art)
            {
                case "fruit": Fruit(area); break;
                case "box": Gloves(area); break;
                case "wall": Wall(area); break;
                case "dance": Dance(area); break;
                case "tennis": Tennis(area); break;
                case "bubbles": Bubbles(area); break;
                case "sprint": Sprint(area); break;
                case "jump": Jump(area); break;
                case "volley": Volley(area); break;
                case "reflex": Reflex(area); break;
                case "lava": Lava(area); break;
                case "highjump": HighJump(area); break;
                case "hurdles": Hurdles(area); break;
                case "football": Football(area); break;
                case "pingpong": PingPong(area); break;
                case "targets": Targets(area); break;
                case "bowling": Bowling(area); break;
                case "jetski": Jetski(area); break;
                case "climb": Climb(area); break;
                case "lights": Lights(area); break;
                case "course": Course(area); break;
                case "river": River(area); break;
            }
        }

        // ---------- Pictures ----------

        static void Ground(RectTransform area, Color color, float height = 0.26f)
        {
            var ground = Look.Image(area, "Ground", Look.Gradient(Color.Lerp(color, Color.black, 0.1f), Color.Lerp(color, Color.white, 0.15f)), Color.white);
            var rect = ground.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(1f, height);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        static void Fruit(RectTransform area)
        {
            Ground(area, new Color(0.5f, 0.78f, 0.4f));
            // A watermelon slice: green rind, white edge, red flesh and seeds.
            Shape(area, "melon-rind", p => Half(p, 0.95f), new Color(0.2f, 0.6f, 0.25f), new Vector2(0.36f, 0.42f), 0.62f, -18f);
            Shape(area, "melon-white", p => Half(p, 0.82f), new Color(0.92f, 1f, 0.85f), new Vector2(0.36f, 0.42f), 0.62f, -18f);
            Shape(area, "melon-red", p => Half(p, 0.74f), new Color(1f, 0.3f, 0.35f), new Vector2(0.36f, 0.42f), 0.62f, -18f);
            Shape(area, "melon-seeds", p => Seeds(p), new Color(0.15f, 0.1f, 0.1f), new Vector2(0.36f, 0.42f), 0.62f, -18f);
            Shape(area, "orange", p => p.magnitude - 0.9f, new Color(1f, 0.62f, 0.15f), new Vector2(0.72f, 0.5f), 0.36f);
            Shape(area, "orange-leaf", p => Look.Ellipse(p - new Vector2(0.1f, 0f), 0.8f, 0.35f), new Color(0.3f, 0.68f, 0.3f), new Vector2(0.78f, 0.67f), 0.16f, 30f);
            Shape(area, "shine", p => Look.Ellipse(p, 0.6f, 0.3f), new Color(1f, 1f, 1f, 0.5f), new Vector2(0.67f, 0.56f), 0.1f, 40f);
            // The slash.
            Shape(area, "slash", p => Look.Segment(p, new Vector2(-0.9f, -0.5f), new Vector2(0.9f, 0.55f)) - 0.05f * (1.2f - Mathf.Abs(p.x)), new Color(1f, 1f, 1f, 0.9f), new Vector2(0.5f, 0.55f), 0.9f);
        }

        static void Gloves(RectTransform area)
        {
            Ground(area, new Color(0.3f, 0.55f, 0.85f), 0.2f);
            Shape(area, "ring-rope", p => Mathf.Min(Mathf.Abs(p.y - 0.2f), Mathf.Abs(p.y + 0.15f)) - 0.025f, new Color(1f, 1f, 1f, 0.85f), new Vector2(0.5f, 0.38f), 1f);
            foreach (var (x, angle, flip) in new[] { (0.32f, 14f, false), (0.68f, -14f, true) })
            {
                var c = new Vector2(x, 0.5f);
                Shape(area, "glove", Glove, new Color(0.88f, 0.15f, 0.18f), c, 0.42f, angle, flip);
                Shape(area, "glove-light", p => Look.Ellipse(p - new Vector2(-0.15f, 0.35f), 0.35f, 0.18f), new Color(1f, 1f, 1f, 0.35f), c, 0.42f, angle, flip);
                Shape(area, "glove-cuff", p => Look.Box(p - new Vector2(0.05f, -0.68f), 0.42f, 0.1f, 0.16f), Color.white, c, 0.42f, angle, flip);
            }
        }

        static void Wall(RectTransform area)
        {
            Ground(area, new Color(0.95f, 0.85f, 0.65f), 0.22f);
            // A wall with a person-shaped hole; the sky shows through it.
            Shape(area, "wall", p => Mathf.Max(Look.Box(p, 0.82f, 0.06f, 0.78f), -StarFigure(p * 1.15f + new Vector2(0f, 0.05f))), new Color(0.28f, 0.6f, 0.95f), new Vector2(0.5f, 0.5f), 0.8f);
            Shape(area, "wall-bricks", p => Look.Box(p, 0.82f, 0.06f, 0.78f) > 0f || StarFigure(p * 1.15f + new Vector2(0f, 0.05f)) < 0.03f ? 1f : Bricks(p), new Color(0.2f, 0.45f, 0.8f, 0.6f), new Vector2(0.5f, 0.5f), 0.8f);
        }

        static void Dance(RectTransform area)
        {
            Ground(area, new Color(0.95f, 0.6f, 0.75f), 0.2f);
            Shape(area, "note1", Note, Color.white, new Vector2(0.2f, 0.7f), 0.22f, -10f);
            Shape(area, "note2", Note, new Color(1f, 0.9f, 0.4f), new Vector2(0.82f, 0.62f), 0.18f, 12f);
            Figure(area, "dancer", new[] { (-0.1f, 0.55f), (0f, 0.15f) }, new[] { ((0f, 0.42f), (-0.4f, 0.62f), (-0.55f, 0.9f)), ((0f, 0.42f), (0.38f, 0.25f), (0.6f, 0.4f)),
                ((0f, -0.05f), (-0.25f, -0.4f), (-0.3f, -0.85f)), ((0f, -0.05f), (0.28f, -0.4f), (0.5f, -0.75f)) }, new Color(0.25f, 0.2f, 0.45f), new Vector2(0.5f, 0.47f), 0.42f);
        }

        static void Tennis(RectTransform area)
        {
            Ground(area, new Color(0.35f, 0.7f, 0.45f), 0.24f);
            Shape(area, "court-lines", p => Mathf.Min(Mathf.Abs(p.y + 0.2f), Mathf.Abs(Mathf.Abs(p.x) - 0.7f + p.y * 0.3f)) - 0.02f, new Color(1f, 1f, 1f, 0.8f), new Vector2(0.5f, 0.1f), 0.5f);
            Shape(area, "racket", p => Mathf.Min(Look.Ring(new Vector2(p.x, p.y * 0.8f - 0.25f), 0.42f, 0.07f), Look.Segment(p, new Vector2(0f, -0.25f), new Vector2(0f, -0.95f)) - 0.08f), new Color(0.18f, 0.25f, 0.35f), new Vector2(0.42f, 0.5f), 0.55f, 25f);
            Shape(area, "strings", p => Mathf.Max(new Vector2(p.x, p.y * 0.8f - 0.25f).magnitude - 0.38f, Mathf.Min(Mathf.Abs(Mathf.Repeat(p.x + 0.05f, 0.14f) - 0.07f), Mathf.Abs(Mathf.Repeat(p.y, 0.14f) - 0.07f)) - 0.012f),
                new Color(1f, 1f, 1f, 0.8f), new Vector2(0.42f, 0.5f), 0.55f, 25f);
            Shape(area, "ball", p => p.magnitude - 0.9f, new Color(0.85f, 0.95f, 0.2f), new Vector2(0.73f, 0.68f), 0.13f);
            Shape(area, "ball-line", p => Mathf.Abs((p - new Vector2(-1.1f, 0f)).magnitude - 1f) - 0.08f + Mathf.Max(0f, p.magnitude - 0.9f) * 10f, Color.white, new Vector2(0.73f, 0.68f), 0.13f);
        }

        static void Bubbles(RectTransform area)
        {
            Ground(area, new Color(0.96f, 0.86f, 0.66f), 0.2f);
            var spots = new[] { (0.3f, 0.6f, 0.2f), (0.62f, 0.45f, 0.26f), (0.78f, 0.75f, 0.13f), (0.2f, 0.32f, 0.12f), (0.5f, 0.8f, 0.1f) };
            for (int i = 0; i < spots.Length; i++)
            {
                var (x, y, r) = spots[i];
                Shape(area, "bubble-body", p => p.magnitude - 0.92f, new Color(0.75f, 0.9f, 1f, 0.35f), new Vector2(x, y), r);
                Shape(area, "bubble-rim", p => Look.Ring(p, 0.88f, 0.05f), new Color(i % 2 == 0 ? 0.85f : 1f, 0.7f, 1f, 0.95f), new Vector2(x, y), r);
                Shape(area, "bubble-shine", p => Look.Ellipse(p - new Vector2(-0.35f, 0.4f), 0.28f, 0.14f), new Color(1f, 1f, 1f, 0.9f), new Vector2(x, y), r, 35f);
            }
        }

        static void Sprint(RectTransform area)
        {
            Ground(area, new Color(0.85f, 0.35f, 0.28f), 0.34f);
            Shape(area, "lanes", p => Mathf.Abs(Mathf.Repeat(p.x - p.y * 0.6f, 0.5f) - 0.25f) - 0.015f + Mathf.Max(0f, p.y - 0.95f) * 10f, new Color(1f, 1f, 1f, 0.8f), new Vector2(0.5f, 0.17f), 0.5f);
            Figure(area, "runner", new[] { (0.08f, 0.6f), (0f, 0.15f) }, new[] { ((0.02f, 0.42f), (-0.3f, 0.22f), (-0.4f, 0.45f)), ((0.02f, 0.42f), (0.3f, 0.3f), (0.45f, 0.5f)),
                ((0f, -0.05f), (0.35f, -0.25f), (0.25f, -0.65f)), ((0f, -0.05f), (-0.2f, -0.45f), (-0.55f, -0.6f)) }, new Color(0.15f, 0.25f, 0.45f), new Vector2(0.5f, 0.55f), 0.4f, -8f);
            Shape(area, "speed", p => Mathf.Min(Mathf.Min(Look.Segment(p, new Vector2(-0.9f, 0.3f), new Vector2(-0.4f, 0.3f)), Look.Segment(p, new Vector2(-0.95f, 0f), new Vector2(-0.5f, 0f))),
                Look.Segment(p, new Vector2(-0.9f, -0.3f), new Vector2(-0.45f, -0.3f))) - 0.04f, new Color(1f, 1f, 1f, 0.85f), new Vector2(0.32f, 0.58f), 0.3f);
        }

        static void Jump(RectTransform area)
        {
            Ground(area, new Color(0.96f, 0.82f, 0.55f), 0.26f);
            Shape(area, "marks", p => Mathf.Abs(Mathf.Repeat(p.x, 0.4f) - 0.2f) - 0.015f + Mathf.Max(0f, Mathf.Abs(p.y) - 0.3f) * 10f, new Color(1f, 1f, 1f, 0.9f), new Vector2(0.6f, 0.13f), 0.4f);
            Shape(area, "arc", p => Mathf.Abs((p - new Vector2(0f, -0.9f)).magnitude - 1.1f) - 0.025f + Mathf.Max(0f, -p.y - 0.2f) * 10f, new Color(1f, 1f, 1f, 0.7f), new Vector2(0.5f, 0.45f), 0.45f);
            Figure(area, "jumper", new[] { (0.05f, 0.55f), (0f, 0.15f) }, new[] { ((0f, 0.42f), (0.3f, 0.6f), (0.5f, 0.85f)), ((0f, 0.42f), (-0.25f, 0.6f), (-0.4f, 0.85f)),
                ((0f, -0.05f), (0.4f, -0.05f), (0.45f, -0.45f)), ((0f, -0.05f), (0.3f, -0.3f), (0.55f, -0.35f)) }, new Color(0.15f, 0.25f, 0.45f), new Vector2(0.5f, 0.6f), 0.38f, -15f);
        }

        static void Volley(RectTransform area)
        {
            Ground(area, new Color(0.96f, 0.85f, 0.63f), 0.24f);
            Shape(area, "net", p => Mathf.Max(Look.Box(p, 0.95f, 0.02f, 0.18f), -(Mathf.Min(Mathf.Abs(Mathf.Repeat(p.x, 0.1f) - 0.05f), Mathf.Abs(Mathf.Repeat(p.y, 0.1f) - 0.05f)) - 0.012f)) ,
                new Color(1f, 1f, 1f, 0.9f), new Vector2(0.5f, 0.36f), 0.5f);
            Shape(area, "posts", p => Mathf.Min(Look.Box(p - new Vector2(-0.93f, -0.3f), 0.03f, 0.01f, 0.5f), Look.Box(p - new Vector2(0.93f, -0.3f), 0.03f, 0.01f, 0.5f)), new Color(0.3f, 0.3f, 0.35f), new Vector2(0.5f, 0.36f), 0.5f);
            Shape(area, "vball", p => p.magnitude - 0.92f, Color.white, new Vector2(0.55f, 0.68f), 0.2f);
            Shape(area, "vball-lines", p => Mathf.Max(p.magnitude - 0.92f, Mathf.Min(Mathf.Min(Mathf.Abs((p - new Vector2(-0.9f, 0.6f)).magnitude - 1.1f), Mathf.Abs((p - new Vector2(0.9f, 0.7f)).magnitude - 1.1f)),
                Mathf.Abs((p - new Vector2(0f, -1.2f)).magnitude - 1.15f)) - 0.07f), new Color(0.2f, 0.55f, 0.95f), new Vector2(0.55f, 0.68f), 0.2f);
        }

        static readonly Color Ink = new Color(0.15f, 0.25f, 0.45f);

        static void Reflex(RectTransform area)
        {
            Ground(area, new Color(0.5f, 0.78f, 0.4f));
            // A striped bar on two posts and a player ducking under it, with the count above.
            Shape(area, "bar-posts", p => Mathf.Min(Look.Box(p - new Vector2(-0.85f, -0.35f), 0.05f, 0.02f, 0.65f), Look.Box(p - new Vector2(0.85f, -0.35f), 0.05f, 0.02f, 0.65f)), Color.white, new Vector2(0.5f, 0.45f), 0.6f);
            Shape(area, "bar", p => Look.Box(p, 0.95f, 0.05f, 0.13f), new Color(1f, 0.5f, 0.15f), new Vector2(0.5f, 0.66f), 0.6f);
            Shape(area, "bar-stripes", p => Mathf.Max(Look.Box(p, 0.95f, 0.05f, 0.13f), Mathf.Abs(Mathf.Repeat(p.x + p.y, 0.3f) - 0.15f) - 0.06f), Color.white, new Vector2(0.5f, 0.66f), 0.6f);
            Figure(area, "ducker", new[] { (0.2f, 0.1f), (-0.05f, -0.1f) }, new[] { ((0.05f, 0.0f), (0.35f, -0.2f), (0.55f, -0.05f)), ((0.05f, 0.0f), (-0.25f, -0.25f), (-0.3f, -0.5f)),
                ((-0.1f, -0.3f), (0.25f, -0.45f), (0.1f, -0.8f)), ((-0.1f, -0.3f), (-0.35f, -0.55f), (-0.25f, -0.85f)) }, Ink, new Vector2(0.48f, 0.4f), 0.42f);
            Shape(area, "count-3", p => Mathf.Min(Mathf.Abs((p - new Vector2(0f, 0.32f)).magnitude - 0.3f) - 0.09f + Mathf.Max(0f, -p.x - 0.05f) * 9f,
                Mathf.Abs((p - new Vector2(0f, -0.32f)).magnitude - 0.3f) - 0.09f + Mathf.Max(0f, -p.x - 0.05f) * 9f), new Color(1f, 0.4f, 0.3f), new Vector2(0.82f, 0.82f), 0.25f);
        }

        static void Lava(RectTransform area)
        {
            Ground(area, new Color(1f, 0.45f, 0.12f), 0.42f);
            Shape(area, "lava-blobs", p => Mathf.Min(Look.Ellipse(p - new Vector2(-0.6f, 0.1f), 0.25f, 0.08f), Look.Ellipse(p - new Vector2(0.55f, -0.2f), 0.3f, 0.09f)), new Color(1f, 0.8f, 0.3f), new Vector2(0.5f, 0.2f), 0.4f);
            for (int i = 0; i < 3; i++)
                Shape(area, "lava-tile", p => Look.Box(p, 0.9f, 0.15f, 0.35f), new Color(0.6f, 0.57f, 0.53f), new Vector2(0.2f + i * 0.3f, 0.24f + (i == 1 ? 0.06f : 0f)), 0.2f);
            Figure(area, "hopper", new[] { (0.02f, 0.6f), (0f, 0.15f) }, new[] { ((0f, 0.42f), (0.3f, 0.55f), (0.45f, 0.8f)), ((0f, 0.42f), (-0.3f, 0.55f), (-0.45f, 0.8f)),
                ((0f, -0.05f), (0.25f, -0.2f), (0.2f, -0.55f)), ((0f, -0.05f), (-0.2f, -0.35f), (-0.2f, -0.7f)) }, Ink, new Vector2(0.5f, 0.6f), 0.42f);
        }

        static void HighJump(RectTransform area)
        {
            Ground(area, new Color(0.85f, 0.35f, 0.28f), 0.26f);
            Shape(area, "hj-mat", p => Look.Box(p, 0.95f, 0.1f, 0.3f), new Color(0.2f, 0.5f, 0.9f), new Vector2(0.62f, 0.27f), 0.35f);
            Shape(area, "hj-stands", p => Mathf.Min(Look.Box(p - new Vector2(-0.8f, 0f), 0.04f, 0.02f, 0.9f), Look.Box(p - new Vector2(0.8f, 0f), 0.04f, 0.02f, 0.9f)), Color.white, new Vector2(0.55f, 0.48f), 0.55f);
            Shape(area, "hj-bar", p => Look.Box(p, 0.95f, 0.02f, 0.04f), new Color(1f, 0.85f, 0.2f), new Vector2(0.55f, 0.66f), 0.55f);
            Figure(area, "flopper", new[] { (-0.55f, 0.05f), (0.15f, 0.12f) }, new[] { ((-0.3f, 0.1f), (-0.55f, 0.35f), (-0.75f, 0.45f)), ((-0.3f, 0.1f), (-0.5f, -0.2f), (-0.7f, -0.3f)),
                ((0.3f, 0.0f), (0.55f, 0.3f), (0.85f, 0.25f)), ((0.3f, 0.0f), (0.6f, -0.15f), (0.85f, -0.35f)) }, Ink, new Vector2(0.55f, 0.74f), 0.4f, 8f);
        }

        static void Hurdles(RectTransform area)
        {
            Ground(area, new Color(0.85f, 0.35f, 0.28f), 0.3f);
            for (int i = 0; i < 2; i++)
                Shape(area, "hurdle", p => Mathf.Min(Look.Box(p - new Vector2(0f, 0.45f), 0.7f, 0.04f, 0.12f), Mathf.Min(Look.Box(p - new Vector2(-0.6f, -0.1f), 0.05f, 0.02f, 0.55f), Look.Box(p - new Vector2(0.6f, -0.1f), 0.05f, 0.02f, 0.55f))),
                    Color.white, new Vector2(0.3f + i * 0.45f, 0.33f - i * 0.04f), 0.3f - i * 0.05f);
            Figure(area, "hurdler", new[] { (0.12f, 0.6f), (0f, 0.15f) }, new[] { ((0.02f, 0.42f), (0.35f, 0.4f), (0.6f, 0.45f)), ((0.02f, 0.42f), (-0.3f, 0.25f), (-0.5f, 0.1f)),
                ((0f, -0.05f), (0.4f, 0.0f), (0.75f, -0.05f)), ((0f, -0.05f), (-0.3f, -0.2f), (-0.35f, -0.6f)) }, Ink, new Vector2(0.42f, 0.58f), 0.42f);
        }

        static void Football(RectTransform area)
        {
            Ground(area, new Color(0.35f, 0.7f, 0.3f), 0.3f);
            Shape(area, "goal", p => Mathf.Max(Look.Box(p, 0.95f, 0.02f, 0.5f), -Look.Box(p - new Vector2(0f, -0.07f), 0.87f, 0.01f, 0.47f)), Color.white, new Vector2(0.5f, 0.5f), 0.55f);
            Shape(area, "goal-net", p => Mathf.Max(Look.Box(p, 0.87f, 0.01f, 0.43f), -(Mathf.Min(Mathf.Abs(Mathf.Repeat(p.x, 0.12f) - 0.06f), Mathf.Abs(Mathf.Repeat(p.y, 0.12f) - 0.06f)) - 0.01f)), new Color(1f, 1f, 1f, 0.55f), new Vector2(0.5f, 0.47f), 0.5f);
            Shape(area, "fball", p => p.magnitude - 0.92f, Color.white, new Vector2(0.68f, 0.26f), 0.18f);
            Shape(area, "fball-patches", p => Mathf.Max(p.magnitude - 0.92f, Mathf.Min(Look.Star(p, 0.35f, 0.25f), Mathf.Min((p - new Vector2(0.75f, 0.45f)).magnitude - 0.25f, (p - new Vector2(-0.7f, -0.5f)).magnitude - 0.25f))), new Color(0.15f, 0.15f, 0.2f), new Vector2(0.68f, 0.26f), 0.18f);
        }

        static void PingPong(RectTransform area)
        {
            Ground(area, new Color(0.55f, 0.7f, 0.85f), 0.3f);
            Shape(area, "pp-table", p => Look.Box(p, 0.95f, 0.04f, 0.12f), new Color(0.12f, 0.45f, 0.35f), new Vector2(0.5f, 0.36f), 0.6f);
            Shape(area, "pp-line", p => Look.Box(p, 0.95f, 0.01f, 0.012f), Color.white, new Vector2(0.5f, 0.395f), 0.6f);
            Shape(area, "pp-net", p => Look.Box(p, 0.03f, 0.01f, 0.5f), new Color(0.95f, 0.95f, 0.95f), new Vector2(0.5f, 0.45f), 0.18f);
            Shape(area, "pp-paddle", p => Mathf.Min(p.magnitude - 0.6f, Look.Box(p - new Vector2(0f, -0.8f), 0.12f, 0.05f, 0.3f)), new Color(0.85f, 0.2f, 0.2f), new Vector2(0.25f, 0.66f), 0.3f, 25f);
            Shape(area, "pp-ball", p => p.magnitude - 0.9f, Color.white, new Vector2(0.62f, 0.7f), 0.08f);
        }

        static void Climb(RectTransform area)
        {
            Shape(area, "climb-wall", p => Look.Box(p, 0.62f, 0.98f, 0.05f), new Color(0.84f, 0.85f, 0.88f), new Vector2(0.5f, 0.5f), 0.5f);
            var colours = new[] { new Color(0.2f, 0.55f, 0.85f), new Color(1f, 0.78f, 0.18f), new Color(0.95f, 0.4f, 0.3f) };
            for (int i = 0; i < 9; i++)
                Shape(area, "climb-hold", p => Look.Ellipse(p, 0.9f, 0.7f), colours[i % 3], new Vector2(0.34f + (i % 3) * 0.16f + (i / 3 % 2) * 0.05f, 0.18f + (i / 3) * 0.28f + (i % 3) * 0.05f), 0.07f);
            Figure(area, "climb-person", new[] { (0f, 0.55f), (0f, 0.05f) }, new[] { ((0f, 0.4f), (-0.3f, 0.6f), (-0.35f, 0.95f)), ((0f, 0.4f), (0.3f, 0.3f), (0.45f, 0.5f)),
                ((0f, 0.05f), (-0.3f, -0.2f), (-0.35f, -0.55f)), ((0f, 0.05f), (0.3f, -0.35f), (0.3f, -0.7f)) }, Ink, new Vector2(0.52f, 0.5f), 0.36f);
            Shape(area, "climb-bell", p => Mathf.Max(Look.Ellipse(p, 0.8f, 0.9f), -p.y - 0.4f), new Color(1f, 0.78f, 0.18f), new Vector2(0.5f, 0.9f), 0.1f);
        }

        static void Jetski(RectTransform area)
        {
            Ground(area, new Color(0.2f, 0.6f, 0.68f), 0.5f);
            Shape(area, "jetski-wake", p => Mathf.Abs(p.y + p.x * 0.25f) - 0.12f - Mathf.Max(0f, -p.x) * 0.25f, new Color(0.92f, 0.98f, 1f), new Vector2(0.35f, 0.3f), 0.5f);
            Shape(area, "jetski-hull", p => Look.Ellipse(p, 0.95f, 0.28f), Color.white, new Vector2(0.58f, 0.34f), 0.42f);
            Shape(area, "jetski-top", p => Look.Ellipse(p - new Vector2(0.25f, 0.2f), 0.55f, 0.22f), new Color(0.98f, 0.55f, 0.15f), new Vector2(0.58f, 0.34f), 0.42f);
            Figure(area, "jetski-rider", new[] { (0.02f, 0.62f), (-0.08f, 0.1f) }, new[] { ((0f, 0.42f), (0.35f, 0.3f), (0.55f, 0.32f)), ((0f, 0.42f), (0.3f, 0.2f), (0.55f, 0.28f)),
                ((-0.08f, 0.1f), (0.15f, -0.25f), (0f, -0.6f)), ((-0.08f, 0.1f), (-0.25f, -0.3f), (-0.3f, -0.6f)) }, Ink, new Vector2(0.52f, 0.62f), 0.36f);
            Shape(area, "jetski-buoy", p => p.magnitude - 0.9f, new Color(0.95f, 0.3f, 0.22f), new Vector2(0.86f, 0.42f), 0.12f);
        }

        static void Bowling(RectTransform area)
        {
            Ground(area, new Color(0.9f, 0.72f, 0.46f), 0.4f);
            float Pin(Vector2 p) => Mathf.Min(Look.Ellipse(p - new Vector2(0f, -0.35f), 0.36f, 0.55f), Mathf.Min(Look.Box(p - new Vector2(0f, 0.25f), 0.13f, 0.3f, 0.1f), Look.Ellipse(p - new Vector2(0f, 0.62f), 0.2f, 0.24f)));
            foreach (var (x, y) in new[] { (0.5f, 0.66f), (0.66f, 0.66f), (0.82f, 0.66f), (0.58f, 0.6f), (0.74f, 0.6f), (0.66f, 0.54f) })
            {
                Shape(area, "bowling-pin", Pin, new Color(0.98f, 0.97f, 0.93f), new Vector2(x, y), 0.34f);
                Shape(area, "bowling-stripe", p => Look.Box(p - new Vector2(0f, 0.3f), 0.16f, 0.045f, 0.03f), new Color(0.88f, 0.2f, 0.18f), new Vector2(x, y), 0.34f);
            }
            Shape(area, "bowling-ball", p => p.magnitude - 0.92f, new Color(0.18f, 0.42f, 0.8f), new Vector2(0.28f, 0.3f), 0.34f);
            Shape(area, "bowling-holes", p => Mathf.Min((p - new Vector2(-0.1f, 0.35f)).magnitude, Mathf.Min((p - new Vector2(0.2f, 0.4f)).magnitude, (p - new Vector2(0.08f, 0.08f)).magnitude)) - 0.1f, new Color(0.06f, 0.14f, 0.3f), new Vector2(0.28f, 0.3f), 0.34f);
        }

        static void Targets(RectTransform area)
        {
            Ground(area, new Color(0.5f, 0.78f, 0.4f));
            Shape(area, "target-red", p => p.magnitude - 0.95f, new Color(0.95f, 0.3f, 0.25f), new Vector2(0.55f, 0.55f), 0.55f);
            Shape(area, "target-white", p => Mathf.Abs(p.magnitude - 0.55f) - 0.18f, Color.white, new Vector2(0.55f, 0.55f), 0.55f);
            Shape(area, "target-gold", p => p.magnitude - 0.2f, new Color(1f, 0.82f, 0.2f), new Vector2(0.55f, 0.55f), 0.55f);
            Shape(area, "target-ball", p => p.magnitude - 0.9f, new Color(0.25f, 0.55f, 0.95f), new Vector2(0.2f, 0.3f), 0.14f);
        }

        static void Lights(RectTransform area)
        {
            Ground(area, new Color(0.55f, 0.6f, 0.75f), 0.22f);
            var colors = new[] { new Color(1f, 0.82f, 0.2f), new Color(0.3f, 0.75f, 0.95f), new Color(1f, 0.42f, 0.35f), new Color(0.4f, 0.85f, 0.45f) };
            for (int i = 0; i < 4; i++)
                Shape(area, "pad", p => Look.Box(p, 0.8f, 0.3f, 0.8f), colors[i], new Vector2(0.28f + (i % 2) * 0.44f, 0.36f + (i / 2) * 0.32f), 0.26f);
            Shape(area, "pad-hand", p => Mathf.Min(Look.Ellipse(p, 0.45f, 0.55f), Look.Box(p - new Vector2(0f, -0.75f), 0.25f, 0.1f, 0.3f)), Color.white, new Vector2(0.72f, 0.68f), 0.22f);
        }

        static void Course(RectTransform area)
        {
            Ground(area, new Color(0.5f, 0.78f, 0.4f), 0.32f);
            Shape(area, "course-path", p => Mathf.Abs(p.x + p.y * 0.4f) - 0.25f - p.y * 0.2f, new Color(0.9f, 0.75f, 0.5f), new Vector2(0.5f, 0.17f), 0.36f);
            Shape(area, "course-log", p => Look.Box(p, 0.9f, 0.2f, 0.2f), new Color(0.6f, 0.4f, 0.22f), new Vector2(0.62f, 0.3f), 0.3f);
            Shape(area, "course-arch", p => Mathf.Max(Mathf.Abs(p.magnitude - 0.8f) - 0.12f, -p.y - 0.4f), new Color(1f, 0.5f, 0.15f), new Vector2(0.3f, 0.48f), 0.4f);
            Figure(area, "course-runner", new[] { (0.08f, 0.6f), (0f, 0.15f) }, new[] { ((0.02f, 0.42f), (-0.3f, 0.22f), (-0.4f, 0.45f)), ((0.02f, 0.42f), (0.3f, 0.3f), (0.45f, 0.5f)),
                ((0f, -0.05f), (0.35f, -0.25f), (0.25f, -0.65f)), ((0f, -0.05f), (-0.2f, -0.45f), (-0.55f, -0.6f)) }, Ink, new Vector2(0.62f, 0.62f), 0.36f);
        }

        static void River(RectTransform area)
        {
            Ground(area, new Color(0.25f, 0.6f, 0.85f), 0.45f);
            Shape(area, "river-waves", p => Mathf.Abs(p.y - Mathf.Sin(p.x * 9f) * 0.06f) - 0.025f + Mathf.Max(0f, Mathf.Abs(p.x) - 0.9f) * 9f, new Color(1f, 1f, 1f, 0.7f), new Vector2(0.5f, 0.2f), 0.4f);
            Shape(area, "raft", p => Mathf.Max(Look.Box(p, 0.9f, 0.1f, 0.22f), -(Mathf.Abs(Mathf.Repeat(p.x, 0.3f) - 0.15f) - 0.13f)), new Color(0.65f, 0.45f, 0.25f), new Vector2(0.5f, 0.32f), 0.42f);
            Figure(area, "rafter", new[] { (-0.15f, 0.6f), (0f, 0.15f) }, new[] { ((0f, 0.42f), (-0.35f, 0.3f), (-0.5f, 0.05f)), ((0f, 0.42f), (0.3f, 0.3f), (0.45f, 0.05f)),
                ((0f, -0.05f), (-0.15f, -0.4f), (-0.2f, -0.8f)), ((0f, -0.05f), (0.2f, -0.4f), (0.25f, -0.8f)) }, Ink, new Vector2(0.5f, 0.55f), 0.38f, 12f);
        }

        // ---------- Parts ----------

        /// <summary>Draws a shape once (cached by key) and places it: centre in 0..1 of the area, size as a share of the area's height.</summary>
        static Image Shape(RectTransform area, string key, Func<Vector2, float> distance, Color color, Vector2 centre, float size, float angle = 0f, bool flip = false)
        {
            if (!Cache.TryGetValue(key, out var sprite) || sprite == null || sprite.texture == null) Cache[key] = sprite = Look.Draw(160, distance, null);
            var image = Look.Image(area, key, sprite, color);
            Put(image.rectTransform, centre, size);
            image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
            if (flip) image.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
            image.preserveAspect = true;
            return image;
        }

        static void Put(RectTransform rect, Vector2 centre, float size)
        {
            rect.anchorMin = rect.anchorMax = centre;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.gameObject.AddComponent<SquareOfParent>().share = size;
        }

        /// <summary>A stick figure: head and hips, then limbs as shoulder or hip, elbow or knee, hand or foot.</summary>
        static void Figure(RectTransform area, string key, (float, float)[] spine, ((float, float), (float, float), (float, float))[] limbs, Color color, Vector2 centre, float size, float angle = 0f)
        {
            Vector2 V((float, float) v) => new Vector2(v.Item1, v.Item2);
            Shape(area, key, p =>
            {
                float d = (p - V(spine[0])).magnitude - 0.16f;
                d = Mathf.Min(d, Look.Segment(p, V(spine[0]) + new Vector2(0f, -0.15f), V(spine[1]) + new Vector2(0f, -0.2f)) - 0.1f);
                foreach (var (a, b, c) in limbs)
                    d = Mathf.Min(d, Mathf.Min(Look.Segment(p, V(a), V(b)), Look.Segment(p, V(b), V(c))) - 0.07f);
                return d;
            }, color, centre, size, angle);
        }

        static float Half(Vector2 p, float radius) => Mathf.Max(p.magnitude - radius, p.y);

        static float Seeds(Vector2 p)
        {
            float d = 9f;
            for (int i = 0; i < 7; i++)
            {
                float a = Mathf.PI * (1.12f + i * 0.11f);
                var at = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (i % 2 == 0 ? 0.45f : 0.6f);
                d = Mathf.Min(d, Look.Ellipse(p - at, 0.035f, 0.06f));
            }
            return d;
        }

        static float Glove(Vector2 p)
        {
            float fist = Look.Box(p - new Vector2(0f, 0.15f), 0.5f, 0.42f, 0.48f);
            float thumb = Look.Ellipse(p - new Vector2(-0.48f, 0f), 0.18f, 0.3f);
            float wrist = Look.Box(p - new Vector2(0.05f, -0.5f), 0.36f, 0.12f, 0.28f);
            return Mathf.Min(fist, Mathf.Min(thumb, wrist));
        }

        static float StarFigure(Vector2 p)
        {
            float d = (p - new Vector2(0f, 0.55f)).magnitude - 0.16f;
            d = Mathf.Min(d, Look.Segment(p, new Vector2(0f, 0.38f), new Vector2(0f, -0.05f)) - 0.13f);
            d = Mathf.Min(d, Look.Segment(p, new Vector2(0f, 0.32f), new Vector2(-0.55f, 0.65f)) - 0.08f);
            d = Mathf.Min(d, Look.Segment(p, new Vector2(0f, 0.32f), new Vector2(0.55f, 0.65f)) - 0.08f);
            d = Mathf.Min(d, Look.Segment(p, new Vector2(0f, -0.05f), new Vector2(-0.4f, -0.65f)) - 0.09f);
            d = Mathf.Min(d, Look.Segment(p, new Vector2(0f, -0.05f), new Vector2(0.4f, -0.65f)) - 0.09f);
            return d;
        }

        static float Bricks(Vector2 p)
        {
            float row = Mathf.Floor(p.y / 0.2f);
            float x = p.x + (Mathf.Repeat(row, 2f) > 0.5f ? 0.15f : 0f);
            float line = Mathf.Min(Mathf.Abs(Mathf.Repeat(p.y, 0.2f) - 0.1f), Mathf.Abs(Mathf.Repeat(x, 0.3f) - 0.15f) * 1.2f);
            return line - 0.012f;
        }

        static float Note(Vector2 p) =>
            Mathf.Min(Look.Ellipse(p - new Vector2(-0.3f, -0.55f), 0.32f, 0.24f), Mathf.Min(Look.Segment(p, new Vector2(0f, -0.55f), new Vector2(0f, 0.75f)) - 0.08f,
                Look.Segment(p, new Vector2(0f, 0.75f), new Vector2(0.45f, 0.4f)) - 0.1f));
    }

    /// <summary>Keeps a picture part square, sized as a share of its parent's height.</summary>
    public sealed class SquareOfParent : MonoBehaviour
    {
        public float share = 0.5f;
        float _height = -1f;

        void LateUpdate()
        {
            var parent = transform.parent as RectTransform;
            if (parent == null) return;
            float height = parent.rect.height;
            if (Mathf.Approximately(height, _height)) return;
            _height = height;
            ((RectTransform)transform).sizeDelta = Vector2.one * height * share;
        }
    }
}
