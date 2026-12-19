using System.Collections.Generic;
using PokretArena.Game;
using PokretArena.Pose;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PokretArena.UI
{
    /// <summary>
    /// A pointer that follows the player's raised hand. Holding it still on a button for a moment presses it,
    /// so the phone under the TV never has to be touched.
    /// </summary>
    public sealed class HandCursor : MonoBehaviour
    {
        const float DwellTime = 1.1f, Cooldown = 0.9f;

        public static HandCursor Instance { get; private set; }

        /// <summary>Shows the pointer and lets it press buttons.</summary>
        public bool Active { get; set; } = true;
        /// <summary>For tests without a player: a point on the screen, 0..1 from the bottom left.</summary>
        public Vector2? SimulatedPoint { get; set; }

        readonly List<RaycastResult> _hits = new List<RaycastResult>();
        RectTransform _cursor;
        Image _fill, _dot;
        Vector2 _position;
        Button _hovered;
        float _dwell, _cooldownUntil, _seenUntil;
        bool _placed;
        OneEuroFilter _filter;
        float _lastHandTime;
        int _wrist = -1;

        void Awake()
        {
            Instance = this;
            var canvas = UiKit.Canvas("Hand Cursor", 100, transform);
            _cursor = new GameObject("Cursor", typeof(RectTransform)).GetComponent<RectTransform>();
            _cursor.SetParent(canvas.transform, false);
            UiKit.Place(_cursor, Vector2.zero, Vector2.zero, new Vector2(120f, 120f));

            var back = UiKit.Panel(_cursor, "Ring", new Color(0f, 0f, 0f, 0.35f), false);
            back.sprite = UiKit.Ring;
            UiKit.Fill(back.rectTransform);
            _fill = UiKit.Panel(_cursor, "Progress", UiKit.Lime, false);
            _fill.sprite = UiKit.Ring;
            _fill.type = Image.Type.Filled;
            _fill.fillMethod = Image.FillMethod.Radial360;
            _fill.fillOrigin = (int)Image.Origin360.Top;
            _fill.fillAmount = 0f;
            UiKit.Fill(_fill.rectTransform);
            _dot = UiKit.Panel(_cursor, "Hand", Color.white, false);
            _dot.sprite = UiKit.Circle;
            UiKit.Place(_dot.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(56f, 56f));
            _cursor.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            var canvasRect = (RectTransform)_cursor.parent;
            Vector2? target = Active ? FindHand() : null;
            if (target.HasValue)
            {
                Vector2 screen = Magnet(Vector2.Scale(target.Value, new Vector2(Screen.width, Screen.height)));
                _position = _placed ? Vector2.Lerp(_position, screen, 1f - Mathf.Exp(-Time.unscaledDeltaTime / 0.03f)) : screen;
                _placed = true;
                _seenUntil = Time.unscaledTime + 0.4f;
            }

            bool visible = Active && _placed && Time.unscaledTime < _seenUntil;
            _cursor.gameObject.SetActive(visible);
            var hand = HandPose.Instance;
            if (hand != null)
            {
                hand.Wanted = visible;
                hand.Wrist = _wrist;
            }
            bool fist = hand != null && hand.Current == HandPose.State.Fist;
            bool click = hand != null && hand.TakeClick();
            if (!visible)
            {
                Hover(null);
                return;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, _position, null, out var local);
            _cursor.anchoredPosition = local + canvasRect.rect.size * 0.5f;

            Hover(Time.unscaledTime < _cooldownUntil ? null : ButtonAt(_position));
            // Closing the open hand presses the button under the pointer at once; holding still presses it too.
            if (click && _hovered == null && Time.unscaledTime >= _cooldownUntil) Hover(ButtonAt(_position));
            if (_hovered != null)
            {
                _dwell += Time.unscaledDeltaTime;
                if (_dwell >= HoldTime || click)
                {
                    var pressed = _hovered;
                    Hover(null);
                    _cooldownUntil = Time.unscaledTime + Cooldown;
                    Sfx.Play(Sfx.Click, 0.8f);
                    pressed.onClick.Invoke();
                }
            }
            _fill.fillAmount = _hovered != null ? _dwell / HoldTime : 0f;
            // The button grows a little while it fills, so the player sees it is about to be pressed.
            if (_hovered != null) _hovered.transform.localScale = Vector3.one * (1.05f + 0.06f * Mathf.Clamp01(_dwell / HoldTime));
            _dot.color = fist ? new Color(1f, 0.55f, 0.2f) : _hovered != null ? UiKit.Lime : Color.white;
            // An open hand shows a big dot, a closed one a small one.
            _dot.rectTransform.sizeDelta = Vector2.one * (fist ? 36f : 56f);
            _cursor.localScale = Vector3.one * (_hovered != null ? 1.1f : 1f);
        }

        Button[] _buttons = new Button[0];
        float _nextScan;
        readonly Vector3[] _corners = new Vector3[4];

        /// <summary>Pulls the pointer towards the nearest button, so a shaky hand still lands on it.</summary>
        Vector2 Magnet(Vector2 screen)
        {
            if (Time.unscaledTime > _nextScan)
            {
                _buttons = FindObjectsByType<Button>(FindObjectsSortMode.None);
                _nextScan = Time.unscaledTime + 0.5f;
            }
            float reach = 120f * Screen.height / 1080f, best = reach;
            Vector2 centre = screen;
            bool found = false;
            foreach (var button in _buttons)
            {
                if (button == null || !button.isActiveAndEnabled || !button.IsInteractable()) continue;
                ((RectTransform)button.transform).GetWorldCorners(_corners);
                // The game screens are overlays, where world corners are screen points.
                var rect = Rect.MinMaxRect(_corners[0].x, _corners[0].y, _corners[2].x, _corners[2].y);
                float dx = Mathf.Max(rect.xMin - screen.x, 0f, screen.x - rect.xMax), dy = Mathf.Max(rect.yMin - screen.y, 0f, screen.y - rect.yMax);
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                if (distance < best)
                {
                    best = distance;
                    centre = rect.center;
                    found = true;
                }
            }
            if (!found) return screen;
            float pull = best <= 0f ? 0.3f : 0.4f * (1f - best / reach);
            return Vector2.Lerp(screen, centre, pull);
        }

        float HoldTime => _hovered != null && _hovered.TryGetComponent(out SlowPress slow) ? slow.seconds : DwellTime;

        void Hover(Button button)
        {
            if (button == _hovered) return;
            if (_hovered != null) _hovered.transform.localScale = Vector3.one;
            _hovered = button;
            _dwell = 0f;
            if (_hovered != null) _hovered.transform.localScale = Vector3.one * 1.06f;
        }

        Button ButtonAt(Vector2 screen)
        {
            var events = EventSystem.current;
            if (events == null) return null;
            _hits.Clear();
            events.RaycastAll(new PointerEventData(events) { position = screen }, _hits);
            foreach (var hit in _hits)
            {
                var button = hit.gameObject.GetComponentInParent<Button>();
                if (button != null && button.IsInteractable()) return button;
            }
            return null;
        }

        /// <summary>The raised hand as a point on the screen, 0..1 from the bottom left, measured against the player's shoulders.</summary>
        Vector2? FindHand()
        {
            if (SimulatedPoint.HasValue) return SimulatedPoint;
            var tracker = PoseTracker.Instance;
            if (tracker == null || !tracker.HasPose || tracker.Simulated) return null;

            var p = tracker.Picture;
            var seen = tracker.Visibility;
            if (Mathf.Min(seen[11], seen[12]) < 0.5f) return null;
            Vector2 shoulders = (p[11] + p[12]) * 0.5f, hips = (p[23] + p[24]) * 0.5f;
            // The torso is the unit: it changes little when the player turns, unlike the width of the shoulders.
            float unit = Mathf.Max(Vector2.Distance(shoulders, hips), Vector2.Distance(p[11], p[12]) * 1.2f, 0.04f);

            // The higher hand counts, if it is above the hips.
            int hand = -1;
            foreach (int wrist in new[] { 15, 16 })
                if (seen[wrist] > 0.5f && p[wrist].y < shoulders.y + unit * 0.8f && (hand < 0 || p[wrist].y < p[hand].y))
                    hand = wrist;
            if (hand < 0) return null;
            _wrist = hand;

            // The picture is seen as in a mirror, so moving the hand to the right moves the pointer to the right.
            // About one torso to either side, and from the waist to above the head, covers the screen.
            float x = 0.5f + (shoulders.x - p[hand].x) / (unit * 2.2f);
            float y = 0.6f + (shoulders.y - p[hand].y) / (unit * 2f);
            float dt = Mathf.Clamp(Time.unscaledTime - _lastHandTime, 0.001f, 0.2f);
            _lastHandTime = Time.unscaledTime;
            // Smooth while the hand is still, so the pointer rests on a button; quick when it moves.
            Vector3 smooth = _filter.Filter(new Vector3(Mathf.Clamp01(x), Mathf.Clamp01(y), 0f), dt, 0.8f, 3f);
            return new Vector2(smooth.x, smooth.y);
        }
    }
}
