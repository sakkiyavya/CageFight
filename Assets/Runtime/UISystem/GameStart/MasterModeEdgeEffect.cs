using System;
using FairyGUI;
using UnityEngine;

/// <summary>Decorative edge flow scoped to the FairyGUI stage selection screen.</summary>
internal sealed class MasterModeEdgeEffect : IDisposable
{
    private const int Layers = 2;
    private const int Edges = 4;
    private readonly GComponent overlay = new GComponent { name = "MasterModeEdges", touchable = false };
    private readonly NTexture[] textures = new NTexture[Layers];
    private readonly GLoader[,,] strips = new GLoader[Layers, Edges, 2];
    private float opacity;
    private float flash;
    private bool wasMaster;

    public MasterModeEdgeEffect()
    {
        for (int layer = 0; layer < Layers; layer++)
        {
            textures[layer] = CreateStrip(layer);
            for (int side = 0; side < Edges; side++)
            for (int tile = 0; tile < 2; tile++)
            {
                var strip = new GLoader
                {
                    fill = FillType.ScaleFree,
                    texture = textures[layer],
                    touchable = false
                };
                overlay.AddChild(strip);
                strips[layer, side, tile] = strip;
            }
        }
    }

    public void Tick(bool master)
    {
        float dt = Time.unscaledDeltaTime;
        if (master && !wasMaster) flash = 1f;
        wasMaster = master;
        flash = Mathf.MoveTowards(flash, 0f, dt * 1.85f);
        opacity = Mathf.MoveTowards(opacity, master ? 1f : 0f, dt * (master ? 7f : 3.6f));
        if (opacity <= 0f)
        {
            overlay.RemoveFromParent();
            return;
        }

        GRoot root = GRoot.inst;
        if (overlay.parent == null) root.AddChild(overlay);
        float width = root.width;
        float height = root.height;
        if (width <= 0 || height <= 0) return;

        overlay.SetSize(width, height);
        overlay.rootContainer.clipRect = new Rect(0, 0, width, height);
        float now = Time.unscaledTime;
        for (int layer = 0; layer < Layers; layer++)
        for (int side = 0; side < Edges; side++)
        {
            bool horizontal = side >= 2;
            float length = horizontal ? width : height;
            float thickness = Mathf.Min(width * .115f, height * .23f) * (layer == 0 ? 1f : .74f) * (1f + .10f * flash);
            float speed = (layer == 0 ? .095f : -.175f) * (side % 2 == 0 ? 1f : -.83f);
            float offset = (Mathf.Repeat(now * speed + .37f * side, 1f) - 1f) * length;
            float breath = .9f + .1f * Mathf.Sin(now * 1.6f + side + layer);
            for (int tile = 0; tile < 2; tile++)
            {
                GLoader strip = strips[layer, side, tile];
                float along = offset + tile * length;
                strip.SetSize(thickness, length);
                strip.SetScale(side == 1 ? -1f : 1f, 1f);
                strip.rotation = side == 2 ? 90f : side == 3 ? -90f : 0f;
                if (side == 2) strip.SetXY(along + length, 0);
                else if (side == 3) strip.SetXY(along, height);
                else strip.SetXY(side == 0 ? 0 : width, along);
                strip.alpha = opacity * Mathf.Lerp(layer == 0 ? .79f : .65f, 1f, flash) * breath;
            }
        }
    }

    public void Detach()
    {
        overlay.RemoveFromParent();
        opacity = flash = 0f;
        wasMaster = false;
    }

    public void Dispose()
    {
        overlay.Dispose();
        foreach (NTexture texture in textures) texture.Dispose();
    }

    private static NTexture CreateStrip(int layer)
    {
        const int width = 80, height = 256;
        var image = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "Master mode edge " + layer,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[width * height];
        Color deep = new Color(.49f, .06f, .085f);
        Color light = layer == 0 ? new Color(.94f, .18f, .22f) : new Color(1f, .38f, .32f);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float u = x / (width - 1f);
            float v = y * Mathf.PI * 2f / height;
            float wave = Mathf.Sin(3f * v + 1.1f * Mathf.Sin(2f * v) - 8f * u);
            float grain = Mathf.PerlinNoise(2f + 4f * u + .65f * Mathf.Sin(v), 4f + .65f * Mathf.Cos(v));
            // Vary how far the mist reaches, including gaps between the longer curls.
            float reach = .49f + .20f * Mathf.Sin(3f * v + .9f * Mathf.Sin(2f * v))
                + .13f * Mathf.Sin(7f * v + 1.2f) + .07f * Mathf.Sin(11f * v);
            float edge = 1f - Mathf.SmoothStep(.12f, 1f, u / reach);
            float breakup = Mathf.SmoothStep(.12f, 1f, .52f + .30f * Mathf.Sin(4f * v + 6f * u)
                + .18f * Mathf.Sin(9f * v - 5f * u));
            float ribbonX = .28f + .17f * Mathf.Sin(2f * v + .6f * Mathf.Sin(3f * v));
            float ribbon = Mathf.Exp(-Mathf.Pow((u - ribbonX) * (layer == 0 ? 7f : 24f), 2f));
            float strength = layer == 0
                ? edge * (.16f + .42f * grain + .29f * ribbon) * (.82f + .18f * wave)
                : edge * ribbon * Mathf.Pow(Mathf.Clamp01(.52f + .48f * wave), 2f) * .7f;
            Color color = Color.Lerp(deep, light, Mathf.Clamp01(grain + .38f * ribbon));
            color.a = Mathf.Clamp01(strength * breakup * (layer == 0 ? 1.18f : 1.32f));
            pixels[y * width + x] = color;
        }
        image.SetPixels32(pixels);
        image.Apply(false, true);
        return new NTexture(image) { destroyMethod = DestroyMethod.Destroy };
    }
}
