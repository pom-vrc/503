using System;
using System.Collections.Generic;
using System.Linq;
using SkinnedAtlaser2.Runtime;
using UnityEngine;

namespace SkinnedAtlaser2.Editors
{
    /// <summary>
    /// Does the actual atlasing work for one SkinnedMeshAtlaser2 component. Knows nothing about
    /// NDMF - it walks the component's transform, builds one material per group, remaps UVs and
    /// reassigns renderers - so the build pass and the inspector's bake button share it.
    /// </summary>
    internal static class AtlasProcessor
    {
        private readonly struct Placement
        {
            public readonly int GroupIndex;
            public readonly Rect Rect;

            public Placement(int groupIndex, Rect rect)
            {
                GroupIndex = groupIndex;
                Rect = rect;
            }
        }

        public struct Summary
        {
            /// <summary>Materials that will be folded into a group's output material.</summary>
            public int CombinedMaterials;

            /// <summary>Output materials that will be created (one per active group).</summary>
            public int OutputMaterials;

            /// <summary>Scanned materials that stay as they are.</summary>
            public int UntouchedMaterials;
        }

        // ------------------------------------------------------------------ scanning

        public static SkinnedMeshRenderer[] ScanSkinnedRenderers(SkinnedMeshAtlaser2 component)
        {
            return component.transform.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(r => r.sharedMesh != null)
                .ToArray();
        }

        public static SkinnedMeshRenderer[] GetIncludedSkinnedRenderers(SkinnedMeshAtlaser2 component)
        {
            var excluded = component.excludedRenderers;
            return ScanSkinnedRenderers(component)
                .Where(r => excluded == null || !excluded.Contains(r))
                .ToArray();
        }

        public static MeshRenderer[] GetIncludedMeshRenderers(SkinnedMeshAtlaser2 component)
        {
            if (component.ignoreRegularMeshes) return Array.Empty<MeshRenderer>();
            return component.transform.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                .ToArray();
        }

        /// <summary>Every distinct material on the included renderers, in scan order.</summary>
        public static List<Material> CollectMaterials(SkinnedMeshAtlaser2 component)
        {
            var result = new List<Material>();
            var seen = new HashSet<Material>();

            void Collect(Renderer r)
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m != null && seen.Add(m)) result.Add(m);
                }
            }

            foreach (var r in GetIncludedSkinnedRenderers(component)) Collect(r);
            foreach (var r in GetIncludedMeshRenderers(component)) Collect(r);
            return result;
        }

        /// <summary>Which renderers use each material (for tooltips in the inspector).</summary>
        public static Dictionary<Material, List<string>> CollectMaterialUsers(SkinnedMeshAtlaser2 component)
        {
            var result = new Dictionary<Material, List<string>>();

            void Collect(Renderer r)
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    if (!result.TryGetValue(m, out var list))
                    {
                        list = new List<string>();
                        result[m] = list;
                    }
                    if (!list.Contains(r.name)) list.Add(r.name);
                }
            }

            foreach (var r in GetIncludedSkinnedRenderers(component)) Collect(r);
            foreach (var r in GetIncludedMeshRenderers(component)) Collect(r);
            return result;
        }

        public static string ComputeDefaultMergedMeshName(SkinnedMeshAtlaser2 component)
        {
            var included = GetIncludedSkinnedRenderers(component);
            var baseName = included.Length > 0 ? included[0].name : component.gameObject.name;
            return baseName + " (Merged)";
        }

        /// <summary>
        /// If the merged mesh name matches an included skinned mesh, that renderer survives the
        /// merge as-is - so direct references to it (VRCAvatarDescriptor's eyelids/viseme mesh)
        /// keep working. Null when blank or unmatched.
        /// </summary>
        public static SkinnedMeshRenderer FindNamedMergeTarget(SkinnedMeshAtlaser2 component, SkinnedMeshRenderer[] included)
        {
            var trimmed = component.mergedMeshName?.Trim();
            if (string.IsNullOrEmpty(trimmed)) return null;
            return included.FirstOrDefault(r => r != null && string.Equals(r.name, trimmed, StringComparison.OrdinalIgnoreCase));
        }

        // ------------------------------------------------------------------ group membership

        /// <summary>
        /// The materials that will really be combined into a group. Materials with a tiled main
        /// texture are reported separately: they can't be atlased and keep their own material.
        /// </summary>
        public static List<Material> GetGroupMembers(
            SkinnedMeshAtlaser2 component, AtlasGroup group, List<Material> scanned, out List<Material> tiledSkipped)
        {
            var members = new List<Material>();
            tiledSkipped = new List<Material>();
            foreach (var material in scanned)
            {
                if (component.GetGroupId(material) != group.id) continue;
                if (material.shader == null) continue;
                if (!AtlasTextureUtil.HasIdentityTiling(material))
                {
                    tiledSkipped.Add(material);
                    continue;
                }
                members.Add(material);
            }
            return members;
        }

        /// <summary>A group with nothing to combine, or only its own target, would change nothing.</summary>
        public static bool IsActive(AtlasGroup group, List<Material> members)
        {
            if (group == null || group.targetMaterial == null || group.targetMaterial.shader == null) return false;
            if (members.Count == 0) return false;
            return !(members.Count == 1 && members[0] == group.targetMaterial);
        }

        public static Summary Summarize(SkinnedMeshAtlaser2 component, List<Material> scanned)
        {
            var summary = new Summary();
            foreach (var group in component.groups)
            {
                if (group == null) continue;
                var members = GetGroupMembers(component, group, scanned, out _);
                if (!IsActive(group, members)) continue;
                summary.OutputMaterials++;
                summary.CombinedMaterials += members.Count;
            }
            summary.UntouchedMaterials = scanned.Count - summary.CombinedMaterials;
            return summary;
        }

        /// <summary>The target's texture slots that at least one member actually has a texture for.</summary>
        public static List<string> GetAtlasedSlotNames(AtlasGroup group, List<Material> members)
        {
            var names = new List<string>();
            if (group.targetMaterial == null) return names;

            foreach (var property in AtlasPropertyMapper.GetAtlasableProperties(group.targetMaterial))
            {
                if (members.Any(m => AtlasPropertyMapper.GetSourceTexture(m, property, out _) != null))
                {
                    names.Add(property.Name);
                }
            }
            return names;
        }

        // ------------------------------------------------------------------ process

        public static void Process(SkinnedMeshAtlaser2 component)
        {
            component.SanitizeInEditor();

            var skinnedRenderers = GetIncludedSkinnedRenderers(component);
            var meshRenderers = GetIncludedMeshRenderers(component);
            if (skinnedRenderers.Length == 0 && meshRenderers.Length == 0) return;

            var scanned = CollectMaterials(component);
            if (scanned.Count == 0) return;

            var placements = new Dictionary<Material, Placement>();
            var atlasMaterials = new List<Material>();
            var combinedCount = 0;

            foreach (var group in component.groups)
            {
                if (group == null) continue;

                var members = GetGroupMembers(component, group, scanned, out var tiledSkipped);
                if (tiledSkipped.Count > 0)
                {
                    Debug.LogWarning($"(SkinnedMeshAtlaser2) '{component.gameObject.name}' group '{group.name}': " +
                                     $"{tiledSkipped.Count} material(s) with non-default texture tiling " +
                                     $"({string.Join(", ", tiledSkipped.Select(m => m.name))}) were left out and keep their own material.");
                }
                if (!IsActive(group, members)) continue;

                var built = BuildGroup(component, group, members, atlasMaterials.Count, placements);
                if (built == null) continue;

                atlasMaterials.Add(built);
                combinedCount += members.Count;
            }

            if (atlasMaterials.Count == 0)
            {
                if (component.assignments.Count > 0)
                {
                    Debug.LogWarning($"(SkinnedMeshAtlaser2) '{component.gameObject.name}': nothing was combined. " +
                                     "Check that each group has a target material and at least one assigned material.");
                }
                return;
            }

            var atlasMaterialArray = atlasMaterials.ToArray();
            var atlasedSkinned = new List<SkinnedMeshRenderer>();
            var processedRenderers = 0;

            foreach (var smr in skinnedRenderers)
            {
                if (ProcessRenderer(smr, smr.sharedMesh, m => smr.sharedMesh = m, placements, atlasMaterialArray))
                {
                    processedRenderers++;
                    atlasedSkinned.Add(smr);
                }
            }
            foreach (var mr in meshRenderers)
            {
                var mf = mr.GetComponent<MeshFilter>();
                if (ProcessRenderer(mr, mf.sharedMesh, m => mf.sharedMesh = m, placements, atlasMaterialArray))
                    processedRenderers++;
            }

            Debug.Log($"(SkinnedMeshAtlaser2) '{component.gameObject.name}': combined {combinedCount} material(s) " +
                      $"into {atlasMaterialArray.Length} output material(s) across {processedRenderers} renderer(s).");

            if (!component.mergeSkinnedMeshesAndMaterialSlots) return;

            var atlasedArray = atlasedSkinned.ToArray();
            var namedTarget = FindNamedMergeTarget(component, atlasedArray);
            var hasExplicitName = !string.IsNullOrWhiteSpace(component.mergedMeshName);
            var meshName = hasExplicitName ? component.mergedMeshName.Trim() : ComputeDefaultMergedMeshName(component);
            var primary = SkinnedMeshMerger.Merge(component.gameObject.name, atlasedArray, meshName, namedTarget);

            // Renaming the mesh alone is invisible in the Hierarchy. Only done for an explicit name
            // that didn't match an existing renderer: silently renaming on the default path could
            // break an animation clip that targets the renderer by its relative path.
            if (hasExplicitName && namedTarget == null && primary != null)
            {
                primary.gameObject.name = meshName;
            }
        }

        // ------------------------------------------------------------------ group build

        /// <summary>
        /// Builds one output material: a copy of the group's target with every atlasable texture
        /// slot replaced by an atlas packed from all members, all sharing one tile layout (so a
        /// single UV remap serves every slot). Returns null if the target shader has nothing to
        /// atlas. Fills <paramref name="placements"/> for every member.
        /// </summary>
        private static Material BuildGroup(
            SkinnedMeshAtlaser2 component, AtlasGroup group, List<Material> members, int groupIndex,
            Dictionary<Material, Placement> placements)
        {
            var target = group.targetMaterial;
            var properties = AtlasPropertyMapper.GetAtlasableProperties(target);
            if (properties.Count == 0)
            {
                Debug.LogWarning($"(SkinnedMeshAtlaser2) '{component.gameObject.name}' group '{group.name}': " +
                                 $"the target material '{target.name}' ({target.shader.name}) has no atlasable texture slots - skipped.");
                return null;
            }

            var maxSize = (int)group.atlasSize;

            // What each member would put into each of the target's slots.
            var sources = new Dictionary<Material, Texture[]>();
            var tints = new Dictionary<Material, Color>();
            var emission = new Dictionary<Material, EmissionState[]>();
            var tilingSkips = new List<string>();
            foreach (var member in members)
            {
                var textures = new Texture[properties.Count];
                for (var p = 0; p < properties.Count; p++)
                {
                    textures[p] = AtlasPropertyMapper.GetSourceTexture(member, properties[p], out var skipped);
                    if (skipped) tilingSkips.Add($"{member.name} -> {properties[p].Name}");
                }
                sources[member] = textures;
                tints[member] = AtlasPropertyMapper.ComputeTintRatio(member, target);

                var states = new EmissionState[properties.Count];
                for (var p = 0; p < properties.Count; p++)
                {
                    if (properties[p].IsEmission)
                    {
                        states[p] = AtlasPropertyMapper.GetEmissionState(member, properties[p], textures[p]);
                    }
                }
                emission[member] = states;
            }

            if (tilingSkips.Count > 0)
            {
                Debug.LogWarning($"(SkinnedMeshAtlaser2) '{component.gameObject.name}' group '{group.name}': " +
                                 "these texture slots have non-default tiling/offset and were not atlased (the member " +
                                 $"gets the target's default there): {string.Join(", ", tilingSkips)}");
            }

            // Members that carry exactly the same textures and tint only need one tile between them.
            var tileKeys = new Dictionary<string, List<Material>>();
            var tileKeyOf = new Dictionary<Material, string>();
            var tileOwners = new List<Material>();
            foreach (var member in members)
            {
                var tint = tints[member];
                var key = string.Join(",", sources[member].Select(t => t != null ? t.GetInstanceID() : 0)) +
                          $"|{tint.r:F3},{tint.g:F3},{tint.b:F3},{tint.a:F3}";
                // Emission colour / on-off state changes what the tile looks like, so it is part of
                // the identity: two materials sharing a texture but not an emission setting differ.
                foreach (var state in emission[member])
                {
                    key += state.Enabled
                        ? $"|e{state.Color.r:F3},{state.Color.g:F3},{state.Color.b:F3}"
                        : "|e-";
                }
                tileKeyOf[member] = key;
                if (!tileKeys.TryGetValue(key, out var sharing))
                {
                    sharing = new List<Material>();
                    tileKeys[key] = sharing;
                    tileOwners.Add(member);
                }
                sharing.Add(member);
            }

            // Layout: packed once, used by every slot. RectanglePacker isn't capped to maxSize, so
            // everything is renormalized afterwards so the bin's larger side exactly touches it.
            var rawSizes = tileOwners.Select(o => AtlasTextureUtil.GetTileSize(sources[o])).ToArray();
            var scale = AtlasTextureUtil.ComputeFitScale(rawSizes, maxSize);
            var tileSizes = rawSizes.Select(s => AtlasTextureUtil.ScaleTileSize(s, scale, maxSize * 4)).ToArray();
            var packed = RectanglePacker.Pack(tileSizes, out var binSize);

            var normalize = maxSize / (float)Mathf.Max(binSize.x, binSize.y);
            for (var i = 0; i < packed.Length; i++)
            {
                packed[i] = new RectInt(
                    Mathf.RoundToInt(packed[i].x * normalize), Mathf.RoundToInt(packed[i].y * normalize),
                    Mathf.Max(4, Mathf.RoundToInt(packed[i].width * normalize)),
                    Mathf.Max(4, Mathf.RoundToInt(packed[i].height * normalize)));
            }

            var atlasMaterial = new Material(target)
            {
                name = $"{component.gameObject.name} {group.name}",
            };
            var fileBase = $"{component.gameObject.name} G{group.id} {group.name}";
            var builtSlots = new List<string>();

            for (var p = 0; p < properties.Count; p++)
            {
                var property = properties[p];
                var owner = p;
                var ownerTextures = tileOwners.Select(o => sources[o][owner]).ToArray();

                // Emission: only materials that really glow contribute a map. Everything else bakes
                // as black, and the tiles are normalized against one reference colour so a bright
                // material and a dim one keep their relative strength.
                var emissionReference = Color.white;
                if (property.IsEmission)
                {
                    var emitting = tileOwners.Where(o => emission[o][owner].Enabled).ToList();
                    if (emitting.Count == 0)
                    {
                        atlasMaterial.SetTexture(property.Name, null);
                        continue;
                    }

                    var reference = new Color(0f, 0f, 0f, 1f);
                    foreach (var emitter in emitting)
                    {
                        var c = emission[emitter][owner].Color;
                        reference.r = Mathf.Max(reference.r, c.r);
                        reference.g = Mathf.Max(reference.g, c.g);
                        reference.b = Mathf.Max(reference.b, c.b);
                    }
                    emissionReference = reference;

                    for (var i = 0; i < ownerTextures.Length; i++)
                    {
                        if (!emission[tileOwners[i]][owner].Enabled) ownerTextures[i] = null;
                    }
                }

                var textured = ownerTextures.Where(t => t != null).ToArray();
                var hasTint = property.IsMain && tileOwners.Any(o => tints[o] != Color.white);

                if (textured.Length == 0 && !hasTint && !property.IsEmission)
                {
                    // Nothing to put here. The copied target may still hold a texture bound to the
                    // old UV space, which would now sample the wrong place - clear it.
                    atlasMaterial.SetTexture(property.Name, null);
                    continue;
                }

                var isNormal = textured.Any(AtlasTextureUtil.IsNormalMap);
                var linear = isNormal || (textured.Length > 0 && textured.Count(t => !AtlasTextureUtil.IsSrgb(t)) * 2 > textured.Length);
                var fill = isNormal
                    ? new Color32(128, 128, 255, 255)
                    : property.IsMain ? new Color32(255, 255, 255, 255) : property.Fill;

                var tiles = new Texture2D[tileOwners.Count];
                for (var i = 0; i < tileOwners.Count; i++)
                {
                    var texture = ownerTextures[i];
                    var tint = property.IsMain ? tints[tileOwners[i]] : Color.white;
                    var tileFill = fill;

                    if (property.IsEmission)
                    {
                        var state = emission[tileOwners[i]][owner];
                        if (state.Enabled)
                        {
                            // Emission colour relative to the reference; no map = flat white * colour.
                            tint = new Color(
                                SafeRatio(state.Color.r, emissionReference.r),
                                SafeRatio(state.Color.g, emissionReference.g),
                                SafeRatio(state.Color.b, emissionReference.b), 1f);
                            tileFill = new Color32(255, 255, 255, 255);
                        }
                        else
                        {
                            tileFill = new Color32(0, 0, 0, 255);
                        }
                    }

                    tiles[i] = AtlasTextureUtil.BuildTile(
                        texture, new Vector2Int(packed[i].width, packed[i].height), linear,
                        texture != null && AtlasTextureUtil.IsNormalMap(texture), tileFill, tint);
                }

                var atlas = AtlasTextureUtil.CompositeAtlas(tiles, packed, maxSize, linear, isNormal);
                foreach (var tile in tiles) UnityEngine.Object.DestroyImmediate(tile);

                var asset = AtlasTextureUtil.SaveAtlasAsset(atlas, $"{fileBase} {property.Name}", linear, isNormal, maxSize);
                UnityEngine.Object.DestroyImmediate(atlas);

                atlasMaterial.SetTexture(property.Name, asset);
                atlasMaterial.SetTextureScale(property.Name, Vector2.one);
                atlasMaterial.SetTextureOffset(property.Name, Vector2.zero);
                builtSlots.Add(property.Name);

                if (property.IsEmission)
                {
                    // The tiles carry each material's emission relative to the reference colour, so the
                    // output material must use the reference colour, with emission switched on even if
                    // the target itself had it off.
                    AtlasPropertyMapper.EnableEmission(atlasMaterial, property);
                    AtlasPropertyMapper.SetEmissionColor(atlasMaterial, property, emissionReference);
                }
            }

            // RectanglePacker's Y grows downward; UV space grows upward. A placement's bottom edge
            // (y + height, top-down) becomes the UV rect's yMin.
            for (var i = 0; i < tileOwners.Count; i++)
            {
                var p = packed[i];
                var rect = new Rect(
                    p.x / (float)maxSize,
                    1f - (p.y + p.height) / (float)maxSize,
                    p.width / (float)maxSize,
                    p.height / (float)maxSize);

                foreach (var member in tileKeys[tileKeyOf[tileOwners[i]]]) placements[member] = new Placement(groupIndex, rect);
            }

            Debug.Log($"(SkinnedMeshAtlaser2) '{component.gameObject.name}' group '{group.name}': {members.Count} material(s) " +
                      $"-> '{target.name}' settings; atlased slots: {string.Join(", ", builtSlots)}");
            return atlasMaterial;
        }

        private static float SafeRatio(float value, float reference)
        {
            return reference > 0.0001f ? Mathf.Clamp01(value / reference) : 0f;
        }

        // ------------------------------------------------------------------ renderer remap

        private static bool ProcessRenderer(
            Renderer renderer, Mesh originalMesh, Action<Mesh> assignMesh,
            Dictionary<Material, Placement> placements, Material[] atlasMaterials)
        {
            var materials = renderer.sharedMaterials;
            if (!TryRemapMesh(originalMesh, materials, placements, atlasMaterials, out var newMesh, out var newMaterials))
            {
                return false;
            }

            assignMesh(newMesh);
            renderer.sharedMaterials = newMaterials;
            return true;
        }

        private static bool TryRemapMesh(
            Mesh originalMesh, Material[] sourceMaterials,
            Dictionary<Material, Placement> placements, Material[] atlasMaterials,
            out Mesh newMesh, out Material[] newMaterials)
        {
            newMesh = null;
            newMaterials = null;
            if (originalMesh == null) return false;

            // Each vertex's UV is transformed exactly once (remappedVertices), no matter how many
            // triangles share it - transforming per triangle would compound and contract the UVs.
            var originalUvs = originalMesh.uv;
            var remappedUvs = (Vector2[])originalUvs.Clone();
            var remappedVertices = new HashSet<int>();
            var trianglesByGroup = new Dictionary<int, List<int>>();
            var trianglesByPassthrough = new Dictionary<Material, List<int>>();
            var passthroughOrder = new List<Material>();
            var submeshCount = Mathf.Min(sourceMaterials.Length, originalMesh.subMeshCount);
            var anyPlaced = false;

            for (var i = 0; i < submeshCount; i++)
            {
                var material = sourceMaterials[i];
                if (material == null) continue;

                var triangles = originalMesh.GetTriangles(i);

                if (!placements.TryGetValue(material, out var placement))
                {
                    // Not part of any group: keep its geometry and UVs exactly as authored.
                    if (!trianglesByPassthrough.TryGetValue(material, out var passthroughList))
                    {
                        passthroughList = new List<int>();
                        trianglesByPassthrough[material] = passthroughList;
                        passthroughOrder.Add(material);
                    }
                    passthroughList.AddRange(triangles);
                    continue;
                }

                anyPlaced = true;
                foreach (var vertexIndex in triangles)
                {
                    if (!remappedVertices.Add(vertexIndex)) continue;
                    var uv = originalUvs[vertexIndex];
                    remappedUvs[vertexIndex] = new Vector2(
                        placement.Rect.xMin + uv.x * placement.Rect.width,
                        placement.Rect.yMin + uv.y * placement.Rect.height);
                }

                if (!trianglesByGroup.TryGetValue(placement.GroupIndex, out var list))
                {
                    list = new List<int>();
                    trianglesByGroup[placement.GroupIndex] = list;
                }
                list.AddRange(triangles);
            }

            if (!anyPlaced) return false;

            newMesh = UnityEngine.Object.Instantiate(originalMesh);
            newMesh.name = originalMesh.name + " (Atlased)";
            newMesh.uv = remappedUvs;

            var usedGroups = trianglesByGroup.Keys.OrderBy(g => g).ToList();
            newMesh.subMeshCount = usedGroups.Count + passthroughOrder.Count;
            var submeshIndex = 0;
            for (; submeshIndex < usedGroups.Count; submeshIndex++)
            {
                newMesh.SetTriangles(trianglesByGroup[usedGroups[submeshIndex]], submeshIndex);
            }
            for (var p = 0; p < passthroughOrder.Count; p++, submeshIndex++)
            {
                newMesh.SetTriangles(trianglesByPassthrough[passthroughOrder[p]], submeshIndex);
            }

            newMaterials = usedGroups.Select(g => atlasMaterials[g]).Concat(passthroughOrder).ToArray();
            return true;
        }
    }
}
