using UnityEditor;

namespace BeneathTheVeil.EditorTools
{
    /// <summary>How to Play illustrations keep their exact size and aspect (no power-of-two rescale) and stay crisp.</summary>
    public sealed class HowToPlayImageImport : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').StartsWith("Assets/Game/Resources/HowToPlay/")) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = true;
            importer.sRGBTexture = true;
            importer.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            importer.maxTextureSize = 2048;
            importer.textureCompression = assetPath.Contains("/journal_") ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
        }
    }
}
