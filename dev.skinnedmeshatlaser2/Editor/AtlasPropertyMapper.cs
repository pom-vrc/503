using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinnedAtlaser2.Editors
{
    /// <summary>One texture slot of the target shader that can be packed into an atlas.</summary>
    internal sealed class AtlasProperty
    {
        public string Name;
        public bool IsMain;

        /// <summary>The shader declares this slot as a normal map ([Normal] or a "bump" default).</summary>
        public bool NormalHint;

        /// <summary>What a member without a texture here contributes (the shader's own default texture).</summary>
        public Color32 Fill;

        /// <summary>
        /// An emission colour map (_EmissionMap, lilToon's _Emission2ndMap...). Emission is special:
        /// a member that doesn't glow must contribute BLACK, not the shader's default white, and the
        /// member's emission colour/on-off state has to be carried into its tile.
        /// </summary>
        public bool IsEmission;

        /// <summary>The emission tint property that goes with this slot (e.g. _EmissionColor).</summary>
        public string[] ColorProperties;

        /// <summary>Float toggles that switch this emission on (e.g. _UseEmission).</summary>
        public string[] EnableProperties;

        /// <summary>The primary Standard-style emission (also governed by the _EMISSION keyword).</summary>
        public bool IsPrimaryEmission;
    }

    /// <summary>Whether a material actually emits through a given emission slot, and in what colour.</summary>
    internal struct EmissionState
    {
        public bool Enabled;
        public Color Color;
    }

    /// <summary>
    /// Works out, for a target material, which texture slots are worth atlasing, and how to find
    /// the matching texture on a member material that may use a completely different shader.
    ///
    /// The rule is deliberately simple and predictable: a member's texture lands in the target's
    /// slot of the same name (or a well-known alias - _BaseMap/_MainTex, _NormalMap/_BumpMap, ...).
    /// Nothing else about the member is copied: floats, colors and on/off toggles all come from the
    /// target, so a target with a slot switched off stays switched off.
    /// </summary>
    internal static class AtlasPropertyMapper
    {
        private static readonly string[][] AliasGroups =
        {
            new[] { "_MainTex", "_BaseMap", "_BaseColorMap", "_BaseTex", "_AlbedoMap", "_Albedo" },
            new[] { "_BumpMap", "_NormalMap", "_NormalTex", "_BumpTex", "_Normal" },
            new[] { "_EmissionMap", "_EmissiveMap", "_EmissionTex", "_EmissiveTex" },
            new[] { "_MetallicGlossMap", "_MetallicMap", "_MetallicTex", "_MetallicGlossTex" },
            new[] { "_OcclusionMap", "_AOMap", "_OcclusionTex", "_AmbientOcclusionMap" },
            new[] { "_ParallaxMap", "_HeightMap", "_HeightTex" },
        };

        /// <summary>
        /// Slots whose texture is not sampled with the mesh's plain UVs (view-space lookups, ramps,
        /// custom-positioned decals, noise...). Moving the mesh UVs into an atlas tile would break
        /// them, so they are never atlased: the group simply keeps the target's own texture there.
        /// </summary>
        private static readonly string[] NonUvTokens =
        {
            "matcap", "ramp", "gradation", "gradient", "lut", "cube", "noise", "lightmap",
            "audiolink", "dither", "decal", "reflectionprobe", "environment",
        };

        public static string[] GetAliasesOf(string propertyName)
        {
            foreach (var group in AliasGroups)
            {
                if (Array.IndexOf(group, propertyName) >= 0) return group;
            }
            return new[] { propertyName };
        }

        private static bool IsMainAlias(string propertyName) => Array.IndexOf(AliasGroups[0], propertyName) >= 0;

        private static bool IsNonUvSlot(string propertyName)
        {
            var lower = propertyName.ToLowerInvariant();
            return NonUvTokens.Any(lower.Contains);
        }

        public static string FindMainTextureName(Shader shader)
        {
            if (shader == null) return null;
            var count = shader.GetPropertyCount();
            for (var i = 0; i < count; i++)
            {
                if (shader.GetPropertyType(i) != ShaderPropertyType.Texture) continue;
                if (Array.IndexOf(shader.GetPropertyAttributes(i), "MainTexture") >= 0) return shader.GetPropertyName(i);
            }
            return shader.FindPropertyIndex("_MainTex") >= 0 ? "_MainTex" : null;
        }

        /// <summary>The target's atlasable texture slots, main texture first.</summary>
        public static List<AtlasProperty> GetAtlasableProperties(Material target)
        {
            var result = new List<AtlasProperty>();
            var shader = target != null ? target.shader : null;
            if (shader == null) return result;

            var mainName = FindMainTextureName(shader);
            var count = shader.GetPropertyCount();
            for (var i = 0; i < count; i++)
            {
                if (shader.GetPropertyType(i) != ShaderPropertyType.Texture) continue;
                if (shader.GetPropertyTextureDimension(i) != TextureDimension.Tex2D) continue;

                var name = shader.GetPropertyName(i);
                var isMain = name == mainName;
                if (!isMain && (IsNonUvSlot(name) || IsMainAlias(name))) continue;

                var attributes = shader.GetPropertyAttributes(i);
                var defaultName = shader.GetPropertyTextureDefaultName(i);
                var normalHint = Array.IndexOf(attributes, "Normal") >= 0 || defaultName == "bump";

                var property = new AtlasProperty
                {
                    Name = name,
                    IsMain = isMain,
                    NormalHint = normalHint,
                    Fill = DefaultFill(defaultName),
                };
                ConfigureEmission(property);
                result.Add(property);
            }

            result.Sort((a, b) => b.IsMain.CompareTo(a.IsMain));
            return result;
        }

        private static void ConfigureEmission(AtlasProperty property)
        {
            if (property.IsMain) return;

            var lower = property.Name.ToLowerInvariant();
            if (!lower.Contains("emission") && !lower.Contains("emissive")) return;
            if (lower.Contains("mask") || lower.Contains("blend") || lower.Contains("grad")) return;

            property.IsEmission = true;
            property.IsPrimaryEmission = Array.IndexOf(AliasGroups[2], property.Name) >= 0;

            if (property.IsPrimaryEmission)
            {
                property.ColorProperties = new[] { "_EmissionColor", "_EmissiveColor", "_EmissionTint" };
                property.EnableProperties = new[] { "_UseEmission", "_EnableEmission", "_UseEmissive", "_EmissionEnabled" };
                return;
            }

            // lilToon-style secondary layers: _Emission2ndMap -> _Emission2ndColor / _UseEmission2nd.
            var stem = property.Name.TrimStart('_');
            foreach (var suffix in new[] { "Texture", "Map", "Tex" })
            {
                if (stem.EndsWith(suffix, StringComparison.Ordinal) && stem.Length > suffix.Length)
                {
                    stem = stem.Substring(0, stem.Length - suffix.Length);
                    break;
                }
            }
            property.ColorProperties = new[] { "_" + stem + "Color" };
            property.EnableProperties = new[] { "_Use" + stem, "_Enable" + stem };
        }

        /// <summary>
        /// Does <paramref name="material"/> really glow through this emission slot? A leftover emission
        /// map on a material whose emission is switched off (or whose emission colour is black) does
        /// not, and must be baked as black. Reads only the member's own toggle/colour, never the
        /// target's.
        /// </summary>
        public static EmissionState GetEmissionState(Material material, AtlasProperty property, Texture sourceTexture)
        {
            var state = new EmissionState { Enabled = false, Color = Color.white };
            if (material == null || !property.IsEmission) return state;

            var hasColor = false;
            foreach (var colorName in property.ColorProperties)
            {
                if (!material.HasProperty(colorName)) continue;
                state.Color = material.GetColor(colorName);
                hasColor = true;
                break;
            }

            var hasToggle = false;
            var toggledOn = false;
            foreach (var toggleName in property.EnableProperties)
            {
                if (!material.HasProperty(toggleName)) continue;
                toggledOn = material.GetFloat(toggleName) > 0.5f;
                hasToggle = true;
                break;
            }

            // A material that knows nothing about emission, and has no texture for it, doesn't emit.
            if (!hasColor && !hasToggle && sourceTexture == null) return state;

            if (!hasToggle && property.IsPrimaryEmission && IsKeywordGoverned(material))
            {
                toggledOn = material.IsKeywordEnabled("_EMISSION");
                hasToggle = true;
            }

            var bright = state.Color.r > 0.001f || state.Color.g > 0.001f || state.Color.b > 0.001f;
            state.Enabled = (!hasToggle || toggledOn) && bright;
            return state;
        }

        // Standard / URP-style shaders switch emission with the _EMISSION keyword rather than a float.
        private static bool IsKeywordGoverned(Material material)
        {
            var name = material.shader != null ? material.shader.name : string.Empty;
            return name.StartsWith("Standard", StringComparison.Ordinal) ||
                   name.StartsWith("Universal Render Pipeline", StringComparison.Ordinal) ||
                   name.StartsWith("Autodesk", StringComparison.Ordinal);
        }

        /// <summary>Makes sure the output material's emission is switched on for this slot.</summary>
        public static void EnableEmission(Material material, AtlasProperty property)
        {
            foreach (var toggleName in property.EnableProperties)
            {
                if (material.HasProperty(toggleName)) material.SetFloat(toggleName, 1f);
            }
            if (property.IsPrimaryEmission)
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags &= ~MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
        }

        public static void SetEmissionColor(Material material, AtlasProperty property, Color color)
        {
            foreach (var colorName in property.ColorProperties)
            {
                if (!material.HasProperty(colorName)) continue;
                material.SetColor(colorName, color);
                return;
            }
        }

        private static Color32 DefaultFill(string defaultTextureName)
        {
            switch (defaultTextureName)
            {
                case "black": return new Color32(0, 0, 0, 255);
                case "gray":
                case "grey": return new Color32(128, 128, 128, 128);
                case "bump": return new Color32(128, 128, 255, 255);
                case "red": return new Color32(255, 0, 0, 255);
                default: return new Color32(255, 255, 255, 255);
            }
        }

        /// <summary>
        /// The texture a member material would feed into the target's slot, or null. Sets
        /// <paramref name="tilingSkipped"/> when the member has a texture there but with non-default
        /// tiling/offset, which can't be baked into an atlas tile.
        /// </summary>
        public static Texture GetSourceTexture(Material source, AtlasProperty property, out bool tilingSkipped)
        {
            tilingSkipped = false;
            if (source == null) return null;

            if (property.IsMain)
            {
                // Main tiling is checked once, up front, for the whole material.
                return source.mainTexture;
            }

            var available = new HashSet<string>(source.GetTexturePropertyNames());
            string found = null;
            if (available.Contains(property.Name))
            {
                found = property.Name;
            }
            else
            {
                foreach (var alias in GetAliasesOf(property.Name))
                {
                    if (available.Contains(alias))
                    {
                        found = alias;
                        break;
                    }
                }
            }
            if (found == null) return null;

            var texture = source.GetTexture(found);
            if (texture == null) return null;

            if (source.GetTextureScale(found) != Vector2.one || source.GetTextureOffset(found) != Vector2.zero)
            {
                tilingSkipped = true;
                return null;
            }
            return texture;
        }

        public static Color GetMainTint(Material material)
        {
            if (material == null) return Color.white;
            if (material.HasProperty("_Color")) return material.GetColor("_Color");
            if (material.HasProperty("_BaseColor")) return material.GetColor("_BaseColor");
            return Color.white;
        }

        /// <summary>
        /// What a member's tint has to be multiplied by in its tile so that, once the target's own
        /// tint is applied on top, the member looks the way it did before. White (no change) for a
        /// member that has the same tint as the target - including the target itself.
        /// </summary>
        public static Color ComputeTintRatio(Material member, Material target)
        {
            var m = GetMainTint(member);
            var t = GetMainTint(target);
            float Ratio(float a, float b) => b > 0.001f ? Mathf.Clamp01(a / b) : Mathf.Clamp01(a);

            var ratio = new Color(Ratio(m.r, t.r), Ratio(m.g, t.g), Ratio(m.b, t.b), Ratio(m.a, t.a));

            const float epsilon = 0.004f;
            var isWhite = Mathf.Abs(ratio.r - 1f) < epsilon && Mathf.Abs(ratio.g - 1f) < epsilon &&
                          Mathf.Abs(ratio.b - 1f) < epsilon && Mathf.Abs(ratio.a - 1f) < epsilon;
            return isWhite ? Color.white : ratio;
        }
    }
}
