using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using Mediapipe.Tasks.Core;
using Mediapipe.Tasks.Vision.Core;
using Mediapipe.Tasks.Vision.PoseLandmarker;
using Unity.Collections;
using UnityEngine;
using Debug = UnityEngine.Debug;
using MpImage = Mediapipe.Image;
using MpImageFormat = Mediapipe.ImageFormat;

namespace PokretArena.Pose
{
    /// <summary>
    /// Reads the camera and runs MediaPipe Pose on it. One frame is processed at a time and it is
    /// always the newest one, so slow hardware lowers the tracking rate instead of adding delay.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class PoseTracker : MonoBehaviour
    {
        public const int LandmarkCount = 33;
        const int BufferCount = 4;
        const double ResultTimeoutMs = 1000;

        [SerializeField] string modelFile = "pose_landmarker_full.bytes";
        [SerializeField] int requestedWidth = 640;
        [SerializeField] int requestedHeight = 480;
        [SerializeField] int requestedFps = 30;
        [Tooltip("On a phone, use the camera on the back. It sees more and better than the front one.")]
        [SerializeField] bool preferRearCamera = true;
        [Tooltip("Used instead of the camera when set. Must be readable.")]
        [SerializeField] Texture2D testImage;

        /// <summary>Joints in metres around the hips, mirrored, in Unity axes (y up).</summary>
        public readonly Vector3[] World = new Vector3[LandmarkCount];
        /// <summary>Joints in the camera picture, 0..1, x to the right and y down.</summary>
        public readonly Vector2[] Picture = new Vector2[LandmarkCount];
        public readonly float[] Visibility = new float[LandmarkCount];

        public bool HasPose { get; private set; }
        /// <summary>Goes up by one for every processed camera frame.</summary>
        public int ResultId { get; private set; }
        /// <summary>From the frame reaching Unity to its pose being used. Excludes the camera's own delay.</summary>
        public float LatencyMs { get; private set; }
        public float TrackingFps { get; private set; }
        /// <summary>Frames per second that the camera really delivers. Webcams slow down in dim light.</summary>
        public float CameraFps { get; private set; }
        public string Status { get; private set; } = "Pokrećem kameru…";
        public Texture PreviewTexture => testImage != null ? testImage : _camera;
        /// <summary>Quarter turns clockwise that bring the camera picture upright. Phones deliver it sideways.</summary>
        public int QuarterTurns => testImage == null && _camera != null ? Mathf.RoundToInt(_camera.videoRotationAngle / 90f) & 3 : 0;
        public bool IsUpsideDown => testImage == null && _camera != null && _camera.videoVerticallyMirrored;

        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly object _lock = new object();
        readonly Vector3[] _pendingWorld = new Vector3[LandmarkCount];
        readonly Vector2[] _pendingPicture = new Vector2[LandmarkCount];
        readonly float[] _pendingVisibility = new float[LandmarkCount];
        bool _resultReady, _pendingHasPose;
        long _pendingTimestamp;

        WebCamTexture _camera;
        PoseLandmarker _landmarker;
        NativeArray<Color32>[] _buffers;
        Color32[] _pixels;
        int _bufferIndex;
        bool _frameWaiting, _busy;
        double _frameArrivedMs, _sentArrivedMs, _sentAtMs, _lastResultMs;
        long _lastTimestamp = -1;

        IEnumerator Start()
        {
            string modelPath = Path.Combine(Application.streamingAssetsPath, modelFile);
            if (!File.Exists(modelPath))
            {
                Fail($"Nedostaje model {modelFile}");
                yield break;
            }

            if (testImage == null)
            {
                yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);
                if (!Application.HasUserAuthorization(UserAuthorization.WebCam))
                {
                    Fail("Kamera nije dopuštena");
                    yield break;
                }
                if (WebCamTexture.devices.Length == 0)
                {
                    Fail("Kamera nije pronađena");
                    yield break;
                }

                _camera = new WebCamTexture(PickCamera(), requestedWidth, requestedHeight, requestedFps);
                _camera.Play();
                double deadline = _clock.Elapsed.TotalSeconds + 10;
                // Until the first frame arrives the texture reports a 16x16 placeholder.
                while (_camera.width <= 16 || !_camera.didUpdateThisFrame)
                {
                    if (_clock.Elapsed.TotalSeconds > deadline)
                    {
                        Fail("Kamera ne šalje sliku (možda je koristi drugi program)");
                        yield break;
                    }
                    yield return null;
                }
                Debug.Log($"[PoseTracker] Camera {_camera.deviceName} {_camera.width}x{_camera.height}, rotation {_camera.videoRotationAngle}");
            }

            try
            {
                var options = new PoseLandmarkerOptions(
                    new BaseOptions(BaseOptions.Delegate.CPU, modelAssetBuffer: File.ReadAllBytes(modelPath)),
                    runningMode: RunningMode.LIVE_STREAM,
                    numPoses: 1,
                    resultCallback: OnResult);
                _landmarker = PoseLandmarker.CreateFromOptions(options);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Fail("Praćenje se nije pokrenulo");
                yield break;
            }

            Status = "Tražim osobu…";
        }

        string PickCamera()
        {
            foreach (var device in WebCamTexture.devices)
                if (device.isFrontFacing != preferRearCamera) return device.name;
            return WebCamTexture.devices[0].name;
        }

        void Fail(string message)
        {
            Status = message;
            Debug.LogError("[PoseTracker] " + message);
        }

        void Update()
        {
            if (_landmarker == null) return;

            double now = _clock.Elapsed.TotalMilliseconds;
            if (testImage != null || _camera.didUpdateThisFrame)
            {
                _frameWaiting = true;
                if (_frameArrivedMs > 0) CameraFps = SmoothRate(CameraFps, now - _frameArrivedMs);
                _frameArrivedMs = now;
            }

            ConsumeResult(now);

            if (_busy && now - _sentAtMs > ResultTimeoutMs) _busy = false;
            if (_frameWaiting && !_busy) SendFrame(now);
        }

        void ConsumeResult(double now)
        {
            lock (_lock)
            {
                if (!_resultReady) return;
                _resultReady = false;
                // A late answer to a frame we already gave up on.
                if (_pendingTimestamp != _lastTimestamp) return;

                HasPose = _pendingHasPose;
                if (HasPose)
                {
                    Array.Copy(_pendingWorld, World, LandmarkCount);
                    Array.Copy(_pendingPicture, Picture, LandmarkCount);
                    Array.Copy(_pendingVisibility, Visibility, LandmarkCount);
                }
            }

            _busy = false;
            ResultId++;
            Status = HasPose ? "Pratim" : "Tražim osobu…";
            LatencyMs = Smooth(LatencyMs, (float)(now - _sentArrivedMs));
            if (_lastResultMs > 0) TrackingFps = SmoothRate(TrackingFps, now - _lastResultMs);
            _lastResultMs = now;
        }

        static float Smooth(float current, float sample) => current <= 0 ? sample : Mathf.Lerp(current, sample, 0.1f);

        /// <summary>Averages the interval and not the rate, which would overstate an uneven rate.</summary>
        static float SmoothRate(float rate, double intervalMs) =>
            1000f / Smooth(rate > 0 ? 1000f / rate : 0, Mathf.Max((float)intervalMs, 0.01f));

        void SendFrame(double now)
        {
            int width = testImage != null ? testImage.width : _camera.width;
            int height = testImage != null ? testImage.height : _camera.height;
            int size = width * height;
            if (_buffers == null)
            {
                _buffers = new NativeArray<Color32>[BufferCount];
                for (int i = 0; i < BufferCount; i++) _buffers[i] = new NativeArray<Color32>(size, Allocator.Persistent);
                _pixels = new Color32[size];
            }
            else if (_buffers[0].Length != size) return;

            if (testImage != null) _pixels = testImage.GetPixels32();
            else _camera.GetPixels32(_pixels);

            var buffer = _buffers[_bufferIndex];
            _bufferIndex = (_bufferIndex + 1) % BufferCount;
            int turns = QuarterTurns;
            CopyUpright(_pixels, width, height, IsUpsideDown, turns, buffer);
            if ((turns & 1) == 1) (width, height) = (height, width);

            long timestamp = Math.Max(_lastTimestamp + 1, (long)now);
            _lastTimestamp = timestamp;
            _frameWaiting = false;
            _busy = true;
            _sentAtMs = now;
            _sentArrivedMs = _frameArrivedMs;

            using var image = new MpImage(MpImageFormat.Types.Format.Srgba, width, height, width * 4, buffer.Reinterpret<byte>(4));
            _landmarker.DetectAsync(image, timestamp);
        }

        /// <summary>
        /// Writes the picture upright with the top row first, as MediaPipe expects.
        /// Unity stores the bottom row first unless the camera reports a vertically mirrored picture.
        /// </summary>
        public static void CopyUpright(Color32[] source, int width, int height, bool upsideDown, int quarterTurns, NativeArray<Color32> target)
        {
            int rowStep = upsideDown ? width : -width;
            int topLeft = upsideDown ? 0 : (height - 1) * width;
            if (quarterTurns == 0)
            {
                for (int y = 0; y < height; y++)
                    NativeArray<Color32>.Copy(source, topLeft + y * rowStep, target, y * width, width);
                return;
            }

            // Where the first output pixel comes from, and how the source moves per output column and row.
            int start, perColumn, perRow;
            switch (quarterTurns)
            {
                case 1: start = topLeft + (height - 1) * rowStep; perColumn = -rowStep; perRow = 1; break;
                case 2: start = topLeft + (height - 1) * rowStep + width - 1; perColumn = -1; perRow = -rowStep; break;
                default: start = topLeft + width - 1; perColumn = rowStep; perRow = -1; break;
            }
            bool sideways = (quarterTurns & 1) == 1;
            int columns = sideways ? height : width, rows = sideways ? width : height;
            int index = 0;
            for (int y = 0; y < rows; y++)
                for (int x = 0, from = start + y * perRow; x < columns; x++, from += perColumn)
                    target[index++] = source[from];
        }

        // Runs on a MediaPipe thread.
        void OnResult(PoseLandmarkerResult result, MpImage image, long timestamp)
        {
            lock (_lock)
            {
                _pendingTimestamp = timestamp;
                _pendingHasPose = result.poseWorldLandmarks != null && result.poseWorldLandmarks.Count > 0
                    && result.poseWorldLandmarks[0].landmarks.Count >= LandmarkCount;
                if (_pendingHasPose)
                {
                    var world = result.poseWorldLandmarks[0].landmarks;
                    var picture = result.poseLandmarks[0].landmarks;
                    for (int i = 0; i < LandmarkCount; i++)
                    {
                        // Negating x makes the avatar a mirror image of the player.
                        _pendingWorld[i] = new Vector3(-world[i].x, -world[i].y, world[i].z);
                        _pendingPicture[i] = new Vector2(picture[i].x, picture[i].y);
                        _pendingVisibility[i] = picture[i].visibility ?? 1f;
                    }
                }
                _resultReady = true;
            }
        }

        void OnDestroy()
        {
            // Close waits for the running frame, so the buffers are free afterwards.
            _landmarker?.Close();
            _landmarker = null;
            if (_camera != null)
            {
                _camera.Stop();
                Destroy(_camera);
            }
            if (_buffers != null)
                foreach (var buffer in _buffers) buffer.Dispose();
        }
    }
}
