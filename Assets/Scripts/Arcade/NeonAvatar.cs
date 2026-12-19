using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>The player drawn as a figure of glowing tubes and balls, following <see cref="BodySpace"/>.</summary>
    public sealed class NeonAvatar : MonoBehaviour
    {
        static readonly int[,] Bones =
        {
            { 11, 12 }, { 11, 13 }, { 13, 15 }, { 12, 14 }, { 14, 16 }, { 11, 23 }, { 12, 24 }, { 23, 24 },
            { 23, 25 }, { 25, 27 }, { 24, 26 }, { 26, 28 }, { 27, 31 }, { 28, 32 },
        };
        static readonly int[] Joints = { 11, 12, 13, 14, 23, 24, 25, 26, 27, 28 };

        public Color bodyColor = Neon.Cyan;
        public Color[] handColors = { Neon.Cyan, Neon.Magenta };
        public float handSize = 0.16f;
        public bool trails = true;
        /// <summary>Whose body to draw; the first person when not set.</summary>
        public BodySpace source;
        /// <summary>Moves the whole figure, for a second stage beside the first.</summary>
        public Vector3 offset;
        /// <summary>Gives every bone its own material, so <see cref="SetBoneColor"/> can colour them one by one.</summary>
        public bool colourBones;
        Material[] _boneMaterials;
        public static int BoneCount => Bones.GetLength(0);
        public static (int from, int to) Bone(int i) => (Bones[i, 0], Bones[i, 1]);

        Transform[] _bones, _joints, _hands;
        Transform _head, _neck, _shadow;
        TrailRenderer[] _trails;
        Renderer[] _renderers;

        public Transform HandVisual(int side) => _hands[side];

        void Start()
        {
            var body = BodySpace.Ensure();
            var tube = Neon.Glow(bodyColor, 2.2f);
            var core = Neon.Glow(Color.Lerp(bodyColor, Color.white, 0.45f), 2f);
            _bones = new Transform[Bones.GetLength(0)];
            _boneMaterials = new Material[_bones.Length];
            for (int i = 0; i < _bones.Length; i++)
            {
                _boneMaterials[i] = colourBones ? new Material(tube) : tube;
                _bones[i] = Neon.Shape("Bone", Neon.Cylinder, _boneMaterials[i], transform).transform;
            }
            _joints = new Transform[Joints.Length];
            for (int i = 0; i < _joints.Length; i++)
            {
                _joints[i] = Neon.Shape("Joint", Neon.Sphere, core, transform).transform;
                _joints[i].localScale = Vector3.one * 0.075f;
            }
            _head = Neon.Shape("Head", Neon.Sphere, Neon.Glow(bodyColor, 1.5f), transform).transform;
            _head.localScale = Vector3.one * 0.22f;
            var halo = Neon.Shape("Halo", Neon.Ring, Neon.Glow(bodyColor, 2.5f), _head);
            halo.transform.localScale = Vector3.one * 0.6f;
            halo.AddComponent<FaceCamera>();
            _neck = Neon.Shape("Neck", Neon.Cylinder, tube, transform).transform;

            _hands = new Transform[2];
            _trails = new TrailRenderer[2];
            for (int side = 0; side < 2; side++)
            {
                var color = handColors[side];
                _hands[side] = Neon.Shape(side == 0 ? "Left Hand" : "Right Hand", Neon.Sphere, Neon.Glow(color, 3f), transform).transform;
                _hands[side].localScale = Vector3.one * handSize;
                var glow = Neon.Shape("Glow", Neon.Quad, Neon.Additive(color, 1.6f), _hands[side]);
                glow.transform.localScale = Vector3.one * 3.2f;
                glow.AddComponent<FaceCamera>();
                if (!trails) continue;
                var trail = _hands[side].gameObject.AddComponent<TrailRenderer>();
                trail.time = 0.22f;
                trail.minVertexDistance = 0.02f;
                trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
                trail.widthMultiplier = handSize * 1.1f;
                trail.sharedMaterial = Neon.Additive(color, 2.2f);
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.numCapVertices = 4;
                _trails[side] = trail;
            }

            _shadow = Neon.Shape("Floor Glow", Neon.Quad, Neon.Additive(bodyColor, 0.9f), transform).transform;
            _shadow.rotation = Quaternion.Euler(90f, 0f, 0f);
            _renderers = GetComponentsInChildren<Renderer>();
        }

        void LateUpdate()
        {
            var body = source != null ? source : BodySpace.Instance;
            if (body == null) return;
            bool show = body.Weight > 0.05f;
            foreach (var r in _renderers) r.enabled = show;
            if (!show) return;

            Vector3 o = offset;
            for (int i = 0; i < _bones.Length; i++) Place(_bones[i], body.Joint(Bones[i, 0]) + o, body.Joint(Bones[i, 1]) + o, 0.055f);
            for (int i = 0; i < _joints.Length; i++) _joints[i].position = body.Joint(Joints[i]) + o;
            _head.position = body.Head + Vector3.up * 0.05f + o;
            Place(_neck, body.Shoulders + o, _head.position, 0.06f);
            for (int side = 0; side < 2; side++) _hands[side].position = body.Hand(side) + o;

            Vector3 feet = (body.Joint(27) + body.Joint(28)) * 0.5f + o;
            _shadow.position = new Vector3(feet.x, 0.02f, o.z);
            float height = Mathf.Max(feet.y, 0f);
            _shadow.localScale = Vector3.one * Mathf.Lerp(1.4f, 0.7f, Mathf.Clamp01(height / 0.6f));
        }

        /// <summary>Stretches a unit cylinder between two points.</summary>
        static void Place(Transform tube, Vector3 a, Vector3 b, float thickness)
        {
            Vector3 d = b - a;
            float length = d.magnitude;
            tube.position = (a + b) * 0.5f;
            tube.rotation = length > 1e-4f ? Quaternion.FromToRotation(Vector3.up, d / length) : Quaternion.identity;
            tube.localScale = new Vector3(thickness, length * 0.5f, thickness);
        }

        public void SetBoneColor(int bone, Color color, float brightness = 2.2f)
        {
            if (colourBones && _boneMaterials != null) _boneMaterials[bone].SetColor("_BaseColor", Neon.Bright(color, brightness));
        }

        /// <summary>Clears the trails, for example when the player is seen again after a while.</summary>
        public void ClearTrails()
        {
            foreach (var t in _trails) if (t != null) t.Clear();
        }
    }

    /// <summary>Keeps a flat glow turned to the camera.</summary>
    public sealed class FaceCamera : MonoBehaviour
    {
        void LateUpdate()
        {
            var view = Camera.main;
            if (view != null) transform.rotation = view.transform.rotation;
        }
    }
}
