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

            var source = tracker.PreviewTexture;
            if (source != null && source.width > 16 && preview.texture != source)
            {
                preview.texture = source;
                preview.color = Color.white;
                bool flipped = source is WebCamTexture cam && cam.videoVerticallyMirrored;
                preview.uvRect = flipped ? new Rect(1f, 1f, -1f, -1f) : new Rect(1f, 0f, -1f, 1f);
                preview.GetComponent<AspectRatioFitter>().aspectRatio = (float)source.width / source.height;
            }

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
