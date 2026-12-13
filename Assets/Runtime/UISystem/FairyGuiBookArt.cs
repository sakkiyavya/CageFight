using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

internal static class FairyGuiBookArt
{
    const string Path = "FairyGUI/BookTheatre/";
    static readonly Dictionary<string, NTexture> textures = new Dictionary<string, NTexture>();

    internal static NTexture Load(string name)
    {
        if (textures.TryGetValue(name, out var texture)) return texture;
        var source = Resources.Load<Texture2D>(Path + name);
        texture = source ? new NTexture(source) { destroyMethod = DestroyMethod.None } : null;
        textures.Add(name, texture);
        return texture;
    }

    internal static void Apply(GObject target, string name)
    {
        var texture = Load(name);
        if (texture == null) return;
        if (target is GLoader loader) loader.texture = texture;
        else if (target is GImage image) image.texture = texture;
    }
}
