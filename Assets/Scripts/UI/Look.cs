using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.UI
{
    /// <summary>
    /// The bright, friendly look of the app: colours, fonts, frosted glass panels, pill buttons and line icons,
    /// all made in code. Shapes are drawn from distance functions, so they stay smooth at any size.
    /// </summary>
    public static class Look
    {
        public static readonly Color Teal = Hex(0x1F6B57);
        public static readonly Color TealBright = Hex(0x2BA37F);
        public static readonly Color TealDeep = Hex(0x0E3E33);
        public static readonly Color Orange = Hex(0xF07A4A);
        public static readonly Color Yellow = Hex(0xFFC63D);
        public static readonly Color Mint = Hex(0xE8F5EE);
        public static readonly Color MintDeep = Hex(0xCDEDE0);
        public static readonly Color Sky = Hex(0x7CC8F0);
        public static readonly Color Coral = Hex(0xFF6F61);
        public static readonly Color Berry = Hex(0xE0457B);
        public static readonly Color Violet = Hex(0x8A6CF0);
        public static readonly Color Green = Hex(0x3DBE6A);
        public static readonly Color Ink = Hex(0x123A31);
        /// <summary>The see-through dark teal of the in-game pills.</summary>
        public static readonly Color Hud = new Color(0.05f, 0.24f, 0.2f, 0.78f);
        /// <summary>The panels over a game, as on a sports broadcast: deep navy, nearly solid.</summary>
        public static readonly Color Broadcast = new Color(0.05f, 0.09f, 0.19f, 0.9f);

        public static Color Hex(int rgb, float alpha = 1f) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);

        static Font _heavy, _bold;
        /// <summary>The heaviest weight, for titles and numbers.</summary>
        public static Font Heavy => _heavy != null ? _heavy : _heavy = Resources.Load<Font>("Fonts/Roboto-Black") ?? UiKit.Font;
        public static Font Bold => _bold != null ? _bold : _bold = Resources.Load<Font>("Fonts/Roboto-Bold") ?? UiKit.Font;

        // ---------- Sprites ----------

        const int RoundSize = 128, RoundRadius = 48;
        static Sprite _round, _shadow, _soft, _gloss;

        /// <summary>A rounded rectangle for sliced images; <see cref="Radius"/> sets the corner size.</summary>
        public static Sprite Round => _round != null ? _round : _round = MakeRound(false);
        /// <summary>A blurred rounded rectangle, for shadows under panels.</summary>
        public static Sprite Shadow => _shadow != null ? _shadow : _shadow = MakeRound(true);
        /// <summary>A round blurred spot, for glows.</summary>
        public static Sprite Soft => _soft != null ? _soft : _soft = Draw(128, p => 0f, p => Mathf.Pow(Mathf.Clamp01(1f - p.magnitude), 2f));
        /// <summary>White at the top fading to nothing, for the shine on panels and buttons.</summary>
        public static Sprite Gloss => _gloss != null ? _gloss : _gloss = MakeGloss();

        /// <summary>Gives a sliced image corners of the given radius in canvas units.</summary>
        public static void Radius(Image image, float radius) => image.pixelsPerUnitMultiplier = RoundRadius / Mathf.Max(radius, 1f);

        static Sprite MakeRound(bool blurred)
        {
            int size = RoundSize;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float radius = RoundRadius, blur = blurred ? 22f : 0.75f, inset = blurred ? 26f : 0f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float r = radius - (blurred ? 6f : 0f);
                    float cx = Mathf.Clamp(x + 0.5f, inset + r, size - inset - r), cy = Mathf.Clamp(y + 0.5f, inset + r, size - inset - r);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy)) - r;
                    float a = blurred ? Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((d + blur * 0.35f) / blur)) : Mathf.Clamp01(0.5f - d / blur);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            texture.SetPixels32(pixels);
            texture.Apply();
            float border = blurred ? size * 0.5f - 1f : radius + 1f;
            return Keep(Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * border));
        }

        static Sprite MakeGloss()
        {
            var texture = new Texture2D(4, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
            {
                float t = y / 63f;
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, t));
                for (int x = 0; x < 4; x++) texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            texture.Apply();
            return Keep(Sprite.Create(texture, new Rect(0, 0, 4, 64), new Vector2(0.5f, 0.5f)));
        }

        /// <summary>A vertical gradient sprite, bottom colour to top colour.</summary>
        public static Sprite Gradient(Color bottom, Color top)
        {
            var texture = new Texture2D(4, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 128; y++)
            {
                var c = Color.Lerp(bottom, top, y / 127f);
                for (int x = 0; x < 4; x++) texture.SetPixel(x, y, c);
            }
            texture.Apply();
            return Keep(Sprite.Create(texture, new Rect(0, 0, 4, 128), new Vector2(0.5f, 0.5f)));
        }

        // ---------- Building blocks ----------

        public static Image Image(Transform parent, string name, Sprite sprite, Color color, bool sliced = false)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            if (sliced) image.type = UnityEngine.UI.Image.Type.Sliced;
            return image;
        }

        /// <summary>A frosted glass panel: a soft shadow, a milky white body, a thin bright edge and a shine at the top.</summary>
        public static Image Glass(Transform parent, string name, float radius = 30f, float opacity = 0.8f)
        {
            var shadow = Image(parent, name + " Shadow", Shadow, new Color(0.05f, 0.25f, 0.2f, 0.22f), true);
            // A thin bright edge just outside the panel, drawn before it.
            var edge = Image(shadow.transform, "Edge", Round, new Color(1f, 1f, 1f, 0.6f), true);
            Radius(edge, radius + 2f);
            UiKit.Fill(edge.rectTransform);
            edge.rectTransform.offsetMin = new Vector2(22f, 28f);
            edge.rectTransform.offsetMax = new Vector2(-22f, -16f);
            var body = Image(shadow.transform, name, Round, new Color(1f, 1f, 1f, opacity), true);
            Radius(body, radius);
            // The shadow sits a little lower than the panel and reaches beyond it.
            var rect = shadow.rectTransform;
            UiKit.Fill(body.rectTransform);
            body.rectTransform.offsetMin = new Vector2(24f, 30f);
            body.rectTransform.offsetMax = new Vector2(-24f, -18f);
            Shine(body.transform, radius, 0.12f);
            body.gameObject.AddComponent<GlassSize>().shadow = rect;
            return body;
        }

        /// <summary>A soft light band over the upper half of a rounded shape.</summary>
        static Image Shine(Transform parent, float radius, float strength)
        {
            var shine = Image(parent, "Shine", Round, new Color(1f, 1f, 1f, strength), true);
            Radius(shine, Mathf.Max(radius - 4f, 4f));
            UiKit.Fill(shine.rectTransform);
            shine.rectTransform.anchorMin = new Vector2(0f, 0.52f);
            shine.rectTransform.offsetMin = new Vector2(5f, 0f);
            shine.rectTransform.offsetMax = new Vector2(-5f, -4f);
            return shine;
        }

        /// <summary>Places a glass panel made by <see cref="Glass"/>: its shadow is the rectangle that moves.</summary>
        public static RectTransform PlaceGlass(Image glass, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var shadow = (RectTransform)glass.transform.parent;
            UiKit.Place(shadow, anchor, position + new Vector2(0f, -6f), size + new Vector2(48f, 48f));
            return glass.rectTransform;
        }

        public static Text Text(Transform parent, string text, int size, Color color, TextAnchor alignment = TextAnchor.MiddleCenter, bool heavy = true)
        {
            var label = UiKit.Label(parent, text, size, color, alignment, false, false);
            label.font = heavy ? Heavy : Bold;
            label.fontStyle = FontStyle.Normal;
            return label;
        }

        /// <summary>A pill button with a gradient, a shine, an optional icon before the text and a soft coloured shadow.</summary>
        public static Button Pill(Transform parent, string text, Color color, UnityEngine.Events.UnityAction onClick, int size = 44, Sprite icon = null, Color? textColor = null)
        {
            var shadow = Image(parent, text + " Shadow", Shadow, new Color(color.r * 0.5f, color.g * 0.5f, color.b * 0.5f, 0.35f), true);
            var body = Image(shadow.transform, text, Round, color, true);
            body.raycastTarget = true;
            UiKit.Fill(body.rectTransform);
            body.rectTransform.offsetMin = new Vector2(24f, 30f);
            body.rectTransform.offsetMax = new Vector2(-24f, -18f);
            // A darker rim at the bottom and a light band at the top make it look pressed out of the screen.
            var rim = Image(body.transform, "Rim", Round, Color.Lerp(color, Color.black, 0.22f), true);
            UiKit.Fill(rim.rectTransform);
            rim.rectTransform.offsetMax = new Vector2(0f, -6f);
            rim.gameObject.AddComponent<PillShape>();
            var face = Image(body.transform, "Face", Round, color, true);
            UiKit.Fill(face.rectTransform);
            face.rectTransform.offsetMin = new Vector2(0f, 6f);
            face.gameObject.AddComponent<PillShape>();
            var shine = Shine(body.transform, 30f, 0.28f);
            shine.gameObject.AddComponent<PillShape>();

            var button = body.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(1.08f, 1.08f, 1.08f);
            colors.pressedColor = new Color(0.88f, 0.88f, 0.88f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.onClick.AddListener(onClick);
            body.gameObject.AddComponent<PillShape>();

            var ink = textColor ?? (color.grayscale > 0.72f ? Ink : Color.white);
            var label = Text(body.transform, text, size, ink);
            UiKit.Fill(label.rectTransform, 6f);
            if (icon != null)
            {
                var mark = Image(body.transform, "Icon", icon, ink);
                mark.rectTransform.anchorMin = mark.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                mark.gameObject.AddComponent<IconBeforeText>().text = label;
                mark.rectTransform.sizeDelta = Vector2.one * size * 1.1f;
            }
            return button;
        }

        /// <summary>Places a button made by <see cref="Pill"/> through its shadow.</summary>
        public static RectTransform PlacePill(Button pill, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var shadow = (RectTransform)pill.transform.parent;
            UiKit.Place(shadow, anchor, position + new Vector2(0f, -6f), size + new Vector2(48f, 48f));
            return (RectTransform)pill.transform;
        }

        /// <summary>A small rounded label with a dark teal see-through back, as used in the games' top bar.</summary>
        /// <summary>
        /// A panel over a game in the broadcast style: angular (two corners cut on the slant), deep navy, with a thin
        /// yellow stripe along its left edge.
        /// </summary>
        public static Image HudPill(Transform parent, string name, float radius = 26f)
        {
            var pill = Image(parent, name, Slant, Broadcast, true);
            Radius(pill, Mathf.Max(radius * 0.8f, 14f));
            var stripe = Image(pill.transform, "Stripe", null, Yellow);
            stripe.raycastTarget = false;
            var r = stripe.rectTransform;
            r.anchorMin = new Vector2(0f, 0.18f);
            r.anchorMax = new Vector2(0f, 0.82f);
            r.pivot = new Vector2(0f, 0.5f);
            r.anchoredPosition = new Vector2(Mathf.Max(radius * 0.35f, 6f), 0f);
            r.sizeDelta = new Vector2(5f, 0f);
            r.localRotation = Quaternion.Euler(0f, 0f, -14f);
            return pill;
        }

        static Sprite _slant;
        /// <summary>A rectangle with its top-left and bottom-right corners cut off on the slant, for sliced images.</summary>
        public static Sprite Slant
        {
            get
            {
                if (_slant != null) return _slant;
                int size = RoundSize;
                float cut = RoundRadius;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f;
                        // Distance inside the two slanted edges (in pixels), smoothed over one pixel.
                        float topLeft = (px + (size - py) - cut) * 0.7071f, bottomRight = ((size - px) + py - cut) * 0.7071f;
                        float a = Mathf.Clamp01(Mathf.Min(topLeft, bottomRight) + 0.5f);
                        pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                    }
                texture.SetPixels32(pixels);
                texture.Apply();
                return _slant = Keep(Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * (cut + 1f)));
            }
        }

        // ---------- Icons ----------

        static readonly Dictionary<string, Sprite> Icons = new Dictionary<string, Sprite>();

        /// <summary>A white line icon by name: play, check, gear, person, help, games, star, camera, tv, left, right,
        /// music, heart, back, close, sound, level, globe, info, people, trophy, bolt.</summary>
        public static Sprite Icon(string name)
        {
            // A sprite from an earlier play session in the editor may be destroyed: then it is drawn again.
            if (Icons.TryGetValue(name, out var sprite) && sprite != null && sprite.texture != null) return sprite;
            const float w = 0.09f; // line width, in the icon's -1..1 units
            Func<Vector2, float> shape = name switch
            {
                "play" => p => Triangle(p, new Vector2(-0.45f, 0.62f), new Vector2(-0.45f, -0.62f), new Vector2(0.65f, 0f)) - 0.06f,
                "check" => p => Mathf.Min(Segment(p, new Vector2(-0.6f, 0f), new Vector2(-0.18f, -0.42f)), Segment(p, new Vector2(-0.18f, -0.42f), new Vector2(0.62f, 0.45f))) - w * 1.4f,
                "gear" => p => Gear(p),
                "person" => p => Mathf.Min(Ring(p - new Vector2(0f, 0.38f), 0.28f, w), Arc(p - new Vector2(0f, -0.7f), 0.62f, w, 0f)),
                "people" => p => Mathf.Min(Mathf.Min(Ring(p - new Vector2(-0.3f, 0.35f), 0.22f, w), Arc(p - new Vector2(-0.3f, -0.6f), 0.48f, w, 0f)),
                    Mathf.Min(Ring(p - new Vector2(0.38f, 0.42f), 0.2f, w), Arc(p - new Vector2(0.4f, -0.45f), 0.42f, w, 0.1f))),
                "help" => p => Mathf.Min(Mathf.Min(Arc(p - new Vector2(0f, 0.3f), 0.32f, w * 1.3f, -0.6f, true), Segment(p, new Vector2(0f, -0.02f), new Vector2(0f, -0.25f)) - w * 1.3f),
                    (p - new Vector2(0f, -0.55f)).magnitude - w * 1.6f),
                "games" => p => Mathf.Min(Mathf.Min(Box(p - new Vector2(-0.38f, 0.38f), 0.26f, 0.12f), Box(p - new Vector2(0.38f, 0.38f), 0.26f, 0.12f)),
                    Mathf.Min(Box(p - new Vector2(-0.38f, -0.38f), 0.26f, 0.12f), (p - new Vector2(0.38f, -0.38f)).magnitude - 0.3f)),
                "star" => p => Star(p, 0.85f, 0.38f) - 0.04f,
                "camera" => p => Mathf.Min(Mathf.Abs(Box(p - new Vector2(0f, -0.08f), 0.75f, 0.12f, 0.5f)) - w, Ring(p - new Vector2(0f, -0.08f), 0.26f, w)),
                "tv" => p => Mathf.Min(Mathf.Abs(Box(p - new Vector2(0f, 0.1f), 0.8f, 0.1f, 0.5f)) - w, Segment(p, new Vector2(-0.35f, -0.72f), new Vector2(0.35f, -0.72f)) - w),
                "left" => p => Chevron(new Vector2(-p.x, p.y)),
                "right" => p => Chevron(p),
                "back" => p => Mathf.Min(Chevron(new Vector2(-p.x - 0.25f, p.y)), Segment(p, new Vector2(-0.55f, 0f), new Vector2(0.6f, 0f)) - w * 1.3f),
                "close" => p => Mathf.Min(Segment(p, new Vector2(-0.5f, -0.5f), new Vector2(0.5f, 0.5f)), Segment(p, new Vector2(-0.5f, 0.5f), new Vector2(0.5f, -0.5f))) - w * 1.4f,
                "music" => p => Mathf.Min(Mathf.Min(Ellipse(p - new Vector2(-0.4f, -0.5f), 0.26f, 0.2f), Ellipse(p - new Vector2(0.42f, -0.36f), 0.26f, 0.2f)),
                    Mathf.Min(Mathf.Min(Segment(p, new Vector2(-0.18f, -0.5f), new Vector2(-0.18f, 0.6f)), Segment(p, new Vector2(0.64f, -0.36f), new Vector2(0.64f, 0.74f))) - w,
                        Segment(p, new Vector2(-0.18f, 0.6f), new Vector2(0.64f, 0.74f)) - w * 1.6f)),
                "heart" => p => Heart(p),
                "sound" => p => Mathf.Min(Mathf.Min(Triangle(p, new Vector2(-0.15f, 0.6f), new Vector2(-0.15f, -0.6f), new Vector2(-0.62f, 0f)), Box(p - new Vector2(-0.45f, 0f), 0.18f, 0.2f)),
                    Mathf.Min(Arc(p - new Vector2(-0.1f, 0f), 0.38f, w, 0f, false, true), Arc(p - new Vector2(-0.1f, 0f), 0.7f, w, 0f, false, true))),
                "level" => p => Mathf.Min(Mathf.Min(Box(p - new Vector2(-0.5f, -0.5f), 0.13f, 0.05f, 0.25f), Box(p - new Vector2(0f, -0.3f), 0.13f, 0.05f, 0.45f)), Box(p - new Vector2(0.5f, -0.1f), 0.13f, 0.05f, 0.65f)),
                "globe" => p => Mathf.Min(Mathf.Min(Ring(p, 0.75f, w), Mathf.Abs(Ellipse(p, 0.32f, 0.75f)) - w), Mathf.Min(Segment(p, new Vector2(-0.72f, 0f), new Vector2(0.72f, 0f)), Segment(p, new Vector2(0f, -0.72f), new Vector2(0f, 0.72f))) - w),
                "info" => p => Mathf.Min(Ring(p, 0.78f, w), Mathf.Min(Segment(p, new Vector2(0f, -0.4f), new Vector2(0f, 0.08f)) - w * 1.3f, (p - new Vector2(0f, 0.36f)).magnitude - w * 1.6f)),
                "trophy" => p => Mathf.Min(Mathf.Min(Box(p - new Vector2(0f, 0.32f), 0.42f, 0.38f, 0.32f), Box(p - new Vector2(0f, -0.72f), 0.4f, 0.08f, 0.04f)),
                    Mathf.Min(Segment(p, new Vector2(0f, -0.1f), new Vector2(0f, -0.66f)) - w * 1.2f, Mathf.Min(Ring(p - new Vector2(-0.5f, 0.38f), 0.2f, w), Ring(p - new Vector2(0.5f, 0.38f), 0.2f, w)))),
                "bolt" => p => Mathf.Min(Triangle(p, new Vector2(0.25f, 0.85f), new Vector2(-0.45f, -0.08f), new Vector2(0.1f, -0.08f)), Triangle(p, new Vector2(-0.1f, 0.12f), new Vector2(0.45f, 0.12f), new Vector2(-0.25f, -0.85f))),
                // The pointer: an open hand with spread fingers, and the same hand closed.
                "hand" => p => Mathf.Min(Box(p - new Vector2(0.04f, -0.38f), 0.38f, 0.22f, 0.36f), Mathf.Min(
                    Mathf.Min(Segment(p, new Vector2(-0.2f, -0.2f), new Vector2(-0.34f, 0.5f)), Segment(p, new Vector2(-0.02f, -0.1f), new Vector2(-0.06f, 0.72f))) - 0.1f,
                    Mathf.Min(Mathf.Min(Segment(p, new Vector2(0.16f, -0.1f), new Vector2(0.22f, 0.64f)), Segment(p, new Vector2(0.32f, -0.2f), new Vector2(0.48f, 0.4f))) - 0.095f,
                        Segment(p, new Vector2(-0.24f, -0.5f), new Vector2(-0.66f, -0.06f)) - 0.11f))),
                "fist" => p => Mathf.Min(Mathf.Max(Box(p - new Vector2(0.02f, -0.12f), 0.52f, 0.22f, 0.44f),
                    -Mathf.Min(Mathf.Min(Segment(p, new Vector2(-0.24f, 0.02f), new Vector2(-0.24f, 0.4f)), Segment(p, new Vector2(0.02f, 0.02f), new Vector2(0.02f, 0.4f))),
                        Mathf.Min(Segment(p, new Vector2(0.28f, 0.02f), new Vector2(0.28f, 0.4f)), Segment(p, new Vector2(-0.5f, -0.06f), new Vector2(0.16f, -0.06f)))) + 0.035f),
                    Box(p - new Vector2(0.04f, -0.7f), 0.3f, 0.08f, 0.16f)),
                _ => p => p.magnitude - 0.5f,
            };
            sprite = Draw(128, shape, null);
            sprite.name = name;
            Icons[name] = sprite;
            return sprite;
        }

        /// <summary>Draws a shape given by its signed distance (negative inside) in -1..1 units, or a free alpha function.</summary>
        public static Sprite Draw(int size, Func<Vector2, float> distance, Func<Vector2, float> alpha)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float pixel = 2f / size;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                    float a = alpha != null ? alpha(p) : Mathf.Clamp01(0.5f - distance(p) / pixel);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
                }
            texture.SetPixels32(pixels);
            texture.Apply(true);
            return Keep(Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f)));
        }

        /// <summary>Keeps a sprite made in code, and its texture, when a new scene is loaded.</summary>
        public static Sprite Keep(Sprite sprite)
        {
            sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            sprite.texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return sprite;
        }

        public static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Vector2.Dot(ab, ab));
            return (p - a - ab * t).magnitude;
        }

        public static float Ring(Vector2 p, float radius, float width) => Mathf.Abs(p.magnitude - radius) - width;

        /// <summary>The upper half of a ring (for shoulders), or from an angle, as a stroke.</summary>
        static float Arc(Vector2 p, float radius, float width, float cut, bool question = false, bool right = false)
        {
            float ring = Ring(p, radius, width);
            if (question)
            {
                // A ring open at the lower left: the top of a question mark.
                float angle = Mathf.Atan2(p.y, p.x);
                if (angle < -Mathf.PI * 0.5f || (angle < 0f && angle > -0.2f && false)) return 9f;
                if (angle < -1.2f && angle > -Mathf.PI) return 9f;
                return ring;
            }
            if (right) return p.x > Mathf.Abs(p.y) * 0.9f ? ring : 9f;
            return p.y > cut ? ring : Mathf.Max(ring, 9f);
        }

        public static float Box(Vector2 p, float halfWidth, float corner, float halfHeight = -1f)
        {
            if (halfHeight < 0f) halfHeight = halfWidth;
            Vector2 q = new Vector2(Mathf.Abs(p.x) - halfWidth + corner, Mathf.Abs(p.y) - halfHeight + corner);
            return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - corner;
        }

        public static float Ellipse(Vector2 p, float a, float b) => (new Vector2(p.x / a, p.y / b).magnitude - 1f) * Mathf.Min(a, b);

        public static float Triangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d = Mathf.Min(Segment(p, a, b), Mathf.Min(Segment(p, b, c), Segment(p, c, a)));
            float s1 = Cross(b - a, p - a), s2 = Cross(c - b, p - b), s3 = Cross(a - c, p - c);
            bool inside = (s1 >= 0 && s2 >= 0 && s3 >= 0) || (s1 <= 0 && s2 <= 0 && s3 <= 0);
            return inside ? -d : d;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static float Chevron(Vector2 p) => Mathf.Min(Segment(p, new Vector2(-0.2f, 0.55f), new Vector2(0.28f, 0f)), Segment(p, new Vector2(0.28f, 0f), new Vector2(-0.2f, -0.55f))) - 0.13f;

        public static float Star(Vector2 p, float outer, float inner)
        {
            // Inside test by angle: the star's edge radius at this angle.
            float angle = Mathf.Atan2(p.x, p.y);
            float sector = Mathf.PI * 2f / 5f;
            float a = Mathf.Repeat(angle + sector * 0.5f, sector) - sector * 0.5f;
            Vector2 q = new Vector2(Mathf.Abs(a), 0f);
            Vector2 tip = new Vector2(0f, outer), valley = new Vector2(Mathf.Sin(sector * 0.5f) * inner, Mathf.Cos(sector * 0.5f) * inner);
            Vector2 local = new Vector2(Mathf.Sin(Mathf.Abs(a)), Mathf.Cos(Mathf.Abs(a))) * p.magnitude;
            float edge = Segment(local, tip, valley);
            return Cross(valley - tip, local - tip) < 0f ? -edge : edge;
        }

        static float Gear(Vector2 p)
        {
            float angle = Mathf.Atan2(p.y, p.x);
            float teeth = Mathf.Clamp(Mathf.Cos(angle * 8f) * 3f, -1f, 1f) * 0.5f + 0.5f;
            float outer = p.magnitude - (0.6f + teeth * 0.2f);
            return Mathf.Max(outer, -(p.magnitude - 0.26f));
        }

        static float Heart(Vector2 p)
        {
            p = new Vector2(Mathf.Abs(p.x), p.y + 0.15f);
            float lobe = (p - new Vector2(0.32f, 0.28f)).magnitude - 0.36f;
            float point = Triangle(p, new Vector2(0f, -0.72f), new Vector2(0.64f, 0.18f), new Vector2(0f, 0.3f));
            return Mathf.Min(lobe, point);
        }
    }

    /// <summary>Keeps a pill button's corners fully round whatever its height.</summary>
    [ExecuteAlways]
    public sealed class PillShape : MonoBehaviour
    {
        Image _image;
        float _height = -1f;

        void LateUpdate()
        {
            if (_image == null) _image = GetComponent<Image>();
            float height = ((RectTransform)transform).rect.height;
            if (Mathf.Approximately(height, _height)) return;
            _height = height;
            Look.Radius(_image, height * 0.5f);
        }
    }

    /// <summary>Keeps an icon just left of its label's text.</summary>
    public sealed class IconBeforeText : MonoBehaviour
    {
        public Text text;
        float _width = -1f;

        void LateUpdate()
        {
            if (text == null || Mathf.Approximately(text.preferredWidth, _width)) return;
            _width = text.preferredWidth;
            var rect = (RectTransform)transform;
            float gap = rect.sizeDelta.x * 0.35f;
            float total = _width + rect.sizeDelta.x + gap;
            rect.anchoredPosition = new Vector2(-total * 0.5f + rect.sizeDelta.x * 0.5f, 0f);
            text.rectTransform.anchoredPosition = new Vector2((rect.sizeDelta.x + gap) * 0.5f, 0f);
        }
    }

    /// <summary>Marks a glass panel; the shadow is its parent.</summary>
    public sealed class GlassSize : MonoBehaviour
    {
        public RectTransform shadow;
    }
}
