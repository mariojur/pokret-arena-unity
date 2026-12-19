using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The player, following <see cref="BodySpace"/>: a figure of glowing tubes (neon), a friendly painted
    /// figure with a shirt and gloves (sunny places), or only the two gloves, for games seen through the player's eyes.
    /// </summary>
    public sealed class NeonAvatar : MonoBehaviour
    {
        public enum Style { Neon, Figure, Hands }
        public Style style = Style.Neon;
        /// <summary>The shirt colour of the painted figure.</summary>
        public Color shirtColor = new Color(0.12f, 0.6f, 0.5f);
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

        Transform _torso;

        void Start()
        {
            var body = BodySpace.Ensure();
            if (style != Style.Neon)
            {
                BuildPainted();
                return;
            }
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

        /// <summary>The painted figure: rounded limbs, a shirt, a round head and gloves, lit by the sun with real shadows.</summary>
        void BuildPainted()
        {
            bool full = style == Style.Figure;
            var skin = Outdoor.Paint(Color.Lerp(bodyColor, Color.white, 0.55f), 0.35f);
            var joint = Outdoor.Paint(Color.white, 0.4f);
            _bones = new Transform[Bones.GetLength(0)];
            _boneMaterials = new Material[_bones.Length];
            _joints = new Transform[Joints.Length];
            if (full)
            {
                for (int i = 0; i < _bones.Length; i++)
                {
                    _boneMaterials[i] = colourBones ? new Material(skin) : skin;
                    _bones[i] = Painted("Bone", Neon.Cylinder, _boneMaterials[i]);
                }
                for (int i = 0; i < _joints.Length; i++)
                {
                    _joints[i] = Painted("Joint", Neon.Sphere, joint);
                    _joints[i].localScale = Vector3.one * 0.1f;
                }
                _torso = Painted("Shirt", Neon.Sphere, Outdoor.Paint(shirtColor, 0.3f));
                _head = Painted("Head", Neon.Sphere, Outdoor.Paint(Color.white, 0.5f));
                _head.localScale = new Vector3(0.24f, 0.27f, 0.24f);
                _neck = Painted("Neck", Neon.Cylinder, skin);
            }
            _hands = new Transform[2];
            _trails = new TrailRenderer[2];
            for (int side = 0; side < 2; side++)
            {
                var color = handColors[side];
                // A glove: a rounded fist, a thumb and a white cuff.
                var hand = new GameObject(side == 0 ? "Left Glove" : "Right Glove").transform;
                hand.SetParent(transform, false);
                var paint = Outdoor.Paint(color, 0.55f);
                var fist = Painted("Fist", Neon.Sphere, paint, hand);
                fist.localScale = new Vector3(1f, 0.92f, 1.1f);
                var thumb = Painted("Thumb", Neon.Sphere, paint, hand);
                thumb.localPosition = new Vector3(side == 0 ? 0.42f : -0.42f, 0.05f, 0.05f);
                thumb.localScale = new Vector3(0.38f, 0.5f, 0.5f);
                var cuff = Painted("Cuff", Neon.Cylinder, Outdoor.Paint(Color.white, 0.3f), hand);
                cuff.localPosition = new Vector3(0f, -0.55f, -0.1f);
                cuff.localScale = new Vector3(0.75f, 0.22f, 0.75f);
                hand.localScale = Vector3.one * (full ? handSize : handSize * 1.35f);
                _hands[side] = hand;
                if (!trails) continue;
                var trail = hand.gameObject.AddComponent<TrailRenderer>();
                trail.time = 0.2f;
                trail.minVertexDistance = 0.02f;
                trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
                trail.widthMultiplier = handSize * 0.9f;
                // A particle material, so the trail's own colours fade it out towards its end.
                var streak = Neon.Particles(new Color(Mathf.Lerp(color.r, 1f, 0.5f), Mathf.Lerp(color.g, 1f, 0.5f), Mathf.Lerp(color.b, 1f, 0.5f), 0.45f));
                streak.SetTexture("_BaseMap", Texture2D.whiteTexture);
                trail.sharedMaterial = streak;
                trail.colorGradient = Fading(Color.white);
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.numCapVertices = 4;
                _trails[side] = trail;
            }
            _shadow = Neon.Shape("Shadow", Neon.Quad, Neon.Fade(new Color(0.1f, 0.2f, 0.15f, 0.22f), Neon.Dot), transform).transform;
            _shadow.rotation = Quaternion.Euler(90f, 0f, 0f);
            _shadow.gameObject.SetActive(full);
            _renderers = GetComponentsInChildren<Renderer>(true);
        }

        static Gradient Fading(Color color)
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        Transform Painted(string name, Mesh mesh, Material material, Transform parent = null)
        {
            var go = Neon.Shape(name, mesh, material, parent != null ? parent : transform);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
            return go.transform;
        }

        void LateUpdate()
        {
            var body = source != null ? source : BodySpace.Instance;
            if (body == null) return;
            bool show = body.Weight > 0.05f;
            foreach (var r in _renderers) r.enabled = show && (r.transform != _shadow || style == Style.Figure || style == Style.Neon);
            if (!show) return;
            if (style == Style.Hands)
            {
                for (int side = 0; side < 2; side++) PlaceHand(side, body);
                return;
            }
            if (style == Style.Figure)
            {
                LayFigure(body);
                return;
            }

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

        void LayFigure(BodySpace body)
        {
            Vector3 o = offset;
            for (int i = 0; i < _bones.Length; i++)
            {
                // The upper arms and thighs are a little thicker than the forearms and shins.
                int from = Bones[i, 0], to = Bones[i, 1];
                bool across = (from == 11 && to == 12) || (from == 23 && to == 24) || (from == 11 && to == 23) || (from == 12 && to == 24);
                _bones[i].gameObject.SetActive(!across);
                if (across) continue;
                float thick = from == 11 || from == 12 || from == 23 || from == 24 ? 0.095f : 0.075f;
                Place(_bones[i], body.Joint(from) + o, body.Joint(to) + o, thick);
            }
            for (int i = 0; i < _joints.Length; i++) _joints[i].position = body.Joint(Joints[i]) + o;
            // The shirt: an egg from the shoulders to the hips, as wide as the shoulders.
            Vector3 shoulders = body.Shoulders + o, hips = body.Hips + o;
            Vector3 up = shoulders - hips;
            float width = Mathf.Max(Vector3.Distance(body.Joint(11), body.Joint(12)) * 1.25f, 0.3f);
            _torso.position = Vector3.Lerp(hips, shoulders, 0.45f);
            _torso.rotation = up.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(Vector3.forward, up) : Quaternion.identity;
            _torso.localScale = new Vector3(width, up.magnitude * 1.3f, 0.24f);
            _head.position = body.Head + Vector3.up * 0.06f + o;
            Place(_neck, shoulders, _head.position, 0.08f);
            for (int side = 0; side < 2; side++) PlaceHand(side, body);
            Vector3 feet = (body.Joint(27) + body.Joint(28)) * 0.5f + o;
            _shadow.position = new Vector3(feet.x, 0.012f, o.z);
            _shadow.localScale = new Vector3(0.9f, 0.6f, 1f) * Mathf.Lerp(1f, 0.6f, Mathf.Clamp01(Mathf.Max(feet.y, 0f) / 0.6f));
        }

        void PlaceHand(int side, BodySpace body)
        {
            var hand = _hands[side];
            hand.position = body.Hand(side) + offset;
            // The glove points along the forearm, knuckles forward.
            Vector3 elbow = body.Joint(side == 0 ? 13 : 14) + offset;
            Vector3 along = hand.position - elbow;
            if (along.sqrMagnitude > 1e-4f) hand.rotation = Quaternion.LookRotation(Vector3.forward + along.normalized * 0.3f, along.normalized);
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
            if (colourBones && _boneMaterials != null) Neon.Tint(_boneMaterials[bone], color, brightness);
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
