using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// A simple running figure made of rounded parts, for rivals and the record "ghost": a body, a head,
    /// arms and legs that swing as it runs. Faces +z.
    /// </summary>
    public sealed class Runner : MonoBehaviour
    {
        Transform _body;
        readonly Transform[] _thighs = new Transform[2], _shins = new Transform[2], _arms = new Transform[2];
        float _phase;

        public static Runner Make(string name, Transform parent, Material skin, Material shirt)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            var runner = root.gameObject.AddComponent<Runner>();
            runner._body = new GameObject("Body").transform;
            runner._body.SetParent(root, false);
            Part("Torso", Neon.Sphere, shirt, runner._body, new Vector3(0f, 1.25f, 0f), new Vector3(0.42f, 0.62f, 0.3f));
            Part("Head", Neon.Sphere, skin, runner._body, new Vector3(0f, 1.74f, 0.02f), new Vector3(0.24f, 0.27f, 0.24f));
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? -0.11f : 0.11f;
                runner._thighs[side] = Joint("Hip", runner._body, new Vector3(x, 0.95f, 0f));
                Part("Thigh", Neon.Cylinder, skin, runner._thighs[side], new Vector3(0f, -0.22f, 0f), new Vector3(0.12f, 0.22f, 0.12f));
                runner._shins[side] = Joint("Knee", runner._thighs[side], new Vector3(0f, -0.44f, 0f));
                Part("Shin", Neon.Cylinder, skin, runner._shins[side], new Vector3(0f, -0.22f, 0f), new Vector3(0.1f, 0.22f, 0.1f));
                Part("Shoe", Neon.Sphere, shirt, runner._shins[side], new Vector3(0f, -0.46f, 0.05f), new Vector3(0.11f, 0.08f, 0.2f));
                runner._arms[side] = Joint("Shoulder", runner._body, new Vector3(side == 0 ? -0.24f : 0.24f, 1.5f, 0f));
                Part("Arm", Neon.Cylinder, skin, runner._arms[side], new Vector3(0f, -0.25f, 0f), new Vector3(0.09f, 0.25f, 0.09f));
            }
            return runner;
        }

        static Transform Joint(string name, Transform parent, Vector3 position)
        {
            var joint = new GameObject(name).transform;
            joint.SetParent(parent, false);
            joint.localPosition = position;
            return joint;
        }

        static void Part(string name, Mesh mesh, Material material, Transform parent, Vector3 position, Vector3 scale)
        {
            var part = Neon.Shape(name, mesh, material, parent);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>Moves the limbs for a running speed in metres per second; zero stands still.</summary>
        public void Run(float speed, float dt)
        {
            float stride = Mathf.Clamp01(speed / 8f);
            _phase += dt * Mathf.Lerp(0f, 9f, Mathf.Sqrt(stride));
            for (int side = 0; side < 2; side++)
            {
                float s = Mathf.Sin(_phase + side * Mathf.PI);
                _thighs[side].localRotation = Quaternion.Euler(-s * 50f * stride, 0f, 0f);
                _shins[side].localRotation = Quaternion.Euler(Mathf.Lerp(0f, 70f, (s * 0.5f + 0.5f)) * stride, 0f, 0f);
                _arms[side].localRotation = Quaternion.Euler(s * 55f * stride, 0f, side == 0 ? 8f : -8f);
            }
            _body.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(_phase)) * 0.06f * stride, 0f);
            _body.localRotation = Quaternion.Euler(10f * stride, 0f, 0f);
        }

        /// <summary>Bends the legs and lifts the arms, for a jump.</summary>
        public void Pose(float thighs, float knees, float arms)
        {
            for (int side = 0; side < 2; side++)
            {
                _thighs[side].localRotation = Quaternion.Euler(-thighs, 0f, 0f);
                _shins[side].localRotation = Quaternion.Euler(knees, 0f, 0f);
                _arms[side].localRotation = Quaternion.Euler(-arms, 0f, side == 0 ? 8f : -8f);
            }
        }
    }
}
