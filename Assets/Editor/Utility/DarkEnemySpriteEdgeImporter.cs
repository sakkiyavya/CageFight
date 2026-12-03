using System;
using UnityEditor;
using UnityEngine;

/// <summary>在导入时压低旧敌方帧图墨线内侧的浅色残边。</summary>
public sealed class DarkEnemySpriteEdgeImporter : AssetPostprocessor
{
    private const string EnemyArt = "Assets/RemoteResource/Animation/Enemy/";
    private const string DarkMage = EnemyArt + "Great Dark Mage AP.png";
    private const string BarrierBeast = EnemyArt + "Dark Magic Beast AP.png";
    private const byte Transparent = 1;
    private const byte DarkInk = 2;

    private static readonly Vector2Int[] Directions =
    {
        new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(-1, 0), new Vector2Int(0, -1),
        new Vector2Int(1, 1), new Vector2Int(-1, 1), new Vector2Int(1, -1), new Vector2Int(-1, -1)
    };

    public override uint GetVersion() => 1;

    private void OnPostprocessTexture(Texture2D texture)
    {
        float scale;
        switch (assetPath)
        {
            case DarkMage:
                scale = texture.width / 7176f;
                break;
            case BarrierBeast:
                scale = texture.width / 4328f;
                break;
            default:
                return;
        }

        Color32[] pixels = texture.GetPixels32();
        if (SoftenFringe(pixels, texture.width, texture.height, scale))
            texture.SetPixels32(pixels);
    }

    private static bool SoftenFringe(Color32[] pixels, int width, int height, float scale)
    {
        var coverage = new byte[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            Color32 pixel = pixels[i];
            if (pixel.a <= 15)
                coverage[i] = Transparent;
            else if (pixel.a >= 160 && MaxChannel(pixel) <= 90)
                coverage[i] = DarkInk;
        }

        int outsideRadius = Mathf.Max(3, Mathf.RoundToInt(12 * scale));
        int innerStart = Mathf.Max(1, Mathf.RoundToInt(2 * scale));
        int innerRadius = Mathf.Max(innerStart, Mathf.RoundToInt(7 * scale));
        bool changed = false;
        for (int y = outsideRadius; y < height - outsideRadius; y++)
        {
            int row = y * width;
            for (int x = outsideRadius; x < width - outsideRadius; x++)
            {
                int index = row + x;
                Color32 pixel = pixels[index];
                if (pixel.a < 160)
                    continue;

                int lightness = Math.Min(pixel.r, Math.Min(pixel.g, pixel.b));
                int chroma = MaxChannel(pixel) - lightness;
                if (lightness <= 105 || lightness >= 231 || chroma >= 44)
                    continue;

                if (!IsBetweenInkAndInterior(coverage, index, width, outsideRadius, innerStart, innerRadius))
                    continue;

                // 只降低亮度，保留透明度、色相和绘制在主体里的光效。
                float pale = Mathf.InverseLerp(105, 145, lightness) * (1f - Mathf.InverseLerp(205, 231, lightness));
                float neutral = 1f - Mathf.InverseLerp(22, 44, chroma);
                float multiplier = 1f - 0.42f * pale * neutral;
                pixel.r = (byte)Mathf.RoundToInt(pixel.r * multiplier);
                pixel.g = (byte)Mathf.RoundToInt(pixel.g * multiplier);
                pixel.b = (byte)Mathf.RoundToInt(pixel.b * multiplier);
                pixels[index] = pixel;
                changed = true;
            }
        }

        return changed;
    }

    private static bool IsBetweenInkAndInterior(
        byte[] coverage, int index, int width, int outsideRadius, int innerStart, int innerRadius)
    {
        foreach (Vector2Int direction in Directions)
        {
            int step = direction.x + direction.y * width;
            if (coverage[index + outsideRadius * step] != Transparent)
                continue;

            bool touchesInk = false;
            for (int distance = 1; distance < outsideRadius; distance++)
            {
                byte sample = coverage[index + distance * step];
                if (sample == Transparent)
                    break;

                touchesInk |= sample == DarkInk;
            }

            if (!touchesInk)
                continue;

            // 明亮的大片挥砍和烟尾内部没有这条紧邻的暗面。
            for (int distance = innerStart; distance <= innerRadius; distance++)
            {
                byte sample = coverage[index - distance * step];
                if (sample == Transparent)
                    break;
                if (sample == DarkInk)
                    return true;
            }
        }

        return false;
    }

    private static int MaxChannel(Color32 color) => Math.Max(color.r, Math.Max(color.g, color.b));
}
