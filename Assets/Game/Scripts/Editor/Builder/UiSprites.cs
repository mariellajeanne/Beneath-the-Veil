using System.IO;
using UnityEditor;
using UnityEngine;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>
    /// Generates the few HUD sprites (anti-aliased ring and disc) as PNG files under Art/Textures/UI,
    /// imported as sprites. Like every generated asset, an existing file is kept unless overwriting.
    /// </summary>
    public static class UiSprites
    {
        private const string Folder = BuildPaths.Textures + "/UI";
        private const int Size = 128;

        /// <summary>Ring for key hints and their radial progress fill (outer radius 1, inner 0.8).</summary>
        public static Sprite Ring(BuildContext ctx) => Get(ctx, "T_UI_Ring", r => Band(r, 0.8f, 0.98f));

        /// <summary>Solid disc behind the key glyph.</summary>
        public static Sprite Disc(BuildContext ctx) => Get(ctx, "T_UI_Disc", r => Band(r, -1f, 0.98f));

        private static float Band(float r, float inner, float outer)
        {
            const float aa = 1.5f / (Size * 0.5f);
            return Mathf.Clamp01((outer - r) / aa + 0.5f) * Mathf.Clamp01((r - inner) / aa + 0.5f);
        }

        private static Sprite Get(BuildContext ctx, string name, System.Func<float, float> alphaAtRadius)
        {
            string path = $"{Folder}/{name}.png";
            if (ctx.ShouldBuild(path))
            {
                BuildContext.EnsureFolder(Folder);
                var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        float dx = (x + 0.5f) / (Size * 0.5f) - 1f, dy = (y + 0.5f) / (Size * 0.5f) - 1f;
                        texture.SetPixel(x, y, new Color(1f, 1f, 1f, alphaAtRadius(Mathf.Sqrt(dx * dx + dy * dy))));
                    }
                }

                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
