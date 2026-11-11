using UnityEditor;
using UnityEngine;

/// <summary>Preserves published atlas resolution and alpha when StageSelect is republished.</summary>
public sealed class StageSelectTextureImporter : AssetPostprocessor
{
    public override uint GetVersion() { return 3; }
    private void OnPreprocessTexture()
    {
        // 发布产物已从 Assets/Resources/FairyGUI 移到 Assets/FairyGUI（走 Addressables 远程）。
        if (!assetPath.StartsWith("Assets/FairyGUI/") || !assetPath.Contains("_atlas") ||
            !assetPath.EndsWith(".png")) return;
        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Default;
        importer.maxTextureSize = 4096;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Compressed;
    }
}
