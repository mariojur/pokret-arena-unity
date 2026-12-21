using System;
using System.IO;
using Mediapipe.Tasks.Core;
using Mediapipe.Tasks.Vision.Core;
using Mediapipe.Tasks.Vision.HandLandmarker;
using Unity.Collections;
using UnityEngine;
using MpImage = Mediapipe.Image;
using MpImageFormat = Mediapipe.ImageFormat;

namespace PokretArena.Pose
{
    /// <summary>
    /// Tells an open hand from a fist, for clicking in menus: open hand = pointer, closing it = click.
    /// The whole picture is too small for a hand three metres away, so MediaPipe's hand tracking gets a square cut
    /// around the pointing wrist, a few times a second, and only while a menu wants it, so the games stay fast.
    /// </summary>
    public sealed class HandPose : MonoBehaviour
    {
        public enum State { Unknown, Open, Fist }

        const string ModelFile = "hand_landmarker.bytes";
        public const int CropSize = 224;
        const float Interval = 0.09f, ClickPause = 0.6f, OpenMemory = 1.5f;

        public static HandPose Instance { get; private set; }

        /// <summary>A menu shows the pointer: the hand is read. Off during play.</summary>
        public bool Wanted { get; set; }
        /// <summary>The wrist landmark (15 or 16, as the tracker names the player's sides) that points.</summary>
        public int Wrist { get; set; } = -1;
        public State Current { get; private set; }
        /// <summary>For tests without a camera.</summary>
        public State? TestState { get; set; }
        /// <summary>Hand readings per second, for the log.</summary>
        public float Rate { get; private set; }

        HandLandmarker _landmarker;
        NativeArray<Color32> _crop;
        bool _failed, _busy;
        long _timestamp;
        float _nextAt, _openSeenAt = -9f, _lastClick = -9f, _lastResultAt;
        int _fistInRow;
        readonly int[] _seenStates = new int[3];
        float _nextLog;
        bool _click;
        volatile int _pending = -1;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            _landmarker?.Close();
            _landmarker = null;
            if (_crop.IsCreated) _crop.Dispose();
        }

        /// <summary>True once for each closing of the open hand.</summary>
        public bool TakeClick()
        {
            bool click = _click;
            _click = false;
            return click;
        }

        void Update()
        {
            int result = _pending;
            if (TestState.HasValue) result = (int)TestState.Value;
            else if (result >= 0) _pending = -1;
            else if (Time.unscaledTime - _lastResultAt > 0.6f) Current = State.Unknown;
            if (result < 0 || !Wanted) return;
            if (!TestState.HasValue)
            {
                float since = Mathf.Max(Time.unscaledTime - _lastResultAt, 0.01f);
                Rate = Rate <= 0f ? 1f / since : Mathf.Lerp(Rate, 1f / since, 0.1f);
                _lastResultAt = Time.unscaledTime;
            }
            var state = (State)result;
            Current = state;
            _seenStates[(int)state]++;
            if (Time.unscaledTime > _nextLog)
            {
                // Shows from the phone's log how well the hand is read, since the fist is the only click.
                _nextLog = Time.unscaledTime + 5f;
                FileLog.Write($"[HandPose] readings: open {_seenStates[1]}, fist {_seenStates[2]}, unclear {_seenStates[0]}, {Rate:0} a second");
                _seenStates[0] = _seenStates[1] = _seenStates[2] = 0;
            }
            if (state == State.Open) { _openSeenAt = Time.unscaledTime; _fistInRow = 0; }
            if (state == State.Fist) _fistInRow++;
            // A click is the open hand closing: a fist held from before does not click again.
            bool needed = TestState.HasValue ? _fistInRow >= 1 : _fistInRow >= 2;
            if (state == State.Fist && needed && Time.unscaledTime - _openSeenAt < OpenMemory && Time.unscaledTime - _lastClick > ClickPause)
            {
                _click = true;
                _lastClick = Time.unscaledTime;
                _openSeenAt = -9f;
                FileLog.Write("[HandPose] Fist: click");
            }
        }

        /// <summary>A new hand picture is wanted now (for trackers that cut it out themselves, like Apple's).</summary>
        public bool Ready => Wanted && Wrist >= 0 && !_failed && !_busy && Time.unscaledTime >= _nextAt;

        /// <summary>The buffer to fill with the <see cref="CropSize"/> square around the hand, rows top first; then call <see cref="SendCrop"/>.</summary>
        public NativeArray<Color32> BeginCrop()
        {
            _nextAt = Time.unscaledTime + Interval;
            if (_landmarker == null && !Create()) return default;
            if (!_crop.IsCreated) _crop = new NativeArray<Color32>(CropSize * CropSize, Allocator.Persistent);
            return _crop;
        }

        public void SendCrop()
        {
            _timestamp = Math.Max(_timestamp + 1, (long)(Time.realtimeSinceStartupAsDouble * 1000));
            _busy = true;
            try
            {
                using var image = new MpImage(MpImageFormat.Types.Format.Srgba, CropSize, CropSize, CropSize * 4, _crop.Reinterpret<byte>(4));
                _landmarker.DetectAsync(image, _timestamp);
            }
            catch (Exception e)
            {
                _busy = false;
                Debug.LogWarning("[HandPose] " + e.Message);
            }
        }

        /// <summary>Where the hand is in the picture (0..1, rows down) and the side of the square around it, in shares of the picture height.</summary>
        public void HandSquare(PoseTracker tracker, float aspect, out Vector2 centre, out float side)
        {
            int elbow = Wrist == 15 ? 13 : 14, finger = Wrist == 15 ? 19 : 20;
            Vector2 Point(int i) => new Vector2(tracker.Picture[i].x * aspect, tracker.Picture[i].y);
            Vector2 wrist = Point(Wrist), arm = wrist - Point(elbow), tip = Point(finger);
            centre = Vector2.Lerp(wrist + arm * 0.35f, tip, 0.5f);
            centre.x /= aspect;
            side = Mathf.Max(arm.magnitude * 1.5f, 0.08f);
        }

        /// <summary>Called by the tracker with each upright camera picture.</summary>
        public void Offer(PoseTracker tracker, NativeArray<Color32> upright, int width, int height)
        {
            if (!Wanted || Wrist < 0 || _failed || _busy || Time.unscaledTime < _nextAt || !tracker.HasPose) return;
            _nextAt = Time.unscaledTime + Interval;
            if (_landmarker == null && !Create()) return;

            // The tracker's joints are as the player's sides; the picture may be the other way round.
            int elbow = Wrist == 15 ? 13 : 14, finger = Wrist == 15 ? 19 : 20;
            Vector2 Pixel(int i)
            {
                var p = tracker.Picture[i];
                return new Vector2((tracker.SwapSides ? 1f - p.x : p.x) * width, p.y * height);
            }
            Vector2 wrist = Pixel(Wrist), arm = wrist - Pixel(elbow), tip = Pixel(finger);
            // The hand is about half a forearm long, beyond the wrist.
            Vector2 centre = Vector2.Lerp(wrist + arm * 0.35f, tip, 0.5f);
            float side = Mathf.Max(arm.magnitude * 1.5f, height * 0.08f);
            if (!_crop.IsCreated) _crop = new NativeArray<Color32>(CropSize * CropSize, Allocator.Persistent);
            float step = side / CropSize;
            float left = centre.x - side * 0.5f, top = centre.y - side * 0.5f;
            for (int y = 0; y < CropSize; y++)
            {
                int sy = Mathf.Clamp((int)(top + y * step), 0, height - 1) * width;
                for (int x = 0; x < CropSize; x++)
                    _crop[y * CropSize + x] = upright[sy + Mathf.Clamp((int)(left + x * step), 0, width - 1)];
            }
            _timestamp = Math.Max(_timestamp + 1, (long)(Time.realtimeSinceStartupAsDouble * 1000));
            _busy = true;
            try
            {
                using var image = new MpImage(MpImageFormat.Types.Format.Srgba, CropSize, CropSize, CropSize * 4, _crop.Reinterpret<byte>(4));
                _landmarker.DetectAsync(image, _timestamp);
            }
            catch (Exception e)
            {
                _busy = false;
                Debug.LogWarning("[HandPose] " + e.Message);
            }
        }

        bool Create()
        {
            try
            {
                string path = Path.Combine(Application.streamingAssetsPath, ModelFile);
                var options = new HandLandmarkerOptions(new BaseOptions(BaseOptions.Delegate.CPU, modelAssetBuffer: File.ReadAllBytes(path)),
                    runningMode: RunningMode.LIVE_STREAM, numHands: 1, minHandDetectionConfidence: 0.4f,
                    minHandPresenceConfidence: 0.4f, minTrackingConfidence: 0.4f, resultCallback: OnResult);
                _landmarker = HandLandmarker.CreateFromOptions(options);
                FileLog.Write("[HandPose] Hand tracking started");
                return true;
            }
            catch (Exception e)
            {
                _failed = true;
                FileLog.Write("[HandPose] Hand tracking could not start: " + e.Message);
                return false;
            }
        }

        // Runs on a MediaPipe thread.
        void OnResult(HandLandmarkerResult result, MpImage image, long timestamp)
        {
            _busy = false;
            if (result.handLandmarks == null || result.handLandmarks.Count == 0 || result.handLandmarks[0].landmarks.Count < 21)
            {
                _pending = (int)State.Unknown;
                return;
            }
            var points = result.handLandmarks[0].landmarks;
            Vector2 P(int i) => new Vector2(points[i].x, points[i].y);
            _pending = (int)Classify(P);
        }

        /// <summary>
        /// A finger is curled when its tip is hardly further from the wrist than its knuckle, stretched when it is much further.
        /// Three of the four long fingers decide.
        /// </summary>
        public static State Classify(Func<int, Vector2> point)
        {
            Vector2 wrist = point(0);
            int curled = 0, stretched = 0;
            for (int finger = 0; finger < 4; finger++)
            {
                int knuckle = 5 + finger * 4, tip = knuckle + 3;
                float ratio = Vector2.Distance(point(tip), wrist) / Mathf.Max(Vector2.Distance(point(knuckle), wrist), 1e-4f);
                if (ratio < 1.3f) curled++;
                else if (ratio > 1.6f) stretched++;
            }
            return curled >= 3 ? State.Fist : stretched >= 3 ? State.Open : State.Unknown;
        }
    }
}
