using System.Collections.Generic;
using PokretArena.Game;
using PokretArena.Pose;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PokretArena.UI
{
    /// <summary>
    /// A pointer that follows the player's raised hand, drawn as an open hand. Closing the hand into a fist is the only
    /// click; holding the hand still does nothing. After every scene change, and whenever the pointer is switched on,
    /// it first waits for an open hand that moves, so a hand left in the air from the game never presses anything.
    /// </summary>
    public sealed class HandCursor : MonoBehaviour
    {
        /// <summary>The right hand's box beside the shoulder, in torso lengths: width, height, how far out and up its middle is.</summary>
        const float BoxWidth = 0.75f, BoxHeight = 0.6f, BoxOut = 0.3f, BoxUp = 0.05f;
        const float Cooldown = 0.7f, ArmSeconds = 0.5f, ArmTravel = 0.06f, HoverMemory = 0.45f;

        public static HandCursor Instance { get; private set; }

        /// <summary>Shows the pointer and lets it press buttons.</summary>
        public bool Active
        {
            get => _active;
            set { if (value && !_active) Disarm(); _active = value; }
        }
        bool _active = true;
        /// <summary>True once an open hand has been seen for a moment and has moved: only then can a fist click.</summary>
        public bool Armed => _openFor >= ArmSeconds && _travel >= ArmTravel;
        /// <summary>For tests without a player: a point on the screen, 0..1 from the bottom left.</summary>
        public Vector2? SimulatedPoint { get; set; }

        readonly List<RaycastResult> _hits = new List<RaycastResult>();
        RectTransform _cursor;
        Image _icon, _halo;
        Sprite _open, _fist;
        Vector2 _position;
        Button _hovered;
        Button _lastHovered;
        float _cooldownUntil, _seenUntil, _openFor, _travel, _hoveredAt = -9f, _punch;
        Vector2 _lastTarget;
        bool _hasTarget;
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

            // A white hand on a dark disc: easy to see on light and dark pages.
            _halo = UiKit.Panel(_cursor, "Disc", new Color(0.05f, 0.24f, 0.2f, 0.75f), false);
            _halo.sprite = UiKit.Circle;
            UiKit.Fill(_halo.rectTransform);
            _open = Look.Icon("hand");
            _fist = Look.Icon("fist");
            _icon = UiKit.Panel(_cursor, "Hand", Color.white, false);
            _icon.sprite = _open;
            UiKit.Place(_icon.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(86f, 86f));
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
                if (_hasTarget) _travel += Mathf.Min(0.05f, Vector2.Distance(_lastTarget, target.Value));
                _lastTarget = target.Value;
                _hasTarget = true;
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
                Disarm();
                return;
            }
            if (hand != null && hand.Current == HandPose.State.Open) _openFor += Time.unscaledDeltaTime;

            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, _position, null, out var local);
            _cursor.anchoredPosition = local + canvasRect.rect.size * 0.5f;

            bool ready = Armed && Time.unscaledTime >= _cooldownUntil;
            Hover(ready ? ButtonAt(_position) : null);
            if (_hovered != null) { _lastHovered = _hovered; _hoveredAt = Time.unscaledTime; }
            if (click)
            {
                // A closing hand often dips a little: the button it was on a moment ago is the one meant.
                var pressed = _hovered != null ? _hovered : Time.unscaledTime - _hoveredAt < HoverMemory ? _lastHovered : null;
                if (ready && pressed != null && pressed.isActiveAndEnabled && pressed.IsInteractable())
                {
                    FileLog.Write($"[HandCursor] Fist on {pressed.name}");
                    Hover(null);
                    _lastHovered = null;
                    _cooldownUntil = Time.unscaledTime + Cooldown;
                    _punch = 1f;
                    Sfx.Play(Sfx.Click, 0.8f);
                    pressed.onClick.Invoke();
                }
                else FileLog.Write($"[HandCursor] Fist without effect: armed {Armed} (open {_openFor:0.0} s, moved {_travel:0.00}), on a button {pressed != null}");
            }
            _punch = Mathf.MoveTowards(_punch, 0f, Time.unscaledDeltaTime * 4f);
            _icon.sprite = fist ? _fist : _open;
            _icon.color = Armed ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            _halo.color = fist ? new Color(0.94f, 0.48f, 0.29f, 0.95f) : _hovered != null ? new Color(0.24f, 0.74f, 0.42f, 0.95f) : new Color(0.05f, 0.24f, 0.2f, 0.75f);
            _cursor.localScale = Vector3.one * ((_hovered != null ? 1.12f : 1f) - 0.25f * _punch);
        }

        /// <summary>The pointer must see an open, moving hand again before it can click.</summary>
        void Disarm()
        {
            _openFor = _travel = 0f;
            _hasTarget = false;
            _hoveredAt = -9f;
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
            float reach = 170f * Screen.height / 1080f, best = reach;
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
            // On a button the pointer leans to its middle; near one it is drawn in (Mario 23.12.: hard to hit buttons).
            float pull = best <= 0f ? 0.45f : 0.6f * (1f - best / reach);
            return Vector2.Lerp(screen, centre, pull);
        }

        void Hover(Button button)
        {
            if (button == _hovered) return;
            if (_hovered != null) _hovered.transform.localScale = Vector3.one;
            _hovered = button;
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

        const int RightWrist = 16, RightShoulder = 12;

        /// <summary>
        /// The right hand's place on the screen (0..1 from the bottom left, not clamped), or null when the right hand is
        /// not raised. Only the right hand points (Mario 23.12.: "uvik desna ruka glavna"). Joint 16 is the real right
        /// wrist: left and right are already exchanged for mirror-image cameras. A small box beside the right shoulder
        /// covers the whole screen, so a small move goes far: about a shoulder width across and 0.6 of the torso high,
        /// centred a little out from the shoulder. The picture is seen as in a mirror: the right hand moving to the
        /// player's right moves the pointer right.
        /// </summary>
        public static Vector2? Point(Vector2[] p, float[] seen, float gain)
        {
            if (Mathf.Min(seen[11], seen[12]) < 0.5f) return null;
            Vector2 shoulders = (p[11] + p[12]) * 0.5f, hips = (p[23] + p[24]) * 0.5f;
            // The torso is the unit: it changes little when the player turns, unlike the width of the shoulders.
            float unit = Mathf.Max(Vector2.Distance(shoulders, hips), Vector2.Distance(p[11], p[12]) * 1.2f, 0.04f);
            if (seen[RightWrist] < 0.5f || p[RightWrist].y > shoulders.y + unit * 0.8f) return null;
            float side = p[11].x > p[12].x ? 1f : -1f;
            float width = unit * BoxWidth / gain, height = unit * BoxHeight / gain;
            float centreX = p[RightShoulder].x - side * unit * BoxOut, centreY = p[RightShoulder].y - unit * BoxUp;
            return new Vector2(0.5f + side * (centreX - p[RightWrist].x) / width, 0.5f + (centreY - p[RightWrist].y) / height);
        }

        /// <summary>The raised hand as a point on the screen, 0..1 from the bottom left, measured against the player's shoulders.</summary>
        Vector2? FindHand()
        {
            if (SimulatedPoint.HasValue) return SimulatedPoint;
            var tracker = PoseTracker.Instance;
            if (tracker == null || !tracker.HasPose || tracker.Simulated) return null;

            var raw = Point(tracker.Picture, tracker.Visibility, Prefs.PointerGain);
            if (!raw.HasValue) return null;
            _wrist = RightWrist;
            float x = raw.Value.x, y = raw.Value.y;
            float dt = Mathf.Clamp(Time.unscaledTime - _lastHandTime, 0.001f, 0.2f);
            _lastHandTime = Time.unscaledTime;
            // Smooth while the hand is still, so the pointer rests on a button; quick when it moves. The small box
            // makes tracking jitter bigger too, so the rest smoothing is stronger than before.
            Vector3 smooth = _filter.Filter(new Vector3(Mathf.Clamp01(x), Mathf.Clamp01(y), 0f), dt, 0.5f, 4f);
            return new Vector2(smooth.x, smooth.y);
        }
    }
}
