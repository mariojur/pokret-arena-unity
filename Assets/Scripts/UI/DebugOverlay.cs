using PokretArena.Pose;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.UI
{
    /// <summary>
    /// Two things in a corner of the screen, each switched in the settings:
    /// the speed line (on by default for now): tracking FPS, picture FPS and the estimated delay, big enough to read on the TV;
    /// and the details (off by default): camera, orientation, model, people, for finding problems on the phone.
    /// </summary>
    public sealed class DebugOverlay : MonoBehaviour
    {
        const string Key = "debug.info", StatsKey = "debug.stats";

        static DebugOverlay _instance;
        Text _text, _stats;
        float _nextRefresh, _frameTime;

        /// <summary>The details panel.</summary>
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

        /// <summary>The speed line: tracking FPS, picture FPS and the estimated delay.</summary>
        public static bool StatsEnabled
        {
            get => PlayerPrefs.GetInt(StatsKey, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(StatsKey, value ? 1 : 0);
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
            UiKit.Place(panel.rectTransform, Vector2.zero, new Vector2(16f, 90f), new Vector2(1100f, 210f));
            _text = UiKit.Label(panel.transform, "", 24, Color.white, TextAnchor.MiddleLeft, false, false);
            UiKit.Fill(_text.rectTransform, 16f);

            var bar = UiKit.Panel(canvas.transform, "Stats", new Color(0f, 0f, 0f, 0.55f));
            UiKit.Place(bar.rectTransform, Vector2.zero, new Vector2(16f, 16f), new Vector2(860f, 62f));
            _stats = UiKit.Label(bar.transform, "", 32, Color.white, TextAnchor.MiddleLeft, true, false);
            UiKit.Fill(_stats.rectTransform, 14f);
        }

        void Update()
        {
            _frameTime = Mathf.Lerp(_frameTime <= 0f ? Time.unscaledDeltaTime : _frameTime, Time.unscaledDeltaTime, 0.05f);
            bool on = Enabled, stats = StatsEnabled;
            _text.transform.parent.gameObject.SetActive(on);
            _stats.transform.parent.gameObject.SetActive(stats);
            if ((!on && !stats) || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.25f;
            var tracker = PoseTracker.Instance;
            float render = 1f / Mathf.Max(_frameTime, 0.001f);
            if (on) _text.text = (tracker != null ? tracker.DebugText : "Nema kamere") + $"   |   Slika {render:0} FPS";
            if (stats)
            {
                if (tracker == null) _stats.text = $"Slika {render:0} FPS · nema praćenja";
                else
                {
                    // Green under 100 ms, yellow under 150, red above: the aim is under 100 ms at 60 FPS.
                    float delay = tracker.EstimatedLatencyMs;
                    string colour = delay < 100f ? "#7CF29A" : delay < 150f ? "#FFD966" : "#FF8A80";
                    _stats.supportRichText = true;
                    _stats.text = $"Praćenje {tracker.TrackingFps:0} FPS · Slika {render:0} FPS · Kašnjenje <color={colour}>~{delay:0} ms</color>";
                }
            }
        }
    }
}
