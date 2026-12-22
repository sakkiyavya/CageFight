using System;
using FairyGUI;
using UnityEngine;

[Flags]
internal enum Lesson
{
    // 旧存档的全局跳过位仅沿用为首战跳过，不屏蔽主界面或后续关卡。
    SkipFirstBattle = 1, FirstSquad = 2, Repair = 4, Defeat = 8, Rewards = 16,
    Chest = 32, Recruit = 64, Upgrade = 128, Mine = 256, Graduate = 512,
    Equipped = 1024, RecruitPrompt = 2048, Entry = 4096, Mode = 8192, BuffUpgrade = 16384,
    StagePick = 32768
}

/// <summary>All guide geometry is expressed in GRoot coordinates. Only the four shutters and skip button receive input.</summary>
internal sealed class DoctorCue : IDisposable
{
    static readonly Color Ink = new Color32(46, 24, 17, 255);
    static readonly Color Gold = new Color32(255, 193, 70, 255);
    static readonly Color Paper = new Color32(255, 243, 201, 255);
    static readonly Color Shade = new Color32(12, 6, 16, 140);
    readonly GComponent layer = new GComponent { name = "DoctorLesson", sortingOrder = 1500 };
    readonly GComponent card = new GComponent { name = "DoctorNote", touchable = false };
    readonly GComponent hand = new GComponent { name = "Glove", touchable = false };
    readonly GGraph[] shutters = new GGraph[4], dashes = new GGraph[16];
    readonly GGraph frame, arrow, skip;
    readonly GTextField words, skipLabel;
    GComponent incomeRow;
    GTextField grossValue, upkeepValue, netValue;
    (int gross, int upkeep, int net) lastRates = (-1, -1, -1);
    readonly GImage portrait;
    readonly Action onSkip;
    Sprite face;
    NTexture texture;
    string line;
    float begin;
    int printed;
    internal Rect Target { get; private set; }
    internal bool Locked { get; private set; }

    internal DoctorCue(Action onSkip)
    {
        this.onSkip = onSkip;
        GRoot.inst.AddChild(layer);
        for (int i = 0; i < shutters.Length; i++)
        {
            shutters[i] = Graph(layer);
            shutters[i].DrawRect(1, 1, 0, Color.clear, Shade);
            shutters[i].touchable = true;
        }
        frame = Graph(layer);
        frame.name = "LessonFocus";
        frame.DrawRect(96, 96, 4, Gold, Color.clear);
        for (int i = 0; i < dashes.Length; i++)
        {
            dashes[i] = Graph(layer);
            dashes[i].DrawRect(1, 1, 0, Color.clear, Paper);
        }
        arrow = Graph(layer);
        arrow.DrawPolygon(52, 44, new Vector2[] {new(2,10),new(18,13),new(18,1),new(34,1),
            new(34,13),new(50,10),new(26,42)}, Gold, 4, Ink);
        layer.AddChild(hand);
        Graph(hand).DrawPolygon(82, 102, new Vector2[] {
            new(17,53),new(9,12),new(12,5),new(19,3),new(25,7),new(33,36),
            new(36,30),new(44,30),new(49,37),new(53,33),new(61,35),new(65,43),
            new(72,42),new(78,50),new(78,68),new(72,84),new(38,94),new(7,69),
            new(4,61),new(9,55),new(21,59)}, Color.white, 4, Ink);
        Graph(hand).DrawPolygon(84, 110, new Vector2[] {new(31,87),new(76,77),new(81,92),new(35,104)}, Gold, 4, Ink);
        layer.AddChild(card);
        Rounded(card, 0, 4, 628, 94, Ink, 21);
        Rounded(card, 0, 0, 628, 92, Gold, 20);
        Rounded(card, 3, 3, 622, 86, new Color32(61, 35, 26, 255), 17);
        portrait = new GImage { touchable = false };
        card.AddChild(portrait);
        words = Label(card, 26, Paper);
        skip = Rounded(layer, 0, 0, 148, 54, Ink, 17);
        skip.name = "SkipLesson";
        skip.touchable = true;
        skip.onClick.Add(() => this.onSkip());
        skipLabel = Label(layer, 23, Gold);
        skipLabel.text = "跳过引导";
        Hide();
    }

    static GGraph Graph(GComponent parent)
    {
        var g = new GGraph { touchable = false };
        parent.AddChild(g);
        return g;
    }

    static GGraph Rounded(GComponent parent, float x, float y, float w, float h, Color color, float r)
    {
        var g = Graph(parent);
        g.DrawRoundRect(w, h, color, new[] { r, r, r, r });
        g.SetXY(x,y);
        return g;
    }

    static GTextField Label(GComponent parent, int size, Color color)
    {
        var label = new GTextField { touchable = false, autoSize = AutoSizeType.Shrink,
            verticalAlign = VertAlignType.Middle, textFormat = new TextFormat {
                font = "Noto Sans SC Medium", size = size, color = color, align = AlignType.Center } };
        parent.AddChild(label);
        return label;
    }

    internal static string TroopName(TroopDefinition troop)
    {
        var catalog = FairyGuiMenuServices.Instance?.Data?.bookCatalog;
        var entry = catalog ? catalog.GetEntryByPrefabKey(troop.PrefabKey) : null;
        string name = (entry ?? BookProgress.FindHeroEntry(troop.Id))?.displayName;
        return string.IsNullOrWhiteSpace(name) ? troop.DisplayName : name;
    }

    internal static Rect Bounds(GObject node)
    {
        if (node == null || !node.onStage || !node.visible) return default;
        var origin = node.pivotAsAnchor ? -Vector2.Scale(node.size,node.pivot) : Vector2.zero;
        return node.TransformRect(new Rect(origin,node.size),GRoot.inst);
    }

    internal static Vector2 Point(Vector2 screen) =>
        GRoot.inst.GlobalToLocal(new Vector2(screen.x, Screen.height - screen.y));

    internal static Rect World(Bounds bounds)
    {
        Camera camera = AudioManager.Instance?.MainCamera;
        if (!camera) return default;
        var a = Point(camera.WorldToScreenPoint(bounds.min));
        var b = Point(camera.WorldToScreenPoint(bounds.max));
        return Rect.MinMaxRect(a.x,b.y,b.x,a.y);
    }

    internal static Rect Slot(TroopTrainingSlot slot)
    {
        var rect = slot.transform as RectTransform;
        var canvas = slot.GetComponentInParent<Canvas>();
        if (!rect || !canvas) return default;
        Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var a = Point(RectTransformUtility.WorldToScreenPoint(cam, rect.TransformPoint(rect.rect.min)));
        var b = Point(RectTransformUtility.WorldToScreenPoint(cam, rect.TransformPoint(rect.rect.max)));
        return Rect.MinMaxRect(a.x,b.y,b.x,a.y);
    }

    static void Place(GObject node, float x, float y, float w, float h)
    {
        node.SetXY(x,y);
        node.SetSize(Mathf.Max(0,w),Mathf.Max(0,h));
    }

    internal void ShowIncome(Coins coins, Rect focus)
    {
        if (incomeRow == null)
        {
            incomeRow = new GComponent { name = "IncomeBreakdown", touchable = false };
            incomeRow.SetSize(492, 88);
            incomeRow.SetXY(117, 2);
            card.AddChild(incomeRow);
            grossValue = Column(0, "每秒产出", Gold);
            upkeepValue = Column(174, "维护费", new Color32(255, 161, 124, 255));
            netValue = Column(348, "每秒实收", new Color32(161, 239, 136, 255));
            // The packaged HUD font has no mathematical minus glyph.
            Rounded(incomeRow, 149, 58, 20, 4, Paper, 2);
            Rounded(incomeRow, 323, 53, 20, 4, Paper, 2);
            Rounded(incomeRow, 323, 63, 20, 4, Paper, 2);
        }
        var rates = (gross: coins.CurrentCoinPerSec, upkeep: coins.TotalUpkeep, net: coins.NetCoinPerSec);
        if (lastRates != rates)
        {
            grossValue.text = rates.gross.ToString();
            upkeepValue.text = rates.upkeep.ToString();
            netValue.text = rates.net.ToString();
            lastRates = rates;
        }
        Show(string.Empty, focus, showIncome:true);

        GTextField Column(int x, string title, Color color)
        {
            var caption = Label(incomeRow, 22, Paper);
            caption.text = title;
            Place(caption, x, 1, 144, 36);
            var value = Label(incomeRow, 34, color);
            Place(value, x, 33, 144, 52);
            return value;
        }

    }

    internal void Show(string text, Rect focus = default, bool locked = false, Rect drop = default,
        bool dragging = false, bool skippable = true, bool urgent = false, bool lower = false, bool showIncome = false)
    {
        var root = GRoot.inst;
        float w = root.width, h = root.height;
        var safe = FairyGuiViewport.RootSafe;
        float s = Mathf.Min(1.18f, safe.width / 1280f, safe.height / 790f);
        layer.SetSize(w,h);
        layer.visible = true;
        words.visible = !showIncome;
        if (incomeRow != null) incomeRow.visible = showIncome;
        if (line != text)
        {
            line = text;
            printed = -1;
            begin = Time.unscaledTime;
        }
        float t = Time.unscaledTime - begin;
        float pulse = Mathf.Sin(Time.unscaledTime * 6f);
        int count = Mathf.Min((int)(t * 32f) + 1, line.Length);
        if (printed != count)
        {
            words.text = line.Substring(0,count);
            printed = count;
        }
        var sprite = ResourceManager.Instance?.GetSprite(urgent ? "Guide_9" : "Guide_8");
        if (sprite != face || (texture != null && !sprite))
        {
            portrait.texture = null;
            texture?.Dispose();
            face = sprite;
            texture = sprite ? new NTexture(sprite) { destroyMethod = DestroyMethod.None } : null;
            portrait.texture = texture;
            if (sprite)
            {
                float k = 130f / Mathf.Max(sprite.rect.width, sprite.rect.height);
                Place(portrait, -12, 92 - sprite.rect.height*k, sprite.rect.width*k, sprite.rect.height*k);
            }
        }
        Place(words, sprite ? 115 : 16, 5, sprite ? 496 : 596, 82);
        bool hasFocus = focus.width > 1 && focus.height > 1 && safe.Contains(focus.center);
        float pad = 9*s;
        Target = hasFocus ? Rect.MinMaxRect(Mathf.Max(0,focus.xMin-pad), Mathf.Max(0,focus.yMin-pad),
            Mathf.Min(w,focus.xMax+pad), Mathf.Min(h,focus.yMax+pad)) : default;
        Locked = locked && hasFocus;
        var r = Target;
        foreach (var g in shutters) g.visible = Locked && !dragging;
        if (Locked && !dragging)
        {
            Place(shutters[0],0,0,w,r.y);
            Place(shutters[1],0,r.yMax,w,h-r.yMax);
            Place(shutters[2],0,r.y,r.x,r.height);
            Place(shutters[3],r.xMax,r.y,w-r.xMax,r.height);
        }
        frame.visible = hasFocus && !dragging;
        if (frame.visible)
        {
            Place(frame,r.x,r.y,r.width,r.height);
            frame.alpha = .8f + pulse*.2f;
        }
        bool dragDemo = drop.width > 0;
        for (int i=0; i<dashes.Length; i++)
        {
            var dash = dashes[i];
            dash.visible = dragDemo;
            if (!dragDemo) continue;
            float offset = (i%4 + .12f) / 4f;
            if (i < 8) Place(dash,drop.x+offset*drop.width,i<4 ? drop.y : drop.yMax,drop.width*.19f,4*s);
            else Place(dash,i<12 ? drop.x : drop.xMax,drop.y+offset*drop.height,4*s,drop.height*.19f);
            dash.alpha = .8f + .2f*pulse;
        }
        hand.visible = Locked && !dragging;
        arrow.visible = hasFocus && !locked;
        if (arrow.visible)
        {
            bool above = r.y > safe.y + 58*s;
            arrow.SetScale(s, above ? s : -s);
            arrow.SetXY(r.center.x-26*s, above ? r.y-(54+pulse*6)*s : r.yMax+(54+pulse*6)*s);
        }
        if (hand.visible)
        {
            float phase = Mathf.Repeat(t, 1.9f);
            var tip = dragDemo ? Vector2.Lerp(r.center,drop.center,Mathf.SmoothStep(0,1,(phase-.25f)/1.15f)) : r.center;
            float k = s * (1 + pulse*.055f);
            hand.SetScale(k,k);
            hand.SetXY(tip.x-17*k,tip.y-(4+pulse*5)*k);
            hand.alpha = dragDemo ? Mathf.Clamp01((1.9f-phase)*4f) : 1;
        }
        float x = safe.x + 36*s, y = lower ? safe.yMax-162*s : safe.y + 144*s;
        if (showIncome && hasFocus) y = Mathf.Max(y, r.yMax + 72*s);
        var box = new Rect(x,y-38*s,635*s,138*s);
        if (box.Overlaps(r) || box.Overlaps(drop)) x = safe.xMax-670*s;
        card.SetScale(s,s);
        card.SetXY(x - 36*s*Mathf.Pow(1-Mathf.Clamp01(t/.18f),2), y);
        skip.visible = skipLabel.visible = skippable && !dragging;
        skip.SetScale(s,s);
        skip.SetXY(x+644*s < safe.center.x+128*s ? x+644*s : x-164*s,y+18*s);
        skipLabel.SetScale(s,s);
        Place(skipLabel,skip.x,skip.y,148,54);
    }

    internal void Hide()
    {
        layer.visible = Locked = false;
        line = null;
        Target = default;
    }

    public void Dispose()
    {
        layer.Dispose();
        texture?.Dispose();
    }
}
