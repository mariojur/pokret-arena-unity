using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace PokretArena.Pose
{
    /// <summary>Shows the mirrored camera picture and the tracking measurements.</summary>
    public sealed class PoseTestHud : MonoBehaviour
    {
        [SerializeField] PoseTracker tracker;
        [SerializeField] Text text;
        [SerializeField] RawImage preview;

        float _frameTime, _nextRefresh;

        public void Assign(PoseTracker source, Text label, RawImage image)
        {
            tracker = source;
            text = label;
            preview = image;
        }

        public string Summary =>
            $"Slika: {(_frameTime > 0f ? 1f / _frameTime : 0f):0} FPS\n" +
            $"Kamera: {tracker.CameraFps:0} FPS\nPraćenje: {tracker.TrackingFps:0} FPS\nKašnjenje: {tracker.LatencyMs:0} ms\n{tracker.Status}";

        void Start() => Application.targetFrameRate = 60;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _frameTime = _frameTime <= 0f ? dt : Mathf.Lerp(_frameTime, dt, 0.05f);

            CameraPreview.Show(preview, tracker);

            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.25f;
            text.text = Summary;
        }

        /// <summary>Saves the Game view to the project's Screenshots folder.</summary>
        public string Capture()
        {
            string folder = Path.Combine(Application.dataPath, "..", "Screenshots");
            Directory.CreateDirectory(folder);
            string file = Path.GetFullPath(Path.Combine(folder, $"PoseTest_{DateTime.Now:yyyyMMdd_HHmmss}.png"));
            ScreenCapture.CaptureScreenshot(file);
            return file;
        }
    }
}
