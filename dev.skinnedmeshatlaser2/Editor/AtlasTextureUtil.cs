using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace SkinnedAtlaser2.Editors
{
    /// <summary>
    /// Texture baking helpers: turn a source texture into a fixed-size tile, composite tiles into
    /// an atlas, and save the atlas as a real PNG asset. Everything here is colour-space aware -
    /// a colour texture travels through an sRGB render target, a data texture (normal map, mask)
    /// through a linear one - so a packed atlas holds exactly the values the originals held.
    /// </summary>
    internal static class AtlasTextureUtil
    {
        // Mip streaming only works on textures that went through a TextureImporter, so atlases are
        // written out as real PNG assets. They live in a dedicated folder and are overwritten in
        // place on every build - nothing accumulates.
        private const string OutputFolderRelative = "Assets/SkinnedAtlaser2 Generated";
        private const string OutputFolderName = "SkinnedAtlaser2 Generated";

        public static long GetPixelArea(Texture texture)
        {
            return texture != null ? (long)texture.width * texture.height : 0L;
        }

        public static long GetMainTexturePixelArea(Material material)
        {
            return material != null ? GetPixelArea(material.mainTexture) : 0L;
        }

        /// <summary>
        /// Tiled materials can't be baked into a tile and remapped with a plain linear UV
        /// transform (and a mesh's UVs may legitimately leave [0,1] for reasons that have nothing to
        /// do with tiling), so they are never atlased.
        /// </summary>
        public static bool HasIdentityTiling(Material material)
        {
            if (material == null) return true;
            return material.mainTextureScale == Vector2.one && material.mainTextureOffset == Vector2.zero;
        }

        /// <summary>
        /// A tile's size before group-wide scaling: the largest width and height among the textures
        /// it will carry (so no slot is forced to lose resolution to a smaller main texture), or a
        /// small fixed size when it carries none.
        /// </summary>
        public static Vector2Int GetTileSize(Texture[] textures)
        {
            var width = 0;
            var height = 0;
            foreach (var texture in textures)
            {
                if (texture == null) continue;
                width = Mathf.Max(width, texture.width);
                height = Mathf.Max(height, texture.height);
            }
            return width > 0 && height > 0 ? new Vector2Int(width, height) : new Vector2Int(64, 64);
        }

        /// <summary>Uniform scale that brings the combined tile area down to ~90% of the atlas, or 1.</summary>
        public static float ComputeFitScale(Vector2Int[] rawSizes, int maxAtlasSize)
        {
            long totalArea = 0;
            foreach (var size in rawSizes) totalArea += (long)size.x * size.y;

            var budget = (long)maxAtlasSize * maxAtlasSize * 9 / 10;
            if (totalArea <= budget || totalArea <= 0) return 1f;
            return Mathf.Sqrt((float)((double)budget / totalArea));
        }

        public static Vector2Int ScaleTileSize(Vector2Int rawSize, float scale, int maxSize)
        {
            return new Vector2Int(
                Mathf.Clamp(Mathf.RoundToInt(rawSize.x * scale), 8, maxSize),
                Mathf.Clamp(Mathf.RoundToInt(rawSize.y * scale), 8, maxSize));
        }

        // ------------------------------------------------------------------ texture kind

        /// <summary>True for colour textures, false for data textures (normal maps, masks, ...).</summary>
        public static bool IsSrgb(Texture texture)
        {
            return texture != null && GraphicsFormatUtility.IsSRGBFormat(texture.graphicsFormat);
        }

        public static bool IsNormalMap(Texture texture)
        {
            if (texture == null) return false;
            var path = AssetDatabase.GetAssetPath(texture);
            if (string.IsNullOrEmpty(path)) return false;
            return AssetImporter.GetAtPath(path) is TextureImporter importer &&
                   importer.textureType == TextureImporterType.NormalMap;
        }

        // ------------------------------------------------------------------ tiles & atlas

        /// <summary>
        /// Resamples a texture into a tile of the given size. A null source gives a flat tile of
        /// <paramref name="fill"/>. A normal map is decoded from Unity's packed storage into a plain
        /// RGB normal map, so the saved atlas can be re-imported as a normal map. A colour tint is
        /// multiplied in (used to carry a member's own tint over once the target's tint applies).
        /// </summary>
        public static Texture2D BuildTile(
            Texture source, Vector2Int size, bool linear, bool unpackNormal, Color32 fill, Color tint)
        {
            var tile = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false, linear);

            if (source == null)
            {
                var flat = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(fill.r * tint.r), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(fill.g * tint.g), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(fill.b * tint.b), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(fill.a * tint.a), 0, 255));
                var pixels = new Color32[size.x * size.y];
                for (var i = 0; i < pixels.Length; i++) pixels[i] = flat;
                tile.SetPixels32(pixels);
            }
            else
            {
                var rt = RenderTexture.GetTemporary(size.x, size.y, 0, RenderTextureFormat.ARGB32,
                    linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
                var previousActive = RenderTexture.active;

                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                tile.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);

                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(rt);

                if (unpackNormal)
                {
                    var pixels = tile.GetPixels32();
                    for (var i = 0; i < pixels.Length; i++) pixels[i] = DecodeNormal(pixels[i]);
                    tile.SetPixels32(pixels);
                }
                else if (tint != Color.white)
                {
                    var pixels = tile.GetPixels32();
                    for (var i = 0; i < pixels.Length; i++)
                    {
                        var p = pixels[i];
                        pixels[i] = new Color32(
                            (byte)Mathf.Clamp(Mathf.RoundToInt(p.r * tint.r), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(p.g * tint.g), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(p.b * tint.b), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(p.a * tint.a), 0, 255));
                    }
                    tile.SetPixels32(pixels);
                }
            }

            tile.Apply();
            return tile;
        }

        /// <summary>
        /// Same decode as Unity's UnpackNormalmapRGorAG: handles both DXT5nm (x in alpha) and BC5
        /// (x in red) storage, then rebuilds z.
        /// </summary>
        private static Color32 DecodeNormal(Color32 packed)
        {
            var x = (packed.r / 255f) * (packed.a / 255f) * 2f - 1f;
            var y = packed.g / 255f * 2f - 1f;
            var z = Mathf.Sqrt(Mathf.Clamp01(1f - x * x - y * y));
            return new Color32(
                (byte)Mathf.RoundToInt((x * 0.5f + 0.5f) * 255f),
                (byte)Mathf.RoundToInt((y * 0.5f + 0.5f) * 255f),
                (byte)Mathf.RoundToInt((z * 0.5f + 0.5f) * 255f),
                255);
        }

        /// <summary>
        /// Composites tiles (positions from RectanglePacker, top-down) into one atlas of exactly
        /// atlasSize x atlasSize. The Y flip to bottom-up UVs is the caller's job, not this method's.
        /// </summary>
        public static Texture2D CompositeAtlas(Texture2D[] tiles, RectInt[] positions, int atlasSize, bool linear, bool flatNormalBackground)
        {
            var rt = RenderTexture.GetTemporary(atlasSize, atlasSize, 0, RenderTextureFormat.ARGB32,
                linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            var previousActive = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(true, true, flatNormalBackground ? new Color(0.5f, 0.5f, 1f, 1f) : new Color(0f, 0f, 0f, 0f));

            GL.PushMatrix();
            GL.LoadPixelMatrix(0, atlasSize, atlasSize, 0);
            for (var i = 0; i < tiles.Length; i++)
            {
                var p = positions[i];
                Graphics.DrawTexture(new Rect(p.x, p.y, p.width, p.height), tiles[i]);
            }
            GL.PopMatrix();

            var atlas = new Texture2D(atlasSize, atlasSize, TextureFormat.RGBA32, false, linear);
            RenderTexture.active = rt;
            atlas.ReadPixels(new Rect(0, 0, atlasSize, atlasSize), 0, 0);
            atlas.Apply();

            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(rt);
            return atlas;
        }

        /// <summary>
        /// Writes an atlas out as a PNG asset and returns the imported asset (not the in-memory
        /// texture). The raw bytes are encoded as-is, so no colour-space conversion can sneak in.
        /// </summary>
        public static Texture2D SaveAtlasAsset(Texture2D atlas, string fileBaseName, bool linear, bool normalMap, int maxSize)
        {
            var absoluteFolder = Path.Combine(Application.dataPath, OutputFolderName);
            if (!Directory.Exists(absoluteFolder)) Directory.CreateDirectory(absoluteFolder);

            var fileName = SanitizeFileName(fileBaseName) + ".png";
            var absolutePath = Path.Combine(absoluteFolder, fileName);
            var relativePath = $"{OutputFolderRelative}/{fileName}";

            var png = ImageConversion.EncodeArrayToPNG(
                atlas.GetRawTextureData(),
                linear ? GraphicsFormat.R8G8B8A8_UNorm : GraphicsFormat.R8G8B8A8_SRGB,
                (uint)atlas.width, (uint)atlas.height);
            File.WriteAllBytes(absolutePath, png);
            AssetDatabase.ImportAsset(relativePath, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(relativePath) is TextureImporter importer)
            {
                importer.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.sRGBTexture = !linear && !normalMap;
                importer.mipmapEnabled = true;
                importer.streamingMipmaps = true;
                // The importer's default cap is 2048, which would silently shrink a 4K/8K atlas.
                importer.maxTextureSize = maxSize;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(relativePath);
        }

        public static string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        }
    }
}
