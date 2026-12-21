using System.Collections;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif
using UnityEngine;

namespace PokretArena.Pose
{
    /// <summary>
    /// Our own iPhone camera (AVFoundation) with Apple Vision's body pose for two people
    /// (<c>Assets/Plugins/iOS/PokretCamera.mm</c>; design in <c>Docs/ios-native-tracking.md</c>).
    /// Vision gives 19 points in the picture and no depth. <see cref="Fill"/> makes the 33 landmarks the games use:
    /// fingers and toes from the joints before them, and the hands' depth from how short the arm looks.
    /// A choice in the settings; MediaPipe stays the default until the phone's log shows which is better.
    /// </summary>
    public sealed class VisionBodySource : MonoBehaviour
    {
        public const int Points = 19, Values = 2 * Points * 3;

        /// <summary>The plugin's point for the landmarks that Vision has, in the plugin's order.</summary>
        static readonly int[] Landmark = { 0, 2, 5, 7, 8, 11, 12, 13, 14, 15, 16, 23, 24, 25, 26, 27, 28 };

        /// <summary>The longest an arm has looked, over the torso, per person and arm; forgotten slowly.</summary>
        sealed class Arms
        {
            public readonly float[] upper = { 0.6f, 0.6f }, fore = { 0.52f, 0.52f };
        }

        static readonly Arms[] Measured = { new Arms(), new Arms() };

        /// <summary>Points of one person (x, y, confidence; from <paramref name="at"/>) into the tracker's three forms.</summary>
        public static void Fill(float[] points, int at, int person, float aspect, Vector3[] body, Vector2[] picture, float[] visibility)
        {
            for (int i = 0; i < Landmark.Length; i++)
            {
                picture[Landmark[i]] = new Vector2(points[at + i * 3], points[at + i * 3 + 1]);
                visibility[Landmark[i]] = points[at + i * 3 + 2];
            }
            void Copy(int from, int to) { picture[to] = picture[from]; visibility[to] = visibility[from]; }
            void Beyond(int before, int from, int to, float share)
            {
                picture[to] = picture[from] + (picture[from] - picture[before]) * share;
                visibility[to] = visibility[from] * 0.9f;
            }
            Copy(2, 1); Copy(2, 3); Copy(5, 4); Copy(5, 6); Copy(0, 9); Copy(0, 10);
            for (int s = 0; s < 2; s++)
            {
                Beyond(13 + s, 15 + s, 17 + s, 0.28f);
                Beyond(13 + s, 15 + s, 19 + s, 0.32f);
                Beyond(13 + s, 15 + s, 21 + s, 0.2f);
                Copy(27 + s, 29 + s);
                Beyond(25 + s, 27 + s, 31 + s, 0.12f);
            }

            // Metres around the hips, from the picture: the torso is 0.52 m.
            Vector2 Flat(int i) => new Vector2(picture[i].x * aspect, picture[i].y);
            Vector2 hips = (Flat(23) + Flat(24)) * 0.5f, shoulders = (Flat(11) + Flat(12)) * 0.5f;
            float torso = Mathf.Max((shoulders - hips).magnitude, 0.03f), scale = 0.52f / torso;
            for (int i = 0; i < PoseTracker.LandmarkCount; i++)
            {
                Vector2 p = (Flat(i) - hips) * scale;
                body[i] = new Vector3(p.x, -p.y, 0f);
            }
            var arms = Measured[person];
            for (int s = 0; s < 2; s++)
            {
                if (Mathf.Min(visibility[11 + s], visibility[13 + s], visibility[15 + s]) < 0.3f) continue;
                float upper = ((Vector2)(body[13 + s] - body[11 + s])).magnitude, fore = ((Vector2)(body[15 + s] - body[13 + s])).magnitude;
                arms.upper[s] = Longest(arms.upper[s], upper / 0.52f, 0.5f, 0.75f);
                arms.fore[s] = Longest(arms.fore[s], fore / 0.52f, 0.44f, 0.65f);
                // What is missing of the length points at the camera (smaller z): hands are hardly ever behind the back.
                body[13 + s].z = -Depth(arms.upper[s] * 0.52f, upper) * 0.6f;
                body[15 + s].z = body[13 + s].z - Depth(arms.fore[s] * 0.52f, fore);
                body[17 + s].z = body[19 + s].z = body[21 + s].z = body[15 + s].z;
            }
        }

        static float Longest(float now, float seen, float least, float most) => Mathf.Clamp(Mathf.Max(seen, now * 0.9995f), least, most);

        static float Depth(float length, float seen) => Mathf.Sqrt(Mathf.Max(0f, length * length - seen * seen));

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int pokret_start(int camera);
        [DllImport("__Internal")] static extern void pokret_stop();
        [DllImport("__Internal")] static extern void pokret_turn(int turned);
        [DllImport("__Internal")] static extern int pokret_latest([Out] float[] points, int capacity, [Out] float[] times);
        [DllImport("__Internal")] static extern int pokret_picture(float left, float top, float width, float height, [Out] Color32[] rgba, int outWidth, int outHeight);
        [DllImport("__Internal")] static extern void pokret_stats([Out] int[] values);

        const float Aspect = 1280f / 720f;
        const int PreviewWidth = 480, PreviewHeight = 270;

        static VisionBodySource _instance;
        PoseTracker _tracker;
        readonly float[] _points = new float[Values], _times = new float[2];
        readonly int[] _stats = new int[5];
        readonly Vector3[][] _body = { new Vector3[PoseTracker.LandmarkCount], new Vector3[PoseTracker.LandmarkCount] };
        readonly Vector2[][] _picture = { new Vector2[PoseTracker.LandmarkCount], new Vector2[PoseTracker.LandmarkCount] };
        readonly float[][] _visibility = { new float[PoseTracker.LandmarkCount], new float[PoseTracker.LandmarkCount] };
        Texture2D _preview;
        readonly Color32[] _previewPixels = new Color32[PreviewWidth * PreviewHeight], _handPixels = new Color32[HandPose.CropSize * HandPose.CropSize];
        float _previewAt, _logAt;
        int _pictures;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            PoseTracker.VisionStart = Begin;
            PoseTracker.VisionStop = End;
        }

        static IEnumerator Begin(PoseTracker tracker)
        {
            tracker.AppleResult = false;
            int camera = tracker.Choice == PoseTracker.CameraChoice.RearUltraWide ? 0 : tracker.Choice == PoseTracker.CameraChoice.RearWide ? 1 : 2;
            if (_instance == null)
            {
                var go = new GameObject("Vision Body Tracking");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<VisionBodySource>();
            }
            _instance.enabled = false;
            _instance._tracker = tracker;
            if (pokret_start(camera) == 0)
            {
                FileLog.Write("[Vision] The camera could not start");
                yield break;
            }
            // It runs once the first picture has been worked through.
            float until = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < until)
            {
                _instance.Turn();
                if (pokret_latest(_instance._points, Values, _instance._times) >= 0)
                {
                    FileLog.Write($"[Vision] Runs: camera {camera}, first picture {_instance._times[0]:0} ms old, Vision {_instance._times[1]:0} ms");
                    _instance.enabled = true;
                    tracker.AppleResult = true;
                    yield break;
                }
                yield return null;
            }
            FileLog.Write("[Vision] No picture in 5 s");
            pokret_stop();
        }

        static void End()
        {
            if (_instance != null) _instance.enabled = false;
            pokret_stop();
            FileLog.Write("[Vision] Stopped");
        }

        /// <summary>The rear sensor is the right way up with the phone one way round; the front one the other way.</summary>
        void Turn() => pokret_turn((Screen.orientation == ScreenOrientation.LandscapeRight) != (_tracker.Choice == PoseTracker.CameraChoice.Front) ? 1 : 0);

        void Update()
        {
            if (_tracker == null) return;
            Turn();
            int people = pokret_latest(_points, Values, _times);
            if (people >= 0)
            {
                for (int p = 0; p < people; p++) Fill(_points, p * Points * 3, p, Aspect, _body[p], _picture[p], _visibility[p]);
                _tracker.FeedPeople(people, _body, _picture, _visibility, _times[0], _times[1], Aspect);
                Hand();
            }
            if (Time.unscaledTime > _previewAt)
            {
                // Ten pictures a second are enough to see oneself.
                _previewAt = Time.unscaledTime + 0.1f;
                Preview();
            }
            if (Time.unscaledTime < _logAt) return;
            _logAt = Time.unscaledTime + 5f;
            pokret_stats(_stats);
            FileLog.Write($"[Vision] camera {(_stats[0] - _pictures) / 5f:0} fps, dropped {_stats[1]}, interruptions {_stats[2]}, errors {_stats[3]}, running {_stats[4]}, picture {_times[0]:0} ms old, Vision {_times[1]:0} ms");
            _pictures = _stats[0];
        }

        void Preview()
        {
            if (_preview == null) _preview = new Texture2D(PreviewWidth, PreviewHeight, TextureFormat.RGBA32, false) { name = "Vision Camera Picture", wrapMode = TextureWrapMode.Clamp };
            if (pokret_picture(0f, 0f, 1f, 1f, _previewPixels, PreviewWidth, PreviewHeight) == 0) return;
            _preview.SetPixelData(_previewPixels, 0);
            _preview.Apply(false);
            _tracker.SetPreview(_preview);
        }

        /// <summary>The square around the pointing hand, for the open hand / fist reader.</summary>
        void Hand()
        {
            var hand = HandPose.Instance;
            if (hand == null || !hand.Ready || !_tracker.HasPose) return;
            hand.HandSquare(_tracker, Aspect, out var centre, out float side);
            var buffer = hand.BeginCrop();
            if (!buffer.IsCreated) return;
            float wide = side / Aspect;
            if (pokret_picture(centre.x - wide * 0.5f, centre.y - side * 0.5f, wide, side, _handPixels, HandPose.CropSize, HandPose.CropSize) == 0) return;
            buffer.CopyFrom(_handPixels);
            hand.SendCrop();
        }
#endif
    }
}
