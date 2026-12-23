using PokretArena.Pose;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// A body pose for the wall game: limb angles in the picture plane, from straight down (0) outwards (90 is
    /// sideways, 180 straight up). Gives the joints of a standard player and the shape of the hole in the wall.
    /// Coordinates are like <see cref="BodySpace"/>, with the player's hips at x = 0.
    /// </summary>
    public struct WallShape
    {
        public string name;
        public float leftUpper, leftLower, rightUpper, rightLower;
        public float leftThigh, leftShin, rightThigh, rightShin;
        /// <summary>Degrees the upper body leans to the player's right.</summary>
        public float lean;

        const float Torso = 0.52f, ShoulderHalf = 0.19f, HipHalf = 0.1f, Neck = 0.27f;
        const float UpperArm = 0.29f, Forearm = 0.3f, Thigh = 0.44f, Shin = 0.44f, Foot = 0.12f;

        public static readonly WallShape[] All =
        {
            new WallShape { name = "ZVIJEZDA", leftUpper = 125, leftLower = 125, rightUpper = 125, rightLower = 125, leftThigh = 22, leftShin = 22, rightThigh = 22, rightShin = 22 },
            new WallShape { name = "SLOVO T", leftUpper = 90, leftLower = 90, rightUpper = 90, rightLower = 90 },
            new WallShape { name = "RAKETA", leftUpper = 170, leftLower = 178, rightUpper = 170, rightLower = 178 },
            new WallShape { name = "SLOVO Y", leftUpper = 145, leftLower = 145, rightUpper = 145, rightLower = 145, leftThigh = 5, leftShin = 5, rightThigh = 5, rightShin = 5 },
            new WallShape { name = "MAHANJE", leftUpper = 165, leftLower = 165, rightUpper = 35, rightLower = 25, leftThigh = 8, leftShin = 8, rightThigh = 8, rightShin = 8 },
            new WallShape { name = "MIŠIĆI", leftUpper = 90, leftLower = 180, rightUpper = 90, rightLower = 180, leftThigh = 12, leftShin = 12, rightThigh = 12, rightShin = 12 },
            new WallShape { name = "ČUČANJ", leftUpper = 90, leftLower = 90, rightUpper = 90, rightLower = 90, leftThigh = 55, leftShin = -5, rightThigh = 55, rightShin = -5 },
            new WallShape { name = "RODA", leftUpper = 110, leftLower = 110, rightUpper = 110, rightLower = 110, leftThigh = 80, leftShin = 10 },
            new WallShape { name = "DIJAGONALA", leftUpper = 150, leftLower = 150, rightUpper = 30, rightLower = 30, leftThigh = 15, leftShin = 15, rightThigh = 15, rightShin = 15 },
            new WallShape { name = "NAGIB", leftUpper = 160, leftLower = 160, rightUpper = 160, rightLower = 160, lean = 20 },
        };

        /// <summary>Joints by MediaPipe number (0 head, 11–16 arms, 15/16 are the hands, 23–28 legs); others stay zero.</summary>
        public Vector3[] Joints()
        {
            var j = new Vector3[33];
            float lowest = Mathf.Max(Leg(leftThigh, leftShin), Leg(rightThigh, rightShin));
            var hips = new Vector3(0f, lowest + Foot, 0f);
            float a = lean * Mathf.Deg2Rad;
            var up = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
            var across = new Vector3(Mathf.Cos(a), -Mathf.Sin(a), 0f);
            var shoulders = hips + up * Torso;
            j[0] = shoulders + up * Neck;
            j[11] = shoulders - across * ShoulderHalf;
            j[12] = shoulders + across * ShoulderHalf;
            j[13] = j[11] + Direction(leftUpper, -1f) * UpperArm;
            j[15] = j[13] + Direction(leftLower, -1f) * Forearm;
            j[14] = j[12] + Direction(rightUpper, 1f) * UpperArm;
            j[16] = j[14] + Direction(rightLower, 1f) * Forearm;
            j[23] = hips - Vector3.right * HipHalf;
            j[24] = hips + Vector3.right * HipHalf;
            j[25] = j[23] + Direction(leftThigh, -1f) * Thigh;
            j[27] = j[25] + Direction(leftShin, -1f) * Shin;
            j[26] = j[24] + Direction(rightThigh, 1f) * Thigh;
            j[28] = j[26] + Direction(rightShin, 1f) * Shin;
            return j;
        }

        static float Leg(float thigh, float shin) => Thigh * Mathf.Cos(thigh * Mathf.Deg2Rad) + Shin * Mathf.Cos(shin * Mathf.Deg2Rad);

        /// <summary>Angle from straight down towards the outside; the player's left side is world -x.</summary>
        static Vector3 Direction(float degrees, float side)
        {
            float a = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * side, -Mathf.Cos(a), 0f);
        }

        /// <summary>The body as round-ended tubes: start, end and radius. The hole is these, a little wider.</summary>
        public static (int a, int b, float radius)[] Parts =
        {
            (11, 13, 0.11f), (13, 15, 0.1f), (12, 14, 0.11f), (14, 16, 0.1f),
            (11, 12, 0.12f), (23, 24, 0.14f), (-1, -2, 0.2f),
            (23, 25, 0.13f), (25, 27, 0.11f), (24, 26, 0.13f), (26, 28, 0.11f),
            (0, 0, 0.16f),
        };

        /// <summary>The ends of a part; -1 and -2 are the middle of the hips and of the shoulders (the trunk).</summary>
        public static Vector3 End(Vector3[] joints, int index) => index switch
        {
            -1 => (joints[23] + joints[24]) * 0.5f,
            -2 => (joints[11] + joints[12]) * 0.5f,
            _ => joints[index],
        };

        /// <summary>How far a point is outside the body (negative inside).</summary>
        public static float Outside(Vector3[] joints, Vector2 point)
        {
            float best = float.MaxValue;
            foreach (var (a, b, radius) in Parts)
            {
                Vector3 p = End(joints, a), q = End(joints, b);
                best = Mathf.Min(best, DistanceToSegment(point, p, q) - radius);
            }
            return best;
        }

        static Vector3[] _standing;
        static Vector3[] Standing => _standing ??= new WallShape { leftUpper = 8, leftLower = 8, rightUpper = 8, rightLower = 8, leftThigh = 3, leftShin = 3, rightThigh = 3, rightShin = 3 }.Joints();

        static readonly int[] KeyJoints = { 13, 14, 15, 16, 25, 26, 27, 28 };
        const float Margin = 0.08f;

        /// <summary>
        /// How well a player matches a pose, 0..1: half for body points inside the shape, half for hands, elbows,
        /// knees and feet near where the shape has them. <paramref name="centre"/> is the player's hip x, which
        /// the shape is placed on. <paramref name="perBone"/> gets each bone and how many of its 3 points fit.
        /// </summary>
        public static float Fit(BodySpace body, Vector3[] target, float centre, System.Action<int, int> perBone = null)
        {
            if (body == null || !body.Visible || target == null) return 0f;
            Vector3 shift = new Vector3(-centre, 0f, 0f);
            int inside = 0, samples = 0;
            for (int i = 0; i < PlayerAvatar.BoneCount; i++)
            {
                var (from, to) = PlayerAvatar.Bone(i);
                Vector3 a = body.Joint(from) + shift, b = body.Joint(to) + shift;
                int boneInside = 0;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p = Vector3.Lerp(a, b, 0.15f + 0.35f * k);
                    samples++;
                    if (Outside(target, p) < Margin + 0.04f)
                    {
                        inside++;
                        boneInside++;
                    }
                }
                perBone?.Invoke(i, boneInside);
            }
            float insideShare = inside / (float)samples;

            // Only the limbs that the pose moves away from just standing count, so standing still does not score.
            // Each limb end may be either of the player's two (the camera can swap left and right).
            float covered = 0f, counted = 0f;
            for (int pair = 0; pair < KeyJoints.Length; pair += 2)
            {
                int l = KeyJoints[pair], r = KeyJoints[pair + 1];
                if (Vector3.Distance(target[l], Standing[l]) < 0.15f && Vector3.Distance(target[r], Standing[r]) < 0.15f) continue;
                counted += 2f;
                // The limb's angles, not where its end is in metres (research 23.12.): a child and a grown-up in
                // the same pose match it equally well. Each limb is two bones from its root (shoulder or hip).
                var (lr, lm) = Chain(l);
                var (rr, rm) = Chain(r);
                float straight = Angles(body, lr, lm, l, target, lr, lm, l) + Angles(body, rr, rm, r, target, rr, rm, r);
                float crossed = Angles(body, rr, rm, r, target, lr, lm, l) + Angles(body, lr, lm, l, target, rr, rm, r);
                covered += Mathf.Max(straight, crossed);
            }
            float coverage = counted > 0f ? covered / counted : 1f;
            return Mathf.Clamp01(insideShare * 0.3f + coverage * 0.7f);
        }

        /// <summary>A bone this many degrees off the pose still counts fully; this many more and it counts nothing.</summary>
        const float AngleFree = 20f, AngleRange = 35f;

        /// <summary>The root and middle joint of the limb that ends in <paramref name="end"/> (elbow 13 → shoulder 11, …).</summary>
        static (int root, int middle) Chain(int end) => end switch
        {
            13 => (11, 11), 14 => (12, 12), 15 => (11, 13), 16 => (12, 14),
            25 => (23, 23), 26 => (24, 24), 27 => (23, 25), 28 => (24, 26),
            _ => (end, end),
        };

        /// <summary>0..1: how close the player's limb bones point to the pose's, in the picture plane.</summary>
        static float Angles(BodySpace body, int root, int middle, int end, Vector3[] target, int tRoot, int tMiddle, int tEnd)
        {
            float Bone(Vector3 a, Vector3 b, Vector3 ta, Vector3 tb)
            {
                Vector2 d = b - a, t = tb - ta;
                if (d.sqrMagnitude < 1e-4f || t.sqrMagnitude < 1e-4f) return 0f;
                return Mathf.Clamp01(1f - (Vector2.Angle(d, t) - AngleFree) / AngleRange);
            }
            Vector3 Point(int i) => i == 15 ? body.Hand(0) : i == 16 ? body.Hand(1) : body.Joint(i);
            if (root == middle) return Bone(Point(root), Point(end), target[tRoot], target[tEnd]);
            // Both bones of the limb; the outer one decides a little more (where the hand or foot points).
            return Bone(Point(root), Point(middle), target[tRoot], target[tMiddle]) * 0.45f
                 + Bone(Point(middle), Point(end), target[tMiddle], target[tEnd]) * 0.55f;
        }

        static float Close(Vector3 player, Vector3 target) => Mathf.Clamp01(1f - (Vector2.Distance(player, target) - 0.15f) / 0.25f);

        /// <summary>For tests: puts a simulated player into the pose.</summary>
        public static void Simulate(PoseSimulator simulator, Vector3[] t)
        {
            // The world's +x is the player's right, the body's +x their left.
            simulator.LeftReach = BodyDirection(t[15] - t[11]);
            simulator.RightReach = BodyDirection(t[16] - t[12]);
            simulator.LeftLeg = BodyDirection(t[27] - t[23]);
            simulator.RightLeg = BodyDirection(t[28] - t[24]);
            float hips = (t[23].y + t[24].y) * 0.5f;
            simulator.Lift = Mathf.Min(0f, (hips - BodySpace.HipHeight) / (0.52f / 0.48f));
        }

        static Vector3 BodyDirection(Vector3 world) => new Vector3(-world.x, world.y, -0.05f);

        public static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(point - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector2.Distance(point, a + ab * t);
        }
    }
}
