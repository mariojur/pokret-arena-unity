using System.Collections.Generic;
using UnityEngine;

namespace PokretArena.Arcade
{
    /// <summary>
    /// Real models and ground textures from Poly Haven (CC0), kept in Resources/PolyHaven: fruit, shrubs and ferns,
    /// and sand, grass and running-track surfaces with normal maps. Everything falls back to null when missing,
    /// so the games still run with their simple shapes.
    /// </summary>
    public static class Props
    {
        public sealed class Model
        {
            public Mesh mesh;
            public Material material;
            public Bounds bounds;
        }

        static readonly Dictionary<string, Model> Models = new Dictionary<string, Model>();
        static readonly Dictionary<string, Material> Grounds = new Dictionary<string, Material>();

        /// <summary>The mesh and material of a Poly Haven model, e.g. "food_apple_01".</summary>
        public static Model Get(string id)
        {
            if (Models.TryGetValue(id, out var model) && (model == null || model.mesh != null)) return model;
            model = null;
            var prefab = Resources.Load<GameObject>($"PolyHaven/{id}/{id}_1k");
            var material = Resources.Load<Material>($"PolyHaven/{id}/{id}");
            var filter = prefab != null ? prefab.GetComponentInChildren<MeshFilter>() : null;
            if (filter != null && material != null)
            {
                // The model's own transform (Blender's axes and centimetres) is folded into the mesh once.
                var mesh = Object.Instantiate(filter.sharedMesh);
                var matrix = Matrix4x4.Translate(-prefab.transform.position) * filter.transform.localToWorldMatrix;
                var vertices = mesh.vertices;
                var normals = mesh.normals;
                var tangents = mesh.tangents;
                for (int i = 0; i < vertices.Length; i++)
                {
                    vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
                    if (i < normals.Length) normals[i] = matrix.MultiplyVector(normals[i]).normalized;
                    if (i < tangents.Length)
                    {
                        var t = matrix.MultiplyVector(tangents[i]).normalized;
                        tangents[i] = new Vector4(t.x, t.y, t.z, tangents[i].w);
                    }
                }
                mesh.vertices = vertices;
                mesh.normals = normals;
                if (tangents.Length > 0) mesh.tangents = tangents;
                mesh.RecalculateBounds();
                model = new Model { mesh = mesh, material = material, bounds = mesh.bounds };
            }
            Models[id] = model;
            return model;
        }

        /// <summary>Places a model so it stands on the ground at the given point, as tall as asked.</summary>
        public static GameObject Place(string id, Transform parent, Vector3 at, float height, float turn, bool shadows = true)
        {
            var model = Get(id);
            if (model == null) return null;
            var go = new GameObject(id);
            go.transform.SetParent(parent, false);
            float scale = height / Mathf.Max(model.bounds.size.y, 0.01f);
            go.transform.localPosition = at - new Vector3(0f, model.bounds.min.y * scale, 0f);
            go.transform.localRotation = Quaternion.Euler(0f, turn, 0f);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = model.mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = model.material;
            renderer.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>
        /// A ground material from a Poly Haven texture ("coast_sand_01", "leafy_grass", "rubberized_track"),
        /// repeated every <paramref name="metres"/> on a plane of the given size; null when missing.
        /// </summary>
        public static Material Ground(string id, Vector2 size, float metres, Color tint)
        {
            string key = $"{id}:{size}:{metres}:{tint}";
            if (Grounds.TryGetValue(key, out var material) && material != null) return material;
            var diffuse = Resources.Load<Texture2D>($"PolyHaven/Textures/{id}_diff_1k");
            if (diffuse == null) return null;
            var normal = Resources.Load<Texture2D>($"PolyHaven/Textures/{id}_nor_gl_1k");
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetTexture("_BaseMap", diffuse);
            material.SetColor("_BaseColor", tint);
            material.SetTextureScale("_BaseMap", size / metres);
            if (normal != null)
            {
                material.SetTexture("_BumpMap", normal);
                material.EnableKeyword("_NORMALMAP");
            }
            material.SetFloat("_Smoothness", 0.08f);
            material.SetFloat("_EnvironmentReflections", 0f);
            material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            Grounds[key] = material;
            return material;
        }

        /// <summary>
        /// Cuts a mesh in two along the horizontal plane through its middle: the upper half, moved so the cut is at
        /// y = 0, and the size of the cut, for a flat flesh-coloured cap. Triangles go to the side of their middle.
        /// </summary>
        public static Mesh UpperHalf(Mesh mesh, out Vector2 cutSize)
        {
            var bounds = mesh.bounds;
            float cut = bounds.center.y;
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            var kept = new List<int>();
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                if ((a.y + b.y + c.y) / 3f < cut) continue;
                kept.Add(triangles[i]);
                kept.Add(triangles[i + 1]);
                kept.Add(triangles[i + 2]);
                foreach (var v in new[] { a, b, c })
                    if (Mathf.Abs(v.y - cut) < bounds.size.y * 0.08f)
                    {
                        minX = Mathf.Min(minX, v.x); maxX = Mathf.Max(maxX, v.x);
                        minZ = Mathf.Min(minZ, v.z); maxZ = Mathf.Max(maxZ, v.z);
                    }
            }
            var half = Object.Instantiate(mesh);
            var moved = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++) moved[i] = vertices[i] - new Vector3(bounds.center.x, cut, bounds.center.z);
            half.vertices = moved;
            half.subMeshCount = 1;
            half.SetTriangles(kept, 0);
            half.RecalculateBounds();
            cutSize = minX < maxX ? new Vector2(maxX - minX, maxZ - minZ) : new Vector2(bounds.size.x, bounds.size.z);
            return half;
        }
    }
}
