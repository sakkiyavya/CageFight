using System;
using FairyGUI;
using UnityEngine;

/// <summary>Shop-only, cosmetic opening timeline. It never chooses or grants a reward.</summary>
internal sealed class ShopChestOpeningAnimation
{
    internal const string WoodenArt = "Shop Open Wooden Chest";
    internal const string CrystalArt = "Shop Open Crystal Chest";
    private const float Duration = 1.26f;
    private const float OpenTime = .47f;
    private const float CenterX = 238f;
    private const float FootY = 258f;
    private const string PackageId = "ui://cgshop01";
    private readonly GComponent _panel, _chest, _closed, _skip;
    private readonly GTextField _heading;
    private readonly GLoader _open;
    private readonly GGraph _ground, _bloom;
    private readonly GGraph[] _sparks = new GGraph[13];
    private readonly bool _crystal, _preview;
    private readonly Action _complete;
    private GTweener _timeline;
    private NTexture _texture;
    private bool _released;

    internal GComponent Panel => _panel;

    internal static void Preload(bool crystal)
    {
        var resources = ResourceManager.Instance;
        string key = crystal ? CrystalArt : WoodenArt;
        if (resources && !resources.GetSprite(key))
            resources.StartCoroutine(resources.LoadPresentationSprite(key));
    }

    internal ShopChestOpeningAnimation(bool crystal, bool preview, Action complete)
    {
        _crystal = crystal;
        _preview = preview;
        _complete = complete;
        string title = crystal ? "水晶箱" : "木箱";
        var tint = crystal ? new Color(.72f, .47f, 1f) : new Color(1f, .64f, .19f);
        var highlight = crystal ? new Color(.94f, .86f, 1f) : new Color(1f, .9f, .53f);

        _panel = new GComponent { name = "ChestOpeningPanel" };
        _panel.SetSize(476, 350);
        _ground = Oval(_panel, "ChestShadow", 240, 31, new Color(.07f, .04f, .04f, .8f));
        _ground.SetXY(CenterX, FootY - 7);
        _bloom = Oval(_panel, "ChestLight", 306, 218, tint);
        _bloom.SetXY(CenterX, 164);
        _bloom.alpha = 0;

        _chest = new GComponent { name = "ChestMotion", touchable = false };
        _chest.SetSize(320, 246);
        _chest.SetPivot(.5f, 1f, true);
        _chest.SetXY(CenterX, FootY);
        _panel.AddChild(_chest);

        // Reuse the exact atlas crop already authored for this offer.
        _closed = UIPackage.CreateObjectFromURL(PackageId + (crystal ? "chcrys" : "chwood"))?.asCom;
        if (_closed != null)
        {
            _closed.name = "ClosedChest";
            _closed.touchable = false;
            _closed.SetXY(25, 16);
            _chest.AddChild(_closed);
        }
        _open = new GLoader
        {
            name = "OpenChestArtwork", fill = FillType.Scale, align = AlignType.Center,
            verticalAlign = VertAlignType.Bottom, touchable = false, visible = false
        };
        _open.SetSize(320, 180);
        _open.SetXY(0, 60);
        _chest.AddChild(_open);

        for (int i = 0; i < _sparks.Length; i++)
        {
            float width = i % 4 == 0 ? 10 : 5;
            float height = i % 3 == 0 ? 25 : 14;
            var spark = new GGraph { touchable = false, alpha = 0 };
            spark.DrawPolygon(width, height, new[]
            {
                new Vector2(width * .5f, 0), new Vector2(width, height * .5f),
                new Vector2(width * .5f, height), new Vector2(0, height * .5f)
            }, (i & 1) == 0 ? highlight : tint);
            spark.SetPivot(.5f, .5f, true);
            _panel.AddChild(spark);
            _sparks[i] = spark;
        }

        _heading = Label(_panel, "ChestOpeningHeading", 24, 0, 428, 38, 24, title);
        _skip = new GComponent { name = "Skip", opaque = true };
        _skip.SetXY(152, 275);
        _skip.SetSize(172, 42);
        var plate = new GGraph { touchable = false };
        plate.DrawRect(172, 42, 1, new Color(.56f, .43f, .29f), new Color(.16f, .10f, .09f, .92f));
        _skip.AddChild(plate);
        Label(_skip, "Title", 0, 0, 172, 42, 19, "跳过演出");
        _skip.onClick.Add(() => _complete());
        _panel.AddChild(_skip);
        if (preview)
            Label(_panel, "PreviewNotice", 24, 319, 428, 24, 14, "仅预览 · 不扣钥匙，不发奖励");
        _panel.onRemovedFromStage.Add(Release);
    }

    internal void Play()
    {
        Pose(0);
        _timeline = GTween.To(0f, Duration, Duration).SetEase(EaseType.Linear).SetIgnoreEngineTimeScale(true)
            .OnUpdate(t => Pose(t.value.x))
            .OnComplete(() => { _timeline = null; _complete(); });
    }

    private void Pose(float time)
    {
        if (_released || _panel.isDisposed) return;
        if (time < OpenTime)
        {
            float tension = Mathf.Clamp01(time / OpenTime);
            float twist = Mathf.Sin(tension * 5f * Mathf.PI) * tension;
            _chest.SetXY(CenterX + twist * 9f, FootY - tension * 5f);
            _chest.SetScale(1f + tension * .09f + twist * .045f, 1f - tension * .13f - twist * .03f);
            _chest.rotation = twist * (_crystal ? 6f : 9f);
            _chest.skew = new Vector2(twist * 5f, -twist * 2f);
            _bloom.alpha = tension * .055f;
            return;
        }

        if (_texture == null)
        {
            var resources = ResourceManager.Instance;
            var sprite = resources ? resources.GetSprite(_crystal ? CrystalArt : WoodenArt) : null;
            if (sprite)
            {
                _texture = new NTexture(sprite) { destroyMethod = DestroyMethod.None };
                _open.texture = _texture;
                _open.visible = true;
                if (_closed != null) _closed.visible = false;
            }
        }

        float elapsed = time - OpenTime;
        float pop = Mathf.Exp(-elapsed * 8f);
        float bounce = Mathf.Sin(elapsed * 18f) * pop;
        _chest.SetXY(CenterX, FootY - 12f * pop);
        _chest.SetScale(1f - .07f * pop + bounce * .03f, 1f + .11f * pop - bounce * .04f);
        _chest.rotation = bounce * 5f;
        _chest.skew = new Vector2(bounce * 3f, 0);
        _ground.SetScale(1f - pop * .2f, 1f);
        _bloom.SetScale(.53f + elapsed * 1.05f, .66f + elapsed * .62f);
        _bloom.alpha = .20f * Mathf.Exp(-elapsed * 5f);
        for (int i = 0; i < _sparks.Length; i++)
        {
            float age = elapsed - (i % 3) * .026f;
            float life = .52f + (i % 4) * .055f;
            float fraction = Mathf.Clamp01(age / life);
            var spark = _sparks[i];
            spark.alpha = age <= 0 ? 0 : (1f - fraction) * Mathf.Clamp01(age * 24f);
            float angle = (i * 26.15f + 4f) * Mathf.Deg2Rad;
            float radius = (1f - Mathf.Pow(1f - fraction, 2f)) * (87 + (i % 5) * 18);
            spark.SetXY(CenterX + Mathf.Cos(angle) * radius, 156f + Mathf.Sin(angle) * radius * .67f
                + 30f * fraction * fraction);
            spark.rotation = i * 22f + fraction * (_crystal ? 87f : 52f);
            spark.SetScale(1f - fraction * .6f, 1f - fraction * .6f);
        }
        if (_preview && _heading.text != "开箱动画预览") _heading.text = "开箱动画预览";
    }

    private void Release()
    {
        if (_released) return;
        _released = true;
        _timeline?.Kill(false);
        _timeline = null;
        if (_texture != null)
        {
            // Detach the Dispose-resistant loader before disposing our wrapper (the Sprite remains registered).
            _open.texture = null;
            _texture.Dispose();
            _texture = null;
        }
    }

    private static GGraph Oval(GComponent host, string name, float w, float h, Color color)
    {
        var graphic = new GGraph { name = name, touchable = false };
        graphic.DrawEllipse(w, h, color);
        graphic.SetPivot(.5f, .5f, true);
        host.AddChild(graphic);
        return graphic;
    }

    private static GTextField Label(GComponent host, string name, float x, float y, float w, float h, int size, string value)
    {
        var label = new GTextField
        {
            name = name, touchable = false, singleLine = true, autoSize = AutoSizeType.Shrink,
            align = AlignType.Center, verticalAlign = VertAlignType.Middle
        };
        var format = label.textFormat;
        format.font = "Noto Sans SC Medium";
        format.size = size;
        format.color = new Color32(253, 230, 190, 255);
        label.textFormat = format;
        label.SetXY(x, y);
        label.SetSize(w, h);
        label.text = value;
        host.AddChild(label);
        return label;
    }
}

