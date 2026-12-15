using UnityEngine;

namespace PokretArena.Pose
{
    /// <summary>
    /// A simple figure made of primitives that copies the player. It takes only the direction of each
    /// limb from the tracker and keeps its own limb lengths, so its proportions never wobble.
    /// Limbs the camera cannot see return to a standing pose.
    /// "Left" means the player's left, which is on the left of the screen because the figure is a mirror image.
    /// </summary>
    public sealed class MirrorAvatar : MonoBehaviour
    {
        const float HipHalf = 0.10f, SpineLength = 0.50f, ShoulderHalf = 0.20f;
        const float UpperArm = 0.28f, Forearm = 0.25f, HandOffset = 0.055f;
        const float Thigh = 0.43f, Shin = 0.42f, AnkleHeight = 0.07f;

        [System.Serializable]
        public struct Limb
        {
            public Transform upper, lower, middleJoint, endJoint, end;
        }

        [SerializeField] PoseTracker tracker;
        [SerializeField] float minCutoff = 1.5f;
        [SerializeField] float beta = 5f;
        [Tooltip("Seconds over which the figure glides between two tracking results.")]
        [SerializeField] float glideTime = 0.025f;
        [SerializeField] float sidewaysRange = 2.2f;
        [SerializeField] Transform pelvis, abdomen, chest, neck, head, shoulderBar;
        [SerializeField] Limb leftArm, rightArm, leftLeg, rightLeg;

        readonly OneEuroFilter[] _filters = new OneEuroFilter[PoseTracker.LandmarkCount];
        readonly Vector3[] _target = new Vector3[PoseTracker.LandmarkCount];
        readonly Vector3[] _joints = new Vector3[PoseTracker.LandmarkCount];
        readonly float[] _weight = new float[PoseTracker.LandmarkCount];
        OneEuroFilter _sidewaysFilter;
        float _targetX, _rootX, _presence, _lastResultTime;
        int _lastResultId;
        bool _started;

        public void Assign(PoseTracker source, Transform[] body, Limb[] limbs)
        {
            tracker = source;
            pelvis = body[0];
            abdomen = body[1];
            chest = body[2];
            neck = body[3];
            head = body[4];
            shoulderBar = body[5];
            leftArm = limbs[0];
            rightArm = limbs[1];
            leftLeg = limbs[2];
            rightLeg = limbs[3];
        }

        void LateUpdate()
        {
            if (tracker.ResultId != _lastResultId) ReadTracker();

            float glide = 1f - Mathf.Exp(-Time.deltaTime / glideTime);
            float slow = 1f - Mathf.Exp(-Time.deltaTime / 0.2f);
            bool tracked = tracker.HasPose;
            _presence = Mathf.Lerp(_presence, tracked ? 1f : 0f, slow);
            _rootX = Mathf.Lerp(_rootX, tracked ? _targetX : 0f, tracked ? glide : slow);
            for (int i = 0; i < _joints.Length; i++)
            {
                _joints[i] = Vector3.Lerp(_joints[i], _target[i], glide);
                float seen = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.6f, tracker.Visibility[i]));
                _weight[i] = Mathf.Lerp(_weight[i], seen, slow);
            }

            ApplyPose();
        }

        void ReadTracker()
        {
            _lastResultId = tracker.ResultId;
            if (!tracker.HasPose) return;

            float dt = Mathf.Clamp(Time.time - _lastResultTime, 0.001f, 0.2f);
            _lastResultTime = Time.time;
            for (int i = 0; i < _target.Length; i++)
                _target[i] = _filters[i].Filter(tracker.World[i], dt, minCutoff, beta);

            float centre = (tracker.Picture[11].x + tracker.Picture[12].x) * 0.5f;
            _targetX = _sidewaysFilter.Filter(new Vector3((0.5f - centre) * sidewaysRange, 0f, 0f), dt, minCutoff, beta).x;

            if (_started) return;
            _started = true;
            _target.CopyTo(_joints, 0);
        }

        /// <summary>Direction from joint a to joint b, or the standing direction where they are not visible.</summary>
        Vector3 Direction(int a, int b, Vector3 standing)
        {
            Vector3 measured = _joints[b] - _joints[a];
            float weight = _presence * Mathf.Min(_weight[a], _weight[b]);
            if (measured.sqrMagnitude < 1e-6f || weight < 0.001f) return standing;
            return Vector3.Slerp(standing, measured.normalized, weight).normalized;
        }

        void ApplyPose()
        {
            float bodyWeight = _presence * Mathf.Min(_weight[23], _weight[24]);
            Vector3 measuredSpine = (_joints[11] + _joints[12] - _joints[23] - _joints[24]) * 0.5f;
            Vector3 spine = measuredSpine.sqrMagnitude > 1e-4f
                ? Vector3.Slerp(Vector3.up, measuredSpine.normalized, bodyWeight).normalized
                : Vector3.up;

            Vector3 hipLeft = Direction(24, 23, Vector3.left);
            Vector3 shoulderLeft = Direction(12, 11, Vector3.left);
            Vector3 hipForward = Vector3.Cross(hipLeft, spine).normalized;
            Vector3 chestForward = Vector3.Cross(shoulderLeft, spine).normalized;

            // Everything is laid out around the pelvis and then lowered so the lower foot stands on the floor.
            Vector3 kneeL = hipLeft * HipHalf + Direction(23, 25, Vector3.down) * Thigh;
            Vector3 kneeR = -hipLeft * HipHalf + Direction(24, 26, Vector3.down) * Thigh;
            Vector3 ankleL = kneeL + Direction(25, 27, Vector3.down) * Shin;
            Vector3 ankleR = kneeR + Direction(26, 28, Vector3.down) * Shin;
            Vector3 root = new Vector3(_rootX, AnkleHeight - Mathf.Min(ankleL.y, ankleR.y), 0f);
            Vector3 chestTop = root + spine * SpineLength;

            Place(pelvis, root + spine * 0.02f, hipForward, spine);
            Place(abdomen, root + spine * 0.17f, hipForward + chestForward, spine);
            Place(chest, root + spine * 0.36f, chestForward, spine);

            Vector3 shoulderL = chestTop + shoulderLeft * ShoulderHalf;
            Vector3 shoulderR = chestTop - shoulderLeft * ShoulderHalf;
            Stretch(shoulderBar, shoulderL, shoulderR);

            PoseHead(chestTop, spine, chestForward);
            PoseArm(leftArm, shoulderL, 11, 13, 15, 17, 19, new Vector3(-0.18f, -1f, 0f).normalized);
            PoseArm(rightArm, shoulderR, 12, 14, 16, 18, 20, new Vector3(0.18f, -1f, 0f).normalized);
            PoseLeg(leftLeg, root + hipLeft * HipHalf, root + kneeL, root + ankleL, 29, 31, hipForward);
            PoseLeg(rightLeg, root - hipLeft * HipHalf, root + kneeR, root + ankleR, 30, 32, hipForward);
        }

        void PoseHead(Vector3 chestTop, Vector3 spine, Vector3 chestForward)
        {
            Vector3 earLine = Direction(8, 7, Vector3.left);
            Vector3 nose = _joints[0] - (_joints[7] + _joints[8]) * 0.5f;
            Vector3 forward = nose.sqrMagnitude > 1e-6f
                ? Vector3.Slerp(chestForward, nose.normalized, _presence * _weight[0]).normalized
                : chestForward;
            Vector3 up = Vector3.Cross(forward, earLine).normalized;
            if (up.sqrMagnitude < 0.5f) up = spine;

            Vector3 centre = chestTop + spine * 0.12f + up * 0.13f;
            Stretch(neck, chestTop, centre);
            Place(head, centre, forward, up);
        }

        void PoseArm(Limb limb, Vector3 shoulder, int s, int e, int w, int pinky, int index, Vector3 standing)
        {
            Vector3 elbow = shoulder + Direction(s, e, standing) * UpperArm;
            Vector3 forearm = Direction(e, w, standing);
            Vector3 wrist = elbow + forearm * Forearm;
            Vector3 fingers = (_joints[index] + _joints[pinky]) * 0.5f - _joints[w];
            float weight = _presence * Mathf.Min(_weight[w], _weight[index]);
            Vector3 hand = fingers.sqrMagnitude > 1e-6f
                ? Vector3.Slerp(forearm, fingers.normalized, weight).normalized
                : forearm;

            Stretch(limb.upper, shoulder, elbow);
            Stretch(limb.lower, elbow, wrist);
            limb.middleJoint.position = elbow;
            limb.endJoint.position = wrist;
            limb.end.SetPositionAndRotation(wrist + hand * HandOffset, Quaternion.FromToRotation(Vector3.up, hand));
        }

        void PoseLeg(Limb limb, Vector3 hip, Vector3 knee, Vector3 ankle, int heel, int toe, Vector3 forward)
        {
            Stretch(limb.upper, hip, knee);
            Stretch(limb.lower, knee, ankle);
            limb.middleJoint.position = knee;
            limb.endJoint.position = ankle;
            Vector3 foot = Direction(heel, toe, Vector3.ProjectOnPlane(forward, Vector3.up).normalized);
            Place(limb.end, ankle + foot * 0.06f + Vector3.down * 0.025f, foot, Vector3.up);
        }

        static void Place(Transform part, Vector3 position, Vector3 forward, Vector3 up) =>
            part.SetPositionAndRotation(position, Quaternion.LookRotation(forward, up));

        /// <summary>Spans a capsule between two points. Unity's capsule is two units tall.</summary>
        static void Stretch(Transform part, Vector3 from, Vector3 to)
        {
            Vector3 line = to - from;
            part.SetPositionAndRotation((from + to) * 0.5f, Quaternion.FromToRotation(Vector3.up, line));
            Vector3 scale = part.localScale;
            scale.y = line.magnitude * 0.5f + scale.x * 0.25f;
            part.localScale = scale;
        }
    }
}
