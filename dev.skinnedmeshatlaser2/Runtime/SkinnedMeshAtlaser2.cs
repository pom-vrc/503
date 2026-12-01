using System;
using System.Collections.Generic;
using UnityEngine;

namespace SkinnedAtlaser2.Runtime
{
    /// <summary>Which power-of-two size a group's generated atlas textures are capped at.</summary>
    public enum AtlasResolution
    {
        [InspectorName("512")] Res512 = 512,
        [InspectorName("1024")] Res1024 = 1024,
        [InspectorName("2048")] Res2048 = 2048,
        [InspectorName("4096")] Res4096 = 4096,
        [InspectorName("8192")] Res8192 = 8192,
    }

    /// <summary>
    /// One output material. <see cref="targetMaterial"/> is the template: the combined material is
    /// a copy of it (same shader, same settings, same toggles), with its texture slots replaced by
    /// atlases built from every material assigned to this group.
    /// </summary>
    [Serializable]
    public class AtlasGroup
    {
        /// <summary>Stable identity (assignments refer to this, not to the list position).</summary>
        public int id;
        public string name = "Group";
        public Material targetMaterial;
        public AtlasResolution atlasSize = AtlasResolution.Res2048;
    }

    /// <summary>Which group a scanned material is combined into. groupId 0 = not combined.</summary>
    [Serializable]
    public class AtlasMaterialAssignment
    {
        public Material material;
        public int groupId;
    }

    /// <summary>
    /// Non-destructive material atlaser with user-defined target materials.
    ///
    /// You decide which materials combine into which target (or press "Guess Groups" in the
    /// inspector and adjust the result). During an NDMF build (entering Play mode, or uploading an
    /// avatar) each group becomes one new material: a copy of the group's target material whose
    /// texture slots hold atlases. The main texture and every other 2D texture slot the target
    /// shader has in common with a member material (normal maps, masks, emission, shadow
    /// textures, ...) are packed with the same layout, so one UV remap serves all of them. The
    /// target's own shader settings and toggles are never overwritten by a member's.
    ///
    /// The original mesh, material and texture assets are never modified. Processing happens on the
    /// in-memory copy of the avatar that NDMF builds, so it is safe to leave on an avatar at all
    /// times.
    /// </summary>
    [AddComponentMenu("Skinned Mesh Atlaser 2/Skinned Mesh Atlaser 2")]
    [DisallowMultipleComponent]
    public class SkinnedMeshAtlaser2 : MonoBehaviour
#if VRC_SDK_VRCSDK3 && !UDON
        , VRC.SDKBase.IEditorOnly
#endif
    {
        [Header("Scan")]
        [Tooltip("When enabled, plain (non-skinned) MeshRenderers under this GameObject are left untouched. Disable to include their materials too.")]
        [SerializeField] public bool ignoreRegularMeshes = true;

        [Tooltip("The largest atlas size 'Guess Groups' will pick, and the size newly added groups start with.")]
        [SerializeField] public AtlasResolution defaultAtlasSize = AtlasResolution.Res2048;

        [Tooltip("Used by 'Guess Groups': when on, materials with different shaders never share a group even if they are otherwise alike.")]
        [SerializeField] public bool keepShadersSeparateWhenGuessing;

        [Header("Groups")]
        [SerializeField] public List<AtlasGroup> groups = new List<AtlasGroup>();
        [SerializeField] public List<AtlasMaterialAssignment> assignments = new List<AtlasMaterialAssignment>();
        [HideInInspector] [SerializeField] public int nextGroupId = 1;

        [Header("Merge")]
        [Tooltip("After atlasing, combine every affected SkinnedMeshRenderer into one SkinnedMeshRenderer sharing a merged mesh. Renderers that rely on being toggled independently should not be merged.")]
        [SerializeField] public bool mergeSkinnedMeshesAndMaterialSlots = true;

        [Tooltip("Name of the merged mesh. If it matches one of the included skinned meshes by name, that renderer survives the merge as-is (keeping references such as VRCAvatarDescriptor's eyelids/viseme mesh intact). Leave blank to use the first included skinned mesh's name plus \" (Merged)\".")]
        [SerializeField] public string mergedMeshName = "";

        /// <summary>SkinnedMeshRenderers under this GameObject that are excluded from everything.</summary>
        [HideInInspector]
        [SerializeField] public List<SkinnedMeshRenderer> excludedRenderers = new List<SkinnedMeshRenderer>();

        // ------------------------------------------------------------------ helpers

        public void SanitizeInEditor()
        {
            if (groups == null) groups = new List<AtlasGroup>();
            if (assignments == null) assignments = new List<AtlasMaterialAssignment>();
            if (excludedRenderers == null) excludedRenderers = new List<SkinnedMeshRenderer>();
            if (nextGroupId < 1) nextGroupId = 1;
            foreach (var group in groups)
            {
                if (group != null && group.id <= 0) group.id = nextGroupId++;
            }
        }

        public AtlasGroup FindGroup(int id)
        {
            if (id <= 0 || groups == null) return null;
            foreach (var group in groups)
            {
                if (group != null && group.id == id) return group;
            }
            return null;
        }

        /// <summary>The group a material is assigned to, or 0 when it isn't (or the group no longer exists).</summary>
        public int GetGroupId(Material material)
        {
            if (material == null || assignments == null) return 0;
            foreach (var assignment in assignments)
            {
                if (assignment != null && assignment.material == material)
                {
                    return FindGroup(assignment.groupId) != null ? assignment.groupId : 0;
                }
            }
            return 0;
        }

        public void SetGroupId(Material material, int groupId)
        {
            if (material == null) return;
            if (assignments == null) assignments = new List<AtlasMaterialAssignment>();
            foreach (var assignment in assignments)
            {
                if (assignment != null && assignment.material == material)
                {
                    assignment.groupId = groupId;
                    return;
                }
            }
            assignments.Add(new AtlasMaterialAssignment { material = material, groupId = groupId });
        }

        public AtlasGroup AddGroup(string groupName, Material target)
        {
            if (groups == null) groups = new List<AtlasGroup>();
            var group = new AtlasGroup
            {
                id = nextGroupId++,
                name = groupName,
                targetMaterial = target,
                atlasSize = defaultAtlasSize,
            };
            groups.Add(group);
            return group;
        }

        public void RemoveGroup(int groupId)
        {
            groups?.RemoveAll(g => g != null && g.id == groupId);
            assignments?.RemoveAll(a => a == null || a.groupId == groupId);
        }
    }
}
