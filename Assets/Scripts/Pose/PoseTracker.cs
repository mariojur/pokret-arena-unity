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
    ///
    /// Phones deliver the camera picture turned or flipped, and what they report about it is not always right.
    /// So the tracker tries the eight ways the picture can lie (four turns, each also flipped) until it finds
    /// a person standing upright, and remembers that way for the camera.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class PoseTracker : MonoBehaviour
    {
        public const int LandmarkCount = 33;
        public const int OrientationCount = 8;
        const int BufferCount = 4;
        const double ResultTimeoutMs = 1000;
        /// <summary>How long a way of turning the picture is tried before the next one.</summary>
        const double CandidateMs = 450;
        const int CandidateResults = 3;
        /// <summary>Upright results in a row before a way of turning the picture is trusted and remembered.</summary>
        const int StableResults = 3;
        /// <summary>Without a person this long, the search for the right way to turn the picture starts.</summary>
        const double SearchAfterMs = 1000, SearchAfterLockedMs = 5000;
        /// <summary>A way of turning is given up after this long even if the tracking gave no answers.</summary>
        const double CandidateMaxMs = 1500;
        /// <summary>No camera picture for this long restarts the camera; no tracking answer for this long restarts the tracking.</summary>
        const double CameraStallMs = 2500, TrackingStallMs = 2000;
        const string FrontKey = "camera.front", ChoiceKey = "camera.choice";
        static readonly Vector2Int[] Sizes = { new Vector2Int(640, 480), new Vector2Int(1280, 720) };

        /// <summary>The cameras the player can choose between. The ultra-wide one fits a whole person in a small room.</summary>
        public enum CameraChoice { RearUltraWide, RearWide, Front }

        /// <summary>The landmark that belongs to the other side of the body, for example the right wrist for the left one.</summary>
        static readonly int[] OtherSide = { 0, 4, 5, 6, 1, 2, 3, 8, 7, 10, 9, 12, 11, 14, 13, 16, 15, 18, 17, 20, 19, 22, 21, 24, 23, 26, 25, 28, 27, 30, 29, 32, 31 };
        /// <summary>The order in which the ways of turning are tried: the likely ones first. Bit 2 is a flip, bits 0-1 quarter turns.</summary>
        static readonly int[] SearchOrder = { 0, 2, 4, 6, 1, 3, 5, 7 };

        /// <summary>
        /// MediaPipe's pose models: lite is about twice as fast as full and a little less exact. Lite is the default:
        /// on a phone under the TV the delay matters most, and the One Euro filter and the bone check calm its noise.
        /// </summary>
        public enum PoseModel { Lite, Full }
        const string ModelKey = "pose.model";
        public PoseModel Model => (PoseModel)PlayerPrefs.GetInt(ModelKey, (int)PoseModel.Lite);
        string ModelFile => Model == PoseModel.Full ? "pose_landmarker_full.bytes" : "pose_landmarker_lite.bytes";
        [SerializeField] int requestedWidth = 640;
        [SerializeField] int requestedHeight = 480;
        [SerializeField] int requestedFps = 30;
        [Tooltip("Keep the tracker, and the camera, when another scene loads.")]
        [SerializeField] bool persistent = true;
        [Tooltip("Used instead of the camera when set. Must be readable.")]
        [SerializeField] Texture2D testImage;

        public static PoseTracker Instance { get; private set; }

        /// <summary>Which body tracking runs: Google's MediaPipe on the camera picture, or Apple's ARKit body tracking (iPhone only).</summary>
        public enum Engine { MediaPipe, Apple, Vision }
        // A new key: Apple's tracking was the iPhone default before and did not work for Mario, so everyone starts on MediaPipe.
        const string EngineKey = "pose.engine2";
        /// <summary>The tracking chosen in the settings. MediaPipe is the default everywhere; Apple's follows only one person.</summary>
        public Engine Preferred => (Engine)PlayerPrefs.GetInt(EngineKey, (int)Engine.MediaPipe);
        /// <summary>The tracking that runs now. MediaPipe also stands in where Apple's cannot: front camera, editor.</summary>
        public Engine Using { get; private set; } = Engine.MediaPipe;
        public static string EngineLabel(Engine engine) => engine == Engine.Apple ? "APPLE" : engine == Engine.Vision ? "VISION" : "MEDIAPIPE";
        /// <summary>Set by the Apple tracking (iPhone build only): starts it and reports through <see cref="AppleResult"/>, and stops it.</summary>
        public static Func<PoseTracker, IEnumerator> AppleStart;
        public static Action AppleStop;
        /// <summary>The same for our own camera with Apple Vision (see <see cref="VisionBodySource"/>); it also answers through <see cref="AppleResult"/>.</summary>
        public static Func<PoseTracker, IEnumerator> VisionStart;
        public static Action VisionStop;
        bool _restartEngine;
        public bool AppleResult { get; set; }
        bool _appleFailed, _switching;
        float _feedAspect = 1f;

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

        /// <summary>Player 2. Same forms as <see cref="Body"/>, <see cref="Picture"/> and <see cref="Visibility"/>.</summary>
        public readonly Vector3[] Body2 = new Vector3[LandmarkCount];
        public readonly Vector2[] Picture2 = new Vector2[LandmarkCount];
        public readonly float[] Visibility2 = new float[LandmarkCount];
        public bool HasSecond { get; private set; }
        float _secondInjectedAt = -9f;

        /// <summary>MediaPipe always looks for two people, so a second player can step in at any time.</summary>
        public const int MaxPeople = 2;
        /// <summary>The two players: identity, smoothing, bone check, coming and going (see <see cref="PeopleTracker"/>).</summary>
        public readonly PeopleTracker People = new PeopleTracker();
        /// <summary>For tests: the simulated people arrive in a random order, as MediaPipe may list them.</summary>
        public bool TestShuffle { get; set; }
        /// <summary>Milliseconds from sending a picture to MediaPipe to its answer.</summary>
        public float InferenceMs { get; private set; }
        /// <summary>
        /// A guess of the whole delay from a movement to the screen: half a camera frame, the tracking, and one drawn
        /// frame. The camera's own exposure and AirPlay to the TV are not included (they cannot be measured here).
        /// </summary>
        public float EstimatedLatencyMs => LatencyMs + (CameraFps > 1f ? 500f / CameraFps : 16f) + 1000f * Mathf.Max(Time.smoothDeltaTime, 0.001f);
        /// <summary>The person has been seen upright for several frames in a row, so the pose can be trusted.</summary>
        public bool Stable => HasPose && (Simulated || _uprightInRow >= StableResults);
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
        /// <summary>
        /// Exactly the picture that the pose tracking gets, upright. Its rows are stored top first,
        /// so it must be shown flipped vertically (see <see cref="CameraPreview"/>).
        /// </summary>
        public Texture PreviewTexture => _preview;
        public string CameraName => _camera != null ? _camera.deviceName : testImage != null ? "test" : "";
        public bool UsesFrontCamera { get; private set; }
        public CameraChoice Choice { get; private set; }
        /// <summary>The choices this device has cameras for.</summary>
        public IReadOnlyList<CameraChoice> AvailableChoices => _available;
        public static string Label(CameraChoice choice) => choice switch
        {
            CameraChoice.RearUltraWide => "STRAŽNJA ULTRA ŠIROKA",
            CameraChoice.RearWide => "STRAŽNJA ŠIROKA",
            _ => "PREDNJA",
        };
        /// <summary>For tests in the editor: no camera pictures arrive, or the tracking never answers.</summary>
        public bool TestHoldFrames { get; set; }
        public bool TestHoldResults { get; set; }
        /// <summary>How often the camera or the tracking had to be restarted because it stopped.</summary>
        public int CameraRestarts { get; private set; }
        public int TrackingRestarts { get; private set; }

        /// <summary>Quarter turns clockwise that the camera itself reports.</summary>
        public int ReportedTurns => testImage == null && _camera != null ? Mathf.RoundToInt(_camera.videoRotationAngle / 90f) & 3 : 0;
        public bool ReportedFlip => testImage == null && _camera != null && _camera.videoVerticallyMirrored;
        /// <summary>The way the picture is turned on top of what the camera reports, 0..7. Bit 2 flips it, bits 0-1 are quarter turns.</summary>
        public int Orientation { get; private set; }
        /// <summary>A person was found upright in this orientation and it is remembered for this camera.</summary>
        public bool OrientationLocked { get; private set; }
        /// <summary>Trying one way of turning the picture after another, because nobody is found.</summary>
        public bool Searching { get; private set; }
        public int SearchStep => Array.IndexOf(SearchOrder, Orientation) + 1;
        public int QuarterTurns => (ReportedTurns + Orientation) & 3;
        public bool FlipRows => ReportedFlip ^ (Orientation & 4) != 0;
        /// <summary>Exchanges the player's left and right, for cameras that deliver a mirror image.</summary>
        public bool SwapSides { get; private set; }
        /// <summary>
        /// Left and right have not been checked with a raised right hand for this camera and the way its picture is turned.
        /// A person looks upright in a picture and in its mirror image too, so only the player can tell which one is right.
        /// </summary>
        public bool SidesUnchecked => Using == Engine.MediaPipe && PlayerPrefs.GetInt(SettingsKey("sides"), -1) != Orientation;
        /// <summary>For tests: the simulated camera delivers a mirror image, as some phone cameras do.</summary>
        public bool TestMirrorCamera { get; set; }
        /// <summary>For replays: the width of the recorded picture over its height.</summary>
        public float? TestAspect { get; set; }
        /// <summary>Width over height of the picture the joints are measured in (the joints' x and y are shares of each).</summary>
        public float PictureAspect => TestAspect ?? (Using != Engine.MediaPipe ? _feedAspect : !Simulated && _preview != null && _preview.height > 0 ? _preview.width / (float)_preview.height : 1f);
        /// <summary>The pose tracking runs on the graphics chip (faster on the iPhone) rather than the processor.</summary>
        public bool UsesGpu { get; private set; }

        public string DebugText =>
            $"Kamera: {(Simulated ? "simulacija" : CameraName)} ({Label(Choice)}), {(_camera != null ? $"{_camera.width}x{_camera.height}" : "-")}, ponovnih pokretanja: kamera {CameraRestarts}, praćenje {TrackingRestarts}\n" +
            $"Kamera javlja: kut {(_camera != null ? _camera.videoRotationAngle : 0)}°, okrenuta {(ReportedFlip ? "da" : "ne")}\n" +
            $"Slika: okret {Orientation & 3}x90°{((Orientation & 4) != 0 ? " + preokret" : "")} ({(OrientationLocked ? "zapamćeno" : "nije zapamćeno")}{(Searching ? $", tražim {SearchStep}/8" : "")}), lijevo-desno {(SwapSides ? "zamijenjeno" : "normalno")}\n" +
            $"Praćenje: {EngineLabel(Using)}{(Using == Engine.MediaPipe ? $" {Model.ToString().ToUpper()} {(UsesGpu ? "GPU" : "CPU")}, model {InferenceMs:0} ms" : "")}, igrača: {(HasPose ? 1 : 0) + (HasSecond ? 1 : 0)}, izbačenih zglobova {People.People[0].Rejected + People.People[1].Rejected}\n" +
            $"Kamera {CameraFps:0} FPS, praćenje {TrackingFps:0} FPS, kašnjenje {LatencyMs:0} ms, osoba: {(HasPose ? "da" : "ne")}\n{Status}";

        /// <summary>One line for the log file.</summary>
        public string LogLine =>
            $"camera={(Simulated ? "simulated" : CameraName)} choice={Choice} front={UsesFrontCamera} restarts={CameraRestarts}/{TrackingRestarts} size={(_camera != null ? $"{_camera.width}x{_camera.height}" : "-")} " +
            $"angle={(_camera != null ? _camera.videoRotationAngle : 0)} vflip={ReportedFlip} orientation={Orientation} locked={OrientationLocked} searching={Searching} " +
            $"engine={Using} model={Model} inference={InferenceMs:0} people={(HasPose ? 1 : 0) + (HasSecond ? 1 : 0)} reorders={People.Reorders} swap={SwapSides} sidesChecked={!SidesUnchecked} gpu={UsesGpu} pose={HasPose} cameraFps={CameraFps:0} trackingFps={TrackingFps:0} latency={LatencyMs:0} screenFps={1f / Mathf.Max(Time.smoothDeltaTime, 0.001f):0} status={Status}";

        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly object _lock = new object();
        readonly Vector3[] _pendingWorld = new Vector3[LandmarkCount];
        readonly Vector2[] _pendingPicture = new Vector2[LandmarkCount];
        readonly float[] _pendingVisibility = new float[LandmarkCount];
        readonly Vector3[] _pendingWorld2 = new Vector3[LandmarkCount];
        readonly Vector2[] _pendingPicture2 = new Vector2[LandmarkCount];
        readonly float[] _pendingVisibility2 = new float[LandmarkCount];
        bool _pendingHasSecond;
        readonly List<NativeArray<Color32>> _retired = new List<NativeArray<Color32>>();
        bool _resultReady, _pendingHasPose;
        long _pendingTimestamp;
        float _pendingInferenceMs;

        WebCamTexture _camera;
        PoseLandmarker _landmarker;
        NativeArray<Color32>[] _buffers;
        Color32[] _pixels;
        Texture2D _preview;
        int _searchCursor, _bufferIndex, _sentOrientation, _resultsInCandidate, _uprightInRow, _framesSent;
        bool _frameWaiting, _busy, _starting, _wasSearching;
        double _frameArrivedMs, _sentArrivedMs, _sentAtMs, _lastResultMs, _lastPersonMs, _candidateStartMs, _landmarkerStartMs, _cameraRestartMs;
        byte[] _model;
        readonly List<CameraChoice> _available = new List<CameraChoice>();
        long _lastTimestamp = -1;

        static string TestFolder => Path.Combine(Application.dataPath, "..", "Temp");

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                // Each scene has a tracker so that it can be played on its own. The one from the earlier scene stays.
                enabled = false;
                Destroy(gameObject);
                return;
            }
            Instance = this;
            if (persistent)
            {
                transform.SetParent(null);
                DontDestroyOnLoad(gameObject);
            }
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
            FileLog.Start();
#if UNITY_EDITOR
            // Editor tests: a fake player, or a still picture that may be stored turned on purpose.
            Simulated = File.Exists(Path.Combine(TestFolder, "pose-simulate.flag"));
            string picture = Path.Combine(TestFolder, "pose-test.png");
            if (!Simulated && File.Exists(picture))
            {
                string orientationFile = Path.Combine(TestFolder, "pose-test-orientation.txt");
                SetTestImage(LoadPicture(picture), File.Exists(orientationFile) ? int.Parse(File.ReadAllText(orientationFile).Trim()) : 0);
            }
#endif
            if (Simulated) gameObject.AddComponent<PoseSimulator>();
            gameObject.AddComponent<HandPose>();
            Choice = PlayerPrefs.HasKey(ChoiceKey) ? (CameraChoice)PlayerPrefs.GetInt(ChoiceKey)
                : PlayerPrefs.GetInt(FrontKey, 0) == 1 ? CameraChoice.Front : CameraChoice.RearUltraWide;
        }

        IEnumerator Start()
        {
            if (Instance != this) yield break;
            if (Simulated)
            {
                Status = "Simulacija";
                yield break;
            }

            string modelPath = Path.Combine(Application.streamingAssetsPath, ModelFile);
            if (!File.Exists(modelPath))
            {
                Fail($"Nedostaje model {ModelFile}");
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

            _model = File.ReadAllBytes(modelPath);
            if (PlayerPrefs.GetInt("pose.apple.trying", 0) == 1)
            {
                // The last start died while Apple's tracking started: it is not tried by itself again.
                PlayerPrefs.DeleteKey("pose.apple.trying");
                PlayerPrefs.SetInt(EngineKey, (int)Engine.MediaPipe);
                PlayerPrefs.Save();
                FileLog.Write("[PoseTracker] Apple tracking: the app stopped while it started last time; back to MediaPipe");
            }
            _gpuState = PlayerPrefs.GetInt(GpuKey, GpuUntried);
            // The last start died while the GPU tracking was being tried.
            if (_gpuState == GpuTrying) SetGpuState(GpuFailed);
            if (Application.platform == RuntimePlatform.IPhonePlayer && (_gpuState == GpuUntried || _gpuState == GpuWorks))
                yield return Mediapipe.Unity.GpuManager.Initialize();
            if (!CreateLandmarker()) yield break;
            StartCoroutine(WriteMoves());
            if (testImage == null) StartCoroutine(ApplyEngine());

            Status = "Tražim osobu…";
            StartCoroutine(WriteStatus());
        }

        bool CreateLandmarker()
        {
            try
            {
                if (_landmarker != null)
                {
                    _landmarker.Close();
                    _landmarker = null;
                }
                _landmarker = null;
                UsesGpu = false;
                if (GpuAllowed)
                {
                    try
                    {
                        // Marked before trying: if the app dies here, the next start uses the processor.
                        if (_gpuState == GpuUntried) SetGpuState(GpuTrying);
                        _landmarker = PoseLandmarker.CreateFromOptions(Options(BaseOptions.Delegate.GPU), Mediapipe.Unity.GpuManager.GpuResources);
                        UsesGpu = true;
                        FileLog.Write($"[PoseTracker] Pose tracking: model {Model} on the GPU, {MaxPeople} people (lite on the GPU is the default: the lowest delay)");
                    }
                    catch (Exception e)
                    {
                        FileLog.Write("[PoseTracker] GPU tracking failed, using the CPU: " + e.Message);
                        SetGpuState(GpuFailed);
                        _landmarker = null;
                    }
                }
                if (_landmarker == null)
                {
                    _landmarker = PoseLandmarker.CreateFromOptions(Options(BaseOptions.Delegate.CPU));
                    FileLog.Write($"[PoseTracker] Pose tracking: model {Model} on the CPU, {MaxPeople} people{(Application.platform == RuntimePlatform.IPhonePlayer ? $" (GPU state {_gpuState})" : "")}");
                }
                _busy = false;
                _landmarkerStartMs = _clock.Elapsed.TotalMilliseconds;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Fail("Praćenje se nije pokrenulo");
                return false;
            }
        }

        PoseLandmarkerOptions Options(BaseOptions.Delegate device) => new PoseLandmarkerOptions(
            new BaseOptions(device, modelAssetBuffer: _model),
            runningMode: RunningMode.LIVE_STREAM,
            numPoses: MaxPeople,
            // Lower than the default 0.5: a second person further back or half turned is still found (Mario's log of
            // 22.12.: the second player kept coming and going). Guessed poses outside the picture are left out by PeopleTracker.
            minPoseDetectionConfidence: 0.3f,
            minPosePresenceConfidence: 0.3f,
            minTrackingConfidence: 0.3f,
            resultCallback: OnResult);

        // The GPU tracking is tried once on the iPhone. A crash while trying is remembered, so it is not tried again.
        // A new key, so that the GPU is tried again with this build and the lite model.
        const string GpuKey = "pose.gpu2";
        const int GpuUntried = 0, GpuTrying = 1, GpuWorks = 2, GpuFailed = 3;
        int _gpuState = -1;
        bool GpuAllowed => Application.platform == RuntimePlatform.IPhonePlayer && Mediapipe.Unity.GpuManager.IsInitialized
            && (_gpuState == GpuUntried || _gpuState == GpuWorks || _gpuState == GpuTrying && !_gpuTriedThisRun);
        bool _gpuTriedThisRun;

        void SetGpuState(int state)
        {
            if (state == GpuTrying) _gpuTriedThisRun = true;
            _gpuState = state;
            PlayerPrefs.SetInt(GpuKey, state);
            PlayerPrefs.Save();
        }

        /// <summary>Once a second: how well the tracking runs and which moves the games saw, to tune from the player's log.</summary>
        IEnumerator WriteMoves()
        {
            var wait = new WaitForSecondsRealtime(1f);
            while (true)
            {
                yield return wait;
                var v = Visibility;
                FileLog.Write($"moves tracker={Using}/{Model}/{(UsesGpu ? "gpu" : "cpu")} inference={InferenceMs:0} trackingFps={TrackingFps:0} latency={LatencyMs:0} estimated={EstimatedLatencyMs:0} screenFps={1f / Mathf.Max(Time.smoothDeltaTime, 0.001f):0} pose={HasPose} second={HasSecond} held={People.People[0].Rejected}/{People.People[1].Rejected} " +
                    $"seen wrists={v[15]:0.0}/{v[16]:0.0} knees={v[25]:0.0}/{v[26]:0.0} ankles={v[27]:0.0}/{v[28]:0.0} actions: {PoseRecorder.TakeActions()}");
            }
        }

        float _sceneLoadedAt = -1f;
        int _sceneResume;

        /// <summary>
        /// The iPhone stops the camera picture on every scene change (Mario's log of 21.12.: all 28 stops came with one).
        /// The camera itself is still there, so it is only told to play again; the full restart stays as the last resort.
        /// The pose from before the change is dropped, so nothing in the new scene reacts to an old hand.
        /// </summary>
        void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (Instance != this || Simulated || _camera == null || _starting || mode != UnityEngine.SceneManagement.LoadSceneMode.Single) return;
            Publish(0);
            _sceneLoadedAt = Time.unscaledTime;
            _sceneResume = 0;
            if (!_camera.isPlaying)
            {
                _camera.Play();
                _sceneResume = 1;
            }
        }

        /// <summary>After a scene change: no picture within a third of a second plays the camera again, then stops and plays it.</summary>
        void ResumeCamera(double now)
        {
            if (_sceneLoadedAt < 0f || _camera == null) return;
            float since = Time.unscaledTime - _sceneLoadedAt;
            bool fresh = now - _frameArrivedMs < since * 1000f - 30f;
            if (fresh || since > 2.4f)
            {
                FileLog.Write($"[PoseTracker] Camera after the scene change: {(fresh ? $"picture after {since:0.00} s" : "no picture")}, played again {_sceneResume} time(s)");
                _sceneLoadedAt = -1f;
                return;
            }
            if (since > 0.35f && _sceneResume < 2) { _sceneResume = 2; _camera.Play(); }
            if (since > 0.9f && _sceneResume < 3) { _sceneResume = 3; _camera.Stop(); _camera.Play(); }
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && Instance == this) PoseRecorder.Save();
        }

        void OnApplicationQuit()
        {
            if (Instance == this) PoseRecorder.Save();
        }

        IEnumerator WriteStatus()
        {
            var wait = new WaitForSecondsRealtime(2f);
            while (true)
            {
                FileLog.Write("status " + LogLine);
                yield return wait;
            }
        }

        /// <summary>Changes to another camera. The choice is remembered.</summary>
        /// <summary>For two players: the rear ultra-wide camera sees both side by side; switch to it if this device has it.</summary>
        public void PreferUltraWide(string why)
        {
            if (Choice != CameraChoice.RearWide || !_available.Contains(CameraChoice.RearUltraWide)) return;
            FileLog.Write($"[PoseTracker] Switching to the rear ultra-wide camera: {why}");
            SetCamera(CameraChoice.RearUltraWide);
        }

        public void SetCamera(CameraChoice choice)
        {
            Debug.Log($"[PoseTracker] Camera chosen: {choice}");
            Choice = choice;
            PlayerPrefs.SetInt(ChoiceKey, (int)choice);
            PlayerPrefs.Save();
            if (!Simulated && testImage == null && !_starting)
            {
                // Our own camera has to start again for another lens.
                _restartEngine = Using == Engine.Vision;
                if (Using != Engine.MediaPipe || Wanted != Engine.MediaPipe) StartCoroutine(ApplyEngine());
                else StartCoroutine(StartCamera());
            }
        }

        /// <summary>The tracking that should run: Apple's when chosen and possible, otherwise MediaPipe.</summary>
        Engine Wanted => _appleFailed || Simulated || testImage != null ? Engine.MediaPipe
            : Preferred == Engine.Apple && AppleStart != null && Choice != CameraChoice.Front ? Engine.Apple
            : Preferred == Engine.Vision && VisionStart != null ? Engine.Vision : Engine.MediaPipe;

        /// <summary>Chooses the tracking in the settings; it changes at once.</summary>
        public void SetEngine(Engine engine)
        {
            PlayerPrefs.SetInt(EngineKey, (int)engine);
            PlayerPrefs.Save();
            _appleFailed = false;
            FileLog.Write($"[PoseTracker] Tracking chosen: {engine}");
            StartCoroutine(ApplyEngine());
        }

        /// <summary>Stops one tracking and starts the other, when the wanted one is not running. Only one may use the camera.</summary>
        IEnumerator ApplyEngine()
        {
            while (_switching || _starting) yield return null;
            if (Wanted == Using && !_restartEngine) yield break;
            _restartEngine = false;
            _switching = true;
            try
            {
                Lose();
                if (Using != Engine.MediaPipe)
                {
                    (Using == Engine.Apple ? AppleStop : VisionStop)?.Invoke();
                    yield return new WaitForSecondsRealtime(0.5f);
                }
                var wanted = Wanted;
                if (wanted != Engine.MediaPipe)
                {
                    if (_camera != null)
                    {
                        _camera.Stop();
                        Destroy(_camera);
                        _camera = null;
                        yield return new WaitForSecondsRealtime(0.5f);
                    }
                    PlayerPrefs.SetInt("pose.apple.trying", 1);
                    PlayerPrefs.Save();
                    yield return (wanted == Engine.Apple ? AppleStart : VisionStart)(this);
                    PlayerPrefs.DeleteKey("pose.apple.trying");
                    if (AppleResult)
                    {
                        Using = wanted;
                        PoseRecorder.Source = wanted == Engine.Apple ? "apple" : "vision";
                        Status = $"Tražim osobu… ({EngineLabel(wanted)})";
                        FileLog.Write($"[PoseTracker] Using {EngineLabel(wanted)} body tracking");
                        yield break;
                    }
                    _appleFailed = true;
                    FileLog.Write($"[PoseTracker] {EngineLabel(wanted)} body tracking did not start; MediaPipe instead");
                }
                Using = Engine.MediaPipe;
                PoseRecorder.Source = "mediapipe";
                _preview = null;
                _switching = false;
                yield return StartCamera();
                ResetSearch();
            }
            finally
            {
                _switching = false;
            }
        }

        /// <summary>A pose from the Apple tracking, in the same forms as MediaPipe's (see <see cref="Body"/>, <see cref="Picture"/>).</summary>
        public void Feed(bool hasPose, Vector3[] body, Vector2[] picture, float[] visibility, float latencyMs, float aspect)
        {
            _feedAspect = aspect;
            double now = _clock.Elapsed.TotalMilliseconds;
            if (hasPose) Candidate(0, body, picture, visibility, false);
            Publish(hasPose ? 1 : 0);
            if (hasPose)
            {
                _uprightInRow++;
                LatencyMs = Smooth(LatencyMs, latencyMs);
            }
            else _uprightInRow = 0;
            ResultId++;
            if (_lastResultMs > 0) TrackingFps = SmoothRate(TrackingFps, now - _lastResultMs);
            _lastResultMs = now;
            Status = HasPose ? "Pratim (Apple)" : "Tražim osobu… (Apple)";
            PoseRecorder.Add(this);
        }

        /// <summary>Up to two people from our own camera (see <see cref="VisionBodySource"/>); who is who is decided here as for MediaPipe.</summary>
        public void FeedPeople(int count, Vector3[][] body, Vector2[][] picture, float[][] visibility, float latencyMs, float inferenceMs, float aspect)
        {
            _feedAspect = aspect;
            double now = _clock.Elapsed.TotalMilliseconds;
            for (int i = 0; i < count; i++) Candidate(i, body[i], picture[i], visibility[i], false);
            Publish(count);
            LatencyMs = Smooth(LatencyMs, latencyMs);
            InferenceMs = Smooth(InferenceMs, inferenceMs);
            ResultId++;
            if (_lastResultMs > 0) CameraFps = TrackingFps = SmoothRate(TrackingFps, now - _lastResultMs);
            _lastResultMs = now;
            Status = HasPose ? "Pratim (Vision)" : "Tražim osobu… (Vision)";
            PoseRecorder.Add(this);
        }

        /// <summary>The camera picture from the Apple tracking, for the calibration screen.</summary>
        public void SetPreview(Texture2D picture) => _preview = picture;

        /// <summary>The next camera this device has, in the order ultra-wide, wide, front.</summary>
        public void NextCamera()
        {
            if (_available.Count == 0) return;
            int index = _available.IndexOf(Choice);
            SetCamera(_available[(index + 1) % _available.Count]);
        }

        static CameraChoice? ChoiceOf(WebCamDevice device) =>
            device.isFrontFacing ? CameraChoice.Front
            : device.kind == WebCamKind.UltraWideAngle ? CameraChoice.RearUltraWide
            : device.kind == WebCamKind.WideAngle ? CameraChoice.RearWide
            : (CameraChoice?)null;

        public void SetSwapSides(bool swap)
        {
            SwapSides = swap;
            PlayerPrefs.SetInt(SettingsKey("swap"), swap ? 1 : 0);
            PlayerPrefs.Save();
            Debug.Log($"[PoseTracker] Left and right {(swap ? "exchanged" : "normal")} for camera {CameraName}");
        }

        /// <summary>
        /// The player was asked to raise their right hand. A camera that looks at the player shows that hand on the left
        /// of the picture; if it shows on the right, the picture is a mirror image and left and right are exchanged.
        /// Returns false while no hand is clearly raised.
        /// </summary>
        public bool FixSidesFromRaisedRightHand()
        {
            if (!Stable) return false;
            Vector2 shoulders = (Picture[11] + Picture[12]) * 0.5f;
            float width = Mathf.Abs(Picture[11].x - Picture[12].x);
            int raised = -1;
            foreach (int wrist in new[] { 15, 16 })
                if (Visibility[wrist] > 0.5f && Picture[wrist].y < Picture[0].y && (raised < 0 || Picture[wrist].y < Picture[raised].y))
                    raised = wrist;
            if (raised < 0 || Mathf.Abs(Picture[raised].x - shoulders.x) < width * 0.3f) return false;
            // Both hands up cannot tell left from right.
            int other = raised == 15 ? 16 : 15;
            if (Visibility[other] > 0.5f && Picture[other].y < shoulders.y) return false;
            bool mirrored = Picture[raised].x > shoulders.x;
            FileLog.Write($"[PoseTracker] Raised right hand (landmark {raised}) shows on the {(mirrored ? "right" : "left")} of the picture; orientation {Orientation}");
            if (mirrored) SetSwapSides(!SwapSides);
            MarkSidesChecked();
            return true;
        }

        /// <summary>Left and right count as checked for the current camera and orientation (also when the player skips the check).</summary>
        public void MarkSidesChecked()
        {
            PlayerPrefs.SetInt(SettingsKey("sides"), Orientation);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Starts the chosen camera. Phones sometimes refuse a camera or a picture size, so each matching camera is tried
        /// with two sizes, then the other cameras, and every attempt is written to the log.
        /// </summary>
        IEnumerator StartCamera()
        {
            if (_starting) yield break;
            _starting = true;
            try
            {
                Lose();
                if (_camera != null)
                {
                    _camera.Stop();
                    Destroy(_camera);
                    _camera = null;
                    // The phone needs a moment to release the camera before another one can start.
                    yield return new WaitForSecondsRealtime(0.5f);
                }

                var devices = WebCamTexture.devices;
                _available.Clear();
                foreach (var device in devices)
                {
                    Debug.Log($"[PoseTracker] Camera found: {device.name}, front {device.isFrontFacing}, kind {device.kind}");
                    var choice = ChoiceOf(device);
                    if (choice.HasValue && !_available.Contains(choice.Value)) _available.Add(choice.Value);
                }
                _available.Sort();
                if (devices.Length == 0)
                {
                    Fail("Kamera nije pronađena");
                    yield break;
                }
                if (_available.Count > 0 && !_available.Contains(Choice)) Choice = _available[0];

                // The chosen kind first, then the other cameras on the same side, then any camera.
                int Rank(WebCamDevice device) => ChoiceOf(device) == Choice ? 0 : device.isFrontFacing == (Choice == CameraChoice.Front) ? 1 : 2;
                var order = new List<WebCamDevice>(devices);
                order.Sort((x, y) => Rank(x).CompareTo(Rank(y)));

                Status = "Pokrećem kameru…";
                foreach (var device in order)
                    foreach (var size in Sizes)
                    {
                        Debug.Log($"[PoseTracker] Starting camera {device.name} at {size.x}x{size.y}");
                        var camera = new WebCamTexture(device.name, size.x, size.y, requestedFps);
                        camera.Play();
                        double deadline = _clock.Elapsed.TotalMilliseconds + 4000;
                        // Until the first frame arrives the texture reports a 16x16 placeholder.
                        while ((camera.width <= 16 || !camera.didUpdateThisFrame) && _clock.Elapsed.TotalMilliseconds < deadline) yield return null;
                        if (camera.width > 16)
                        {
                            _camera = camera;
                            UsesFrontCamera = device.isFrontFacing;
                            if (ChoiceOf(device).HasValue) Choice = ChoiceOf(device).Value;
                            LoadSettings();
                            _frameArrivedMs = _clock.Elapsed.TotalMilliseconds;
                            // The tracking gets time to answer the new camera before it counts as stopped.
                            _landmarkerStartMs = _frameArrivedMs;
                            Debug.Log($"[PoseTracker] Camera {_camera.deviceName} {_camera.width}x{_camera.height}, rotation {_camera.videoRotationAngle}, vertically mirrored {_camera.videoVerticallyMirrored}, orientation {Orientation} (saved: {OrientationLocked}), sides exchanged {SwapSides}");
                            Status = "Tražim osobu…";
                            yield break;
                        }
                        Debug.LogWarning($"[PoseTracker] Camera {device.name} gave no picture at {size.x}x{size.y}");
                        camera.Stop();
                        Destroy(camera);
                        yield return new WaitForSecondsRealtime(0.3f);
                    }
                Fail("Kamera ne šalje sliku (možda je koristi drugi program)");
            }
            finally
            {
                _starting = false;
            }
        }

        string SettingsKey(string what) => $"pose.{what}.{CameraName}";

        void LoadSettings()
        {
            string key = SettingsKey("orientation");
            OrientationLocked = PlayerPrefs.HasKey(key);
            Orientation = PlayerPrefs.GetInt(key, 0) & 7;
            SwapSides = PlayerPrefs.GetInt(SettingsKey("swap"), 0) == 1;
            ResetSearch();
        }

        void ResetSearch()
        {
            Searching = false;
            _uprightInRow = 0;
            _resultsInCandidate = 0;
            _lastPersonMs = _candidateStartMs = _clock.Elapsed.TotalMilliseconds;
        }

        /// <summary>Forgets the remembered way of turning the picture, so that it is searched again.</summary>
        public void ForgetOrientation()
        {
            Debug.Log("[PoseTracker] Remembered orientation forgotten; searching again");
            PlayerPrefs.DeleteKey(SettingsKey("orientation"));
            PlayerPrefs.DeleteKey(SettingsKey("swap"));
            PlayerPrefs.DeleteKey(SettingsKey("sides"));
            PlayerPrefs.Save();
            LoadSettings();
            Lose();
        }

        void Fail(string message)
        {
            Status = message;
            Debug.LogError("[PoseTracker] " + message);
        }

        /// <summary>Sets the pose directly. For tests without a camera; the values are in <see cref="Body"/> and <see cref="Picture"/> form.</summary>
        public void Inject(Vector3[] body, Vector2[] picture, float[] visibility, bool raw = true)
        {
            // As from a camera: a mirroring camera exchanges the sides, and the left-right setting exchanges them back.
            bool flip = raw && (TestMirrorCamera ^ SwapSides);
            Candidate(0, body, picture, visibility, flip);
            int count = 1;
            if (Time.unscaledTime - _secondInjectedAt < 0.5f)
            {
                Candidate(1, _simBody2, _simPicture2, _simVisibility2, flip);
                count = 2;
                // MediaPipe lists the people in any order; the slots must not care.
                if (TestShuffle && UnityEngine.Random.value < 0.5f) People.SwapCandidates();
            }
            Publish(count);
            ResultId++;
            Status = "Simulacija";
            double now = _clock.Elapsed.TotalMilliseconds;
            if (_lastResultMs > 0) TrackingFps = SmoothRate(TrackingFps, now - _lastResultMs);
            _lastResultMs = now;
        }

        readonly Vector3[] _simBody2 = new Vector3[LandmarkCount];
        readonly Vector2[] _simPicture2 = new Vector2[LandmarkCount];
        readonly float[] _simVisibility2 = new float[LandmarkCount];

        /// <summary>A second simulated person, for tests. Takes effect with the next <see cref="Inject"/>.</summary>
        public void InjectSecond(Vector3[] body, Vector2[] picture, float[] visibility)
        {
            Array.Copy(body, _simBody2, LandmarkCount);
            Array.Copy(picture, _simPicture2, LandmarkCount);
            Array.Copy(visibility, _simVisibility2, LandmarkCount);
            _secondInjectedAt = Time.unscaledTime;
        }

        /// <summary>For tests: the second simulated person leaves at once.</summary>
        public void StopSecond() => _secondInjectedAt = -9f;

        /// <summary>
        /// Puts a found person, already in <see cref="Body"/> form (y up), into the people tracker's input
        /// <paramref name="index"/>, exchanging left and right when <paramref name="flip"/> is set.
        /// </summary>
        void Candidate(int index, Vector3[] body, Vector2[] picture, float[] visibility, bool flip)
        {
            var toBody = People.InBody[index];
            var toPicture = People.InPicture[index];
            var toVisibility = People.InVisibility[index];
            for (int i = 0; i < LandmarkCount; i++)
            {
                int to = flip ? OtherSide[i] : i;
                toBody[to] = flip ? new Vector3(-body[i].x, body[i].y, body[i].z) : body[i];
                toPicture[to] = flip ? new Vector2(1f - picture[i].x, picture[i].y) : picture[i];
                toVisibility[to] = visibility[i];
            }
        }

        /// <summary>Hands the people found in this picture to <see cref="People"/> and shows the two players it keeps.</summary>
        void Publish(int count)
        {
            People.Aspect = PictureAspect;
            People.Process(count, (float)_clock.Elapsed.TotalSeconds);
            var first = People.People[0];
            var second = People.People[1];
            HasPose = first.Present;
            HasSecond = second.Present;
            if (HasPose)
                for (int i = 0; i < LandmarkCount; i++)
                {
                    Body[i] = first.Body[i];
                    World[i] = new Vector3(-Body[i].x, Body[i].y, Body[i].z);
                    Picture[i] = first.Picture[i];
                    Visibility[i] = first.Visibility[i];
                }
            if (HasSecond)
            {
                Array.Copy(second.Body, Body2, LandmarkCount);
                Array.Copy(second.Picture, Picture2, LandmarkCount);
                Array.Copy(second.Visibility, Visibility2, LandmarkCount);
            }
        }

        /// <summary>Nobody counts as seen any more (a new camera, a new tracking, a new search).</summary>
        void Lose()
        {
            HasPose = HasSecond = false;
            People.Clear();
        }

        /// <summary>A player came into a slot (true) or left it (false): 0 is player 1.</summary>
        public event Action<int, bool> PlayersChanged;

        /// <summary>Players may be put in order by where they stand. Games switch it off during a round.</summary>
        public bool AllowReorder { get => People.AllowReorder; set => People.AllowReorder = value; }

        /// <summary>Measures every player's bones again, for the calibration.</summary>
        public void RecalibrateBones() => People.Recalibrate();

        /// <summary>Chooses lite or full in the settings; the tracking starts again with it.</summary>
        public void SetModel(PoseModel model)
        {
            PlayerPrefs.SetInt(ModelKey, (int)model);
            PlayerPrefs.Save();
            FileLog.Write($"[PoseTracker] Model chosen: {model}");
            if (Simulated || _landmarker == null) return;
            string path = Path.Combine(Application.streamingAssetsPath, ModelFile);
            if (!File.Exists(path)) { Fail($"Nedostaje model {ModelFile}"); return; }
            _model = File.ReadAllBytes(path);
            CreateLandmarker();
        }

        void Update()
        {
            if (Using != Engine.MediaPipe || _switching || _landmarker == null || _starting) return;

            double now = _clock.Elapsed.TotalMilliseconds;
            if (_testVideo != null) testImage = _testVideo[(int)(TestVideoTime * _testVideoFps) % _testVideo.Length];
            if (!TestHoldFrames && (testImage != null || (_camera != null && _camera.didUpdateThisFrame)))
            {
                _frameWaiting = true;
                if (_frameArrivedMs > 0) CameraFps = SmoothRate(CameraFps, now - _frameArrivedMs);
                _frameArrivedMs = now;
            }

            ResumeCamera(now);
            ConsumeResult(now);
            if (Watchdog(now)) return;
            Search(now);

            if (_busy && now - _sentAtMs > ResultTimeoutMs) _busy = false;
            if (_frameWaiting && !_busy) SendFrame(now);
        }

        /// <summary>
        /// Restarts the camera when its pictures stop, and the tracking when its answers stop. Both happened on the iPhone
        /// when another scene loaded; the game then stood still.
        /// </summary>
        bool Watchdog(double now)
        {
            bool framesArrive = now - _frameArrivedMs < 500;
            if ((HasPose || HasSecond) && now - _lastResultMs > 1000)
            {
                // An old pose must not stay on screen as if the player stood still.
                Publish(0);
                _uprightInRow = 0;
            }
            if (_camera != null && now - _frameArrivedMs > CameraStallMs && now - _cameraRestartMs > CameraStallMs * 2)
            {
                CameraRestarts++;
                _cameraRestartMs = now;
                Debug.LogWarning($"[PoseTracker] No camera picture for {(now - _frameArrivedMs) / 1000:0.0} s; restarting the camera ({CameraRestarts})");
                StartCoroutine(StartCamera());
                return true;
            }
            if (framesArrive && _framesSent > 0 && now - Math.Max(_lastResultMs, _landmarkerStartMs) > TrackingStallMs)
            {
                TrackingRestarts++;
                if (UsesGpu && _gpuState != GpuWorks) SetGpuState(GpuFailed);
                Debug.LogWarning($"[PoseTracker] No tracking answer for {(now - Math.Max(_lastResultMs, _landmarkerStartMs)) / 1000:0.0} s while pictures arrive; restarting the tracking ({TrackingRestarts})");
                CreateLandmarker();
                return true;
            }
            return false;
        }

        /// <summary>Without a person for a while, tries the next way of turning the picture.</summary>
        void Search(double now)
        {
            // Only while pictures arrive: without them every way of turning looks wrong.
            Searching = now - _lastPersonMs > (OrientationLocked ? SearchAfterLockedMs : SearchAfterMs) && now - _frameArrivedMs < 500;
            if (Searching != _wasSearching)
            {
                _wasSearching = Searching;
                Debug.Log(Searching ? $"[PoseTracker] Nobody found; searching how the picture is turned (now {Orientation}, saved {OrientationLocked})" : $"[PoseTracker] Search ended at orientation {Orientation}");
            }
            if (!Searching) return;
            double tried = now - _candidateStartMs;
            // Each way gets a few answers, or a fixed time if the tracking is slow, so the search always moves on.
            if (tried < CandidateMs || (_resultsInCandidate < CandidateResults && tried < CandidateMaxMs)) return;

            int saved = SavedOrientation;
            int next;
            // A remembered way is tried every other time: the player may just have stepped away.
            if (OrientationLocked && Orientation != saved) next = saved;
            else
            {
                do _searchCursor = (_searchCursor + 1) % SearchOrder.Length;
                while (OrientationLocked && SearchOrder[_searchCursor] == saved);
                next = SearchOrder[_searchCursor];
            }
            SetOrientation(next, now);
            Debug.Log($"[PoseTracker] Search: trying orientation {next} ({SearchStep}/8)");
            Status = $"Tražim osobu… (okrećem sliku {SearchStep}/8)";
        }

        void SetOrientation(int orientation, double now)
        {
            Orientation = orientation & 7;
            _candidateStartMs = now;
            _resultsInCandidate = 0;
            _uprightInRow = 0;
        }

        void ConsumeResult(double now)
        {
            int used, count;
            lock (_lock)
            {
                if (!_resultReady) return;
                _resultReady = false;
                // A late answer to a frame we already gave up on.
                if (_pendingTimestamp != _lastTimestamp) return;
                used = _sentOrientation;
                InferenceMs = Smooth(InferenceMs, _pendingInferenceMs);
                count = !_pendingHasPose ? 0 : _pendingHasSecond ? 2 : 1;
                // MediaPipe gives y down; the body form has y up. Left and right are exchanged for mirroring cameras.
                for (int i = 0; i < LandmarkCount; i++)
                {
                    _pendingWorld[i].y = -_pendingWorld[i].y;
                    _pendingWorld2[i].y = -_pendingWorld2[i].y;
                }
                if (count > 0) Candidate(0, _pendingWorld, _pendingPicture, _pendingVisibility, SwapSides);
                if (count > 1) Candidate(1, _pendingWorld2, _pendingPicture2, _pendingVisibility2, SwapSides);
            }

            _busy = false;
            ResultId++;
            if (used == Orientation) _resultsInCandidate++;
            // The first person found decides whether the picture is turned right.
            if (count > 0 && !CheckUpright(used, now, People.InPicture[0], People.InVisibility[0])) count = 0;
            if (count == 0) _uprightInRow = 0;
            Publish(count);
            PoseRecorder.Add(this);
            if (HasPose && _gpuState == GpuTrying) SetGpuState(GpuWorks);
            if (!Searching) Status = HasPose ? "Pratim" : "Tražim osobu…";
            LatencyMs = Smooth(LatencyMs, (float)(now - _sentArrivedMs));
            if (_lastResultMs > 0) TrackingFps = SmoothRate(TrackingFps, now - _lastResultMs);
            _lastResultMs = now;
        }

        /// <summary>
        /// Checks that the head is above the hips. A person lying on their side or upside down in the picture means the
        /// picture is turned wrong: the pose is thrown away and the picture is turned. An upright person fixes the way.
        /// </summary>
        bool CheckUpright(int used, double now, Vector2[] picture, float[] visibility)
        {
            float seen = Mathf.Min(Mathf.Min(visibility[11], visibility[12]), Mathf.Min(visibility[23], visibility[24]));
            Vector2 torso = (picture[11] + picture[12] - picture[23] - picture[24]) * 0.5f;
            if (seen < 0.5f || torso.magnitude < 0.04f)
            {
                _uprightInRow = 0;
                // Too little of the body to judge; the picture is kept while some of the person is seen.
                if (seen >= 0.3f || visibility[0] > 0.6f) _lastPersonMs = now;
                return true;
            }

            // Quarter turns clockwise that would bring the head to the top. The picture's y points down.
            int needed;
            if (-torso.y >= Mathf.Abs(torso.x)) needed = 0;
            else if (torso.y >= Mathf.Abs(torso.x)) needed = 2;
            else needed = torso.x > 0f ? 3 : 1;

            if (needed != 0)
            {
                _uprightInRow = 0;
                // A remembered way is kept: short glitches, for example while a scene loads, gave wrong turns on the iPhone.
                // Only a long time without anybody, or the OKRENI SLIKU button, searches again.
                if (OrientationLocked && !Searching) return false;
                if (used == Orientation)
                {
                    Debug.Log($"[PoseTracker] Person found lying turned in orientation {used}; turning by a further {needed * 90}°");
                    SetOrientation((used & 4) | ((used + needed) & 3), now);
                    _lastPersonMs = now;
                }
                return false;
            }

            _lastPersonMs = now;
            Searching = false;
            if (used != Orientation) return true;
            // The mirror image of the remembered way also shows the person upright, but with left and right exchanged.
            // The remembered way was checked with the raised right hand, so it is kept.
            if (OrientationLocked && used == Mirror(SavedOrientation))
            {
                Debug.Log($"[PoseTracker] Orientation {used} is the mirror image of the remembered {SavedOrientation}; going back to it");
                SetOrientation(SavedOrientation, now);
                return true;
            }
            if (++_uprightInRow >= StableResults && (!OrientationLocked || PlayerPrefs.GetInt(SettingsKey("orientation"), -1) != used))
            {
                OrientationLocked = true;
                PlayerPrefs.SetInt(SettingsKey("orientation"), used);
                PlayerPrefs.Save();
                if (SidesUnchecked) FileLog.Write("[PoseTracker] Left and right not yet checked for this orientation; the game will ask for the right hand");
                Debug.Log($"[PoseTracker] Person found upright: orientation {used} remembered for camera {CameraName} (camera reports angle {(_camera != null ? _camera.videoRotationAngle : 0)}, vertically mirrored {ReportedFlip})");
            }
            return true;
        }

        int SavedOrientation => PlayerPrefs.GetInt(SettingsKey("orientation"), 0) & 7;

        /// <summary>The way of turning that gives the same picture mirrored left-right: flipped and turned by a half turn.</summary>
        static int Mirror(int orientation) => ((orientation & 4) ^ 4) | ((orientation + 2) & 3);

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
            CopyUpright(_pixels, width, height, FlipRows, turns, buffer);
            if ((turns & 1) == 1) (width, height) = (height, width);
            if (_framesSent++ % 2 == 0) UpdatePreview(buffer, width, height);
            if (HandPose.Instance != null) HandPose.Instance.Offer(this, buffer, width, height);

            long timestamp = Math.Max(_lastTimestamp + 1, (long)now);
            _lastTimestamp = timestamp;
            _sentOrientation = Orientation;
            _frameWaiting = false;
            _busy = true;
            _sentAtMs = now;
            _sentArrivedMs = _frameArrivedMs;

            if (TestHoldResults) return;
            using var image = new MpImage(MpImageFormat.Types.Format.Srgba, width, height, width * 4, buffer.Reinterpret<byte>(4));
            _landmarker.DetectAsync(image, timestamp);
        }

        /// <summary>Copies the picture that goes to the pose tracking into a texture, so the player sees exactly that.</summary>
        void UpdatePreview(NativeArray<Color32> upright, int width, int height)
        {
            if (_preview == null || _preview.width != width || _preview.height != height)
            {
                if (_preview != null) Destroy(_preview);
                _preview = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "Tracking Picture", wrapMode = TextureWrapMode.Clamp };
            }
            _preview.SetPixelData(upright, 0);
            _preview.Apply(false);
        }

        /// <summary>
        /// Writes the picture upright with the top row first, as MediaPipe expects.
        /// Unity stores the bottom row first unless the picture is flipped (<paramref name="topRowFirst"/>).
        /// </summary>
        public static void CopyUpright(Color32[] source, int width, int height, bool topRowFirst, int quarterTurns, NativeArray<Color32> target)
        {
            int rowStep = topRowFirst ? width : -width;
            int topLeft = topRowFirst ? 0 : (height - 1) * width;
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

        /// <summary>
        /// For tests: uses a still picture instead of the camera, stored the way a camera might deliver it:
        /// turned clockwise by <c>orientation &amp; 3</c> quarter turns, then flipped upside down when bit 2 is set.
        /// </summary>
        public void SetTestImage(Texture2D picture, int orientation)
        {
            int turns = orientation & 3;
            bool flip = (orientation & 4) != 0;
            var pixels = picture.GetPixels32();
            int width = picture.width, height = picture.height;
            for (int t = 0; t < turns; t++)
            {
                // Clockwise, with y up: the output pixel (x, y) comes from (width - 1 - y, x).
                var turned = new Color32[pixels.Length];
                int newWidth = height, newHeight = width;
                for (int y = 0; y < newHeight; y++)
                    for (int x = 0; x < newWidth; x++)
                        turned[y * newWidth + x] = pixels[x * width + (width - 1 - y)];
                pixels = turned;
                width = newWidth;
                height = newHeight;
            }
            if (flip)
            {
                var flipped = new Color32[pixels.Length];
                for (int y = 0; y < height; y++) Array.Copy(pixels, y * width, flipped, (height - 1 - y) * width, width);
                pixels = flipped;
            }
            var result = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = $"Test picture {orientation}" };
            result.SetPixels32(pixels);
            result.Apply();
            if (testImage != null) Destroy(testImage);
            testImage = result;
            Debug.Log($"[PoseTracker] Test picture stored turned {turns * 90}°{(flip ? " and flipped" : "")}");
        }

        Texture2D[] _testVideo;
        float _testVideoFps, _testVideoStart;

        /// <summary>For tests: plays still pictures in a loop as if the camera delivered them.</summary>
        public void SetTestVideo(Texture2D[] frames, float fps)
        {
            _testVideo = frames;
            _testVideoFps = fps;
            _testVideoStart = Time.realtimeSinceStartup;
        }

        public float TestVideoTime => Time.realtimeSinceStartup - _testVideoStart;

        public static Texture2D LoadPicture(string path)
        {
            var loaded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            loaded.LoadImage(File.ReadAllBytes(path));
            return loaded;
        }

        // Runs on a MediaPipe thread.
        void OnResult(PoseLandmarkerResult result, MpImage image, long timestamp)
        {
            lock (_lock)
            {
                _pendingTimestamp = timestamp;
                _pendingInferenceMs = (float)(_clock.Elapsed.TotalMilliseconds - _sentAtMs);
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
                _pendingHasSecond = _pendingHasPose && result.poseWorldLandmarks.Count > 1 && result.poseLandmarks.Count > 1
                    && result.poseWorldLandmarks[1].landmarks.Count >= LandmarkCount;
                if (_pendingHasSecond)
                {
                    var world = result.poseWorldLandmarks[1].landmarks;
                    var picture = result.poseLandmarks[1].landmarks;
                    for (int i = 0; i < LandmarkCount; i++)
                    {
                        _pendingWorld2[i] = new Vector3(world[i].x, world[i].y, world[i].z);
                        _pendingPicture2[i] = new Vector2(picture[i].x, picture[i].y);
                        _pendingVisibility2[i] = picture[i].visibility ?? 1f;
                    }
                }
                _resultReady = true;
            }
        }

        void OnDestroy()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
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
