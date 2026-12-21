using UnityEngine;

namespace PokretArena.Pose
{
    /// <summary>
    /// A made-up player for tests without a camera: stands like a goalkeeper, steps to the side, jumps and reaches.
    /// Feeds the tracker as if the camera had seen it from about three metres away.
    /// </summary>
    public sealed class PoseSimulator : MonoBehaviour
    {
        /// <summary>Share of the picture per metre at the simulated distance.</summary>
        public const float PictureScale = 0.28f;

        /// <summary>Where the player stands, in metres; positive is the player's left.</summary>
        public float BodyX { get; set; }
        /// <summary>Metres closer to the camera than the usual three metres (negative: further away).</summary>
        public float BodyZ { get; set; }
        /// <summary>Metres the hips rise; negative for a squat.</summary>
        public float Lift { get; set; }
        /// <summary>Directions to reach with each arm, in the player's body frame (left +x, up +y, front -z). Null for the ready stance.</summary>
        public Vector3? LeftReach { get; set; }
        public Vector3? RightReach { get; set; }
        /// <summary>The reaches are exact places (metres from the shoulder) with bent elbows, not only directions of straight arms.</summary>
        public bool Exact { get; set; }
        /// <summary>Directions of the legs from the hips, like the arms; null for standing.</summary>
        public Vector3? LeftLeg { get; set; }
        public Vector3? RightLeg { get; set; }
        /// <summary>This one plays the second person (see <see cref="PoseTracker.InjectSecond"/>).</summary>
        public bool second;
        /// <summary>For tests: the next pictures show the left wrist far from the arm, as a tracking glitch does.</summary>
        public int GlitchFrames { get; set; }

        readonly Vector3[] _body = new Vector3[PoseTracker.LandmarkCount];
        readonly Vector2[] _picture = new Vector2[PoseTracker.LandmarkCount];
        readonly float[] _visibility = new float[PoseTracker.LandmarkCount];
        Vector3 _left, _right;
        float _next;

        void Update()
        {
            var tracker = PoseTracker.Instance;
            if (tracker == null || !tracker.Simulated || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 1f / 30f;

            float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 30f / 0.25f);
            _left = Vector3.Lerp(_left, LeftReach ?? new Vector3(0.25f, -0.55f, -0.8f).normalized, blend);
            _right = Vector3.Lerp(_right, RightReach ?? new Vector3(-0.25f, -0.55f, -0.8f).normalized, blend);
            Build();
            if (second) tracker.InjectSecond(_body, _picture, _visibility);
            else tracker.Inject(_body, _picture, _visibility);
        }

        void Build()
        {
            float squat = Mathf.Min(Lift, 0f);
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? 1f : -1f; // Left landmarks have odd numbers from the shoulders down.
                int o = side;
                Set(11 + o, new Vector3(0.19f * x, 0.48f, 0f));
                Arm(11 + o, 13 + o, 15 + o, side == 0 ? _left : _right, x);
                Set(23 + o, new Vector3(0.1f * x, 0f, 0f));
                float bend = -squat;
                Vector3? leg = side == 0 ? LeftLeg : RightLeg;
                if (leg.HasValue)
                {
                    Vector3 hip = _body[23 + o], d = leg.Value.normalized;
                    Set(25 + o, hip + d * 0.43f);
                    Set(27 + o, hip + d * 0.86f);
                    Set(29 + o, hip + d * 0.9f);
                    Set(31 + o, hip + d * 0.9f + new Vector3(0f, 0f, -0.12f));
                }
                else
                {
                    Set(25 + o, new Vector3(0.14f * x, -0.43f + bend * 0.5f, -0.05f - bend * 0.8f));
                    Set(27 + o, new Vector3(0.15f * x, -0.86f + bend, 0f));
                    Set(29 + o, new Vector3(0.15f * x, -0.9f + bend, 0.05f));
                    Set(31 + o, new Vector3(0.15f * x, -0.93f + bend, -0.13f));
                }
                Set(7 + o, new Vector3(0.075f * x, 0.62f, 0.02f));
                Set(9 + o, new Vector3(0.025f * x, 0.57f, -0.08f));
            }
            Set(0, new Vector3(0f, 0.6f, -0.1f));
            for (int i = 1; i <= 6; i++) Set(i, new Vector3((i <= 3 ? 1f : -1f) * (0.015f + 0.012f * ((i - 1) % 3)), 0.63f, -0.09f));

            if (GlitchFrames > 0)
            {
                GlitchFrames--;
                _body[15] += new Vector3(0.7f, 0.5f, 0f);
            }
            // The picture: the player's left shows on the right, as a camera looking at them sees it.
            // A camera at hip height: closer means bigger, and the feet lower in the picture.
            float near = 3f / Mathf.Max(1f, 3f - BodyZ);
            for (int i = 0; i < _body.Length; i++)
            {
                Vector3 j = _body[i];
                _picture[i] = new Vector2(0.5f + (BodyX + j.x) * PictureScale * near, 0.56f - (j.y + Lift) * PictureScale * near);
                _visibility[i] = 0.98f;
            }
        }

        void Arm(int shoulder, int elbow, int wrist, Vector3 reach, float side)
        {
            Vector3 start = _body[shoulder];
            if (Exact)
            {
                Vector3 end = start + reach;
                Vector3 middle = Arcade.Puppet.Bend(start, ref end, 0.28f, 0.28f, new Vector3(side * 0.5f, -1f, 0.3f));
                Set(elbow, middle);
                Set(wrist, end);
                for (int finger = 0; finger < 3; finger++) Set(wrist + 2 + finger * 2, end + (end - middle).normalized * 0.07f);
                return;
            }
            Vector3 direction = reach.sqrMagnitude > 1e-4f ? reach.normalized : Vector3.down;
            // The elbow bends a little outwards.
            Vector3 outwards = Vector3.ProjectOnPlane(new Vector3(side, 0f, 0f), direction).normalized * 0.06f;
            Set(elbow, start + direction * 0.28f + outwards);
            Set(wrist, start + direction * 0.56f);
            for (int finger = 0; finger < 3; finger++) Set(wrist + 2 + finger * 2, start + direction * 0.63f);
        }

        void Set(int index, Vector3 value) => _body[index] = value;
    }
}
