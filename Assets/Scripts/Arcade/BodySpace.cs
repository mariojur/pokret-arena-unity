using PokretArena.Pose;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The player's joints in the game world, in metres, on the plane z = 0, seen from behind:
    /// world +x is the player's right, +y is up, and the player looks towards +z (into the screen).
    /// Built from the camera picture, which MediaPipe tracks best. The size of the player's torso in the picture
    /// gives the scale, so steps, jumps and reaches are about the real distances whatever the camera and distance.
    /// </summary>
    public sealed class BodySpace : MonoBehaviour
    {
        public const int Nose = 0, LeftShoulder = 11, RightShoulder = 12, LeftElbow = 13, RightElbow = 14, LeftWrist = 15, RightWrist = 16,
            LeftIndex = 19, RightIndex = 20, LeftHip = 23, RightHip = 24, LeftKnee = 25, RightKnee = 26, LeftAnkle = 27, RightAnkle = 28,
            LeftFoot = 31, RightFoot = 32;

        /// <summary>Shoulders to hips of a grown-up, in metres.</summary>
        const float TorsoMetres = 0.52f;
        /// <summary>Where the hips are when the player stands normally.</summary>
        public const float HipHeight = 1f;

        public static BodySpace Instance { get; private set; }
        /// <summary>The second person, in games for two.</summary>
        public static BodySpace Second { get; private set; }

        /// <summary>0 for the tracker's first person, 1 for the second.</summary>
        public int person;

        readonly Vector3[] _joints = new Vector3[PoseTracker.LandmarkCount];
        readonly Vector3[] _previous = new Vector3[PoseTracker.LandmarkCount];
        readonly Vector3[] _shown = new Vector3[PoseTracker.LandmarkCount];
        readonly float[] _seen = new float[PoseTracker.LandmarkCount];
        bool _hasShown;
        static readonly int[] LeftArm = { 13, 15, 17, 19, 21 }, RightArm = { 14, 16, 18, 20, 22 };
        readonly Vector3[] _handSpeed = new Vector3[2];
        readonly Vector3[] _handPrevious = new Vector3[2];
        readonly Vector3[] _hand = new Vector3[2];
        readonly float[] _forward = new float[2], _forwardSpeed = new float[2];
        int _lastResult = -1;
        float _lastResultTime, _scale, _baseHipY = -1f, _visibleWeight;
        bool _hasScale;

        /// <summary>True while the player is seen.</summary>
        public bool Visible { get; private set; }
        /// <summary>The two players are over each other: this could be the other one, so nothing they do counts now.</summary>
        public bool Doubtful { get; private set; }
        /// <summary>0..1, fades in and out with <see cref="Visible"/>, for drawing.</summary>
        public float Weight => _visibleWeight;
        /// <summary>Counts every new tracking result; games read hand movement once per result.</summary>
        public int Frame { get; private set; }
        /// <summary>Seconds between the last two results.</summary>
        public float FrameTime { get; private set; } = 1f / 30f;

        public Vector3 Joint(int index) => _joints[index];
        /// <summary>
        /// The joint for drawing: tracking gives 25-30 results a second, the screen shows 60 frames, so this glides
        /// to each new result in about a third of a tracking frame (about 10 ms of lag) instead of stepping.
        /// </summary>
        public Vector3 Shown(int index) => _shown[index];
        /// <summary>How sure the tracker is of a joint, 0 to 1 (held-back outliers count as unsure).</summary>
        public float Seen(int index) => _seen[index];
        /// <summary>The player's left (0) or right (1) hand, a little beyond the wrist towards the fingers.</summary>
        public Vector3 Hand(int side) => _hand[side];
        public Vector3 HandPrevious(int side) => _handPrevious[side];
        /// <summary>Metres per second.</summary>
        public Vector3 HandSpeed(int side) => _handSpeed[side];
        /// <summary>How far the hand is in front of its shoulder towards the camera, in metres (MediaPipe's depth guess).</summary>
        public float Forward(int side) => _forward[side];
        /// <summary>Metres per second towards the camera; a straight punch is fast here but hardly moves in the picture.</summary>
        public float ForwardSpeed(int side) => _forwardSpeed[side];
        public Vector3 Head => _joints[Nose] + Vector3.up * 0.05f;
        public Vector3 Hips => (_joints[LeftHip] + _joints[RightHip]) * 0.5f;
        public Vector3 Shoulders => (_joints[LeftShoulder] + _joints[RightShoulder]) * 0.5f;
        /// <summary>Both hands are clearly above the head: the start and pause gesture.</summary>
        public bool BothHandsUp => Visible && HandUp(0) && HandUp(1);
        /// <summary>The hand is above the head.</summary>
        public bool HandUp(int side) => _joints[side == 0 ? LeftWrist : RightWrist].y > _joints[Nose].y + 0.08f;
        /// <summary>How far the hips are above standing height; negative while ducking.</summary>
        public float Rise => Hips.y - HipHeight;
        /// <summary>The ankles' height in the camera picture (0 top, 1 bottom): lower in the picture is closer to the camera.</summary>
        public float AnklePictureY { get; private set; } = -1f;
        /// <summary>The shoulders' width in the camera picture, in shares of its height: wider is closer.</summary>
        public float ShoulderPictureWidth { get; private set; }

        public static BodySpace Ensure()
        {
            if (Instance != null) return Instance;
            return new GameObject("Body Space").AddComponent<BodySpace>();
        }

        public static BodySpace EnsureSecond()
        {
            if (Second != null) return Second;
            var go = new GameObject("Body Space 2");
            go.SetActive(false);
            var body = go.AddComponent<BodySpace>();
            body.person = 1;
            go.SetActive(true);
            return body;
        }

        void Awake()
        {
            if (person == 0) Instance = this;
            else Second = this;
            for (int i = 0; i < _joints.Length; i++) _joints[i] = new Vector3(0f, HipHeight, 0f);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (Second == this) Second = null;
        }

        void Update()
        {
            var tracker = PoseTracker.Instance;
            bool has = tracker != null && (person == 0 ? tracker.HasPose : tracker.HasSecond);
            var visibility = tracker == null ? null : person == 0 ? tracker.Visibility : tracker.Visibility2;
            bool seen = has && Mathf.Min(visibility[LeftShoulder], visibility[RightShoulder]) > 0.4f;
            Visible = seen;
            _visibleWeight = Mathf.MoveTowards(_visibleWeight, seen ? 1f : 0f, Time.deltaTime * 4f);
            // During a round for two, a body that could be the other player's is not read: it stays as it was.
            Doubtful = seen && tracker.People.Ambiguous && !tracker.AllowReorder;
            if (seen && !Doubtful && tracker.ResultId != _lastResult) Read(tracker);
            Glide();
        }

        void Glide()
        {
            if (Frame == 0) return;
            float k = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.012f, FrameTime * 0.3f));
            for (int i = 0; i < _shown.Length; i++)
            {
                // A jump of more than half a metre (a new player, a lost and found joint) is shown at once.
                if (!_hasShown || (_shown[i] - _joints[i]).sqrMagnitude > 0.25f) _shown[i] = _joints[i];
                else _shown[i] = Vector3.Lerp(_shown[i], _joints[i], k);
            }
            _hasShown = true;
        }

        void Read(PoseTracker tracker)
        {
            _lastResult = tracker.ResultId;
            float now = Time.time;
            float dt = Mathf.Clamp(now - _lastResultTime, 0.01f, 0.2f);
            _lastResultTime = now;
            FrameTime = dt;

            var p = person == 0 ? tracker.Picture : tracker.Picture2;
            var seenAt = person == 0 ? tracker.Visibility : tracker.Visibility2;
            var depth = person == 0 ? tracker.Body : tracker.Body2;
            // Picture values are shares of the width and the height; the width is longer.
            float aspect = tracker.PictureAspect;

            Vector2 hips = (p[LeftHip] + p[RightHip]) * 0.5f, shoulders = (p[LeftShoulder] + p[RightShoulder]) * 0.5f;
            float torso = new Vector2((shoulders.x - hips.x) * aspect, shoulders.y - hips.y).magnitude;
            ShoulderPictureWidth = Mathf.Abs(p[LeftShoulder].x - p[RightShoulder].x) * aspect;
            if (Mathf.Min(seenAt[LeftAnkle], seenAt[RightAnkle]) > 0.3f) AnklePictureY = (p[LeftAnkle].y + p[RightAnkle].y) * 0.5f;
            else if (Mathf.Max(seenAt[LeftAnkle], seenAt[RightAnkle]) > 0.3f) AnklePictureY = seenAt[LeftAnkle] > seenAt[RightAnkle] ? p[LeftAnkle].y : p[RightAnkle].y;
            bool hipsSeen = Mathf.Min(seenAt[LeftHip], seenAt[RightHip]) > 0.3f;
            if (hipsSeen && torso > 0.03f)
            {
                float scale = TorsoMetres / torso;
                // The scale follows slowly: it changes only when the player walks closer or further away.
                _scale = _hasScale ? Mathf.Lerp(_scale, scale, 1f - Mathf.Exp(-dt / 1.2f)) : scale;
                _hasScale = true;
            }
            if (!_hasScale) _scale = 3f;

            // Standing height follows slowly too, so a jump or a duck shows, but a different camera height does not.
            float hipY = hipsSeen ? hips.y : shoulders.y + torso;
            if (_baseHipY < 0f) _baseHipY = hipY;
            float offset = (_baseHipY - hipY) * _scale;
            float follow = Mathf.Abs(offset) < 0.08f ? 1.5f : offset < 0f ? 6f : 25f;
            _baseHipY = Mathf.Lerp(_baseHipY, hipY, 1f - Mathf.Exp(-dt / follow));

            for (int i = 0; i < _joints.Length; i++)
            {
                // Mirror: the picture shows the player's right on its left, the world shows it on the right.
                // The tracker has already smoothed the joints (One Euro) and held outliers back, so they are used as they are.
                _previous[i] = _joints[i];
                _seen[i] = seenAt[i];
                _joints[i] = new Vector3((0.5f - p[i].x) * aspect * _scale, HipHeight + (_baseHipY - p[i].y) * _scale, 0f);
            }
            // The arms also get depth: how far each hand and elbow is in front of its shoulder (MediaPipe's guess, in metres),
            // so a straight punch reaches forward on screen instead of looking like a hand pulled back.
            for (int side = 0; side < 2; side++)
            {
                int shoulder = side == 0 ? LeftShoulder : RightShoulder;
                foreach (int joint in side == 0 ? LeftArm : RightArm)
                    _joints[joint].z = Mathf.Clamp(depth[shoulder].z - depth[joint].z, -0.25f, 0.75f);
            }

            for (int side = 0; side < 2; side++)
            {
                // Each hand keeps its landmark, so crossing the arms does not make a hand jump.
                int wrist = side == 0 ? LeftWrist : RightWrist;
                int finger = wrist == LeftWrist ? LeftIndex : RightIndex, elbow = wrist == LeftWrist ? LeftElbow : RightElbow;
                Vector3 along = (_joints[wrist] - _joints[elbow]);
                Vector3 hand = _joints[wrist] + (along.sqrMagnitude > 1e-4f ? along.normalized * 0.07f : Vector3.zero);
                if (seenAt[finger] > 0.5f) hand = Vector3.Lerp(hand, _joints[finger], 0.5f);
                _handPrevious[side] = Frame == 0 ? hand : _hand[side];
                _hand[side] = hand;
                // Speed across the picture only; movement towards the camera is ForwardSpeed.
                Vector3 speed = (_hand[side] - _handPrevious[side]) / dt;
                speed.z = 0f;
                int shoulder = side == 0 ? LeftShoulder : RightShoulder;
                float forward = depth[shoulder].z - depth[wrist].z;
                float forwardSpeed = Frame == 0 ? 0f : (forward - _forward[side]) / dt;
                _forward[side] = Mathf.Lerp(_forward[side], forward, 0.6f);
                _forwardSpeed[side] = Mathf.Lerp(_forwardSpeed[side], forwardSpeed, 0.6f);
                _handSpeed[side] = Vector3.Lerp(_handSpeed[side], speed, 0.7f);
            }
            Frame++;
            Motion.Read(dt);
        }

        PlayerMotion _motion;
        /// <summary>This player's speeds and recognised moves.</summary>
        public PlayerMotion Motion => _motion ??= new PlayerMotion(this);
    }
}
