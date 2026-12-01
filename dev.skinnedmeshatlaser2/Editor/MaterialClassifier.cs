using System;
using UnityEngine;

namespace SkinnedAtlaser2.Editors
{
    internal enum BlendKind
    {
        Opaque,
        Cutout,
        Transparent,
        Fur,

        /// <summary>Refraction / gem style shaders: need their own material, never guessed into a group.</summary>
        Special,
    }

    internal enum CullKind
    {
        Back,
        Off,
        Front,
    }

    internal readonly struct MaterialTraits
    {
        public readonly BlendKind Blend;
        public readonly CullKind Cull;
        public readonly bool Outline;
        public readonly string ShaderName;

        public MaterialTraits(BlendKind blend, CullKind cull, bool outline, string shaderName)
        {
            Blend = blend;
            Cull = cull;
            Outline = outline;
            ShaderName = shaderName;
        }

        /// <summary>Materials that can sensibly share one output material share this key.</summary>
        public string GroupKey(bool keepShadersSeparate)
        {
            var key = $"{Blend}|{Cull}|{Outline}";
            return keepShadersSeparate ? key + "|" + ShaderName : key;
        }

        /// <summary>Short human-readable label, e.g. "Cutout, 2-sided, outline".</summary>
        public string Describe()
        {
            var text = Blend.ToString();
            if (Cull == CullKind.Off) text += ", 2-sided";
            else if (Cull == CullKind.Front) text += ", cull front";
            if (Outline) text += ", outline";
            return text;
        }

        public string GroupName()
        {
            var text = Blend.ToString();
            if (Outline) text += " + Outline";
            if (Cull == CullKind.Off) text += " (2-sided)";
            else if (Cull == CullKind.Front) text += " (Cull Front)";
            return text;
        }
    }

    /// <summary>
    /// Reads a material's blend mode, culling and outline setup from signals that work across the
    /// common avatar shaders (lilToon, Poiyomi, Standard, URP/Lit, ...): keywords first, then the
    /// RenderType tag, then the render queue, then the shader's name as a last resort.
    /// </summary>
    internal static class MaterialClassifier
    {
        public static MaterialTraits Classify(Material material)
        {
            var shaderName = material != null && material.shader != null ? material.shader.name : "";
            var lower = shaderName.ToLowerInvariant();

            BlendKind blend;
            if (lower.Contains("refraction") || lower.Contains("gem")) blend = BlendKind.Special;
            else if (lower.Contains("fur")) blend = BlendKind.Fur;
            else blend = ClassifyBlend(material, lower);

            return new MaterialTraits(blend, ClassifyCull(material), lower.Contains("outline"), shaderName);
        }

        private static BlendKind ClassifyBlend(Material material, string lowerShaderName)
        {
            if (material.IsKeywordEnabled("_ALPHATEST_ON")) return BlendKind.Cutout;
            if (material.IsKeywordEnabled("_ALPHABLEND_ON") ||
                material.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON") ||
                material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"))
            {
                return BlendKind.Transparent;
            }

            var renderType = material.GetTag("RenderType", true, "");
            if (renderType == "TransparentCutout") return BlendKind.Cutout;
            if (renderType == "Transparent") return BlendKind.Transparent;

            var queue = material.renderQueue;
            if (queue >= 3000) return BlendKind.Transparent;
            if (queue >= 2450) return BlendKind.Cutout;

            if (lowerShaderName.Contains("cutout")) return BlendKind.Cutout;
            if (lowerShaderName.Contains("transparent") || lowerShaderName.Contains("fade")) return BlendKind.Transparent;
            return BlendKind.Opaque;
        }

        private static CullKind ClassifyCull(Material material)
        {
            float value = 2f;
            if (material.HasProperty("_Cull")) value = material.GetFloat("_Cull");
            else if (material.HasProperty("_CullMode")) value = material.GetFloat("_CullMode");

            if (value < 0.5f) return CullKind.Off;
            return value < 1.5f ? CullKind.Front : CullKind.Back;
        }
    }
}
