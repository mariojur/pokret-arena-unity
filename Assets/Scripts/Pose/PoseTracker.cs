using System;
using System.Collections;
using System.Collections.Generic;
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
    /// There is one tracker for the whole app; it survives scene changes so the camera keeps running.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class PoseTracker : MonoBehaviour
    {
        public const int LandmarkCount = 33;
        const int BufferCount = 4;
        const double ResultTimeoutMs = 1000;
        /// <summary>Results in a row that must agree before the picture is turned.</summary>
        const int TurnVotes = 6;
        const string FrontKey = "camera.front";

        /// <summary>The landmark that belongs to the other side of the body, for example the right wrist for the left one.</summary>
        static readonly int[] OtherSide = { 0, 4, 5, 6, 1, 2, 3, 8, 7, 10, 9, 12, 11, 14, 13, 16, 15, 18, 17, 20, 19, 22, 21, 24, 23, 26, 25, 28, 27, 30, 29, 32, 31 };

        [SerializeField] string modelFile = "pose_landmarker_full.bytes";
        [SerializeField] int requestedWidth = 640;
        [SerializeField] int requestedHeight = 480;
        [SerializeField] int requestedFps = 30;
        [Tooltip("Keep the tracker, and the camera, when another scene loads.")]
        [SerializeField] bool persistent = true;
        [Tooltip("Used instead of the camera when set. Must be readable.")]
        [SerializeField] Texture2D testImage;

        public static PoseTracker Instance { get; private set; }

        /// <summary>Joints in metres around the hips, mirrored, in Unity axes (y up).</summary>
        public readonly Vector3[] World = new Vector3[LandmarkCount];
        /// <summary>
        /// Joints in metres around the hips, as the player's own body: their left at +x, up at +y, facing -z.
        /// A character that faces -z can copy these directly.
        /// </summary>
        public readonly Vector3[] Body = new Vector3[LandmarkCount];
        /// <summary>Joints in the upright camera picture, 0..1, x to the right and y down, as a camera that looks at the player sees them.</summary>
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
        /// <summary>No camera: the pose comes from <see cref="Inject"/>. Used to test the game without a player.</summary>
        public bool Simulated { get; private set; }
        public Texture PreviewTexture => Simulated ? null : testImage != null ? testImage : _camera;
        public string CameraName => _camera != null ? _camera.deviceName : testImage != null ? "test" : "";
        public bool HasFrontAndBack { get; private set; }
        public bool UsesFrontCamera { get; private set; }

        /// <summary>Quarter turns clockwise that the camera itself reports. Phones deliver the picture sideways.</summary>
        public int ReportedTurns => testImage == null && _camera != null ? Mathf.RoundToInt(_camera.videoRotationAngle / 90f) & 3 : 0;
        public bool IsUpsideDown => testImage == null && _camera != null && _camera.videoVerticallyMirrored;
        /// <summary>
        /// Quarter turns clockwise added after the reported ones. Found by looking at the player: their head must be
        /// above their hips. It corrects cameras that report a wrong rotation, as some phones do.
        /// </summary>
        public int ExtraTurns { get; private set; }
        public int QuarterTurns => (ReportedTurns + ExtraTurns) & 3;
        /// <summary>Exchanges the player's left and right, for cameras that deliver a mirror image.</summary>
        public bool SwapSides { get; private set; }

        public string DebugText =>
            $"Kamera: {(Simulated ? "simulacija" : CameraName)} ({(UsesFrontCamera ? "prednja" : "stražnja")}), {(_camera != null ? $"{_camera.width}x{_camera.height}" : "-")}\n" +
            $"Kut kamere: {(_camera != null ? _camera.videoRotationAngle : 0)}°, okrenuta naopako: {(IsUpsideDown ? "da" : "ne")}\n" +
            $"Ispravak: +{ExtraTurns * 90}°, ukupno {QuarterTurns * 90}°, lijevo-desno zamijenjeno: {(SwapSides ? "da" : "ne")}\n" +
            $"Kamera {CameraFps:0} FPS, praćenje {TrackingFps:0} FPS, kašnjenje {LatencyMs:0} ms\n{Status}";

        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly object _lock = new object();
        readonly Vector3[] _pendingWorld = new Vector3[LandmarkCount];
        readonly Vector2[] _pendingPicture = new Vector2[LandmarkCount];
        readonly float[] _pendingVisibility = new float[LandmarkCount];
        readonly List<NativeArray<Color32>> _retired = new List<NativeArray<Color32>>();
        bool _resultReady, _pendingHasPose;
        long _pendingTimestamp;

        WebCamTexture _camera;
        PoseLandmarker _landmarker;
        NativeArray<Color32>[] _buffers;
        Color32[] _pixels;
        int _bufferIndex, _turnVote, _turnVotes;
        bool _frameWaiting, _busy, _starting;
        double _frameArrivedMs, _sentArrivedMs, _sentAtMs, _lastResultMs;
        long _lastTimestamp = -1;

        static string TestFolder => Path.Combine(Application.dataPath, "..", "Temp");

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            if (persistent)
            {
                transform.SetParent(null);
                DontDestroyOnLoad(gameObject);
            }
#if UNITY_EDITOR
            // Editor tests: a fake player, or a still picture that may be stored turned on purpose.
            Simulated = File.Exists(Path.Combine(TestFolder, "pose-simulate.flag"));
            string picture = Path.Combine(TestFolder, "pose-test.png");
            if (!Simulated && File.Exists(picture)) testImage = LoadTestImage(picture);
#endif
            if (Simulated) gameObject.AddComponent<PoseSimulator>();
            UsesFrontCamera = PlayerPrefs.GetInt(FrontKey, 0) == 1;
        }

        IEnumerator Start()
        {
            if (Simulated)
            {
                Status = "Simulacija";
                yield break;
            }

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
                    Fail("Kamera nije dopuštena. Dopusti je u Postavkama iPhonea.");
                    yield break;
                }
                yield return StartCamera();
                if (_camera == null) yield break;
            }
            else LoadSettings();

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

        /// <summary>Changes between the camera on the front and the one on the back. The choice is remembered.</summary>
        public void SetFrontCamera(bool front)
        {
            PlayerPrefs.SetInt(FrontKey, front ? 1 : 0);
            PlayerPrefs.Save();
            if (front == UsesFrontCamera && _camera != null) return;
            UsesFrontCamera = front;
            if (!Simulated && testImage == null && !_starting && _camera != null) StartCoroutine(StartCamera());
        }

        public void SetSwapSides(bool swap)
        {
            SwapSides = swap;
            PlayerPrefs.SetInt(SettingsKey("swap"), swap ? 1 : 0);
            PlayerPrefs.Save();
        }

        IEnumerator StartCamera()
        {
            _starting = true;
            if (_camera != null)
            {
                _camera.Stop();
                Destroy(_camera);
                _camera = null;
            }
            HasPose = false;

            var devices = WebCamTexture.devices;
            if (devices.Length == 0)
            {
                Fail("Kamera nije pronađena");
                _starting = false;
                yield break;
            }
            bool hasFront = false, hasBack = false;
            foreach (var device in devices)
            {
                hasFront |= device.isFrontFacing;
                hasBack |= !device.isFrontFacing;
            }
            HasFrontAndBack = hasFront && hasBack;

            var chosen = devices[0];
            foreach (var device in devices)
                if (device.isFrontFacing == UsesFrontCamera)
                {
                    chosen = device;
                    break;
                }
            UsesFrontCamera = chosen.isFrontFacing;

            Status = "Pokrećem kameru…";
            _camera = new WebCamTexture(chosen.name, requestedWidth, requestedHeight, requestedFps);
            _camera.Play();
            LoadSettings();

            double deadline = _clock.Elapsed.TotalSeconds + 10;
            // Until the first frame arrives the texture reports a 16x16 placeholder.
            while (_camera.width <= 16 || !_camera.didUpdateThisFrame)
            {
                if (_clock.Elapsed.TotalSeconds > deadline)
                {
                    Fail("Kamera ne šalje sliku (možda je koristi drugi program)");
                    _starting = false;
                    yield break;
                }
                yield return null;
            }
            Debug.Log($"[PoseTracker] Camera {_camera.deviceName} {_camera.width}x{_camera.height}, rotation {_camera.videoRotationAngle}, vertically mirrored {_camera.videoVerticallyMirrored}, extra turns {ExtraTurns}");
            Status = "Tražim osobu…";
            _starting = false;
        }

        string SettingsKey(string what) => $"pose.{what}.{CameraName}";

        void LoadSettings()
        {
            ExtraTurns = PlayerPrefs.GetInt(SettingsKey("turns"), 0) & 3;
            SwapSides = PlayerPrefs.GetInt(SettingsKey("swap"), 0) == 1;
            _turnVotes = 0;
        }

        void Fail(string message)
        {
            Status = message;
            Debug.LogError("[PoseTracker] " + message);
        }

        /// <summary>Sets the pose directly. For tests without a camera; the values are in <see cref="Body"/> and <see cref="Picture"/> form.</summary>
        public void Inject(Vector3[] body, Vector2[] picture, float[] visibility)
        {
            for (int i = 0; i < LandmarkCount; i++)
            {
                Body[i] = body[i];
                World[i] = new Vector3(-body[i].x, body[i].y, body[i].z);
                Picture[i] = picture[i];
                Visibility[i] = visibility[i];
            }
            HasPose = true;
            ResultId++;
            Status = "Simulacija";
        }

        void Update()
        {
            if (_landmarker == null || _starting) return;

            double now = _clock.Elapsed.TotalMilliseconds;
            if (testImage != null || (_camera != null && _camera.didUpdateThisFrame))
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
                if (HasPose && !CheckUpright())
                {
                    // The picture was the wrong way round. The pose is thrown away and the next picture is turned.
                    HasPose = false;
                }
                else if (HasPose)
                {
                    for (int i = 0; i < LandmarkCount; i++)
                    {
                        int to = SwapSides ? OtherSide[i] : i;
                        Vector3 w = _pendingWorld[i];
                        Vector2 p = _pendingPicture[i];
                        // MediaPipe gives x to the right of the picture and y down; the player's left shows on the right.
                        Body[to] = new Vector3(SwapSides ? -w.x : w.x, -w.y, w.z);
                        World[to] = new Vector3(-Body[to].x, Body[to].y, Body[to].z);
                        Picture[to] = SwapSides ? new Vector2(1f - p.x, p.y) : p;
                        Visibility[to] = _pendingVisibility[i];
                    }
                }
            }

            _busy = false;
            ResultId++;
            Status = HasPose ? "Pratim" : "Tražim osobu…";
            LatencyMs = Smooth(LatencyMs, (float)(now - _sentArrivedMs));
            if (_lastResultMs > 0) TrackingFps = SmoothRate(TrackingFps, now - _lastResultMs);
            _lastResultMs = now;
        }

        /// <summary>
        /// Checks that the head is above the hips in the picture. When several results in a row say that the
        /// picture lies on its side or upside down, it is turned from then on. Returns false for a wrong picture.
        /// </summary>
        bool CheckUpright()
        {
            float seen = Mathf.Min(Mathf.Min(_pendingVisibility[11], _pendingVisibility[12]), Mathf.Min(_pendingVisibility[23], _pendingVisibility[24]));
            Vector2 torso = (_pendingPicture[11] + _pendingPicture[12] - _pendingPicture[23] - _pendingPicture[24]) * 0.5f;
            if (seen < 0.5f || torso.magnitude < 0.04f) return true;

            // Quarter turns clockwise that would bring the head to the top. The picture's y points down.
            int needed;
            if (-torso.y >= Mathf.Abs(torso.x)) needed = 0;
            else if (torso.y >= Mathf.Abs(torso.x)) needed = 2;
            else needed = torso.x > 0f ? 3 : 1;

            if (needed == 0)
            {
                _turnVotes = 0;
                return true;
            }
            _turnVotes = needed == _turnVote ? _turnVotes + 1 : 1;
            _turnVote = needed;
            if (_turnVotes >= TurnVotes)
            {
                ExtraTurns = (ExtraTurns + needed) & 3;
                _turnVotes = 0;
                PlayerPrefs.SetInt(SettingsKey("turns"), ExtraTurns);
                PlayerPrefs.Save();
                Debug.Log($"[PoseTracker] The player was not upright; the picture is now turned by a further {ExtraTurns * 90}°");
            }
            return false;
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
            if (_buffers == null || _buffers[0].Length != size)
            {
                // MediaPipe may still read the old buffers; they are freed when the tracker closes.
                if (_buffers != null) _retired.AddRange(_buffers);
                _buffers = new NativeArray<Color32>[BufferCount];
                for (int i = 0; i < BufferCount; i++) _buffers[i] = new NativeArray<Color32>(size, Allocator.Persistent);
                _pixels = new Color32[size];
            }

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

#if UNITY_EDITOR
        /// <summary>Loads a picture of a person for tests. A file next to it can turn it, as a camera that reports a wrong rotation would.</summary>
        static Texture2D LoadTestImage(string path)
        {
            var loaded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            loaded.LoadImage(File.ReadAllBytes(path));
            string turnsFile = Path.Combine(TestFolder, "pose-test-turns.txt");
            int turns = File.Exists(turnsFile) ? int.Parse(File.ReadAllText(turnsFile).Trim()) & 3 : 0;
            if (turns == 0) return loaded;

            var pixels = loaded.GetPixels32();
            var turned = new NativeArray<Color32>(pixels.Length, Allocator.Temp);
            CopyUpright(pixels, loaded.width, loaded.height, false, turns, turned);
            bool sideways = (turns & 1) == 1;
            int width = sideways ? loaded.height : loaded.width, height = sideways ? loaded.width : loaded.height;
            // CopyUpright writes the top row first; a texture keeps the bottom row first.
            var rows = new Color32[turned.Length];
            for (int y = 0; y < height; y++)
                NativeArray<Color32>.Copy(turned, y * width, rows, (height - 1 - y) * width, width);
            turned.Dispose();
            var result = new Texture2D(width, height, TextureFormat.RGBA32, false);
            result.SetPixels32(rows);
            result.Apply();
            Destroy(loaded);
            Debug.Log($"[PoseTracker] Test picture {path}, stored turned by {turns * 90}°");
            return result;
        }
#endif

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
                        _pendingWorld[i] = new Vector3(world[i].x, world[i].y, world[i].z);
                        _pendingPicture[i] = new Vector2(picture[i].x, picture[i].y);
                        _pendingVisibility[i] = picture[i].visibility ?? 1f;
                    }
                }
                _resultReady = true;
            }
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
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
            foreach (var buffer in _retired) buffer.Dispose();
        }
    }
}
