using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// The player on the screen, following <see cref="BodySpace"/>. Two ways:
    /// <see cref="Style.Character"/>: a real skinned 3D character in sportswear (<see cref="PoseCharacter"/>), for games
    /// seen from behind the player; <see cref="Style.Hands"/>: only the hands, low in front of the camera, for games
    /// seen through the player's eyes: bare hands with fingers, red leather boxing gloves, or a racket in the right hand.
    /// </summary>
    public sealed class PlayerAvatar : MonoBehaviour
    {
        public enum Style { Character, Hands }
        public enum Gear { Bare, Gloves, Racket, Paddle }

        public Style style = Style.Character;
        public Gear gear = Gear.Bare;
        /// <summary>The shirt colour of the character, and the sleeve colour at the hands.</summary>
        public Color shirtColor = new Color(0.12f, 0.6f, 0.5f);
        /// <summary>The colour of the boxing gloves.</summary>
        public Color[] handColors = { new Color(0.8f, 0.1f, 0.12f), new Color(0.8f, 0.1f, 0.12f) };
        /// <summary>The character to move, for <see cref="Style.Character"/>; the game finds it in the scene.</summary>
        public PoseCharacter character;
        /// <summary>Whose body to show; the first person when not set.</summary>
        public BodySpace source;
        /// <summary>Moves the whole player, for a second stage beside the first or a jump.</summary>
        public Vector3 offset;
        /// <summary>Kept for the games that colour body parts; the character shows them as a soft tint and dots.</summary>
        public bool colourBones;
        public Color bodyColor = Color.white;

        static readonly int[,] Bones =
        {
            { 11, 12 }, { 11, 13 }, { 13, 15 }, { 12, 14 }, { 14, 16 }, { 11, 23 }, { 12, 24 }, { 23, 24 },
            { 23, 25 }, { 25, 27 }, { 24, 26 }, { 26, 28 }, { 27, 31 }, { 28, 32 },
        };
        public static int BoneCount => Bones.GetLength(0);
        public static (int from, int to) Bone(int i) => (Bones[i, 0], Bones[i, 1]);

        /// <summary>The bones that end at a hand or a foot, where a feedback dot sits: left hand, right hand, left foot, right foot.</summary>
        static readonly int[] DotBones = { 2, 4, 9, 11 };
        static readonly int[] DotJoints = { 15, 16, 27, 28 };

        readonly Color[] _boneColors = new Color[14];
        readonly bool[] _feedback = new bool[14];
        Transform[] _hands, _dots;
        Material[] _dotMaterials;
        Transform _racket;
        bool _built;

        public Transform HandVisual(int side) => _hands != null ? _hands[side] : null;

        void Start()
        {
            BodySpace.Ensure();
            if (style == Style.Hands) BuildHands();
            else BuildDots();
            _built = true;
        }

        // ---------- Hands for first-person games ----------

        static Material _skin;
        static Material Skin => _skin != null ? _skin : _skin = Outdoor.Paint(new Color(0.94f, 0.75f, 0.62f), 0.35f);

        void BuildHands()
        {
            _hands = new Transform[2];
            for (int side = 0; side < 2; side++)
            {
                var hand = new GameObject(side == 0 ? "Left Hand" : "Right Hand").transform;
                hand.SetParent(transform, false);
                hand.localScale = Vector3.one * 1.45f; // a little larger than life, so they read well on the TV
                _hands[side] = hand;
                // A real hand with a sweatband round the wrist; the camera is behind the player, so a whole forearm would float.
                bool holds = (gear == Gear.Racket || gear == Gear.Paddle) && side == 1;
                var profile = Profiles.Active(source != null && source == BodySpace.Second ? 1 : 0);
                if (gear != Gear.Gloves && RealHands.Make(hand, side, holds, profile) != null)
                {
                    Part("Band", Neon.Cylinder, Outdoor.Paint(shirtColor, 0.2f), hand, new Vector3(0f, -0.065f, 0f), new Vector3(0.078f, 0.028f, 0.068f));
                    if (holds)
                    {
                        Racket(hand);
                        // In the palm, under the curled fingers.
                        _racket.localPosition += new Vector3(0f, 0.03f, 0.036f);
                    }
                    continue;
                }
                Part("Wrist", Neon.Capsule, Skin, hand, new Vector3(0f, -0.05f, 0f), new Vector3(0.058f, 0.05f, 0.052f));
                if (gear != Gear.Gloves)
                    Part("Band", Neon.Cylinder, Outdoor.Paint(shirtColor, 0.2f), hand, new Vector3(0f, -0.07f, 0f), new Vector3(0.068f, 0.025f, 0.062f));
                if (gear == Gear.Gloves) Glove(hand, side);
                else if (holds) Fist(hand);
                else OpenHand(hand, side);
            }
        }

        /// <summary>An open hand: palm, four fingers in two joints each, and a thumb, all lit skin.</summary>
        static void OpenHand(Transform hand, int side)
        {
            float inward = side == 0 ? 1f : -1f; // the thumb is on the side towards the body's middle
            Part("Palm", Neon.Sphere, Skin, hand, new Vector3(0f, 0.045f, 0f), new Vector3(0.085f, 0.1f, 0.035f));
            float[] lengths = { 0.038f, 0.045f, 0.042f, 0.032f };
            for (int f = 0; f < 4; f++)
            {
                float x = (f - 1.5f) * 0.02f * -inward;
                float len = lengths[f];
                var finger = new GameObject("Finger").transform;
                finger.SetParent(hand, false);
                finger.localPosition = new Vector3(x, 0.09f, 0f);
                finger.localRotation = Quaternion.Euler(-12f, 0f, (f - 1.5f) * 4f * inward);
                Part("Base", Neon.Capsule, Skin, finger, new Vector3(0f, len * 0.5f, 0f), new Vector3(0.019f, len * 0.6f, 0.019f));
                var tip = new GameObject("Tip").transform;
                tip.SetParent(finger, false);
                tip.localPosition = new Vector3(0f, len, 0f);
                tip.localRotation = Quaternion.Euler(-18f, 0f, 0f);
                Part("Tip", Neon.Capsule, Skin, tip, new Vector3(0f, len * 0.4f, 0f), new Vector3(0.017f, len * 0.5f, 0.017f));
            }
            var thumb = new GameObject("Thumb").transform;
            thumb.SetParent(hand, false);
            thumb.localPosition = new Vector3(0.035f * inward, 0.02f, -0.008f);
            thumb.localRotation = Quaternion.Euler(-20f, 0f, -45f * inward);
            Part("Base", Neon.Capsule, Skin, thumb, new Vector3(0f, 0.022f, 0f), new Vector3(0.024f, 0.026f, 0.024f));
            Part("Tip", Neon.Capsule, Skin, thumb, new Vector3(0f, 0.05f, -0.006f), new Vector3(0.02f, 0.02f, 0.02f));
        }

        /// <summary>A closed fist around a racket handle.</summary>
        void Fist(Transform hand)
        {
            Part("Fist", Neon.Sphere, Skin, hand, new Vector3(0f, 0.04f, 0f), new Vector3(0.09f, 0.1f, 0.075f));
            for (int f = 0; f < 4; f++)
                Part("Knuckle", Neon.Capsule, Skin, hand, new Vector3(0f, 0.012f + f * 0.02f, -0.035f), new Vector3(0.085f, 0.012f, 0.022f), Quaternion.Euler(0f, 0f, 90f));
            Racket(hand);
        }

        /// <summary>A boxing glove or a racket for a real person's hand (<see cref="HeldItem"/>), its handle at the origin, pointing up.</summary>
        public static Transform MakeGlove(int side, Color color)
        {
            var root = new GameObject("Glove").transform;
            GloveParts(root, side, color);
            return root;
        }

        public static Transform MakeRacket(Color frame)
        {
            var root = new GameObject("Racket").transform;
            RacketParts(root, frame);
            return root;
        }

        void Racket(Transform hand)
        {
            if (gear == Gear.Paddle)
            {
                // A table tennis bat: a wooden handle and a round blade with red and black rubber.
                _racket = new GameObject("Paddle").transform;
                _racket.SetParent(hand, false);
                _racket.localPosition = new Vector3(0f, 0.03f, 0f);
                _racket.localRotation = Quaternion.Euler(-10f, 0f, 0f);
                Part("Handle", Neon.Cube, Outdoor.Paint(new Color(0.78f, 0.6f, 0.4f), 0.3f), _racket, new Vector3(0f, 0.06f, 0f), new Vector3(0.028f, 0.11f, 0.022f));
                Part("Red", Neon.Cylinder, Outdoor.Paint(new Color(0.85f, 0.15f, 0.12f), 0.45f), _racket, new Vector3(0f, 0.19f, -0.006f), new Vector3(0.15f, 0.004f, 0.16f), Quaternion.Euler(90f, 0f, 0f));
                Part("Black", Neon.Cylinder, Outdoor.Paint(new Color(0.08f, 0.08f, 0.09f), 0.45f), _racket, new Vector3(0f, 0.19f, 0.006f), new Vector3(0.15f, 0.004f, 0.16f), Quaternion.Euler(90f, 0f, 0f));
                return;
            }
            _racket = new GameObject("Racket").transform;
            _racket.SetParent(hand, false);
            _racket.localPosition = new Vector3(0f, 0.05f, 0f);
            _racket.localRotation = Quaternion.Euler(-10f, 0f, 0f);
            RacketParts(_racket, new Color(0.95f, 0.35f, 0.2f));
        }

        static void RacketParts(Transform _racket, Color colour)
        {
            var grip = Outdoor.Paint(new Color(0.12f, 0.12f, 0.14f), 0.3f);
            var frame = Outdoor.Paint(colour, 0.6f, true);
            Part("Handle", Neon.Cylinder, grip, _racket, new Vector3(0f, 0.08f, 0f), new Vector3(0.032f, 0.12f, 0.032f));
            Part("Throat", Neon.Cylinder, frame, _racket, new Vector3(0f, 0.25f, 0f), new Vector3(0.022f, 0.06f, 0.022f));
            Part("Frame", Neon.Ring, frame, _racket, new Vector3(0f, 0.42f, 0f), new Vector3(0.12f, 0.15f, 0.12f), Quaternion.Euler(0f, 90f, 0f));
            Part("Frame Back", Neon.Ring, frame, _racket, new Vector3(0f, 0.42f, 0f), new Vector3(0.12f, 0.15f, 0.12f), Quaternion.Euler(0f, -90f, 0f));
            var strings = Neon.Fade(new Color(1f, 1f, 1f, 0.55f), Neon.Grid(12, 14));
            Part("Strings", Neon.Quad, strings, _racket, new Vector3(0f, 0.42f, 0f), new Vector3(0.22f, 0.28f, 1f), Quaternion.Euler(0f, 90f, 0f));
        }

        /// <summary>A boxing glove: a padded fist of shiny leather, a thumb, a white cuff with a stripe.</summary>
        void Glove(Transform hand, int side) => GloveParts(hand, side, handColors[side]);

        static void GloveParts(Transform hand, int side, Color color)
        {
            float inward = side == 0 ? 1f : -1f;
            var leather = Outdoor.Paint(color, 0.62f);
            Part("Fist", Neon.Sphere, leather, hand, new Vector3(0f, 0.075f, 0.01f), new Vector3(0.16f, 0.18f, 0.15f));
            Part("Knuckles", Neon.Sphere, leather, hand, new Vector3(0f, 0.12f, 0.025f), new Vector3(0.15f, 0.1f, 0.13f));
            Part("Thumb", Neon.Capsule, leather, hand, new Vector3(0.075f * inward, 0.06f, 0.01f), new Vector3(0.055f, 0.06f, 0.055f), Quaternion.Euler(0f, 0f, 20f * inward));
            Part("Cuff", Neon.Cylinder, leather, hand, new Vector3(0f, -0.02f, 0f), new Vector3(0.115f, 0.035f, 0.105f));
            Part("Band", Neon.Cylinder, Outdoor.Paint(Color.white, 0.4f), hand, new Vector3(0f, -0.03f, 0f), new Vector3(0.118f, 0.012f, 0.108f));
        }

        static Transform Part(string name, Mesh mesh, Material material, Transform parent, Vector3 position, Vector3 scale, Quaternion? rotation = null)
        {
            var go = Neon.Shape(name, mesh, material, parent);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.transform.localRotation = rotation ?? Quaternion.identity;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            return go.transform;
        }

        // ---------- The character ----------

        void BuildDots()
        {
            // Small round markers at the hands and feet that turn green, yellow or red in the pose games.
            _dots = new Transform[DotBones.Length];
            _dotMaterials = new Material[DotBones.Length];
            for (int i = 0; i < _dots.Length; i++)
            {
                _dotMaterials[i] = new Material(Outdoor.Paint(Color.white, 0.5f));
                _dots[i] = Part("Dot", Neon.Sphere, _dotMaterials[i], transform, Vector3.zero, Vector3.one * 0.09f);
                _dots[i].gameObject.SetActive(false);
            }
            if (character != null)
            {
                character.source = source;

            }
        }

        public void SetBoneColor(int bone, Color color, float brightness = 2.2f)
        {
            _boneColors[bone] = color;
            // The games give a brighter colour when they judge the pose.
            _feedback[bone] = brightness > 2.4f;
        }

        void LateUpdate()
        {
            if (!_built) return;
            var body = source != null ? source : BodySpace.Instance;
            if (body == null) return;
            bool show = body.Weight > 0.05f;
            if (style == Style.Hands)
            {
                for (int side = 0; side < 2; side++)
                {
                    // Seen through the player's eyes, a hand hanging by the hip is out of sight; it shows once lifted.
                    bool up = show && body.Hand(side).y > body.Hips.y + 0.12f;
                    _hands[side].gameObject.SetActive(up);
                    if (up) PlaceHand(side, body);
                }
                return;
            }
            if (character == null) return;
            character.source = source;
            character.offset = offset;
            // A soft tint over the whole character: the worst judged part decides it.
            Color tint = Color.clear;
            int judged = 0;
            float worst = 1f;
            for (int i = 0; i < _boneColors.Length; i++)
            {
                if (!_feedback[i]) continue;
                judged++;
                float good = _boneColors[i].g - _boneColors[i].r;
                if (good < worst) { worst = good; tint = _boneColors[i]; }
            }
            character.tint = judged > 0 ? new Color(tint.r, tint.g, tint.b, 0.55f) : Color.clear;
            for (int i = 0; i < _dots.Length; i++)
            {
                bool on = show && _feedback[DotBones[i]];
                _dots[i].gameObject.SetActive(on);
                if (!on) continue;
                _dots[i].position = body.Joint(DotJoints[i]) + offset;
                _dotMaterials[i].SetColor("_BaseColor", _boneColors[DotBones[i]]);
            }
        }

        void PlaceHand(int side, BodySpace body)
        {
            var hand = _hands[side];
            hand.position = body.Hand(side) + offset;
            // Upright, the palm (or the glove's knuckles) away from the player, leaning a little with the forearm:
            // seen from behind the player, a hand pointing away would show only its edge.
            Vector3 elbow = body.Joint(side == 0 ? 13 : 14) + offset;
            Vector3 along = hand.position - elbow;
            Vector3 up = along.sqrMagnitude > 1e-4f ? Vector3.Slerp(Vector3.up, along.normalized, 0.15f) : Vector3.up;
            hand.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.forward, up), up);
        }

        /// <summary>Nothing to clear any more; kept for the games that call it.</summary>
        public void ClearTrails() { }
    }

    /// <summary>Keeps a flat picture turned to the camera.</summary>
    public sealed class FaceCamera : MonoBehaviour
    {
        void LateUpdate()
        {
            var view = Camera.main;
            if (view != null) transform.rotation = view.transform.rotation;
        }
    }
}
