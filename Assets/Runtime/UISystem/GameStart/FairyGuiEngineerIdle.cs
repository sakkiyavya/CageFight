using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

/// <summary>Fixed-scale, pivot-aligned menu animation. Never fits individual frames.</summary>
internal sealed class FairyGuiEngineerIdle : IDisposable
{
    string engineerId;
    Sprite reference;
    GImage image;
    float startedAt, pixelsToUi;
    Vector2 referenceCenterAndFloor;
    readonly Dictionary<Sprite, NTexture> fullFrames = new Dictionary<Sprite, NTexture>();

    public void Update(GComponent button, EngineerDefinition engineer, Func<Sprite, NTexture> texture)
    {
        if (button == null || button.numChildren == 0 || ResourceManager.Instance == null) return;
        string[] keys = engineer.IdlePortraitFrameKeys;
        Sprite first = null;
        foreach (string key in keys)
        {
            first = ResourceManager.Instance.GetSprite(key);
            if (first != null) break;
        }
        if (first == null) first = ResourceManager.Instance.GetSprite(engineer.IconKey);
        if (first == null) return;

        GObject slot = button.GetChildAt(0);
        if (image == null)
        {
            image = new GImage { name = "EngineerIdlePortrait", touchable = false };
            button.AddChild(image);
        }
        if (engineerId != engineer.Id || reference != first)
        {
            engineerId = engineer.Id;
            reference = first;
            startedAt = Time.unscaledTime;
            Rect bounds = VisibleBounds(first);
            pixelsToUi = slot.height / Mathf.Max(1, bounds.height);
            // One reference point for the whole clip, in Sprite pivot coordinates.
            referenceCenterAndFloor = new Vector2(bounds.center.x - first.pivot.x,
                bounds.yMin - first.pivot.y);
        }

        Sprite frame = first;
        if (keys.Length > 0)
        {
            int index = (int)((Time.unscaledTime - startedAt) * Mathf.Max(1, engineer.IdlePortraitFrameRate)) % keys.Length;
            // Keep the last frame if an asynchronous resource is not ready yet.
            Sprite resolved = ResourceManager.Instance.GetSprite(keys[index]);
            if (resolved == null && image.texture != null) return;
            if (resolved != null) frame = resolved;
        }
        Rect region = frame.packed ? frame.textureRect : frame.rect;
        Vector2 trim = frame.packed ? frame.textureRectOffset : Vector2.zero;
        Vector2 pivot = frame.pivot;
        image.texture = frame.packed ? texture(frame) : FullFrame(frame);
        image.SetSize(region.width * pixelsToUi, region.height * pixelsToUi);
        image.SetXY(slot.x + slot.width * .5f +
            (trim.x - pivot.x - referenceCenterAndFloor.x) * pixelsToUi,
            slot.y + slot.height -
            (trim.y + region.height - pivot.y - referenceCenterAndFloor.y) * pixelsToUi);
        slot.visible = false;
        // The authored clips are for FairyGUI preview. Unity supplies the selected
        // engineer's live frames, so it must hide the editor preview composition.
        var preview = button.GetChild("IdlePreview");
        if (preview != null) preview.visible = false;
        var previous = button.GetChild("LivePortrait");
        if (previous != null) previous.visible = false;
    }

    NTexture FullFrame(Sprite sprite)
    {
        if (!fullFrames.TryGetValue(sprite, out var value))
        {
            // textureRect is the tight mesh's UV bounds, which can vary per frame.
            // These unpacked sprite sheets retain the complete cell in Sprite.rect.
            Rect cell = sprite.rect;
            cell.y = sprite.texture.height - cell.yMax;
            value = new NTexture(sprite.texture, cell) { destroyMethod = DestroyMethod.None };
            fullFrames.Add(sprite, value);
        }
        return value;
    }

    public void Dispose()
    {
        foreach (var frame in fullFrames.Values) frame.Dispose();
        fullFrames.Clear();
    }

    // Only the reference frame is read, once per character change. Imported textures
    // need not be readable, and no source texture or import setting is modified.
    Rect VisibleBounds(Sprite sprite)
    {
        Rect region = sprite.packed ? sprite.textureRect : sprite.rect;
        Vector2 trim = sprite.packed ? sprite.textureRectOffset : Vector2.zero;
        RenderTexture temporary = null;
        Texture2D readback = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            int width = Mathf.Max(1, Mathf.RoundToInt(region.width));
            int height = Mathf.Max(1, Mathf.RoundToInt(region.height));
            temporary = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(sprite.texture, temporary,
                new Vector2(region.width / sprite.texture.width, region.height / sprite.texture.height),
                new Vector2(region.x / sprite.texture.width, region.y / sprite.texture.height));
            RenderTexture.active = temporary;
            readback = new Texture2D(width, height, TextureFormat.RGBA32, false);
            readback.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            Color32[] pixels = readback.GetPixels32();
            int left = width, right = -1, bottom = height, top = -1;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    if (pixels[y * width + x].a > 16)
                    {
                        left = Mathf.Min(left, x); right = Mathf.Max(right, x);
                        bottom = Mathf.Min(bottom, y); top = Mathf.Max(top, y);
                    }
            if (right >= left && top >= bottom)
            {
                return new Rect(trim.x + left, trim.y + bottom, right - left + 1, top - bottom + 1);
            }
        }
        catch (Exception error)
        {
            Debug.LogWarning("[EngineerIdle] Reference bounds unavailable: " + error.Message);
        }
        finally
        {
            RenderTexture.active = previous;
            if (temporary != null) RenderTexture.ReleaseTemporary(temporary);
            if (readback != null) UnityEngine.Object.Destroy(readback);
        }
        return new Rect(trim, region.size);
    }
}
