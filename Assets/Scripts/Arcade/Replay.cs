using System.Collections.Generic;
using PokretArena.Pose;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// A television-style slow-motion replay of the best moment of a round. While a round is played the last few
    /// seconds of every person's bones (and of any object a game hands in, such as a ball) are kept, 30 times a second.
    /// A game marks a great moment (a strike, a knock-out, a goal, a finish) with <see cref="Mark"/>; when the round
    /// ends the moment is shown again at a third of the speed from a camera that circles it, under a "REPRIZA" banner.
    /// Only transforms are played back: nothing of the game runs again.
    /// </summary>
    [DefaultExecutionOrder(30000)]
    public sealed class Replay : MonoBehaviour
    {
        const float Rate = 30f, Keep = 5f, Before = 1.7f, After = 1.1f, Speed = 0.34f;

        struct Pose { public Vector3 position; public Quaternion rotation; }

        static Replay _current;
        readonly List<Transform> _tracked = new List<Transform>();
        readonly HashSet<Transform> _known = new HashSet<Transform>();
        readonly List<Pose[]> _frames = new List<Pose[]>();
        readonly List<float> _times = new List<float>();
        // The frames round the marked moment, copied once they are all there: they outlive the few seconds kept.
        readonly List<Pose[]> _savedFrames = new List<Pose[]>();
        readonly List<float> _savedTimes = new List<float>();
        bool _saved;
        List<Pose[]> Frames => _saved ? _savedFrames : _frames;
        List<float> Times => _saved ? _savedTimes : _times;
        readonly List<bool> _shown = new List<bool>();
        Pose[] _restore;
        float _clock, _next, _markAt = -1f, _markScore = -1f, _playFrom, _playAt;
        Vector3 _focus;
        float _eye, _look, _distance, _swing;
        string _label;
        bool _playing;
        Camera _view;
        System.Action _done;
        // A split screen: the other views are off while the replay fills the screen.
        readonly List<Camera> _hidden = new List<Camera>();
        Rect _rect;
        Vector3 _viewPosition;
        Quaternion _viewRotation;
        float _viewField;

        public static bool Playing => _current != null && _current._playing;

        static Replay Current
        {
            get
            {
                if (_current == null) _current = new GameObject("Replay").AddComponent<Replay>();
                return _current;
            }
        }

        /// <summary>Starts keeping a new round: everything kept before is forgotten.</summary>
        public static void Begin()
        {
            var r = Current;
            r.Stop();
            r._frames.Clear();
            r._times.Clear();
            r._saved = false;
            r._savedFrames.Clear();
            r._savedTimes.Clear();
            r._tracked.Clear();
            r._known.Clear();
            r._clock = 0f;
            r._next = 0f;
            r._markAt = -1f;
            r._markScore = -1f;
            foreach (var person in FindObjectsByType<PoseCharacter>(FindObjectsSortMode.None)) Track(person.transform, true);
        }

        /// <summary>Keeps this object (and with <paramref name="withChildren"/> all under it) for the replay.</summary>
        public static void Track(Transform t, bool withChildren = false)
        {
            if (t == null) return;
            var r = Current;
            if (withChildren) foreach (var child in t.GetComponentsInChildren<Transform>(true)) Add(child);
            else Add(t);
            void Add(Transform x)
            {
                if (!r._known.Add(x)) return;
                // Frames kept before it was tracked are shorter: there it is simply left where it is.
                r._tracked.Add(x);
            }
        }

        /// <summary>
        /// A moment worth seeing again, at <paramref name="focus"/>. A better one (higher <paramref name="weight"/>)
        /// replaces the one kept; the round's last word usually is the best, so equal weights take the newer one.
        /// </summary>
        public static void Mark(Vector3 focus, string label, float weight = 1f, float eye = 1.1f, float look = 0.9f, float distance = 3.4f, float swing = 35f)
        {
            var r = Current;
            if (weight < r._markScore) return;
            r._markScore = weight;
            r._markAt = r._clock;
            r._saved = false;
            r._focus = focus;
            r._eye = eye;
            r._look = look;
            r._distance = distance;
            r._swing = swing;
            r._label = label;
        }

        /// <summary>A moment was marked and its frames are still kept.</summary>
        public static bool Ready => _current != null && _current._markAt >= 0f && _current.Times.Count > 10 &&
            _current.Times[0] <= _current._markAt - 0.3f;

        /// <summary>Shows the marked moment again, then calls <paramref name="done"/>.</summary>
        public static void Play(Camera view, System.Action done)
        {
            var r = Current;
            if (!Ready || view == null) { done?.Invoke(); return; }
            r._view = view;
            r._done = done;
            r._playFrom = Mathf.Max(r.Times[0], r._markAt - Before);
            r._playAt = r._playFrom;
            r._playing = true;
            // Where everything is now, to put it back after.
            r._restore = new Pose[r._tracked.Count];
            for (int i = 0; i < r._tracked.Count; i++)
                if (r._tracked[i] != null) r._restore[i] = new Pose { position = r._tracked[i].localPosition, rotation = r._tracked[i].localRotation };
            r._rect = view.rect;
            r._viewPosition = view.transform.position;
            r._viewRotation = view.transform.rotation;
            r._viewField = view.fieldOfView;
            view.rect = new Rect(0f, 0f, 1f, 1f);
            r._hidden.Clear();
            foreach (var other in Camera.allCameras)
                if (other != view && other.targetTexture == null) { other.enabled = false; r._hidden.Add(other); }
            Banner.Show(r._label);
            ArcadeSfx.Play(ArcadeSfx.Whoosh, 0.5f, 0.6f);
            FileLog.Write($"[Replay] {r._label} at {r._markAt:0.0} s, {r._tracked.Count} parts, {r.Frames.Count} frames kept");
        }

        /// <summary>Stops a replay at once (leaving the scene, skipping it).</summary>
        public static void Skip() { if (_current != null) _current.Stop(); }

        void Stop()
        {
            if (!_playing) return;
            _playing = false;
            if (_restore != null)
                for (int i = 0; i < _tracked.Count && i < _restore.Length; i++)
                    if (_tracked[i] != null) { _tracked[i].localPosition = _restore[i].position; _tracked[i].localRotation = _restore[i].rotation; }
            Banner.Hide();
            if (_view != null)
            {
                _view.rect = _rect;
                _view.transform.SetPositionAndRotation(_viewPosition, _viewRotation);
                _view.fieldOfView = _viewField;
            }
            foreach (var other in _hidden) if (other != null) other.enabled = true;
            _hidden.Clear();
            var done = _done;
            _done = null;
            done?.Invoke();
        }

        void LateUpdate()
        {
            if (_playing) { Show(); return; }
            _clock += Time.deltaTime;
            if (_clock < _next || _tracked.Count == 0) return;
            _next = _clock + 1f / Rate;
            // The oldest frame is reused for the newest, so nothing new is made while playing.
            Pose[] frame = null;
            if (_frames.Count > 0 && _times[0] < _clock - Keep) { frame = _frames[0]; _frames.RemoveAt(0); _times.RemoveAt(0); }
            if (frame == null || frame.Length != _tracked.Count) frame = new Pose[_tracked.Count];
            for (int i = 0; i < _tracked.Count; i++)
            {
                var t = _tracked[i];
                if (t != null) frame[i] = new Pose { position = t.localPosition, rotation = t.localRotation };
            }
            _frames.Add(frame);
            _times.Add(_clock);
            if (!_saved && _markAt >= 0f && _clock >= _markAt + After) Save();
        }

        void Save()
        {
            _savedFrames.Clear();
            _savedTimes.Clear();
            for (int i = 0; i < _frames.Count; i++)
                if (_times[i] >= _markAt - Before - 0.1f) { _savedFrames.Add((Pose[])_frames[i].Clone()); _savedTimes.Add(_times[i]); }
            _saved = _savedTimes.Count > 10;
        }

        void Show()
        {
            _playAt += Time.unscaledDeltaTime * Speed;
            var times = Times;
            var frames = Frames;
            float end = Mathf.Min(_markAt + After, times[times.Count - 1]);
            if (_playAt >= end || _view == null) { Stop(); return; }
            // The two frames around the moment shown, blended.
            int k = 1;
            while (k < times.Count - 1 && times[k] < _playAt) k++;
            float u = Mathf.InverseLerp(times[k - 1], times[k], _playAt);
            var a = frames[k - 1];
            var b = frames[k];
            for (int i = 0; i < _tracked.Count && i < a.Length && i < b.Length; i++)
            {
                var t = _tracked[i];
                if (t == null) continue;
                t.localPosition = Vector3.Lerp(a[i].position, b[i].position, u);
                t.localRotation = Quaternion.Slerp(a[i].rotation, b[i].rotation, u);
            }
            // A camera circling the moment slowly, low, as on television.
            float share = Mathf.InverseLerp(_playFrom, end, _playAt);
            float angle = Mathf.Lerp(-_swing, _swing, share) + 180f;
            Vector3 eye = _focus + Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0f, _distance) + Vector3.up * _eye;
            _view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(_focus + Vector3.up * _look - eye));
            _view.fieldOfView = 42f;
        }

        void OnDestroy()
        {
            if (_current == this) _current = null;
        }

        /// <summary>The "REPRIZA" strip at the top of the screen, with what is shown.</summary>
        static class Banner
        {
            static GameObject _root;
            static UnityEngine.UI.Text _text;

            public static void Show(string label)
            {
                if (_root == null)
                {
                    var canvas = new GameObject("Replay Banner", typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler)).GetComponent<Canvas>();
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.sortingOrder = 400;
                    var scaler = canvas.GetComponent<UnityEngine.UI.CanvasScaler>();
                    scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1920f, 1080f);
                    scaler.matchWidthOrHeight = 1f;
                    _root = canvas.gameObject;
                    var strip = UI.Look.Image(canvas.transform, "Strip", null, new Color(0.05f, 0.1f, 0.16f, 0.82f));
                    UI.UiKit.Place(strip.rectTransform, new Vector2(0f, 1f), new Vector2(330f, -150f), new Vector2(620f, 96f));
                    strip.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 0f);
                    var tag = UI.Look.Image(strip.transform, "Tag", null, new Color(0.95f, 0.25f, 0.25f));
                    UI.UiKit.Place(tag.rectTransform, new Vector2(0f, 0.5f), new Vector2(110f, 0f), new Vector2(200f, 96f));
                    var word = UI.Look.Text(tag.transform, "REPRIZA", 40, Color.white);
                    UI.UiKit.Fill(word.rectTransform);
                    _text = UI.Look.Text(strip.transform, "", 36, Color.white, TextAnchor.MiddleLeft);
                    UI.UiKit.Place(_text.rectTransform, new Vector2(0f, 0.5f), new Vector2(420f, 0f), new Vector2(390f, 90f));
                }
                _text.text = label;
                _root.SetActive(true);
            }

            public static void Hide() { if (_root != null) _root.SetActive(false); }
        }
    }
}
