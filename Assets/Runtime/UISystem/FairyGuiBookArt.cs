using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

internal static class FairyGuiBookArt
{
    const string Path = "FairyGUI/BookTheatre/";
    static readonly Dictionary<string, NTexture> textures = new Dictionary<string, NTexture>();
    static readonly Dictionary<Rect, NTexture> ore = new Dictionary<Rect, NTexture>();

    static NTexture Load(string name)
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

    internal static NTexture Ore(Rect region)
    {
        if (ore.TryGetValue(region, out var texture)) return texture;
        var atlas = Load("OreAtlas");
        if (atlas == null) return null;
        return ore[region] = new NTexture(atlas, region, false);
    }
}

/// <summary>Paper cutouts re-enact the countdown on the right-hand page.</summary>
internal sealed class BookMineralExhibit
{
    const float FirstImpact = .48f;
    const float ImpactInterval = .29f;
    const int StoneCount = 5;
    const float Ignition = 1.93f;
    const float ExhibitEnd = 3.03f;

    static readonly Color Gold = new Color(1f, .68f, .31f);
    static readonly Color Crimson = new Color(.87f, .25f, .21f);
    static readonly Color PaperInk = new Color(.24f, .095f, .062f);
    static readonly float[] Positions = { 280f, 340f, 246f, 365f, 302f };
    readonly GComponent page;
    readonly GImage pile, beacon, blast;
    readonly GImage[] stones = new GImage[StoneCount], smoke = new GImage[3];
    readonly GGraph zone, track, meter;
    GTweener timeline;

    internal BookMineralExhibit(GComponent stage)
    {
        foreach (string name in new[] { "WingLeft", "WingRight", "Ring", "Mineral", "ShardLeft", "ShardRight" })
        {
            var legacy = stage.GetChild(name);
            if (legacy != null) legacy.visible = false;
        }

        page = new GComponent { name = "OreCountdownExhibit", touchable = false, visible = false };
        page.SetSize(stage.width, stage.height);
        stage.AddChild(page);
        zone = new GGraph { touchable = false };
        var outline = new Vector2[40];
        for (int i = 0; i < outline.Length; i++)
        {
            float angle = i * (2f * Mathf.PI / outline.Length);
            outline[i] = new Vector2(172f + 172f * Mathf.Cos(angle), 38.5f + 38.5f * Mathf.Sin(angle));
        }
        zone.DrawPolygon(344f, 77f, outline, new Color(.82f, .20f, .11f, .13f), 3f, Crimson);
        zone.SetXY(126f, 379f);
        page.AddChild(zone);
        pile = Sprite(CrystalPressVisual.OrePile, 248f, 114f);
        Place(pile, 300f, 393f, 1f);
        for (int i = 0; i < StoneCount; i++) stones[i] = Sprite(CrystalPressVisual.OreChunk, 51f, 49f);
        for (int i = 0; i < smoke.Length; i++) smoke[i] = Sprite(CrystalPressVisual.Smoke, 120f, 100f);
        blast = Sprite(CrystalPressVisual.OreBurst, 310f, 170f);
        beacon = Sprite(CrystalPressVisual.WarningBeacon, 48f, 65f);
        Place(beacon, 166f, 180f, 1f);
        track = Bar(234f, 18f, PaperInk, 193f, 171f);
        meter = Bar(226f, 10f, Gold, 197f, 175f);
    }

    GGraph Bar(float width, float height, Color ink, float x, float y)
    {
        var bar = new GGraph { touchable = false };
        bar.DrawRect(width, height, 0, Color.clear, ink);
        bar.SetXY(x, y);
        page.AddChild(bar);
        return bar;
    }

    GImage Sprite(Rect rect, float w, float h)
    {
        var image = new GImage { texture = FairyGuiBookArt.Ore(rect), touchable = false };
        image.SetSize(w, h);
        image.SetPivot(.5f, .5f, true);
        page.AddChild(image);
        return image;
    }

    static void Place(GImage image, float x, float y, float scale)
    {
        image.SetXY(x, y);
        image.SetScale(scale, scale);
    }

    internal void Play()
    {
        timeline?.Kill(false);
        page.visible = true;
        Draw(0f);
        timeline = GTween.To(0f, ExhibitEnd, ExhibitEnd).SetEase(EaseType.Linear)
            .SetIgnoreEngineTimeScale(true).OnUpdate(t => Draw(t.value.x))
            .OnComplete(() =>
            {
                timeline = null;
                Draw(1.56f);
                meter.scaleX = 0f;
            });
    }

    internal void Stop()
    {
        timeline?.Kill(false);
        timeline = null;
        if (!page.isDisposed) page.visible = false;
    }

    void Draw(float time)
    {
        bool exploded = time >= Ignition;
        float elapsed = time - Ignition;
        float impactAge = time - FirstImpact;
        int stacked = Mathf.Clamp(Mathf.FloorToInt(impactAge / ImpactInterval) + 1, 0, StoneCount);
        float pulse = stacked == 0 ? 0f :
            Mathf.Clamp01(1f - (time - FirstImpact - (stacked - 1) * ImpactInterval) / .16f);
        float alarm = Mathf.Clamp01((time - 1.65f) * 7f);
        zone.visible = !exploded;
        zone.alpha = .40f + pulse * .34f + alarm * .26f;
        pile.visible = stacked > 0 && !exploded;
        Place(pile, 300f, 415f - stacked * 6f, .52f + stacked * .091f + pulse * .03f);
        pile.color = Color.Lerp(Color.white, Gold, .75f * pulse);
        beacon.color = Color.Lerp(Color.white, Gold, Mathf.Max(pulse, alarm));
        beacon.visible = track.visible = meter.visible = !exploded;
        meter.color = Color.Lerp(Gold, Crimson, alarm);
        meter.SetScale(Mathf.Clamp01(time / 1.65f), 1f);
        for (int i = 0; i < stones.Length; i++)
        {
            float age = time - FirstImpact - ImpactInterval * i;
            var stone = stones[i];
            stone.visible = !exploded && age >= -.24f;
            float travel = Mathf.Clamp01(1f + age / .24f);
            Place(stone, Positions[i], 405f - (i % 3) * 16f - 155f * (1f - travel * travel), 1f - (i % 3) * .10f);
            stone.rotation = (i % 2 == 0 ? 1f : -1f) * Mathf.Lerp(46f, 12f, travel);
            stone.color = Color.Lerp(Color.white, Gold, pulse * .60f);
        }
        blast.visible = exploded && elapsed < .53f;
        if (blast.visible)
        {
            float spread = Mathf.Clamp01(elapsed / .53f);
            Place(blast, 300f, 396f - spread * 40f, .34f + Mathf.Sqrt(spread));
            blast.alpha = 1f - spread * spread;
        }
        for (int i = 0; i < smoke.Length; i++)
        {
            float spread = Mathf.Clamp01((elapsed - i * .06f) / .93f);
            smoke[i].visible = exploded && elapsed >= i * .06f && spread < 1f;
            if (!smoke[i].visible) continue;
            Place(smoke[i], 300f + (i - 1) * (54f + spread * 30f), 406f - spread * (86f + i * 8f),
                .42f + spread * .97f);
            smoke[i].alpha = Mathf.Clamp01(spread * 6f) * Mathf.Pow(1f - spread, 1.3f);
        }
    }
}
