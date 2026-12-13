using System;
using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;
using Kind = ShopChestRewards.Kind;

/// <summary>Owns the presentation of a committed draw. No economy or random draws run on this timeline.</summary>
internal sealed class ShopChestOpeningAnimation : IDisposable
{
    internal const string WoodenArt = "Shop Open Wooden Chest";
    internal const string CrystalArt = "Shop Open Crystal Chest";
    internal readonly GComponent Panel;
    readonly bool crystal, preview;
    readonly float burst, duration;
    readonly Action close;
    readonly Transform audioOrigin;
    readonly GImage table, key, lid, body, closed, shadow, shade;
    readonly GComponent box, reward, caption;
    readonly GLoader portrait;
    readonly GImage placeholder;
    readonly GTextField hint;
    readonly ChestEffects rear, flash, solids, shine;
    readonly ChestSlice lidSlice, bodySlice;
    GGraph innerLid;
    NTexture opened, currency;
    GTweener tween;
    bool settled, disposed;

    internal static void Preload(bool crystal)
    {
        var resources = ResourceManager.Instance;
        string key = crystal ? CrystalArt : WoodenArt;
        if (resources && !resources.GetSprite(key))
            resources.StartCoroutine(resources.LoadPresentationSprite(key));
    }

    internal ShopChestOpeningAnimation(FairyGuiShopBridge source, bool crystal, ShopChestRewards.Prize? prize,
        Transform audioOrigin, Action close)
    {
        this.crystal = crystal;
        this.audioOrigin = audioOrigin;
        this.close = close;
        preview = !prize.HasValue;
        burst = crystal ? 2.04f : 1.62f;
        duration = crystal ? 4.9f : 4.45f;
        Panel = Group(null, "ChestOpeningPanel", 1600, 800);
        Panel.opaque = true;
        // Overscan the shop backdrop beyond the safe area on wide displays.
        Picture(Panel, "Shop", Art("cmbg"), 800, 290, 2450, 1120);
        table = Picture(Panel, "Counter", Art("cmtable"), 617, 463, 2770, 735);
        shade = Picture(Panel, "Shade", NTexture.Empty, 800, 400, 3400, 1800);
        shade.color = crystal ? new Color32(14, 4, 31, 255) : new Color32(12, 4, 8, 255);
        shadow = Picture(Panel, "Shadow", ChestEffects.Glow, 800, 600, 742, 109);
        shadow.color = Color.black;
        rear = new ChestEffects(Panel, ChestEffects.Pass.Room, crystal);

        box = Group(Panel, "Chest", 640, 640);
        box.SetPivot(.5f, 624f / 640f, true);
        var atlas = Art("chobj");
        closed = Picture(box, "Closed", atlas, 320, 320, 640, 640);
        closed.displayObject.graphics.meshFactory = new ChestSlice(crystal, ChestSlice.Part.Whole);
        body = Picture(box, "Base", atlas, 320, 320, 640, 640);
        lid = Picture(box, "Lid", atlas, 320, 320, 640, 640);
        bodySlice = new ChestSlice(crystal, ChestSlice.Part.Body);
        lidSlice = new ChestSlice(crystal, ChestSlice.Part.Lid);
        lid.SetPivot(.62f, .45f, true);
        key = Key(Panel, crystal);
        flash = new ChestEffects(Panel, ChestEffects.Pass.Burst, crystal);
        solids = new ChestEffects(Panel, ChestEffects.Pass.Debris, crystal);

        Kind kind = prize?.Type ?? (crystal ? Kind.Diamonds : Kind.Gold);
        bool product = prize?.Product != null;
        reward = Group(Panel, "Prize", 240, 240);
        reward.SetPivot(.5f, .5f, true);
        if (product)
        {
            // The shop's odds art remains visible if a remote portrait has not arrived yet.
            placeholder = Picture(reward, "Category", Art("chodart" + (int)kind), 120, 120, 224, 192);
            portrait = new GLoader { name = "Portrait", align = AlignType.Center, verticalAlign = VertAlignType.Middle,
                fill = FillType.Scale, touchable = false, showErrorSign = false };
            portrait.SetSize(226, 226);
            portrait.SetXY(7, 7);
            reward.AddChild(portrait);
            source.BindChestProduct(portrait, prize.Value.Product);
        }
        else if (kind == Kind.BrassKey || kind == Kind.CrystalKey)
        {
            var item = Key(reward, kind == Kind.CrystalKey);
            item.SetPivot(.5f, .5f, true);
            item.SetXY(120, 113);
            item.SetScale(.92f, .92f);
            item.rotation = 12;
        }
        else
        {
            bool gold = kind == Kind.Gold;
            var sprite = Resources.Load<Sprite>("Shop/GiftPackArt/" + (gold ? "GoldBars" : "Diamonds"));
            if (sprite) currency = new NTexture(sprite) { destroyMethod = DestroyMethod.None };
            Picture(reward, "Currency", currency ?? Art(gold ? "tb9fvoo" : "tb9fvop"), 120, 120, 235, 235);
        }
        caption = Group(Panel, "PrizeBanner", 560, 88);
        caption.SetPivot(.5f, .5f, true);
        caption.SetXY(800, 352);
        ChestEffects.Banner(caption, crystal);
        string label = prize.HasValue ? ShopChestRewards.PrizeLabel(prize.Value) : "开箱动画预览";
        Label(caption, "PrizeName", label, 106, 8, 348, 72, 47);
        shine = new ChestEffects(Panel, ChestEffects.Pass.Glint, crystal);
        hint = Label(Panel, "Skip", "跳过演出  〉", 1280, 710, 280, 66, 31);
        if (preview) Label(Panel, "Notice", "仅预览 · 不扣钥匙，不发奖励", 30, 720, 460, 52, 25);
        Panel.onClick.Add(Advance);
        Panel.onRemovedFromStage.Add(Dispose);
    }

    internal void Play()
    {
        Pose(0);
        var audio = AudioManager.Instance;
        if (audio)
        {
            // The SFX pool attenuates by world distance. Use the dedicated dialogs host
            // at the listener so closing this chest never stops other camera sounds.
            if (audio.MainCamera) audioOrigin.position = audio.MainCamera.transform.position;
            var clip = Resources.Load<AudioClip>(crystal ? "Shop/Chest/Crystal" : "Shop/Chest/Wood");
            if (clip) audio.PlayEffectClip(clip, 32, audioOrigin);
        }
        tween = GTween.To(0, duration, duration).SetEase(EaseType.Linear).SetIgnoreEngineTimeScale(true)
            .OnUpdate(t => Pose(t.value.x)).OnComplete(Finish);
    }

    internal void Advance()
    {
        if (disposed) return;
        if (settled) { close(); return; }
        tween?.Kill(false);
        StopSound();
        Finish();
    }

    void Finish()
    {
        if (disposed || settled) return;
        tween = null;
        settled = true;
        Pose(duration);
        hint.text = "点击继续  〉";
    }

    static float Ease(float t, float start, float end) => SmoothStep(0, 1, (t - start) / (end - start));
    static float Pop(float t)
    {
        float x = Clamp01(t) - 1;
        return 1 + x * x * (2.65f * x + 1.65f);
    }

    void Pose(float time)
    {
        if (disposed) return;
        float u = time - burst;
        float shift = Ease(u, .18f, .7f);
        float charge = Ease(time, 1.18f, burst - .09f) * Ease(u, .02f, -.05f);
        float lift = crystal ? Ease(time, .38f, 1.1f) * Ease(u, .3f, -.13f) : 0;
        float drop = Clamp01(time / .31f), age = Max(0, time - .31f);
        float hit = Sin(age * 26) * Exp(-age * 8);
        float kick = u > 0 ? Sin(u * 19) * Exp(-u * 6) : 0;
        float scale = .722f - .158f * shift;
        float x = 800 + charge * Sin(time * 61) * 5;
        float y = 624 - 809 * (1 - drop * drop) - Max(0, Sin(age * 19)) * Exp(-age * 9) * 61
            - lift * (76 + 10 * Sin(time * 6)) + shift * 107 - charge * (crystal ? 36 : 7) + kick * 16;
        table.y = 463 + shift * 107;
        shadow.y = 604 + shift * 107;
        shadow.alpha = drop * (.98f - .53f * lift);
        shade.alpha = (crystal ? .65f : .54f) + charge * .27f;
        box.SetXY(x, y);
        box.SetScale(scale * (1 + .124f * hit + .05f * charge - .11f * kick),
            scale * (1 - .19f * hit - .085f * charge + .1f * kick));
        box.rotation = Rad2Deg * (.04f * lift * Sin(time * 4) + charge * .024f * Sin(47 * time)
            + hit * .076f - .28f * (1 - drop) - kick * .063f);
        closed.visible = u < -.024f;
        lid.visible = body.visible = !closed.visible;
        if (!closed.visible)
        {
            if (opened == null) ResolveChest();
            float angle = Ease(u, -.024f, .155f) + Max(0, Sin((u - .16f) * 19)) * Exp(-Max(0, u - .16f) * 8) * .2f;
            lid.SetXY(397 + (1 - angle) * 18, 288 + (opened == null ? -130 * angle : 78 * (1 - angle)));
            lid.scaleY = opened == null ? 1 - .29f * angle : .52f + angle * .48f;
            lid.rotation = opened == null ? angle * 5 : (angle - 1) * 7;
        }
        var socket = new Vector2(x - (crystal ? 94 : 126) * box.scaleX, y - 300 * box.scaleY);
        float f = Clamp01((time - .36f) / .70f), twist = Ease(time, .99f, 1.23f);
        key.visible = f > 0 && time < 1.29f;
        key.alpha = Ease(f, 0, .14f) * Ease(time, 1.29f, 1.09f);
        key.position = ChestEffects.Flight(socket, f, crystal);
        key.rotation = Rad2Deg * ((crystal ? 1 : -1) * ((1 - SmoothStep(0, 1, f)) * 2 * PI + .2f * (1 - f)) + .62f + twist * 1.62f);
        float size = (.83f + .29f * Sin(f * PI)) * (1 - twist * .64f);
        key.SetScale(size, size);

        float pop = Pop((u - .095f) / .62f);
        float prizeY = 404 - 213 * pop + 6 * Sin((u - .095f) * 4.45f);
        reward.visible = pop > 0;
        reward.SetXY(800, prizeY);
        reward.SetScale(pop, pop);
        reward.rotation = (crystal ? 1 : -1) * 18 * (pop - 1);
        if (placeholder != null)
            placeholder.visible = portrait.texture == null && portrait.component == null;
        caption.visible = u > .365f;
        caption.alpha = Ease(u, .365f, .665f);
        caption.SetScale(Pop((u - .365f) / .30f), 1);
        rear.Update(time, u, socket, prizeY);
        flash.Update(time, u, socket, prizeY);
        solids.Update(time, u, socket, prizeY);
        shine.Update(time, u, socket, prizeY);
    }

    // A skip can arrive before either addressable. Update the still result when it arrives.
    internal void RefreshResult()
    {
        if (disposed || !settled) return;
        if (placeholder != null && placeholder.visible && (portrait.texture != null || portrait.component != null))
            placeholder.visible = false;
        if (opened == null && ResourceManager.Instance && ResourceManager.Instance.GetSprite(crystal ? CrystalArt : WoodenArt))
            Pose(duration);
    }

    void ResolveChest()
    {
        var resources = ResourceManager.Instance;
        var sprite = resources ? resources.GetSprite(crystal ? CrystalArt : WoodenArt) : null;
        if (sprite)
        {
            opened = new NTexture(sprite) { destroyMethod = DestroyMethod.None };
            lidSlice.Opened = bodySlice.Opened = true;
            lid.texture = body.texture = opened;
            if (innerLid != null) innerLid.visible = false;
        }
        else
        {
            if (innerLid != null) return;
            // Use the local shop sheet as a hinged box while the full open art downloads.
            innerLid = new GGraph { touchable = false };
            innerLid.DrawPolygon(640, 640, new Vector2[] { new(26,98), new(416,150), new(607,106),
                new(596,292), new(423,375), new(36,306) }, crystal ? new Color32(69,27,105,255)
                : new Color32(102,49,18,255), 6, new Color32(38,19,15,255));
            box.AddChildAt(innerLid, 1);
        }
        lid.displayObject.graphics.meshFactory = lidSlice;
        body.displayObject.graphics.meshFactory = bodySlice;
        lid.displayObject.graphics.SetMeshDirty();
        body.displayObject.graphics.SetMeshDirty();
    }

    static GImage Key(GComponent parent, bool crystal)
    {
        var image = Picture(parent, "Key", Art("chobj"), 0, 0, 150, 248);
        image.displayObject.graphics.meshFactory = new ChestSlice(crystal, ChestSlice.Part.Key);
        image.SetPivot(.28f, .87f, true);
        return image;
    }

    static NTexture Art(string id) => UIPackage.GetItemAssetByURL("ui://cgshop01" + id) as NTexture;

    static GComponent Group(GComponent parent, string name, float w, float h)
    {
        var result = new GComponent { name = name, touchable = parent == null };
        result.SetSize(w, h);
        parent?.AddChild(result);
        return result;
    }

    static GImage Picture(GComponent parent, string name, NTexture texture, float x, float y, float w, float h)
    {
        var image = new GImage { name = name, touchable = false, texture = texture };
        image.SetSize(w, h);
        image.SetPivot(.5f, .5f, true);
        image.SetXY(x, y);
        parent.AddChild(image);
        return image;
    }

    static GTextField Label(GComponent parent, string name, string text, float x, float y, float w, float h, int size)
    {
        var label = new GTextField { name = name, autoSize = AutoSizeType.Shrink, singleLine = true,
            align = AlignType.Center, verticalAlign = VertAlignType.Middle, touchable = false };
        var style = label.textFormat;
        style.size = size;
        style.font = "Noto Sans SC Medium";
        style.color = new Color32(255, 241, 210, 255);
        label.textFormat = style;
        label.SetXY(x, y);
        label.SetSize(w, h);
        label.text = text;
        parent.AddChild(label);
        return label;
    }

    void StopSound()
    {
        if (AudioManager.Instance) AudioManager.Instance.StopEffectsAt(audioOrigin);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        tween?.Kill(false);
        StopSound();
        if (opened != null)
        {
            lid.texture = body.texture = null;
            opened.Dispose();
        }
        currency?.Dispose();
    }
}
