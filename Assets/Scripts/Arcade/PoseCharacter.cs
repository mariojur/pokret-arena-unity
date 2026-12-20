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
        float _hipHeight, _weight;
        Renderer[] _renderers;
        MaterialPropertyBlock _block;
        Color _shownTint = Color.clear;

        const int LS = BodySpace.LeftShoulder, RS = BodySpace.RightShoulder, LE = BodySpace.LeftElbow, RE = BodySpace.RightElbow,
            LW = BodySpace.LeftWrist, RW = BodySpace.RightWrist, LH = BodySpace.LeftHip, RH = BodySpace.RightHip,
            LK = BodySpace.LeftKnee, RK = BodySpace.RightKnee, LA = BodySpace.LeftAnkle, RA = BodySpace.RightAnkle;

        void Awake()
        {
            _animator = GetComponent<Animator>();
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
                Apply(i => pose[i] + offset, pose[BodySpace.Nose] + Vector3.up * 0.05f + offset, 1f);
                UpdateTint();
                return;
            }
            var body = source != null ? source : BodySpace.Instance;
            float target = body != null && body.Visible ? 1f : 0f;
            _weight = Mathf.MoveTowards(_weight, target, Time.deltaTime * 3f);
            if (body == null) return;
            if (_weight <= 0.001f) return;
            if (Mathf.Abs(yaw) < 0.01f) Apply(i => body.Joint(i) + offset, body.Head + offset, _weight);
            else
            {
                // Turned around the hips (only across the floor; heights stay).
                var turn = Quaternion.Euler(0f, yaw, 0f);
                Vector3 pivot = turnPivot ?? body.Hips;
                pivot.y = 0f;
                Vector3 Turned(Vector3 p) => pivot + turn * (p - pivot) + offset;
                transform.rotation = turn * _baseRotation;
                Apply(i => Turned(body.Joint(i)), Turned(body.Head), _weight);
            }
            UpdateTint();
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

            foreach (var s in _limbs)
            {
                Vector3 direction = J(s.to) - J(s.from);
                if (direction.sqrMagnitude < 1e-6f) continue;
                var animated = s.bone.rotation;
                s.bone.localRotation = s.restLocal;
                Vector3 restWorld = s.bone.parent.TransformDirection(s.restDirection);
                var posed = Quaternion.FromToRotation(restWorld, direction.normalized) * s.bone.rotation;
                s.bone.rotation = Quaternion.Slerp(animated, posed, weight);
            }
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
            foreach (var r in _renderers)
                foreach (var m in r.materials)
                    if (m.name.Contains("Jersey")) m.SetColor("_BaseColor", color);
        }

        /// <summary>Shows or hides the whole character.</summary>
        public void Show(bool show)
        {
            foreach (var r in _renderers) if (r != null) r.enabled = show;
        }
    }
}
