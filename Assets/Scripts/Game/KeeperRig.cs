using PokretArena.Pose;
using UnityEngine;

namespace PokretArena.Game
{
    /// <summary>
    /// Moves the goalkeeper with the player's body. The arms follow the player's arms through inverse kinematics,
    /// a step to the side moves the keeper along the goal line, a jump lifts them and a squat lowers them.
    /// The keeper faces -z, like the player who faces the camera, so the tracker's body values fit directly.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class KeeperRig : MonoBehaviour
    {
        [Tooltip("Metres the keeper moves per metre the player steps. Measured against the player's own torso, so it does not depend on the camera or the distance.")]
        [SerializeField] float stepGain = 3f;
        /// <summary>A grown-up's torso, shoulders to hips, in metres. The player's torso in the picture gives the scale.</summary>
        const float TorsoMetres = 0.5f;
        [SerializeField] float sidewaysLimit = 3.3f;
        [SerializeField] float minCutoff = 1.2f, beta = 4f;

        Animator _animator;
        Transform _leftShoulder, _rightShoulder, _leftHand, _rightHand, _head, _hips, _neck, _leftFoot, _rightFoot, _leftKnee, _rightKnee;
        float _upperArm, _foreArm;
        readonly OneEuroFilter[] _filters = new OneEuroFilter[PoseTracker.LandmarkCount];
        readonly Vector3[] _joints = new Vector3[PoseTracker.LandmarkCount];
        OneEuroFilter _hipFilter;
        Vector3 _home, _hipPicture;
        float _x, _lift, _crouch, _weight, _lastResultTime, _baseHipY, _torso = 0.25f, _centreX = 0.5f;
        int _lastResultId;

        /// <summary>The player's standing position has been measured, so steps and jumps can be told apart.</summary>
        public bool Calibrated { get; private set; }
        /// <summary>Where the keeper looks. The game points it at the ball.</summary>
        public Vector3 LookTarget { get; set; }
        /// <summary>How much the player's pose is applied, 0 to 1. It fades when the player is lost.</summary>
        public float Weight => _weight;
        public float StepGain => stepGain;

        void Awake()
        {
            _animator = GetComponent<Animator>();
            _home = transform.position;
            _leftShoulder = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _rightShoulder = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            _leftHand = _animator.GetBoneTransform(HumanBodyBones.LeftHand);
            _rightHand = _animator.GetBoneTransform(HumanBodyBones.RightHand);
            _head = _animator.GetBoneTransform(HumanBodyBones.Head);
            _neck = _animator.GetBoneTransform(HumanBodyBones.Neck);
            _hips = _animator.GetBoneTransform(HumanBodyBones.Hips);
            _leftFoot = _animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            _rightFoot = _animator.GetBoneTransform(HumanBodyBones.RightFoot);
            _leftKnee = _animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            _rightKnee = _animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            var leftElbow = _animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _upperArm = Vector3.Distance(_leftShoulder.position, leftElbow.position);
            _foreArm = Vector3.Distance(leftElbow.position, _leftHand.position);
            LookTarget = transform.position + transform.forward * 10f + Vector3.up;
        }

        /// <summary>Takes the player's current position as the middle of the goal and their hips as standing height.</summary>
        public void Calibrate()
        {
            var tracker = PoseTracker.Instance;
            if (tracker == null || !tracker.HasPose) return;
            var p = tracker.Picture;
            Debug.Log("[KeeperRig] Calibrated: the player's position is the middle of the goal");
            Vector2 hips = (p[23] + p[24]) * 0.5f, shoulders = (p[11] + p[12]) * 0.5f;
            _centreX = hips.x;
            _baseHipY = hips.y;
            _torso = Mathf.Max(Vector2.Distance(hips, shoulders), 0.05f);
            _hipFilter = default;
            Calibrated = true;
        }

        void Update()
        {
            var tracker = PoseTracker.Instance;
            bool tracked = tracker != null && tracker.HasPose;
            if (tracked && tracker.ResultId != _lastResultId) ReadTracker(tracker);
            // When the start screen was skipped, the first trusted pose sets where the player stands.
            if (!Calibrated && tracker != null && tracker.Stable) Calibrate();

            float dt = Time.deltaTime;
            _weight = Mathf.MoveTowards(_weight, tracked ? 1f : 0f, dt * 3f);
            // A step of one metre is about two torsos; the keeper moves stepGain metres for it.
            float sideways = tracked && Calibrated ? Mathf.Clamp((_hipPicture.x - _centreX) / _torso * TorsoMetres * stepGain, -sidewaysLimit, sidewaysLimit) : 0f;
            float rise = tracked && Calibrated ? (_baseHipY - _hipPicture.y) / _torso : 0f;

            // Small changes of height are the player breathing or shifting weight. They are ignored.
            float lift = rise > 0.14f ? Mathf.Min((rise - 0.1f) * 1.6f, 0.95f) : 0f;
            float crouch = rise < -0.12f ? Mathf.Min((-rise - 0.08f) * 1.1f, 0.5f) : 0f;
            if (Calibrated && tracked && Mathf.Abs(rise) < 0.07f) _baseHipY = Mathf.Lerp(_baseHipY, _hipPicture.y, dt * 0.3f);

            _x = Mathf.Lerp(_x, sideways, 1f - Mathf.Exp(-dt / 0.06f));
            _lift = Mathf.Lerp(_lift, lift, 1f - Mathf.Exp(-dt / (lift > _lift ? 0.05f : 0.09f)));
            _crouch = Mathf.Lerp(_crouch, crouch, 1f - Mathf.Exp(-dt / 0.08f));
            // The keeper's local x points to their left, the same as the player's body values.
            transform.position = _home + transform.right * _x + Vector3.up * _lift;
        }

        void ReadTracker(PoseTracker tracker)
        {
            _lastResultId = tracker.ResultId;
            float dt = Mathf.Clamp(Time.time - _lastResultTime, 0.001f, 0.2f);
            _lastResultTime = Time.time;
            for (int i = 0; i < _joints.Length; i++) _joints[i] = _filters[i].Filter(tracker.Body[i], dt, minCutoff, beta);
            var p = tracker.Picture;
            _hipPicture = _hipFilter.Filter((p[23] + p[24]) * 0.5f, dt, minCutoff, beta);
        }

        void OnAnimatorIK(int layer)
        {
            var tracker = PoseTracker.Instance;
            _animator.SetLookAtWeight(1f, 0.15f, 0.7f, 1f, 0.6f);
            _animator.SetLookAtPosition(LookTarget);
            if (tracker == null || _weight <= 0.001f) return;

            Quaternion turn = transform.rotation;
            Vector3 down = Vector3.down * _crouch;

            // The feet stay where they are while the hips go down, so a squat bends the knees.
            if (_crouch > 0.01f && _lift < 0.02f)
                foreach (var foot in new[] { AvatarIKGoal.LeftFoot, AvatarIKGoal.RightFoot })
                {
                    Vector3 position = _animator.GetIKPosition(foot);
                    Quaternion rotation = _animator.GetIKRotation(foot);
                    _animator.SetIKPosition(foot, position);
                    _animator.SetIKRotation(foot, rotation);
                    _animator.SetIKPositionWeight(foot, 1f);
                    _animator.SetIKRotationWeight(foot, 1f);
                }
            _animator.bodyPosition += down;

            // Leaning to the side tilts the body around the hips.
            Vector3 spine = (_joints[11] + _joints[12] - _joints[23] - _joints[24]) * 0.5f;
            spine.z = 0f;
            if (spine.sqrMagnitude > 0.01f)
            {
                Quaternion lean = Quaternion.FromToRotation(Vector3.up, spine.normalized);
                lean = Quaternion.Slerp(Quaternion.identity, lean, 0.9f * _weight);
                _animator.bodyRotation = turn * lean * Quaternion.Inverse(turn) * _animator.bodyRotation;
            }

            Vector3 bodyShift = down;
            // The arm on the player's left (+x) drives the keeper's left arm. The tracking sometimes names the
            // two arms the other way round, so the side is taken from where the shoulders are.
            bool named = _joints[11].x >= _joints[12].x;
            ReachArm(AvatarIKGoal.LeftHand, AvatarIKHint.LeftElbow, _leftShoulder.position + bodyShift, named ? 11 : 12, named ? 13 : 14, named ? 15 : 16, turn, tracker);
            ReachArm(AvatarIKGoal.RightHand, AvatarIKHint.RightElbow, _rightShoulder.position + bodyShift, named ? 12 : 11, named ? 14 : 13, named ? 16 : 15, turn, tracker);
        }

        /// <summary>Points the arm the way the player's arm points, at the character's own arm length.</summary>
        void ReachArm(AvatarIKGoal hand, AvatarIKHint elbowHint, Vector3 shoulder, int s, int e, int w, Quaternion turn, PoseTracker tracker)
        {
            float seen = Mathf.InverseLerp(0.35f, 0.7f, Mathf.Min(tracker.Visibility[e], tracker.Visibility[w]));
            float weight = seen * _weight;
            Vector3 toElbow = _joints[e] - _joints[s], toWrist = _joints[w] - _joints[s];
            if (weight <= 0.001f || toWrist.sqrMagnitude < 1e-4f || toElbow.sqrMagnitude < 1e-4f)
            {
                _animator.SetIKPositionWeight(hand, 0f);
                _animator.SetIKHintPositionWeight(elbowHint, 0f);
                return;
            }

            // The reach keeps how bent the player's arm is, measured against the length of their own arm.
            float playerArm = Vector3.Distance(_joints[s], _joints[e]) + Vector3.Distance(_joints[e], _joints[w]);
            float stretch = Mathf.Clamp(toWrist.magnitude / Mathf.Max(playerArm, 0.05f), 0.35f, 1f);
            Vector3 target = shoulder + turn * toWrist.normalized * ((_upperArm + _foreArm) * stretch);
            Vector3 elbow = shoulder + turn * toElbow.normalized * _upperArm;

            _animator.SetIKPosition(hand, target);
            _animator.SetIKPositionWeight(hand, weight);
            _animator.SetIKHintPosition(elbowHint, elbow);
            _animator.SetIKHintPositionWeight(elbowHint, weight * 0.8f);
        }

        /// <summary>
        /// Checks whether a ball moving from <paramref name="from"/> to <paramref name="to"/> touches the keeper.
        /// Gives the point of contact on the keeper.
        /// </summary>
        public bool Touches(Vector3 from, Vector3 to, float ballRadius, out Vector3 contact)
        {
            Vector3 closest = default;
            float best = float.MaxValue;
            bool hit = false;
            void Check(Vector3 a, Vector3 b, float radius)
            {
                float distance = SegmentDistance(from, to, a, b, out Vector3 onKeeper);
                if (distance < radius + ballRadius && distance < best)
                {
                    best = distance;
                    closest = onKeeper;
                    hit = true;
                }
            }
            // The hands get a generous reach: a fingertip save should count.
            // Generous: on a TV, at this speed, a ball that grazes the glove should count as saved.
            Check(_leftHand.position, _leftHand.position, 0.3f);
            Check(_rightHand.position, _rightHand.position, 0.3f);
            Check(_head.position, _head.position, 0.18f);
            Check(_hips.position, _neck.position, 0.24f);
            Check(_leftShoulder.position, _leftHand.position, 0.08f);
            Check(_rightShoulder.position, _rightHand.position, 0.08f);
            Check(_hips.position, _leftKnee.position, 0.1f);
            Check(_hips.position, _rightKnee.position, 0.1f);
            Check(_leftKnee.position, _leftFoot.position, 0.08f);
            Check(_rightKnee.position, _rightFoot.position, 0.08f);
            contact = closest;
            return hit;
        }

        public Vector3 LeftShoulder => _leftShoulder.position;
        public Vector3 RightShoulder => _rightShoulder.position;
        public float ArmLength => _upperArm + _foreArm;

        /// <summary>Shortest distance between two segments, and the closest point on the second one.</summary>
        static float SegmentDistance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 onSecond)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s, t;
            if (a <= 1e-8f && e <= 1e-8f) { s = t = 0f; }
            else if (a <= 1e-8f) { s = 0f; t = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-8f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                else
                {
                    float b = Vector3.Dot(d1, d2), denominator = a * e - b * b;
                    s = denominator > 1e-8f ? Mathf.Clamp01((b * f - c * e) / denominator) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            onSecond = p2 + d2 * t;
            return Vector3.Distance(p1 + d1 * s, onSecond);
        }
    }
}
