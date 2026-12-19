using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PokretArena.UI
{
    /// <summary>
    /// Builds the game's screens from code: canvases, panels, labels and big buttons in one style.
    /// Buttons work by touch and with the <see cref="HandCursor"/>.
    /// </summary>
    public static class UiKit
    {
        public static readonly Color Navy = new Color(0.03f, 0.06f, 0.15f, 0.9f);
        public static readonly Color NavyLight = new Color(0.08f, 0.13f, 0.28f, 0.92f);
        public static readonly Color Lime = new Color(0.78f, 0.93f, 0.12f);
        public static readonly Color Red = new Color(0.9f, 0.14f, 0.2f);
        public static readonly Color Sky = new Color(0.3f, 0.7f, 1f);
        public static readonly Color Ink = new Color(0.03f, 0.05f, 0.12f);

        static Font _font;
        static Sprite _rounded, _circle, _ring;

        public static Font Font => _font != null ? _font : _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        /// <summary>A rounded rectangle that stretches without distorting its corners.</summary>
        public static Sprite Rounded => _rounded != null ? _rounded : _rounded = MakeRounded();
        public static Sprite Circle => _circle != null ? _circle : _circle = MakeCircle(128, 0f);
        public static Sprite Ring => _ring != null ? _ring : _ring = MakeCircle(128, 0.78f);

        public static Canvas Canvas(string name, int order, Transform parent = null)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (parent != null) go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            EnsureEventSystem();
            return canvas;
        }

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null || Object.FindAnyObjectByType<EventSystem>() != null) return;
            new GameObject("Event System", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        /// <summary>Places a rectangle: anchor and pivot at the same point of the parent, then moved and sized.</summary>
        public static RectTransform Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        public static RectTransform Fill(RectTransform rect, float margin = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.one * margin;
            rect.offsetMax = Vector2.one * -margin;
            return rect;
        }

        public static Image Panel(Transform parent, string name, Color color, bool rounded = true)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color;
            if (rounded)
            {
                image.sprite = Rounded;
                image.type = Image.Type.Sliced;
            }
            image.raycastTarget = false;
            return image;
        }

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor alignment = TextAnchor.MiddleCenter, bool bold = true, bool shadow = true)
        {
            var label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(parent, false);
            label.font = Font;
            label.text = text;
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.color = color;
            label.alignment = alignment;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            if (shadow)
            {
                var outline = label.gameObject.AddComponent<Shadow>();
                outline.effectColor = new Color(0f, 0f, 0f, 0.55f);
                outline.effectDistance = new Vector2(2f, -3f);
            }
            return label;
        }

        /// <summary>A big button with a label. <paramref name="caption"/> is shown under the main text when given.</summary>
        public static Button Button(Transform parent, string text, Color color, UnityAction onClick, int size = 46, string caption = null)
        {
            var image = Panel(parent, text, color);
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(1.12f, 1.12f, 1.12f);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.onClick.AddListener(onClick);

            bool dark = color.grayscale > 0.55f;
            var label = Label(image.transform, text, size, dark ? Ink : Color.white, TextAnchor.MiddleCenter, true, !dark);
            Fill(label.rectTransform, 12f);
            if (caption != null)
            {
                label.rectTransform.offsetMin = new Vector2(16f, 50f);
                var small = Label(image.transform, caption, Mathf.RoundToInt(size * 0.5f), dark ? Ink : new Color(1f, 1f, 1f, 0.85f), TextAnchor.LowerCenter, false, false);
                Fill(small.rectTransform, 18f);
            }
            return button;
        }

        public static void SetText(Button button, string text) => button.GetComponentInChildren<Text>().text = text;

        static Sprite MakeRounded()
        {
            const int size = 96, radius = 36;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // Distance to the rounded corner's centre; the inside is filled with soft edges.
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius), cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(radius - distance + 0.5f)));
                }
            texture.Apply();
            return Look.Keep(Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * (radius + 2)));
        }

        static Sprite MakeCircle(int size, float hole)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float radius = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(radius, radius));
                    float alpha = Mathf.Clamp01(radius - distance);
                    if (hole > 0f) alpha *= Mathf.Clamp01(distance - radius * hole);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            texture.Apply();
            return Look.Keep(Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f)));
        }
    }
}
