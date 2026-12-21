using PokretArena.Pose;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.UI
{
    /// <summary>
    /// The camera picture with both players' skeletons over it, each in their colour, and a label over each head:
    /// "IGRAČ 1" and "IGRAČ 2", with a line under it the owner sets (for example "SPREMAN" or "digni obje ruke").
    /// Used on the calibration screen in the settings and on every game's start card.
    /// </summary>
    public sealed class PlayersView : MonoBehaviour
    {
        public static readonly Color[] Colors = { new Color(0.25f, 0.6f, 0.95f), new Color(1f, 0.5f, 0.4f) };

        static readonly (int, int)[] Skeleton =
        {
            (11, 12), (11, 13), (13, 15), (12, 14), (14, 16), (11, 23), (12, 24), (23, 24), (23, 25), (25, 27), (24, 26), (26, 28), (27, 31), (28, 32),
        };

        /// <summary>For the tracking check: joints coloured by how sure the tracking is, also the unsure ones, and a box around each player.</summary>
        public bool detailed;
        readonly Image[][] _box = new Image[2][];

        RawImage _picture;
        RectTransform _area;
        Text _empty;
        readonly Image[][] _bones = new Image[2][];
        readonly Image[][] _joints = new Image[2][];
        readonly RectTransform[] _labels = new RectTransform[2];
        readonly Text[] _names = new Text[2], _states = new Text[2];
        readonly string[] _stateText = { "", "" };
        readonly Color[] _stateColor = { Color.white, Color.white };

        /// <summary>Makes the view as a rounded dark frame of <paramref name="size"/> in <paramref name="parent"/>; place it with the returned rect.</summary>
        public static PlayersView Create(Transform parent, Vector2 size)
        {
            var frame = Look.Image(parent, "Players View", Look.Round, new Color(0.08f, 0.2f, 0.18f), true);
            Look.Radius(frame, 26f);
            frame.rectTransform.sizeDelta = size;
            frame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var view = frame.gameObject.AddComponent<PlayersView>();
            view.Build();
            return view;
        }

        public RectTransform Rect => (RectTransform)transform;

        void Build()
        {
            _area = new GameObject("Area", typeof(RectTransform)).GetComponent<RectTransform>();
            _area.SetParent(transform, false);
            UiKit.Place(_area, new Vector2(0.5f, 0.5f), Vector2.zero, Rect.sizeDelta);
            _picture = new GameObject("Picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            _picture.transform.SetParent(_area, false);
            _picture.raycastTarget = false;
            UiKit.Fill(_picture.rectTransform);
            _empty = Look.Text(transform, "", 26, new Color(1f, 1f, 1f, 0.7f));
            UiKit.Fill(_empty.rectTransform, 20f);
            for (int p = 0; p < 2; p++)
            {
                _bones[p] = new Image[Skeleton.Length];
                for (int i = 0; i < Skeleton.Length; i++)
                {
                    var bone = Look.Image(_area, "Bone", Look.Round, Colors[p], true);
                    Look.Radius(bone, 4f);
                    bone.rectTransform.pivot = new Vector2(0f, 0.5f);
                    bone.rectTransform.anchorMin = bone.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                    bone.raycastTarget = false;
                    _bones[p][i] = bone;
                }
                _joints[p] = new Image[PoseTracker.LandmarkCount];
                for (int i = 0; i < _joints[p].Length; i++)
                {
                    var joint = Look.Image(_area, "Joint", UiKit.Circle, Color.white);
                    joint.rectTransform.anchorMin = joint.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                    joint.rectTransform.sizeDelta = new Vector2(12f, 12f);
                    joint.raycastTarget = false;
                    _joints[p][i] = joint;
                }
                _box[p] = new Image[4];
                for (int i = 0; i < 4; i++)
                {
                    var side = Look.Image(_area, "Box", null, Colors[p]);
                    side.rectTransform.anchorMin = side.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                    side.raycastTarget = false;
                    side.enabled = false;
                    _box[p][i] = side;
                }
                var label = Look.HudPill(_area, "Label", 22f);
                label.color = new Color(Colors[p].r * 0.55f, Colors[p].g * 0.55f, Colors[p].b * 0.55f, 0.92f);
                label.raycastTarget = false;
                _labels[p] = label.rectTransform;
                _labels[p].anchorMin = _labels[p].anchorMax = new Vector2(0.5f, 0.5f);
                _labels[p].pivot = new Vector2(0.5f, 0f);
                _labels[p].sizeDelta = new Vector2(230f, 78f);
                _names[p] = Look.Text(label.transform, $"IGRAČ {p + 1}", 28, Color.white);
                UiKit.Place(_names[p].rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(220f, 36f));
                _states[p] = Look.Text(label.transform, "", 20, Color.white, TextAnchor.MiddleCenter, false);
                UiKit.Place(_states[p].rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(220f, 30f));
            }
        }

        void Box(int p, bool show, float[] seen, System.Func<int, Vector2> point)
        {
            Vector2 min = Vector2.one * 9999f, max = -min;
            for (int i = 0; show && i < PoseTracker.LandmarkCount; i++)
            {
                if (seen[i] < 0.4f) continue;
                min = Vector2.Min(min, point(i));
                max = Vector2.Max(max, point(i));
            }
            show &= max.x > min.x;
            for (int i = 0; i < 4; i++)
            {
                var side = _box[p][i];
                side.enabled = show;
                if (!show) continue;
                Vector2 from = min - Vector2.one * 14f, to = max + Vector2.one * 14f, middle = (from + to) * 0.5f;
                bool across = i < 2;
                side.rectTransform.anchoredPosition = across ? new Vector2(middle.x, i == 0 ? from.y : to.y) : new Vector2(i == 2 ? from.x : to.x, middle.y);
                side.rectTransform.sizeDelta = across ? new Vector2(to.x - from.x, 4f) : new Vector2(4f, to.y - from.y);
            }
        }

        /// <summary>The small line under a player's label, and its colour.</summary>
        public void SetState(int player, string text, Color color)
        {
            _stateText[player] = text ?? "";
            _stateColor[player] = color;
        }

        void LateUpdate()
        {
            var tracker = PoseTracker.Instance;
            Vector2 frame = Rect.rect.size;
            // The picture fills the frame at its own width over height; without a camera (the test player) a 4:3 area.
            var texture = tracker != null ? tracker.PreviewTexture : null;
            float aspect = texture != null && texture.height > 0 ? texture.width / (float)texture.height : tracker != null && tracker.Simulated ? 4f / 3f : tracker != null ? tracker.PictureAspect : 4f / 3f;
            Vector2 size = aspect >= frame.x / Mathf.Max(frame.y, 1f) ? new Vector2(frame.y * aspect, frame.y) : new Vector2(frame.x, frame.x / aspect);
            _area.sizeDelta = size;
            _picture.enabled = texture != null;
            if (texture != null)
            {
                _picture.texture = texture;
                // Rows are stored top first: flipped up and down. Shown as in a mirror, as the players expect.
                bool mirror = !tracker.SwapSides;
                _picture.uvRect = new Rect(mirror ? 1f : 0f, 1f, mirror ? -1f : 1f, -1f);
            }
            _empty.text = tracker == null ? "Nema kamere" : texture == null && !tracker.Simulated ? "Kamera se pokreće…" : "";

            for (int p = 0; p < 2; p++)
            {
                bool has = tracker != null && (p == 0 ? tracker.HasPose : tracker.HasSecond);
                var picture = tracker == null ? null : p == 0 ? tracker.Picture : tracker.Picture2;
                var seen = tracker == null ? null : p == 0 ? tracker.Visibility : tracker.Visibility2;
                // The joints are already the players' own sides and the picture is a mirror image, so x is turned over.
                Vector2 Point(int i) => new Vector2((0.5f - picture[i].x) * size.x, (0.5f - picture[i].y) * size.y);
                for (int i = 0; i < Skeleton.Length; i++)
                {
                    var (a, b) = Skeleton[i];
                    var bone = _bones[p][i];
                    bool show = has && seen[a] > 0.4f && seen[b] > 0.4f;
                    bone.enabled = show;
                    if (!show) continue;
                    Vector2 pa = Point(a), pb = Point(b);
                    bone.rectTransform.anchoredPosition = pa;
                    bone.rectTransform.sizeDelta = new Vector2((pb - pa).magnitude, 8f);
                    bone.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(pb.y - pa.y, pb.x - pa.x) * Mathf.Rad2Deg);
                }
                for (int i = 0; i < _joints[p].Length; i++)
                {
                    bool show = has && (i == 0 || (i >= 11 && i < 29)) && (seen[i] > 0.4f || detailed);
                    _joints[p][i].enabled = show;
                    if (!show) continue;
                    _joints[p][i].rectTransform.anchoredPosition = Point(i);
                    if (!detailed) continue;
                    _joints[p][i].color = seen[i] > 0.7f ? Look.Green : seen[i] > 0.4f ? Look.Yellow : Look.Hex(0xE5383B);
                    _joints[p][i].rectTransform.sizeDelta = new Vector2(16f, 16f);
                }
                Box(p, has && detailed, seen, Point);
                _labels[p].gameObject.SetActive(has);
                if (!has) continue;
                // Over the head, kept inside the picture.
                Vector2 head = Point(0) + new Vector2(0f, 40f);
                head.x = Mathf.Clamp(head.x, -frame.x * 0.5f + 120f, frame.x * 0.5f - 120f);
                head.y = Mathf.Clamp(head.y, -frame.y * 0.5f + 10f, frame.y * 0.5f - 88f);
                _labels[p].anchoredPosition = head;
                _states[p].text = _stateText[p];
                _states[p].color = _stateColor[p];
            }
        }
    }
}
