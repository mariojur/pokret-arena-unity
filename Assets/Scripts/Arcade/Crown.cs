using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>A small golden crown that floats and turns over the winner's head.</summary>
    public sealed class Crown : MonoBehaviour
    {
        public static Transform Make()
        {
            var root = new GameObject("Crown").AddComponent<Crown>().transform;
            var gold = Outdoor.Paint(new Color(1f, 0.78f, 0.22f), 0.8f);
            var red = Outdoor.Paint(new Color(0.85f, 0.15f, 0.2f), 0.9f);
            void Part(Mesh mesh, Material material, Vector3 at, Vector3 scale, Quaternion rotation)
            {
                var go = new GameObject("Part");
                go.transform.SetParent(root, false);
                go.transform.localPosition = at;
                go.transform.localRotation = rotation;
                go.transform.localScale = scale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = material;
            }
            Part(Neon.Cylinder, gold, Vector3.zero, new Vector3(0.22f, 0.03f, 0.22f), Quaternion.identity);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                var at = new Vector3(Mathf.Cos(a) * 0.1f, 0.06f, Mathf.Sin(a) * 0.1f);
                Part(Outdoor.Cone, gold, at, new Vector3(0.05f, 0.09f, 0.05f), Quaternion.identity);
                Part(Neon.Sphere, red, at + Vector3.up * 0.1f, Vector3.one * 0.03f, Quaternion.identity);
            }
            return root;
        }

        void LateUpdate()
        {
            transform.rotation = Quaternion.Euler(0f, Time.time * 90f, 0f);
            transform.position += Vector3.up * Mathf.Sin(Time.time * 3f) * 0.0008f;
        }
    }
}
