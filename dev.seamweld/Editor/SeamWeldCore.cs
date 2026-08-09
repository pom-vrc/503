using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SeamWeld.Editors
{
    /// <summary>
    /// Pure algorithm: finds vertices that sit at (almost) the same world position across two or
    /// more Skinned Mesh Renderers, and computes a shared normal/tangent/position for each such
    /// group by blending in both meshes' triangles. Nothing here touches a Renderer, a Mesh asset,
    /// or the scene - see <see cref="SeamWeldProcessor"/> for that.
    /// </summary>
    public static class SeamWeldCore
    {
        public class MeshData
        {
            public SkinnedMeshRenderer renderer;
            public Mesh mesh;
            public Vector3[] localVertices;
            public Vector3[] worldVertices;
            public bool hasTangents;
            public BoneWeight[] boneWeights;
            public Transform[] bones;
            public int[] triangles; // flattened across every triangle-topology submesh
            public Bounds worldBounds;
        }

        public class WeldGroup
        {
            public List<(int meshIndex, int vertexIndex)> members = new List<(int meshIndex, int vertexIndex)>();
            public Vector3 blendedWorldPosition;
            public Vector3 blendedWorldNormal;
            public Vector3 blendedTangentDir;
            public bool hasTangent;
        }

        public class WeldPlan
        {
            public List<MeshData> meshes = new List<MeshData>();
            public List<WeldGroup> boundaryGroups = new List<WeldGroup>();
            public HashSet<Transform> allowedBones = new HashSet<Transform>();
            public int candidateVertexCount;

            public IEnumerable<SkinnedMeshRenderer> AffectedRenderers()
            {
                var seen = new HashSet<SkinnedMeshRenderer>();
                foreach (var group in boundaryGroups)
                    foreach (var (mi, _) in group.members)
                        if (seen.Add(meshes[mi].renderer)) yield return meshes[mi].renderer;
            }
        }

        /// <summary>Bones covering this fraction of the seam's votes make the allowlist; the rest is treated as noise.</summary>
        private const float BoneAllowlistCoverage = 0.9f;

        public static WeldPlan ComputeWeld(IList<SkinnedMeshRenderer> renderers, float weldDistance)
        {
            var plan = new WeldPlan();
            var valid = renderers.Where(r => r != null && r.sharedMesh != null).ToList();
            if (valid.Count < 2) return plan;

            foreach (var renderer in valid) plan.meshes.Add(BuildMeshData(renderer));

            // Only vertices near some OTHER renderer's (expanded) world bounds are worth grouping -
            // the seam only exists where the meshes actually come close to each other.
            var expandedBounds = plan.meshes.Select(m =>
            {
                var b = m.worldBounds;
                b.Expand(Mathf.Max(weldDistance, 0.0001f) * 4f);
                return b;
            }).ToList();

            var candidates = new List<(int meshIndex, int vertexIndex)>();
            for (var mi = 0; mi < plan.meshes.Count; mi++)
            {
                var data = plan.meshes[mi];
                for (var vi = 0; vi < data.worldVertices.Length; vi++)
                {
                    var p = data.worldVertices[vi];
                    for (var oi = 0; oi < plan.meshes.Count; oi++)
                    {
                        if (oi == mi) continue;
                        if (!expandedBounds[oi].Contains(p)) continue;
                        candidates.Add((mi, vi));
                        break;
                    }
                }
            }
            plan.candidateVertexCount = candidates.Count;
            if (candidates.Count == 0) return plan;

            // Grid-quantize candidate positions so vertices from different renderers occupying
            // (almost) the same point land in the same cell. Mirrors
            // ShapeKeyDecimatorUtil.WeldVertices, but with a configurable, more generous epsilon:
            // that helper welds duplicate vertices *within* one mesh's own authored topology, while
            // this is matching boundary vertices across two independently authored meshes.
            var inv = 1f / Mathf.Max(weldDistance, 1e-6f);
            var lookup = new Dictionary<Vector3Int, List<(int meshIndex, int vertexIndex)>>();
            foreach (var (mi, vi) in candidates)
            {
                var p = plan.meshes[mi].worldVertices[vi];
                var key = new Vector3Int(
                    Mathf.RoundToInt(p.x * inv),
                    Mathf.RoundToInt(p.y * inv),
                    Mathf.RoundToInt(p.z * inv));
                if (!lookup.TryGetValue(key, out var list))
                {
                    list = new List<(int, int)>();
                    lookup[key] = list;
                }
                list.Add((mi, vi));
            }

            // Only cells that contain more than one renderer are an actual seam; a coincidence
            // within one mesh's own geometry is not something this tool touches.
            var rawGroups = lookup.Values.Where(members => members.Select(m => m.meshIndex).Distinct().Count() > 1).ToList();
            if (rawGroups.Count == 0) return plan;

            // Safety filter: keep only members whose single most-influential bone belongs to the
            // small set of bones that actually dominate the seam. Without this, an epsilon match
            // could accidentally pair unrelated coincident points elsewhere on the body (e.g. inside
            // the mouth) that happen to sit within weldDistance of each other.
            plan.allowedBones = DetectAllowedBones(plan.meshes, rawGroups);

            foreach (var members in rawGroups)
            {
                var filtered = plan.allowedBones.Count == 0
                    ? members
                    : members.Where(m => IsMemberInAllowlist(plan.meshes[m.meshIndex], m.vertexIndex, plan.allowedBones)).ToList();

                if (filtered.Select(m => m.meshIndex).Distinct().Count() < 2) continue;
                plan.boundaryGroups.Add(new WeldGroup { members = filtered });
            }

            if (plan.boundaryGroups.Count == 0) return plan;

            ComputeBlendedAttributes(plan);
            return plan;
        }

        /// <summary>
        /// New mesh copies with just the boundary vertices' position/normal/tangent overwritten.
        /// Vertex count, UVs, bone weights, blend shapes and submesh/material assignment are
        /// completely untouched. Keyed by the renderer the mesh came from; caller decides what to do
        /// with the result (assign directly, save as an asset, etc.) - nothing here touches a scene
        /// object or an asset.
        /// </summary>
        public static Dictionary<SkinnedMeshRenderer, Mesh> BuildWeldedMeshes(WeldPlan plan)
        {
            var result = new Dictionary<SkinnedMeshRenderer, Mesh>();
            if (plan == null || plan.boundaryGroups.Count == 0) return result;

            var perMesh = new Dictionary<int, Dictionary<int, WeldGroup>>();
            foreach (var group in plan.boundaryGroups)
            {
                foreach (var (mi, vi) in group.members)
                {
                    if (!perMesh.TryGetValue(mi, out var map))
                    {
                        map = new Dictionary<int, WeldGroup>();
                        perMesh[mi] = map;
                    }
                    map[vi] = group;
                }
            }

            foreach (var kv in perMesh)
            {
                var data = plan.meshes[kv.Key];
                var copy = UnityEngine.Object.Instantiate(data.mesh);
                copy.name = data.mesh.name;

                var vertices = copy.vertices;
                var normals = copy.normals;
                var tangents = data.hasTangents ? copy.tangents : null;

                // Assumes uniform scale on the renderer's transform, same as every other bake-time
                // tool in this project - a correct non-uniform-scale normal transform needs the
                // inverse-transpose, which InverseTransformDirection does not provide.
                var xform = data.renderer.transform;
                foreach (var pair in kv.Value)
                {
                    var vi = pair.Key;
                    var group = pair.Value;

                    vertices[vi] = xform.InverseTransformPoint(group.blendedWorldPosition);
                    normals[vi] = xform.InverseTransformDirection(group.blendedWorldNormal).normalized;

                    if (tangents != null && group.hasTangent)
                    {
                        var localTangentDir = xform.InverseTransformDirection(group.blendedTangentDir).normalized;
                        var w = tangents[vi].w; // handedness is per-vertex authoring, kept as-is
                        tangents[vi] = new Vector4(localTangentDir.x, localTangentDir.y, localTangentDir.z, w);
                    }
                }

                copy.vertices = vertices;
                copy.normals = normals;
                if (tangents != null) copy.tangents = tangents;
                copy.RecalculateBounds();

                result[data.renderer] = copy;
            }

            return result;
        }

        // ------------------------------------------------------------------ mesh data

        private static MeshData BuildMeshData(SkinnedMeshRenderer renderer)
        {
            var mesh = renderer.sharedMesh;
            var data = new MeshData
            {
                renderer = renderer,
                mesh = mesh,
                localVertices = mesh.vertices,
                boneWeights = mesh.boneWeights,
                bones = renderer.bones,
                worldBounds = renderer.bounds
            };

            var tangents = mesh.tangents;
            data.hasTangents = tangents != null && tangents.Length == data.localVertices.Length;

            var xform = renderer.transform;
            data.worldVertices = new Vector3[data.localVertices.Length];
            for (var i = 0; i < data.localVertices.Length; i++)
                data.worldVertices[i] = xform.TransformPoint(data.localVertices[i]);

            var triangles = new List<int>();
            for (var s = 0; s < mesh.subMeshCount; s++)
            {
                if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                triangles.AddRange(mesh.GetIndices(s));
            }
            data.triangles = triangles.ToArray();

            return data;
        }

        // ------------------------------------------------------------------ bone allowlist

        private static Transform DominantBone(MeshData data, int vertexIndex)
        {
            if (data.boneWeights == null || data.bones == null) return null;
            if (vertexIndex < 0 || vertexIndex >= data.boneWeights.Length) return null;

            var w = data.boneWeights[vertexIndex];
            var bestIndex = w.boneIndex0;
            var bestWeight = w.weight0;
            if (w.weight1 > bestWeight) { bestWeight = w.weight1; bestIndex = w.boneIndex1; }
            if (w.weight2 > bestWeight) { bestWeight = w.weight2; bestIndex = w.boneIndex2; }
            if (w.weight3 > bestWeight) { bestIndex = w.boneIndex3; }

            if (bestIndex < 0 || bestIndex >= data.bones.Length) return null;
            return data.bones[bestIndex];
        }

        private static bool IsMemberInAllowlist(MeshData data, int vertexIndex, HashSet<Transform> allowed)
        {
            var bone = DominantBone(data, vertexIndex);
            return bone != null && allowed.Contains(bone);
        }

        /// <summary>
        /// Tallies each candidate boundary vertex's dominant bone, then keeps the smallest set of
        /// bones (by vote count, descending) whose combined votes cover
        /// <see cref="BoneAllowlistCoverage"/> of the total. That keeps whichever bone(s) actually run
        /// along the seam and drops one-off matches elsewhere on the body.
        /// </summary>
        private static HashSet<Transform> DetectAllowedBones(List<MeshData> meshes, List<List<(int meshIndex, int vertexIndex)>> rawGroups)
        {
            var votes = new Dictionary<Transform, int>();
            var total = 0;
            foreach (var members in rawGroups)
            {
                foreach (var (mi, vi) in members)
                {
                    var bone = DominantBone(meshes[mi], vi);
                    if (bone == null) continue;
                    votes.TryGetValue(bone, out var count);
                    votes[bone] = count + 1;
                    total++;
                }
            }

            var allowed = new HashSet<Transform>();
            if (total == 0) return allowed;

            var covered = 0;
            foreach (var kv in votes.OrderByDescending(kv => kv.Value))
            {
                allowed.Add(kv.Key);
                covered += kv.Value;
                if (covered >= total * BoneAllowlistCoverage) break;
            }
            return allowed;
        }

        // ------------------------------------------------------------------ blending

        private static void ComputeBlendedAttributes(WeldPlan plan)
        {
            var memberToGroup = new Dictionary<(int, int), int>();
            for (var g = 0; g < plan.boundaryGroups.Count; g++)
                foreach (var m in plan.boundaryGroups[g].members)
                    memberToGroup[m] = g;

            var normalAccum = new Vector3[plan.boundaryGroups.Count];
            var tangentAccum = new Vector3[plan.boundaryGroups.Count];
            var tangentHas = new bool[plan.boundaryGroups.Count];

            for (var mi = 0; mi < plan.meshes.Count; mi++)
            {
                var data = plan.meshes[mi];
                var uv = data.mesh.uv;
                var hasUv = uv != null && uv.Length == data.localVertices.Length;

                for (var t = 0; t + 2 < data.triangles.Length; t += 3)
                {
                    var i0 = data.triangles[t];
                    var i1 = data.triangles[t + 1];
                    var i2 = data.triangles[t + 2];

                    var p0 = data.worldVertices[i0];
                    var p1 = data.worldVertices[i1];
                    var p2 = data.worldVertices[i2];

                    var edge1 = p1 - p0;
                    var edge2 = p2 - p0;
                    // Unnormalized: its magnitude is twice the triangle's area, so accumulating it
                    // directly gives a standard area-weighted normal average.
                    var faceNormal = Vector3.Cross(edge1, edge2);

                    var hasFaceTangent = false;
                    var faceTangent = Vector3.zero;
                    if (hasUv)
                    {
                        var deltaUv1 = uv[i1] - uv[i0];
                        var deltaUv2 = uv[i2] - uv[i0];
                        var denom = deltaUv1.x * deltaUv2.y - deltaUv2.x * deltaUv1.y;
                        if (Mathf.Abs(denom) > 1e-8f)
                        {
                            var r = 1f / denom;
                            faceTangent = (edge1 * deltaUv2.y - edge2 * deltaUv1.y) * r;
                            hasFaceTangent = true;
                        }
                    }

                    AccumulateCorner(mi, i0, faceNormal, faceTangent, hasFaceTangent, memberToGroup, normalAccum, tangentAccum, tangentHas);
                    AccumulateCorner(mi, i1, faceNormal, faceTangent, hasFaceTangent, memberToGroup, normalAccum, tangentAccum, tangentHas);
                    AccumulateCorner(mi, i2, faceNormal, faceTangent, hasFaceTangent, memberToGroup, normalAccum, tangentAccum, tangentHas);
                }
            }

            for (var g = 0; g < plan.boundaryGroups.Count; g++)
            {
                var group = plan.boundaryGroups[g];

                var posSum = Vector3.zero;
                foreach (var (mi, vi) in group.members) posSum += plan.meshes[mi].worldVertices[vi];
                group.blendedWorldPosition = posSum / group.members.Count;

                group.blendedWorldNormal = normalAccum[g].sqrMagnitude > 1e-12f ? normalAccum[g].normalized : Vector3.up;

                if (!tangentHas[g]) continue;
                // Orthogonalize against the blended normal (Gram-Schmidt), same as a standard
                // tangent recompute.
                var tan = tangentAccum[g];
                tan -= group.blendedWorldNormal * Vector3.Dot(group.blendedWorldNormal, tan);
                if (tan.sqrMagnitude <= 1e-12f) continue;
                group.blendedTangentDir = tan.normalized;
                group.hasTangent = true;
            }
        }

        private static void AccumulateCorner(int meshIndex, int vertexIndex, Vector3 faceNormal, Vector3 faceTangent, bool hasFaceTangent,
            Dictionary<(int, int), int> memberToGroup, Vector3[] normalAccum, Vector3[] tangentAccum, bool[] tangentHas)
        {
            if (!memberToGroup.TryGetValue((meshIndex, vertexIndex), out var g)) return;
            normalAccum[g] += faceNormal;
            if (!hasFaceTangent) return;
            tangentAccum[g] += faceTangent;
            tangentHas[g] = true;
        }
    }
}
