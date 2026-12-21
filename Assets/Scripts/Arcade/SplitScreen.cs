using PokretArena.UI;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace PokretArena.Arcade
{
    /// <summary>
    /// One picture for one player, two halves for two: each half has its own camera behind its own player, its own
    /// part of the screen for the score (<see cref="Area"/>), and its own big calls.
    /// </summary>
    public sealed class SplitScreen
    {
        readonly Camera[] _cameras = new Camera[2];
        readonly RectTransform[] _areas = new RectTransform[2];
        readonly Text[] _calls = new Text[2];
        readonly float[] _until = new float[2];
        readonly Vector3[] _eye = new Vector3[2], _look = new Vector3[2];
        readonly bool[] _placed = new bool[2];
        readonly Image _divider;
        readonly bool _sideBySide;
        public bool Two { get; private set; }

        /// <param name="sideBySide">Left and right halves (a tall view each); otherwise player 1 above and player 2 below.</param>
        public SplitScreen(Transform screen, Camera first, bool sideBySide)
        {
            _sideBySide = sideBySide;
            _cameras[0] = first;
            var second = new GameObject("Second Camera", typeof(Camera)).GetComponent<Camera>();
            second.CopyFrom(first);
            var data = second.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            _cameras[1] = second;
            _divider = Look.Image(screen, "Divider", UiKit.Rounded, new Color(0.02f, 0.1f, 0.09f, 1f));
            UiKit.Place(_divider.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, sideBySide ? new Vector2(10f, 4000f) : new Vector2(4000f, 10f));
            for (int p = 0; p < 2; p++)
            {
                _areas[p] = new GameObject("Area " + (p + 1), typeof(RectTransform)).GetComponent<RectTransform>();
                _areas[p].SetParent(screen, false);
                _calls[p] = Look.Text(_areas[p], "", 64, Color.white);
                var outline = _calls[p].gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0.03f, 0.2f, 0.17f, 0.9f);
                outline.effectDistance = new Vector2(4f, -4f);
                UiKit.Place(_calls[p].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 90f), new Vector2(900f, 160f));
            }
            Set(false, 50f, 50f);
        }

        /// <param name="one">Field of view for one player.</param>
        /// <param name="two">Field of view of each half for two.</param>
        public void Set(bool isTwo, float one, float two)
        {
            Two = isTwo;
            for (int p = 0; p < 2; p++)
            {
                Rect rect = !isTwo ? new Rect(0f, 0f, 1f, 1f) : _sideBySide ? new Rect(p * 0.5f, 0f, 0.5f, 1f) : new Rect(0f, p == 0 ? 0.5f : 0f, 1f, 0.5f);
                _cameras[p].rect = rect;
                _cameras[p].fieldOfView = isTwo ? two : one;
                _areas[p].anchorMin = rect.min;
                _areas[p].anchorMax = rect.max;
                _areas[p].offsetMin = _areas[p].offsetMax = Vector2.zero;
                _areas[p].gameObject.SetActive(p == 0 || isTwo);
                _placed[p] = false;
            }
            _cameras[1].gameObject.SetActive(isTwo);
            _divider.gameObject.SetActive(isTwo);
        }

        /// <summary>The player's part of the screen, for what belongs to them alone.</summary>
        public RectTransform Area(int p) => _areas[p];
        public Camera View(int p) => _cameras[p];

        /// <summary>The next <see cref="Aim"/> jumps there instead of gliding.</summary>
        public void Cut() => _placed[0] = _placed[1] = false;

        /// <summary>Glides a player's camera; returns where it is, for the first camera (which the game places, because of its shake).</summary>
        public (Vector3 eye, Vector3 look) Aim(int p, Vector3 eye, Vector3 look, float soft, float dt)
        {
            float f = _placed[p] ? 1f - Mathf.Exp(-dt / Mathf.Max(soft, 0.001f)) : 1f;
            _placed[p] = true;
            _eye[p] = Vector3.Lerp(_eye[p], eye, f);
            _look[p] = Vector3.Lerp(_look[p], look, f);
            if (p == 1) _cameras[1].transform.SetPositionAndRotation(_eye[1], Quaternion.LookRotation(_look[1] - _eye[1]));
            return (_eye[p], _look[p]);
        }

        public void Call(int p, string text, Color color, float seconds, int size = 64)
        {
            if (p < 0) return;
            _calls[p].text = text;
            _calls[p].color = color;
            _calls[p].fontSize = size;
            _until[p] = Time.time + seconds;
        }

        public void Quiet() { foreach (var call in _calls) call.text = ""; }

        public void Tick()
        {
            for (int p = 0; p < 2; p++) if (Time.time > _until[p] && _calls[p].text != "") _calls[p].text = "";
        }
    }
}
