using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Moves a real skinned 3D character (a humanoid Quaternius model dressed in sportswear) to the player's pose:
    /// every limb bone is turned so that it points the way the tracked limb points, keeping the model's own
    /// lengths, so it never looks stretched. The character stands where the player's hips are and faces +z, away
    /// from the camera, like the player. When the player is not seen it blends back to its idle animation.
    /// </summary>
    public sealed class PoseCharacter : MonoBehaviour
    {
        public BodySpace source;
        public Vector3 offset;
        /// <summary>A soft colour over the whole character, for feedback (green fits, red does not); clear for none.</summary>
        public Color tint = Color.clear;
        /// <summary>A fixed pose (33 joints, as <see cref="WallShape.Joints"/> makes them) shown instead of a tracked body.</summary>
        public Vector3[] pose;
        /// <summary>
        /// Degrees to turn the whole tracked body around its hips: 90 makes a player facing the TV face +x on screen
        /// (two boxers facing each other). Movements turn with it: a punch towards the TV goes towards +x.
        /// </summary>
        public float yaw;
        /// <summary>Where the body turns around (world, y ignored); null for the hips. A fixed point makes a step to the side show as a step towards or away from the camera.</summary>
        public Vector3? turnPivot;
        Quaternion _baseRotation;
        /// <summary>How fast the body travels in its own space (x right, z forwards), when a game moves it further than the player steps: the legs then run.</summary>
        public Vector3 stride;
        float _stridePhase, _strideWeight;
        /// <summary>Degrees the whole body is tipped over backwards around the heels: a knock-down.</summary>
        public float tip;
        /// <summary>The height of the floor for a fixed pose (a boxing ring).</summary>
        public float floor;
        /// <summary>
        /// A punch: the hand (0 left, 1 right) that goes to a place in the world, and how far on its way it is (0..1).
        /// The arm goes where the punch lands even when the tracking sees it late.
        /// </summary>
        public (int side, Vector3 at, float amount) strike;
        /// <summary>The way the body looks, in the world.</summary>
        public Vector3 Facing => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

        struct Segment
        {
            public Transform bone;
            public int from, to;
            public Quaternion restLocal;
            public Vector3 restDirection; // towards the child bone, in the parent's space
        }

        Animator _animator;
        Transform _hips, _spine, _neck;
        Segment[] _limbs;
        Quaternion _hipsRest, _spineRestLocal, _neckRestLocal;
        Vector3 _spineRestUp, _spineRestRight, _neckRestDirection;
        float _hipHeight, _weight, _footRest, _lift;
        Transform _footL, _footR;
        // Each limb fades to the idle animation on its own when its joints are not seen (legs out of the picture).
        readonly float[] _limbWeight = { 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f };
        // The longest each leg bone has looked lately (thigh L, shin L, thigh R, shin R): a shorter one points towards or away from the camera.
        readonly float[] _legLength = { 0.45f, 0.42f, 0.45f, 0.42f };
        readonly Vector3[] _work = new Vector3[PokretArena.Pose.PoseTracker.LandmarkCount];
        readonly Quaternion[] _lastLimb = new Quaternion[8];
        /// <summary>For the tests: the most any limb bone turned in the last frame, in degrees (a jerk shows as a big number).</summary>
        public float BoneStep { get; private set; }
        /// <summary>For the tests: the bone behind <see cref="BoneStep"/>, and how far it wanted to turn before the speed limit.</summary>
        public string BoneStepName { get; private set; }
        public float BoneWanted { get; private set; }
        /// <summary>The fastest a limb turns, in degrees a second: over a quick punch, under a flip of the tracking.</summary>
        const float FastestTurn = 1700f;
        /// <summary>For the tests: how far the lower foot is from the floor after the last frame, in metres (negative: in it).</summary>
        public float FloorGap { get; private set; }
        Renderer[] _renderers;
        MaterialPropertyBlock _block;
        Color _shownTint = Color.clear;

        const int LS = BodySpace.LeftShoulder, RS = BodySpace.RightShoulder, LE = BodySpace.LeftElbow, RE = BodySpace.RightElbow,
            LW = BodySpace.LeftWrist, RW = BodySpace.RightWrist, LH = BodySpace.LeftHip, RH = BodySpace.RightHip,
            LK = BodySpace.LeftKnee, RK = BodySpace.RightKnee, LA = BodySpace.LeftAnkle, RA = BodySpace.RightAnkle;

        void Awake()
        {
            _animator = GetComponent<Animator>();
            Cartoon.Apply(_animator);
            _hips = Bone(HumanBodyBones.Hips);
            _spine = Bone(HumanBodyBones.Spine);
            _neck = Bone(HumanBodyBones.Neck);
            // Turned to face +z, away from the camera, like the player.
            FaceForward(_animator);
            _baseRotation = transform.rotation;
            // The rest pose is the model's own pose as saved in the scene, before any animation runs.
            _hipsRest = Quaternion.Inverse(transform.rotation) * _hips.rotation;
            // Sized so its hips are as high as the player's standing hips in the game world.
            float modelHips = _hips.position.y - transform.position.y;
            if (modelHips > 0.1f) transform.localScale *= BodySpace.HipHeight / modelHips;
            _hipHeight = _hips.position.y - transform.position.y;
            _spineRestLocal = _spine.localRotation;
            Vector3 shoulderL = Bone(HumanBodyBones.LeftUpperArm).position, shoulderR = Bone(HumanBodyBones.RightUpperArm).position;
            _spineRestUp = _spine.parent.InverseTransformDirection(((shoulderL + shoulderR) * 0.5f - _spine.position).normalized);
            _spineRestRight = _spine.parent.InverseTransformDirection((shoulderR - shoulderL).normalized);
            _neckRestLocal = _neck.localRotation;
            _neckRestDirection = _neck.parent.InverseTransformDirection((Bone(HumanBodyBones.Head).position - _neck.position).normalized);
            _footL = Bone(HumanBodyBones.LeftFoot);
            _footR = Bone(HumanBodyBones.RightFoot);
            _footRest = Mathf.Min(_footL.position.y, _footR.position.y) - transform.position.y;
            _limbs = new[]
            {
                Limb(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, LS, LE),
                Limb(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, LE, LW),
                Limb(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, RS, RE),
                Limb(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, RE, RW),
                Limb(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, LH, LK),
                Limb(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, LK, LA),
                Limb(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, RH, RK),
                Limb(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, RK, RA),
            };
            _renderers = GetComponentsInChildren<Renderer>(true);
            _block = new MaterialPropertyBlock();
            // Own copies of the materials with emission switched on, so the feedback tint can light them.
            foreach (var r in _renderers)
                foreach (var m in r.materials)
                    if (m.HasProperty("_EmissionColor"))
                    {
                        m.EnableKeyword("_EMISSION");
                        m.SetColor("_EmissionColor", Color.black);
                    }
        }

        Transform Bone(HumanBodyBones bone) => _animator.GetBoneTransform(bone);

        /// <summary>Turns a humanoid around the vertical so it faces +z in its parent, worked out from its own shoulders.</summary>
        public static void FaceForward(Animator person)
        {
            var left = person.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var right = person.GetBoneTransform(HumanBodyBones.RightUpperArm);
            if (left == null || right == null) return;
            Vector3 across = right.position - left.position;
            Vector3 facing = Vector3.Cross(new Vector3(across.x, 0f, across.z).normalized, Vector3.up);
            if (facing.sqrMagnitude < 0.1f) return;
            Vector3 forward = person.transform.parent != null ? person.transform.parent.forward : Vector3.forward;
            person.transform.rotation = Quaternion.Euler(0f, Vector3.SignedAngle(facing, forward, Vector3.up), 0f) * person.transform.rotation;
        }

        Segment Limb(HumanBodyBones bone, HumanBodyBones child, int from, int to)
        {
            var b = Bone(bone);
            return new Segment
            {
                bone = b, from = from, to = to, restLocal = b.localRotation,
                restDirection = b.parent.InverseTransformDirection((Bone(child).position - b.position).normalized),
            };
        }

        /// <summary>Hips height of the model standing, in metres; the game can scale the model to the player.</summary>
        public float HipHeight => _hipHeight;

        void LateUpdate()
        {
            if (pose != null)
            {
                _weight = 1f;
                for (int l = 0; l < _limbWeight.Length; l++) _limbWeight[l] = 1f;
                transform.rotation = Quaternion.Euler(0f, yaw, 0f) * _baseRotation;
                Apply(i => pose[i] + offset, pose[BodySpace.Nose] + Vector3.up * 0.05f + offset, 1f);
                KeepFeetDown(false);
                Tip();
                UpdateTint();
                return;
            }
            var body = source != null ? source : BodySpace.Instance;
            float target = body != null && body.Visible ? 1f : 0f;
            _weight = Mathf.MoveTowards(_weight, target, Time.deltaTime * 3f);
            if (body == null) return;
            if (_weight <= 0.001f) return;

            // The joints as drawn (gliding between tracking results), with depth for the legs and the elbows and
            // knees bending only the way they can.
            for (int i = 0; i < _work.Length; i++) _work[i] = body.Shown(i);
            for (int l = 0; l < _limbs.Length; l++)
            {
                float seen = Mathf.Min(body.Seen(_limbs[l].from), body.Seen(_limbs[l].to));
                // Hysteresis: lost under 0.3, back over 0.55; a lost limb fades out in about 0.25 s, back in 0.15 s.
                float want = seen > 0.55f ? 1f : seen < 0.3f ? 0f : (_limbWeight[l] > 0.5f ? 1f : 0f);
                _limbWeight[l] = Mathf.MoveTowards(_limbWeight[l], want, Time.deltaTime * (want > 0.5f ? 7f : 4f));
            }
            LegDepth(body);
            BendRightWay();
            _strideWeight = Mathf.MoveTowards(_strideWeight, Mathf.InverseLerp(0.5f, 1.3f, stride.magnitude), Time.deltaTime * 6f);
            if (_strideWeight > 0.01f)
            {
                // In the body's own space around the hips' floor point; the legs' limb weights go up, they are drawn, not tracked.
                Vector3 floor = (_work[LH] + _work[RH]) * 0.5f;
                floor.y = 0f;
                for (int i = 0; i < _work.Length; i++) _work[i] -= floor;
                Puppet.Legs(_work, (_work[LH] + _work[RH]) * 0.5f, stride, ref _stridePhase, Time.deltaTime, 0.15f, 0.05f, _strideWeight);
                for (int i = 0; i < _work.Length; i++) _work[i] += floor;
                for (int l = 4; l < 8; l++) _limbWeight[l] = Mathf.Max(_limbWeight[l], _strideWeight);
            }

            if (Mathf.Abs(yaw) < 0.01f)
            {
                if (tip != 0f || _tipped) transform.rotation = _baseRotation;
                for (int i = 0; i < _work.Length; i++) _work[i] += offset;
                Apply(i => _work[i], _work[BodySpace.Nose] + Vector3.up * 0.05f, _weight);
            }
            else
            {
                // Turned around the hips (only across the floor; heights stay).
                var turn = Quaternion.Euler(0f, yaw, 0f);
                Vector3 pivot = turnPivot ?? body.Hips;
                pivot.y = 0f;
                for (int i = 0; i < _work.Length; i++) _work[i] = pivot + turn * (_work[i] - pivot) + offset;
                transform.rotation = turn * _baseRotation;
                if (strike.amount > 0.01f)
                {
                    int shoulder = strike.side == 0 ? LS : RS, elbow = strike.side == 0 ? LE : RE, wrist = strike.side == 0 ? LW : RW;
                    Vector3 hand = Vector3.Lerp(_work[wrist], strike.at, strike.amount);
                    Vector3 middle = Puppet.Bend(_work[shoulder], ref hand, Puppet.UpperArm, Puppet.Forearm, Vector3.down - Facing * 0.3f);
                    _work[elbow] = Vector3.Lerp(_work[elbow], middle, strike.amount);
                    _work[wrist] = hand;
                }
                Apply(i => _work[i], _work[BodySpace.Nose] + Vector3.up * 0.05f, _weight);
            }
            KeepFeetDown(body.Rise > 0.08f);
            Tip();
            UpdateTint();
        }

        bool _tipped;

        void Tip()
        {
            _tipped = Mathf.Abs(tip) > 0.01f;
            if (!_tipped) return;
            Vector3 heels = new Vector3(transform.position.x, offset.y + (pose != null ? floor : 0f), transform.position.z) - Facing * 0.1f;
            transform.RotateAround(heels, Vector3.Cross(Vector3.up, Facing), -tip);
            // A back is thicker than the line of the heels: lie on the floor, not in it.
            transform.position += Vector3.up * (0.13f * Mathf.Sin(Mathf.Clamp(tip, 0f, 90f) * Mathf.Deg2Rad));
        }

        /// <summary>
        /// The camera gives no depth for the legs. A leg bone that looks shorter than it is points towards or away
        /// from the camera: the thigh forwards (a knee lift), the shin backwards (the foot behind the knee).
        /// </summary>
        void LegDepth(BodySpace body)
        {
            for (int side = 0; side < 2; side++)
            {
                int hip = side == 0 ? LH : RH, knee = side == 0 ? LK : RK, ankle = side == 0 ? LA : RA;
                if (Mathf.Min(body.Seen(hip), body.Seen(knee), body.Seen(ankle)) < 0.5f) continue;
                Vector3 thigh = _work[knee] - _work[hip], shin = _work[ankle] - _work[knee];
                thigh.z = shin.z = 0f;
                float thighLong = Track(side * 2, thigh.magnitude, 0.38f), shinLong = Track(side * 2 + 1, shin.magnitude, 0.35f);
                float thighDepth = Mathf.Sqrt(Mathf.Max(0f, thighLong * thighLong - thigh.sqrMagnitude));
                float shinDepth = Mathf.Sqrt(Mathf.Max(0f, shinLong * shinLong - shin.sqrMagnitude));
                _work[knee].z = _work[hip].z + thighDepth;
                _work[ankle].z = _work[knee].z - shinDepth;
            }
        }

        float Track(int bone, float length, float least)
        {
            // The longest lately, forgetting slowly (3 % a second) so a player walking closer is followed.
            _legLength[bone] = Mathf.Max(least, Mathf.Max(length, _legLength[bone] * (1f - 0.03f * Time.deltaTime)));
            return _legLength[bone];
        }

        /// <summary>An arm hanging down bends its elbow forwards only; a knee bends with the shin behind the thigh.</summary>
        void BendRightWay()
        {
            for (int side = 0; side < 2; side++)
            {
                int shoulder = side == 0 ? LS : RS, elbow = side == 0 ? LE : RE, wrist = side == 0 ? LW : RW;
                Vector3 upper = _work[elbow] - _work[shoulder];
                if (upper.sqrMagnitude > 1e-4f && Vector3.Dot(upper.normalized, Vector3.down) > 0.5f)
                {
                    // Where the hand would be with the arm straight; a hand behind that line would be an elbow bent backwards.
                    Vector3 straight = _work[elbow] + upper.normalized * (_work[wrist] - _work[elbow]).magnitude;
                    if (_work[wrist].z < straight.z - 0.02f) _work[wrist].z = straight.z;
                }
                int hip = side == 0 ? LH : RH, knee = side == 0 ? LK : RK, ankle = side == 0 ? LA : RA;
                // A knee never bends forwards past straight: the foot is not in front of the line from hip through knee.
                Vector3 thigh = _work[knee] - _work[hip];
                if (thigh.sqrMagnitude > 1e-4f)
                {
                    Vector3 line = _work[knee] + thigh.normalized * (_work[ankle] - _work[knee]).magnitude;
                    if (_work[ankle].z > line.z + 0.02f && thigh.normalized.y < -0.3f) _work[ankle].z = line.z;
                }
            }
        }

        /// <summary>
        /// The lower foot stands on the floor: a pose that would sink a foot lifts the body, a pose that would leave
        /// both feet in the air brings it down, unless the player is jumping.
        /// </summary>
        void KeepFeetDown(bool jumping)
        {
            float lowest = Mathf.Min(_footL.position.y, _footR.position.y);
            float ground = offset.y + (pose != null ? floor : 0f) + _footRest;
            float want = ground - lowest;
            if (jumping) want = Mathf.Max(0f, want);
            want = Mathf.Clamp(want, -0.25f, 0.4f);
            _lift = Mathf.Lerp(_lift, want, 1f - Mathf.Exp(-Time.deltaTime / 0.03f));
            transform.position += Vector3.up * _lift;
            FloorGap = jumping && want <= 0f ? 0f : Mathf.Min(_footL.position.y, _footR.position.y) - ground;
        }

        void Apply(System.Func<int, Vector3> J, Vector3 headAt, float weight)
        {
            Vector3 hips = (J(LH) + J(RH)) * 0.5f, shoulders = (J(LS) + J(RS)) * 0.5f;

            // Stand where the player stands, turned with the hips (only around the vertical).
            Vector3 hipLine = J(RH) - J(LH);
            hipLine.y = 0f;
            Vector3 across = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            float turn = hipLine.sqrMagnitude > 1e-4f ? Mathf.Clamp(Vector3.SignedAngle(across, hipLine, Vector3.up), -60f, 60f) : 0f;
            var place = new Vector3(hips.x, hips.y - _hipHeight, hips.z);
            transform.position = Vector3.Lerp(transform.position, place, weight);
            Quaternion facing = Quaternion.Euler(0f, turn, 0f);
            _hips.rotation = Quaternion.Slerp(_hips.rotation, facing * transform.rotation * _hipsRest, weight);

            // The spine leans towards the shoulders and turns with the shoulder line.
            _spine.localRotation = _spineRestLocal;
            Vector3 up = (shoulders - hips).normalized, right = (J(RS) - J(LS)).normalized;
            var rest = Quaternion.LookRotation(Vector3.Cross(_spine.parent.TransformDirection(_spineRestRight), _spine.parent.TransformDirection(_spineRestUp)), _spine.parent.TransformDirection(_spineRestUp));
            var now = Quaternion.LookRotation(Vector3.Cross(right, up), up);
            _spine.rotation = Quaternion.Slerp(_spine.rotation, now * Quaternion.Inverse(rest) * _spine.rotation, weight);

            // The head follows the nose a little.
            _neck.localRotation = _neckRestLocal;
            Vector3 head = headAt - shoulders;
            Vector3 neckRest = _neck.parent.TransformDirection(_neckRestDirection);
            _neck.rotation = Quaternion.Slerp(_neck.rotation, Quaternion.FromToRotation(neckRest, Vector3.Slerp(neckRest, head.normalized, 0.5f)) * _neck.rotation, weight);

            float step = 0f, wanted = 0f;
            string stepName = "";
            for (int l = 0; l < _limbs.Length; l++)
            {
                var s = _limbs[l];
                Vector3 direction = J(s.to) - J(s.from);
                float limbWeight = weight * _limbWeight[l];
                if (direction.sqrMagnitude < 1e-6f || limbWeight <= 0.001f) { KeepSmooth(l, ref step, ref wanted, ref stepName); continue; }
                var animated = s.bone.rotation;
                s.bone.localRotation = s.restLocal;
                Vector3 restWorld = s.bone.parent.TransformDirection(s.restDirection);
                // Nearly opposite to the rest direction (an arm straight up) the turn's axis is undefined and can flip
                // from frame to frame: go through a direction leaning to the front first, then the small rest of the way.
                Vector3 goal = direction.normalized;
                float opposite = Mathf.InverseLerp(-0.85f, -1f, Vector3.Dot(restWorld.normalized, goal));
                Quaternion swing;
                if (opposite > 0f)
                {
                    Vector3 via = (goal + transform.forward * 0.45f * opposite).normalized;
                    swing = Quaternion.FromToRotation(via, goal) * Quaternion.FromToRotation(restWorld, via);
                }
                else swing = Quaternion.FromToRotation(restWorld, goal);
                var posed = swing * s.bone.rotation;
                s.bone.rotation = Quaternion.Slerp(animated, posed, limbWeight);
                KeepSmooth(l, ref step, ref wanted, ref stepName);
            }
            BoneStep = step;
            BoneWanted = wanted;
            BoneStepName = stepName;
        }

        /// <summary>A limb never turns faster than a person can: when the tracking jumps, it swings there in a few frames.</summary>
        void KeepSmooth(int l, ref float step, ref float wanted, ref string name)
        {
            var bone = _limbs[l].bone;
            var local = Quaternion.Inverse(transform.rotation) * bone.rotation;
            var last = _lastLimb[l];
            if (last.x != 0f || last.y != 0f || last.z != 0f || last.w != 0f)
            {
                float turn = Quaternion.Angle(last, local);
                // Slow frames count as normal ones, so a hitch does not let a jump through.
                float most = FastestTurn * Mathf.Min(Time.deltaTime, 1f / 30f);
                if (turn > most)
                {
                    local = Quaternion.RotateTowards(last, local, most);
                    bone.rotation = transform.rotation * local;
                }
                if (turn > wanted) { wanted = turn; name = bone.name; }
                step = Mathf.Max(step, Mathf.Min(turn, most));
            }
            _lastLimb[l] = local;
        }

        void UpdateTint()
        {
            _shownTint = Color.Lerp(_shownTint, tint, 1f - Mathf.Exp(-Time.deltaTime / 0.08f));
            foreach (var r in _renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_block);
                _block.SetColor("_EmissionColor", new Color(_shownTint.r, _shownTint.g, _shownTint.b) * _shownTint.a * 0.6f);
                r.SetPropertyBlock(_block);
            }
        }

        /// <summary>Colours the shirt (the material named "Jersey").</summary>
        public void SetShirt(Color color)
        {
            if (_renderers == null) return;
            // Through the property block, like the profile's colours (CharacterStyle), which it replaces.
            foreach (var r in _renderers)
                if (r != null && r.name == "Jersey")
                {
                    r.GetPropertyBlock(_block);
                    _block.SetColor("_BaseColor", color);
                    r.SetPropertyBlock(_block);
                }
        }

        /// <summary>Shows or hides the whole character.</summary>
        public void Show(bool show)
        {
            foreach (var r in _renderers) if (r != null) r.enabled = show;
        }
    }
}
