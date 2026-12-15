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
            if (source != null && source.width > 16) ShowPreview(source);

            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.25f;
            text.text = Summary;
        }

        /// <summary>Turns the camera picture upright, mirrors it left to right and fits it into its frame.</summary>
        void ShowPreview(Texture source)
        {
            preview.texture = source;
            preview.color = Color.white;

            int turns = tracker.QuarterTurns;
            bool sideways = (turns & 1) == 1;
            // On a sideways picture, left and right on the screen are up and down in the texture.
            bool flipX = !sideways, flipY = tracker.IsUpsideDown ^ sideways;
            preview.uvRect = new Rect(flipX ? 1f : 0f, flipY ? 1f : 0f, flipX ? -1f : 1f, flipY ? -1f : 1f);

            Vector2 frame = ((RectTransform)preview.transform.parent).rect.size;
            Vector2 upright = sideways ? new Vector2(source.height, source.width) : new Vector2(source.width, source.height);
            upright *= Mathf.Min(frame.x / upright.x, frame.y / upright.y);
            preview.rectTransform.sizeDelta = sideways ? new Vector2(upright.y, upright.x) : upright;
            preview.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f * turns);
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
