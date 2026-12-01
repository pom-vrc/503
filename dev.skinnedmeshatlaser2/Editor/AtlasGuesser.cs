using System.Collections.Generic;
using System.Linq;
using SkinnedAtlaser2.Runtime;
using UnityEngine;

namespace SkinnedAtlaser2.Editors
{
    /// <summary>
    /// The "Guess Groups" button: sorts the scanned materials into groups of materials that can
    /// sensibly share one output material (see <see cref="MaterialClassifier"/>), picks a target
    /// material for each, and fills in the component. Everything it produces is ordinary, editable
    /// component data - the guess is only a starting point.
    /// </summary>
    internal static class AtlasGuesser
    {
        public struct Result
        {
            public int Groups;
            public int Assigned;
            public int Uncombined;
        }

        private static readonly int[] CandidateSizes = { 512, 1024, 2048, 4096, 8192 };

        /// <summary>Replaces the component's groups and assignments with a fresh guess.</summary>
        public static Result Guess(SkinnedMeshAtlaser2 component)
        {
            component.SanitizeInEditor();
            var scanned = AtlasProcessor.CollectMaterials(component);

            component.groups.Clear();
            component.assignments.Clear();

            var buckets = new Dictionary<string, List<(Material material, MaterialTraits traits)>>();
            var bucketOrder = new List<string>();
            var result = new Result();

            foreach (var material in scanned)
            {
                // Tiled materials can't be atlased; refraction/gem style shaders need their own material.
                if (material.shader == null || !AtlasTextureUtil.HasIdentityTiling(material))
                {
                    result.Uncombined++;
                    continue;
                }

                var traits = MaterialClassifier.Classify(material);
                if (traits.Blend == BlendKind.Special)
                {
                    result.Uncombined++;
                    continue;
                }

                var key = traits.GroupKey(component.keepShadersSeparateWhenGuessing);
                if (!buckets.TryGetValue(key, out var list))
                {
                    list = new List<(Material, MaterialTraits)>();
                    buckets[key] = list;
                    bucketOrder.Add(key);
                }
                list.Add((material, traits));
            }

            foreach (var key in bucketOrder)
            {
                var list = buckets[key];

                // A group of one would change nothing - leave that material alone.
                if (list.Count < 2)
                {
                    result.Uncombined += list.Count;
                    continue;
                }

                var target = PickTarget(list.Select(x => x.material).ToList());
                var name = list[0].traits.GroupName();
                if (component.keepShadersSeparateWhenGuessing)
                {
                    var shaderName = list[0].traits.ShaderName;
                    name += " - " + shaderName.Substring(shaderName.LastIndexOf('/') + 1);
                }

                var group = component.AddGroup(name, target);
                group.atlasSize = ChooseSize(list.Select(x => x.material), component.defaultAtlasSize);
                foreach (var item in list) component.SetGroupId(item.material, group.id);

                result.Groups++;
                result.Assigned += list.Count;
            }

            return result;
        }

        /// <summary>
        /// The most common shader in the group wins (it's the one most members already look right
        /// with); within it, the material with the largest main texture, which tends to be the
        /// best-configured "main" material of that kind.
        /// </summary>
        private static Material PickTarget(List<Material> materials)
        {
            var bestShader = materials
                .GroupBy(m => m.shader)
                .OrderByDescending(g => g.Count())
                .ThenByDescending(g => g.Sum(m => AtlasTextureUtil.GetMainTexturePixelArea(m)))
                .First().Key;

            return materials
                .Where(m => m.shader == bestShader)
                .OrderByDescending(AtlasTextureUtil.GetMainTexturePixelArea)
                .First();
        }

        /// <summary>The smallest atlas that fits the group's distinct main textures (~85% packing), capped.</summary>
        private static AtlasResolution ChooseSize(IEnumerable<Material> materials, AtlasResolution cap)
        {
            long area = 0;
            var seen = new HashSet<Texture>();
            foreach (var material in materials)
            {
                var texture = material.mainTexture;
                if (texture != null && seen.Add(texture)) area += AtlasTextureUtil.GetPixelArea(texture);
            }

            foreach (var size in CandidateSizes)
            {
                if (size > (int)cap) break;
                if ((long)size * size * 85 / 100 >= area) return (AtlasResolution)size;
            }
            return cap;
        }
    }
}
