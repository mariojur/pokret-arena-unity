using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// A computer-played athlete's body: from where they stand, how they lean and where their hands go it works out the
    /// 33 joints that <see cref="PoseCharacter.pose"/> shows. In its own space +x is the athlete's right, +y up, +z forwards.
    /// Arms and legs bend by two-bone reach, so a hand goes exactly where the game needs it (a punch, a racket).
    /// </summary>
    public sealed class Puppet
    {
        public const float UpperArm = 0.29f, Forearm = 0.3f, Thigh = 0.45f, Shin = 0.45f, Torso = 0.52f;

        public Vector3 position;
        /// <summary>Degrees around the vertical; 0 looks towards world +z.</summary>
        public float yaw;
        /// <summary>Metres the upper body goes to the side, forwards, and down (knees bend).</summary>
        public float lean, bend, dip;
        /// <summary>Degrees the shoulders turn against the hips; positive brings the left shoulder forwards.</summary>
        public float twist;
        /// <summary>Hand targets in the athlete's own space, from the floor point between the feet.</summary>
        public Vector3 left = new Vector3(-0.16f, 1.5f, 0.28f), right = new Vector3(0.16f, 1.45f, 0.24f);
        /// <summary>How fast they move, in their own space: the legs run in that direction.</summary>
        public Vector3 stride;
        /// <summary>Feet apart and one ahead of the other, in metres.</summary>
        public float stanceWidth = 0.17f, stanceDepth = 0.14f;

        public readonly Vector3[] joints = new Vector3[Pose.PoseTracker.LandmarkCount];
        float _phase;

        public Vector3 World(Vector3 local) => position + Quaternion.Euler(0f, yaw, 0f) * local;
        public Vector3 Local(Vector3 world) => Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * (world - position);
        public Vector3 HeadLocal => new Vector3(lean, 0.98f - dip + Torso + 0.22f, bend + 0.06f);

        public void Solve(float dt)
        {
            var hips = new Vector3(lean * 0.35f, 0.96f - dip, bend * 0.15f);
            Vector3 up = new Vector3(lean * 0.65f, Torso, bend).normalized;
            Vector3 shoulders = hips + up * Torso;
            Vector3 across = Quaternion.Euler(0f, twist, 0f) * Vector3.right;
            var j = joints;
            j[0] = shoulders + up * 0.2f + Vector3.forward * 0.08f;
            j[11] = shoulders - across * 0.19f;
            j[12] = shoulders + across * 0.19f;
            Vector3 hipLine = Quaternion.Euler(0f, twist * 0.35f, 0f) * Vector3.right * 0.1f;
            j[23] = hips - hipLine;
            j[24] = hips + hipLine;
            Arm(j, 11, 13, 15, left, -1f);
            Arm(j, 12, 14, 16, right, 1f);
            Legs(j, hips, stride, ref _phase, dt, stanceWidth, stanceDepth, 1f);
            var turn = Quaternion.Euler(0f, yaw, 0f);
            for (int i = 0; i < j.Length; i++) j[i] = position + turn * j[i];
        }

        static void Arm(Vector3[] j, int shoulder, int elbow, int wrist, Vector3 target, float side)
        {
            j[wrist] = target;
            j[elbow] = Bend(j[shoulder], ref j[wrist], UpperArm, Forearm, new Vector3(side * 0.55f, -1f, -0.35f));
        }

        /// <summary>The middle joint of two bones that reach from <paramref name="root"/> to <paramref name="end"/> (pulled in when too far).</summary>
        public static Vector3 Bend(Vector3 root, ref Vector3 end, float first, float second, Vector3 pole)
        {
            Vector3 line = end - root;
            float length = Mathf.Clamp(line.magnitude, Mathf.Abs(first - second) + 0.03f, (first + second) * 0.995f);
            Vector3 along = line.sqrMagnitude > 1e-6f ? line.normalized : Vector3.down;
            end = root + along * length;
            float forward = (first * first - second * second + length * length) / (2f * length);
            float out_ = Mathf.Sqrt(Mathf.Max(0f, first * first - forward * forward));
            Vector3 side = Vector3.ProjectOnPlane(pole, along);
            side = side.sqrMagnitude > 1e-5f ? side.normalized : Vector3.ProjectOnPlane(Vector3.forward, along).normalized;
            return root + along * forward + side * out_;
        }

        /// <summary>
        /// Legs under the hips: a stance when standing, a running or side-stepping cycle in the direction of travel when moving.
        /// Works in the body's own space; <paramref name="weight"/> blends over joints that are already there.
        /// </summary>
        public static void Legs(Vector3[] j, Vector3 hips, Vector3 stride, ref float phase, float dt, float width, float depth, float weight)
        {
            stride.y = 0f;
            float speed = stride.magnitude, run = Mathf.Clamp01(speed / 1.2f);
            // Step length grows with the speed; the pace follows from it, so feet do not slide much.
            float step = Mathf.Lerp(0.12f, 0.5f, Mathf.Clamp01(speed / 6f));
            phase = Mathf.Repeat(phase + dt * (speed > 0.05f ? Mathf.Clamp(speed / Mathf.Max(step * 2.6f, 0.1f), 1.2f, 3.4f) : 0f), 1f);
            Vector3 direction = speed > 0.01f ? stride / speed : Vector3.forward;
            for (int side = 0; side < 2; side++)
            {
                float s = side == 0 ? -1f : 1f, a = (phase + (side == 0 ? 0f : 0.5f)) * Mathf.PI * 2f;
                Vector3 stand = new Vector3(hips.x * 0.4f + s * width, 0.07f, side == 0 ? depth : -depth);
                Vector3 moving = new Vector3(hips.x + s * 0.1f, 0.07f, 0f) + direction * (Mathf.Sin(a) * step) + Vector3.up * (Mathf.Max(0f, Mathf.Cos(a)) * Mathf.Lerp(0.08f, 0.3f, Mathf.Clamp01(speed / 6f)));
                Vector3 foot = Vector3.Lerp(stand, moving, run);
                Vector3 hip = j[23 + side];
                Vector3 knee = Bend(hip, ref foot, Thigh, Shin, new Vector3(s * 0.25f, 0f, 1f));
                j[25 + side] = Vector3.Lerp(j[25 + side], knee, weight);
                j[27 + side] = Vector3.Lerp(j[27 + side], foot, weight);
                j[31 + side] = Vector3.Lerp(j[31 + side], foot + new Vector3(s * 0.03f, -0.05f, 0.14f), weight);
            }
        }
    }

    /// <summary>
    /// Something held or worn on a real person's hands (gloves, a racket), kept on the hand bones after the pose is set.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class HeldItem : MonoBehaviour
    {
        Transform _hand, _elbow, _item;
        PoseCharacter _person;
        /// <summary>Turns the item from "along the forearm" towards this world direction (a racket held up); zero for none.</summary>
        public Vector3 towards;
        public float towardsWeight;

        public static HeldItem Give(PoseCharacter person, int side, Transform item)
        {
            var animator = person.GetComponent<Animator>();
            var gear = item.gameObject.AddComponent<HeldItem>();
            gear._person = person;
            gear._hand = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            gear._elbow = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            gear._item = item;
            return gear;
        }

        void LateUpdate()
        {
            if (_person == null || _hand == null) return;
            Vector3 along = (_hand.position - _elbow.position).normalized;
            Vector3 up = towardsWeight > 0f ? Vector3.Slerp(along, towards.normalized, towardsWeight) : along;
            Vector3 front = Vector3.ProjectOnPlane(_person.Facing, up);
            if (front.sqrMagnitude < 1e-3f) front = Vector3.ProjectOnPlane(Vector3.up, up);
            _item.SetPositionAndRotation(_hand.position, Quaternion.LookRotation(front, up));
        }
    }
}
