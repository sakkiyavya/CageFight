using FairyGUI;
using UnityEngine;

public sealed partial class FairyGuiShopBridge
{
    private GComponent goldProp;
    private GLoader bouncingGold;
    private GGraph goldGlint;
    private AudioClip goldSound;
    private float tossStart = -1f;
    private bool goldLanded;
    private GComponent gemProp, pouch;
    private GLoader firstChip, secondChip;
    private GGraph gemGlint;
    private NTexture pouchTexture;
    private float gemStart = -1f;

    private void BindCounterProps()
    {
        var counter = _shopShell.GetChild("Counter");
        if (counter == null) return;
        goldSound = Resources.Load<AudioClip>("Shop/Counter/Gold");

        goldProp = AddCounterProp("CounterGold", 109, 75);
        var shadow = new GGraph { touchable = false };
        shadow.DrawEllipse(96, 21, new Color(.09f, .045f, .025f, .45f));
        shadow.SetXY(5, 47);
        goldProp.AddChild(shadow);
        AddCounterGold(7, 29, -32f);
        AddCounterGold(55, 27, 29f);
        bouncingGold = AddCounterGold(34, 14, -14f);
        goldGlint = new GGraph { touchable = false };
        goldGlint.DrawPolygon(30, 30, new[]
        {
            new Vector2(15, 0), new Vector2(18, 12), new Vector2(30, 15), new Vector2(18, 18),
            new Vector2(15, 30), new Vector2(12, 18), new Vector2(0, 15), new Vector2(12, 12)
        }, new Color(1f, .82f, .43f));
        goldGlint.SetXY(29, 8);
        goldGlint.visible = false;
        goldProp.AddChild(goldGlint);
        goldProp.onClick.Add(() => { tossStart = Time.unscaledTime; goldLanded = false; });
        BindGemProp();
        UpdateCounterProps();
    }

    private GComponent AddCounterProp(string propName, float width, float height)
    {
        var prop = new GComponent { name = propName, opaque = true };
        prop.SetSize(width, height);
        // The category pages span the entire shell and otherwise intercept these clicks.
        // Shop dialogs are attached above the shell on the shop view.
        _shopShell.AddChild(prop);
        return prop;
    }

    private static GLoader CounterImage(GComponent parent, float x, float y, float width, float height)
    {
        var loader = new GLoader { touchable = false, fill = FillType.ScaleFree };
        loader.SetXY(x, y);
        loader.SetSize(width, height);
        parent.AddChild(loader);
        return loader;
    }

    private GLoader AddCounterGold(float x, float y, float angle)
    {
        var bar = CounterImage(goldProp, x, y, 38, 44);
        bar.url = "ui://cgshop01tb9fvoo";
        bar.SetPivot(.5f, .83f);
        bar.rotation = angle;
        return bar;
    }

    private void BindGemProp()
    {
        var art = Resources.Load<Texture2D>("Shop/Counter/GemPouch");
        if (art == null) return;
        pouchTexture = new NTexture(art) { destroyMethod = DestroyMethod.None };
        gemProp = AddCounterProp("CounterGemPouch", 199, 108);
        pouch = new GComponent { touchable = false };
        pouch.SetSize(143, 101);
        pouch.SetPivot(.5f, .88f);
        gemProp.AddChild(pouch);
        CounterImage(pouch, 0, 0, 143, 101).texture = pouchTexture;
        AddCounterGem(pouch, 55, 8, 34, -12f);
        firstChip = AddCounterGem(gemProp, 142, 72, 23, -23f);
        secondChip = AddCounterGem(gemProp, 167, 83, 15, 32f);
        gemGlint = new GGraph { touchable = false };
        gemGlint.DrawPolygon(26, 26, new[]
        {
            new Vector2(13, 0), new Vector2(15, 11), new Vector2(26, 13), new Vector2(15, 15),
            new Vector2(13, 26), new Vector2(11, 15), new Vector2(0, 13), new Vector2(11, 11)
        }, new Color(.76f, .95f, 1f));
        gemGlint.SetXY(69, 4);
        gemGlint.visible = false;
        pouch.AddChild(gemGlint);
        gemProp.onClick.Add(() =>
        {
            if (gemStart < 0f) gemStart = Time.unscaledTime;
        });
    }

    private static GLoader AddCounterGem(GComponent parent, float x, float y, float size, float rotation)
    {
        var gem = CounterImage(parent, x, y, size, size);
        gem.url = "ui://cgshop01tb9fvop";
        gem.fill = FillType.Scale;
        gem.SetPivot(.5f, .5f);
        gem.rotation = rotation;
        return gem;
    }

    private void UpdateGemProp()
    {
        if (gemProp == null) return;
        gemProp.SetXY(1440, 595 + _layoutExtraHeight);
        if (gemStart < 0f) return;

        float t = Mathf.Clamp01((Time.unscaledTime - gemStart) / .68f);
        float shake = Mathf.Sin(t * 4f * Mathf.PI) * (1f - t);
        pouch.rotation = -8f * shake;
        pouch.SetScale(1f + .035f * shake, 1f - .05f * shake);
        float roll = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / .46f))
            * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.46f, 1f, t)));
        firstChip.SetXY(142f + 22f * roll, 72f - 3f * roll);
        firstChip.rotation = -23f + 82f * roll;
        secondChip.SetXY(167f + 25f * roll, 83f + 3f * roll);
        secondChip.rotation = 32f + 95f * roll;
        float light = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.06f, .54f, t));
        gemGlint.visible = light > .015f;
        gemGlint.alpha = Mathf.Clamp01(light);
        if (t >= 1f) ResetGemProp();
    }

    private void ResetGemProp()
    {
        gemStart = -1f;
        if (pouch == null) return;
        pouch.rotation = 0f;
        pouch.SetScale(1f, 1f);
        firstChip.SetXY(142f, 72f);
        firstChip.rotation = -23f;
        secondChip.SetXY(167f, 83f);
        secondChip.rotation = 32f;
        gemGlint.visible = false;
    }

    private void UpdateCounterProps()
    {
        UpdateGemProp();
        if (goldProp != null) goldProp.SetXY(868, 625 + _layoutExtraHeight);
        if (tossStart < 0f || bouncingGold == null) return;
        float progress = Mathf.Clamp01((Time.unscaledTime - tossStart) / .52f);
        float hop = Mathf.Sin(Mathf.Clamp01(progress / .72f) * Mathf.PI);
        bouncingGold.SetXY(34 + 9f * hop, 14 - 18f * hop);
        bouncingGold.rotation = -14f + 22f * hop;
        if (progress >= .72f && !goldLanded)
        {
            goldLanded = true;
            if (AudioManager.Instance != null && goldSound != null)
                AudioManager.Instance.PlayEffectClip(goldSound, 40, transform, .42f);
        }
        goldGlint.visible = progress >= .72f && progress < 1f;
        goldGlint.alpha = 1f - Mathf.Clamp01((progress - .72f) / .28f);
        if (progress >= 1f) tossStart = -1f;
    }

    private void ResetCounterProps()
    {
        ResetGemProp();
        tossStart = -1f;
        if (goldGlint != null) goldGlint.visible = false;
        if (bouncingGold == null) return;
        bouncingGold.SetXY(34, 14);
        bouncingGold.rotation = -14f;
    }

    private void DisposeCounterProps()
    {
        pouchTexture?.Dispose();
    }
}
