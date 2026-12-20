using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PokretArena.EditorTools
{
    /// <summary>
    /// Dresses a body model in a football kit. Each garment is a copy of the body surface that is smoothed,
    /// pushed outwards and cut off along straight hems. It keeps the body's bone weights, so it moves with it.
    /// Works in the body's mesh space: T-pose, z up, facing -y, the model's left at -x.
    /// </summary>
    static class KitBuilder
    {
        public struct Kit
        {
            public Material jersey, shorts, socks, boots;
        }

        sealed class Garment
        {
            public string name;
            public Material material;
            public int smoothing;
            public float clearance;
            /// <summary>Positive inside the garment, zero on its hems, in metres.</summary>
            public System.Func<Vector3, float> inside;
            /// <summary>Extra looseness towards the hems.</summary>
            public System.Func<Vector3, float> flare = _ => 0f;
            /// <summary>Optional final shaping of the welded surface: skin points, garment points, normals.</summary>
            public System.Action<Vector3[], Vector3[], Vector3[]> shape;
        }

        /// <summary>Adds the garments to a character instance and removes the skin they hide.</summary>
        public static void Dress(GameObject character, Kit kit, string meshFolder)
        {
            var body = character.GetComponentsInChildren<SkinnedMeshRenderer>().OrderByDescending(r => r.sharedMesh.vertexCount).First();
            var source = body.sharedMesh;

            Vector3 Bone(string name)
            {
                int index = System.Array.FindIndex(body.bones, b => b.name == name);
                return source.bindposes[index].inverse.GetColumn(3);
            }

            Vector3 pelvis = Bone("pelvis"), neck = Bone("neck_01"), shoulder = Bone("upperarm_r"), elbow = Bone("lowerarm_r");
            float knee = Bone("calf_r").z, ankle = Bone("foot_r").z;
            float sleeve = Mathf.Lerp(shoulder.x, elbow.x, 0.66f), hem = pelvis.z + 0.02f, waist = pelvis.z + 0.09f, shortsHem = knee + 0.11f;
            float BootTop(Vector3 p) => ankle + 0.012f + (p.y - 0.06f) * 0.2f;

            var garments = new[]
            {
                // The shirt is tucked into the shorts. Both are smoothed alike, so the shorts stay outside.
                new Garment
                {
                    name = "Jersey", material = kit.jersey, smoothing = 26, clearance = 0.012f,
                    inside = p => Mathf.Min(sleeve - Mathf.Abs(p.x), p.z - hem, neck.z + 0.004f + (p.y - neck.y) * 0.45f - p.z
                        + Mathf.Max(0f, Mathf.Abs(p.x) - 0.1f)),
                    flare = p => 0.014f * Mathf.InverseLerp(shoulder.x, sleeve, Mathf.Abs(p.x)),
                },
                new Garment
                {
                    name = "Shorts", material = kit.shorts, smoothing = 26, clearance = 0.024f,
                    inside = p => Mathf.Min(waist - p.z, p.z - shortsHem),
                    flare = p => 0.012f * Mathf.InverseLerp(pelvis.z - 0.1f, shortsHem, p.z),
                    // Between the legs and the shirt the cloth hangs straight instead of following the body.
                    shape = (skin, points, normals) => Envelope(points, normals, i => skin[i].z > pelvis.z - 0.1f && skin[i].z < waist + 0.04f && Mathf.Abs(skin[i].x) < shoulder.x + 0.05f,
                        p => p.z, p => new Vector2(p.x, p.y), (p, uv) => new Vector3(uv.x, uv.y, p.z), 2.4f, z => Mathf.InverseLerp(pelvis.z - 0.1f, pelvis.z - 0.05f, z) * Mathf.InverseLerp(hem - 0.015f, hem - 0.06f, z)),
                },
                new Garment
                {
                    name = "Socks", material = kit.socks, smoothing = 3, clearance = 0.005f,
                    inside = p => Mathf.Min(knee - 0.06f - p.z, p.z - BootTop(p) + 0.01f),
                    flare = p => 0.003f * Mathf.InverseLerp(knee - 0.1f, knee - 0.06f, p.z),
                },
                new Garment
                {
                    name = "Boots", material = kit.boots, smoothing = 14, clearance = 0.012f,
                    inside = p => BootTop(p) - p.z,
                    flare = p => 0.008f * Mathf.InverseLerp(0.04f, 0f, BootTop(p) - p.z),
                    // Closes the gaps between the toes.
                    shape = (skin, points, normals) =>
                    {
                        foreach (float side in new[] { -1f, 1f })
                            Envelope(points, normals, i => skin[i].x * side > 0f && skin[i].z < ankle + 0.03f && skin[i].y < 0.03f,
                                p => p.y, p => new Vector2(p.x, p.z), (p, uv) => new Vector3(uv.x, p.y, uv.y), 2.6f, y => Mathf.InverseLerp(0.03f, -0.02f, y), true);
                    },
                },
            };

            var positions = source.vertices;
            var hidden = new bool[positions.Length];
            foreach (var garment in garments)
            {
                var mesh = BuildGarment(source, garment);
                mesh.name = $"{body.name}_{garment.name}";
                mesh = SaveMesh(mesh, $"{meshFolder}/{mesh.name}.asset");
                AddSkinned(body, mesh, garment.name, garment.material);
                for (int i = 0; i < positions.Length; i++) hidden[i] |= garment.inside(positions[i]) > 0.02f;
            }

            var skin = Object.Instantiate(source);
            skin.name = body.name + "_Skin";
            var triangles = source.triangles;
            var visible = new List<int>(triangles.Length);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                if (hidden[triangles[i]] && hidden[triangles[i + 1]] && hidden[triangles[i + 2]]) continue;
                visible.Add(triangles[i]);
                visible.Add(triangles[i + 1]);
                visible.Add(triangles[i + 2]);
            }
            skin.triangles = visible.ToArray();
            skin = SaveMesh(skin, $"{meshFolder}/{skin.name}.asset");
            body.sharedMesh = skin;
        }

        /// <summary>Attaches a hair model that uses the same skeleton.</summary>
        public static SkinnedMeshRenderer AddHair(GameObject character, string modelPath, Material material)
        {
            var body = character.GetComponentsInChildren<SkinnedMeshRenderer>().First();
            var hair = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath).GetComponentInChildren<SkinnedMeshRenderer>();
            var added = AddSkinned(body, hair.sharedMesh, hair.name, material);
            added.bones = hair.bones.Select(bone => body.bones.First(b => b.name == bone.name)).ToArray();
            return added;
        }

        static SkinnedMeshRenderer AddSkinned(SkinnedMeshRenderer body, Mesh mesh, string name, Material material)
        {
            var part = new GameObject(name).AddComponent<SkinnedMeshRenderer>();
            part.transform.SetParent(body.transform.parent, false);
            part.transform.SetLocalPositionAndRotation(body.transform.localPosition, body.transform.localRotation);
            part.sharedMesh = mesh;
            part.bones = body.bones;
            part.rootBone = body.rootBone;
            part.localBounds = body.localBounds;
            part.sharedMaterial = material;
            return part;
        }

        static Mesh SaveMesh(Mesh mesh, string path)
        {
            // Characters of one model share these meshes. Deleting and creating the asset again would destroy the
            // mesh the characters built before still hold (they show without a body until the editor restarts),
            // so an existing one is overwritten in place.
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            string name = existing.name;
            EditorUtility.CopySerialized(mesh, existing);
            existing.name = name;
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssetIfDirty(existing);
            return existing;
        }

        struct Corner
        {
            public Vector3 original, position, normal;
            public BoneWeight weight;
            public float inside;
        }

        static Mesh BuildGarment(Mesh source, Garment garment)
        {
            var original = source.vertices;
            var weights = source.boneWeights;
            var triangles = source.triangles;
            Inflate(original, triangles, garment, out var positions, out var normals);

            var corners = new Corner[original.Length];
            for (int i = 0; i < corners.Length; i++)
                corners[i] = new Corner
                {
                    original = original[i], position = positions[i], normal = normals[i], weight = weights[i],
                    inside = garment.inside(original[i]),
                };

            var result = new List<Corner>();
            var polygon = new List<Corner>(4);
            for (int t = 0; t < triangles.Length; t += 3)
            {
                polygon.Clear();
                for (int k = 0; k < 3; k++)
                {
                    Corner a = corners[triangles[t + k]], b = corners[triangles[t + (k + 1) % 3]];
                    if (a.inside >= 0f) polygon.Add(a);
                    if (a.inside >= 0f != b.inside >= 0f) polygon.Add(Cut(a, b));
                }
                for (int k = 2; k < polygon.Count; k++)
                {
                    result.Add(polygon[0]);
                    result.Add(polygon[k - 1]);
                    result.Add(polygon[k]);
                }
            }

            // Share the corners that neighbouring triangles have in common.
            var uvs = FrontBackUvs(result);
            var indexOf = new Dictionary<(Vector3, Vector2), int>();
            var unique = new List<int>();
            var indices = new int[result.Count];
            for (int i = 0; i < result.Count; i++)
            {
                if (!indexOf.TryGetValue((result[i].position, uvs[i]), out indices[i]))
                {
                    indexOf[(result[i].position, uvs[i])] = indices[i] = unique.Count;
                    unique.Add(i);
                }
            }

            var mesh = new Mesh();
            mesh.SetVertices(unique.Select(i => result[i].position).ToList());
            mesh.SetNormals(unique.Select(i => result[i].normal).ToList());
            mesh.SetUVs(0, unique.Select(i => uvs[i]).ToList());
            mesh.boneWeights = unique.Select(i => result[i].weight).ToArray();
            mesh.bindposes = source.bindposes;
            mesh.triangles = indices;
            mesh.RecalculateTangents();
            MeshUtility.Optimize(mesh);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Projects the left half of a texture onto the front and the right half onto the back.</summary>
        static List<Vector2> FrontBackUvs(List<Corner> corners)
        {
            var uvs = new List<Vector2>(corners.Count);
            for (int t = 0; t < corners.Count; t += 3)
            {
                bool front = corners[t].normal.y + corners[t + 1].normal.y + corners[t + 2].normal.y < 0f;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p = corners[t + k].original;
                    float u = front ? (0.4f - p.x) / 1.6f : 0.5f + (p.x + 0.4f) / 1.6f;
                    uvs.Add(new Vector2(u, Mathf.InverseLerp(0.85f, 1.55f, p.z)));
                }
            }
            return uvs;
        }

        /// <summary>Smooths the surface to hide muscles and toes, keeping it outside the body everywhere.</summary>
        static void Inflate(Vector3[] original, int[] triangles, Garment garment, out Vector3[] positions, out Vector3[] normals)
        {
            // Vertices on texture seams are stored twice. They must move together.
            var groups = new Dictionary<Vector3Int, int>();
            var groupOf = new int[original.Length];
            var points = new List<Vector3>();
            for (int i = 0; i < original.Length; i++)
            {
                var key = Vector3Int.RoundToInt(original[i] * 20000f);
                if (!groups.TryGetValue(key, out int group))
                {
                    groups[key] = group = points.Count;
                    points.Add(original[i]);
                }
                groupOf[i] = group;
            }

            var welded = triangles.Select(i => groupOf[i]).ToArray();
            var neighbours = points.Select(_ => new HashSet<int>()).ToArray();
            for (int t = 0; t < welded.Length; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    neighbours[welded[t + k]].Add(welded[t + (k + 1) % 3]);
                    neighbours[welded[t + k]].Add(welded[t + (k + 2) % 3]);
                }

            var skin = points.ToArray();
            var skinNormals = Normals(skin, welded);
            var current = points.ToArray();
            const int rounds = 3;
            for (int round = 0; round < rounds; round++)
            {
                for (int step = 0; step < garment.smoothing / rounds + 1; step++)
                {
                    var next = new Vector3[current.Length];
                    for (int i = 0; i < current.Length; i++)
                    {
                        Vector3 sum = Vector3.zero;
                        foreach (int n in neighbours[i]) sum += current[n];
                        next[i] = neighbours[i].Count == 0 ? current[i] : Vector3.Lerp(current[i], sum / neighbours[i].Count, 0.6f);
                    }
                    current = next;
                }
                for (int i = 0; i < current.Length; i++)
                {
                    float wanted = garment.clearance + garment.flare(skin[i]);
                    float actual = Vector3.Dot(current[i] - skin[i], skinNormals[i]);
                    if (actual < wanted) current[i] += skinNormals[i] * (wanted - actual);
                }
            }

            var smoothNormals = Normals(current, welded);
            garment.shape?.Invoke(skin, current, smoothNormals);
            positions = groupOf.Select(g => current[g]).ToArray();
            normals = groupOf.Select(g => smoothNormals[g]).ToArray();
        }

        /// <summary>
        /// Moves points onto a rounded tube that encloses them. The tube is measured in slices along one axis.
        /// The weight says how far along that axis the tube takes over from the original surface.
        /// </summary>
        static void Envelope(Vector3[] points, Vector3[] normals, System.Func<int, bool> member, System.Func<Vector3, float> along,
            System.Func<Vector3, Vector2> across, System.Func<Vector3, Vector2, Vector3> combine, float power, System.Func<float, float> weight, bool closeStart = false)
        {
            const int slices = 24;
            var members = Enumerable.Range(0, points.Length).Where(member).ToList();
            if (members.Count == 0) return;
            float from = members.Min(i => along(points[i])), to = members.Max(i => along(points[i]));
            var min = Enumerable.Repeat(Vector2.positiveInfinity, slices).ToArray();
            var max = Enumerable.Repeat(Vector2.negativeInfinity, slices).ToArray();
            foreach (int i in members)
            {
                int slice = Mathf.Min(slices - 1, (int)(Mathf.InverseLerp(from, to, along(points[i])) * slices));
                min[slice] = Vector2.Min(min[slice], across(points[i]));
                max[slice] = Vector2.Max(max[slice], across(points[i]));
            }
            for (int pass = 0; pass < 3; pass++)
            {
                var oldMin = (Vector2[])min.Clone();
                var oldMax = (Vector2[])max.Clone();
                for (int slice = 0; slice < slices; slice++)
                {
                    var near = Enumerable.Range(slice - 1, 3).Where(n => n >= 0 && n < slices && !float.IsInfinity(oldMin[n].x)).ToList();
                    if (near.Count == 0) continue;
                    min[slice] = near.Aggregate(Vector2.zero, (sum, n) => sum + oldMin[n]) / near.Count;
                    max[slice] = near.Aggregate(Vector2.zero, (sum, n) => sum + oldMax[n]) / near.Count;
                }
            }

            foreach (int i in members)
            {
                float position = along(points[i]), blend = weight(position);
                if (blend <= 0f) continue;
                float slice = Mathf.InverseLerp(from, to, position) * slices - 0.5f;
                int low = Mathf.Clamp(Mathf.FloorToInt(slice), 0, slices - 1), high = Mathf.Min(low + 1, slices - 1);
                Vector2 lower = Vector2.Lerp(min[low], min[high], slice - low), upper = Vector2.Lerp(max[low], max[high], slice - low);
                Vector2 centre = (lower + upper) / 2f, radius = (upper - lower) / 2f;

                // Round off the end, for example the tip of a shoe.
                float cap = closeStart ? 1f - Mathf.Clamp01((position - from) / 0.035f) : 0f;
                radius *= Mathf.Sqrt(Mathf.Max(0.02f, 1f - cap * cap));

                Vector2 offset = across(points[i]) - centre;
                if (offset.sqrMagnitude < 1e-8f) offset = Vector2.up * 1e-4f;
                float size = Mathf.Pow(Mathf.Pow(Mathf.Abs(offset.x) / radius.x, power) + Mathf.Pow(Mathf.Abs(offset.y) / radius.y, power), 1f / power);
                Vector2 surface = offset / size;
                var slope = new Vector2(
                    Mathf.Sign(surface.x) * Mathf.Pow(Mathf.Abs(surface.x) / radius.x, power - 1f) / radius.x,
                    Mathf.Sign(surface.y) * Mathf.Pow(Mathf.Abs(surface.y) / radius.y, power - 1f) / radius.y).normalized * Mathf.Sqrt(1f - cap * cap * 0.98f);

                Vector3 point = points[i];
                Vector3 axis = combine(Vector3.zero, Vector2.zero) - combine(Vector3.one, Vector2.zero);
                points[i] = combine(point, centre + Vector2.Lerp(offset, surface, blend));
                normals[i] = Vector3.Lerp(normals[i], combine(Vector3.zero, slope) + axis * cap, blend).normalized;
            }
        }

        static Vector3[] Normals(Vector3[] points, int[] triangles)
        {
            var normals = new Vector3[points.Length];
            for (int t = 0; t < triangles.Length; t += 3)
            {
                int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                Vector3 normal = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
                normals[a] += normal;
                normals[b] += normal;
                normals[c] += normal;
            }
            for (int i = 0; i < normals.Length; i++) normals[i].Normalize();
            return normals;
        }

        static Corner Cut(Corner a, Corner b)
        {
            float t = a.inside / (a.inside - b.inside);
            return new Corner
            {
                original = Vector3.Lerp(a.original, b.original, t),
                position = Vector3.Lerp(a.position, b.position, t),
                normal = Vector3.Lerp(a.normal, b.normal, t).normalized,
                weight = Blend(a.weight, b.weight, t),
            };
        }

        static BoneWeight Blend(BoneWeight a, BoneWeight b, float t)
        {
            var sums = new Dictionary<int, float>();
            void Add(int bone, float weight)
            {
                sums.TryGetValue(bone, out float sum);
                sums[bone] = sum + weight;
            }
            Add(a.boneIndex0, a.weight0 * (1f - t)); Add(a.boneIndex1, a.weight1 * (1f - t));
            Add(a.boneIndex2, a.weight2 * (1f - t)); Add(a.boneIndex3, a.weight3 * (1f - t));
            Add(b.boneIndex0, b.weight0 * t); Add(b.boneIndex1, b.weight1 * t);
            Add(b.boneIndex2, b.weight2 * t); Add(b.boneIndex3, b.weight3 * t);

            var top = sums.OrderByDescending(pair => pair.Value).Take(4).ToList();
            float total = top.Sum(pair => pair.Value);
            while (top.Count < 4) top.Add(new KeyValuePair<int, float>(0, 0f));
            return new BoneWeight
            {
                boneIndex0 = top[0].Key, weight0 = top[0].Value / total,
                boneIndex1 = top[1].Key, weight1 = top[1].Value / total,
                boneIndex2 = top[2].Key, weight2 = top[2].Value / total,
                boneIndex3 = top[3].Key, weight3 = top[3].Value / total,
            };
        }
    }
}
