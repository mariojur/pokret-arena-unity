using PokretArena.Pose;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.UI
{
    /// <summary>Camera and tracking values in a corner of the screen, to find problems on the phone. Switched in the menu.</summary>
    public sealed class DebugOverlay : MonoBehaviour
    {
        const string Key = "debug.info";

        static DebugOverlay _instance;
        Text _text;
        float _nextRefresh, _frameTime;

        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(Key, 0) == 1;
            set
            {
                PlayerPrefs.SetInt(Key, value ? 1 : 0);
                PlayerPrefs.Save();
                Ensure();
            }
        }

        public static void Ensure()
        {
            if (_instance != null) return;
            var holder = new GameObject("Debug Overlay");
            DontDestroyOnLoad(holder);
            _instance = holder.AddComponent<DebugOverlay>();
        }

        void Awake()
        {
            var canvas = UiKit.Canvas("Debug Canvas", 90, transform);
            var panel = UiKit.Panel(canvas.transform, "Panel", new Color(0f, 0f, 0f, 0.6f));
            UiKit.Place(panel.rectTransform, Vector2.zero, new Vector2(16f, 16f), new Vector2(900f, 210f));
            _text = UiKit.Label(panel.transform, "", 24, Color.white, TextAnchor.MiddleLeft, false, false);
            UiKit.Fill(_text.rectTransform, 16f);
        }

        void Update()
        {
            _frameTime = Mathf.Lerp(_frameTime <= 0f ? Time.unscaledDeltaTime : _frameTime, Time.unscaledDeltaTime, 0.05f);
            bool on = Enabled;
            _text.transform.parent.gameObject.SetActive(on);
            if (!on || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.25f;
            var tracker = PoseTracker.Instance;
            _text.text = (tracker != null ? tracker.DebugText : "Nema kamere") + $"   |   Slika {1f / _frameTime:0} FPS";
        }
    }
}
