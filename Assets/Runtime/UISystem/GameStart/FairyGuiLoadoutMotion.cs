using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>Presentation for the active MenuPage. Selection and inventory stay in the loadout services.</summary>
internal sealed class FairyGuiLoadoutMotion : FairyGuiPanelEffects
{
    static readonly Color Gold = new Color(1, .73f, .16f);
    static readonly Color Ice = new Color(.39f, .86f, 1);
    static readonly Color Violet = new Color(.84f, .43f, 1);
    GComponent page, flags, effects;
    GObject preview, choice, receiving;
    GImage aura, manuscript, scrollEdge;
    sealed class GridEffects : FairyGuiPanelEffects { }
    readonly GridEffects cards = new GridEffects();
    GGraph[] arcs;
    Vector2 previewScale;
    float opened, previewAt, lastScroll, swing, velocity, reveal, closingWidth;
    GTweener flight;
    GComponent flying;
    public bool HasScroll => manuscript != null;

    internal static GGraph Scrim(GComponent page) => page.name switch
    {
        "RacePage" when page.GetChild("RaceBoard") != null => page.GetChild("RaceShade") as GGraph,
        "EngineerPage" when page.GetChild("EngineerRoster") != null => page.GetChild("Shade") as GGraph,
        "SpellPage" when page.GetChild("Manuscript") != null => page.GetChild("Scrim") as GGraph,
        "WeaponPage" when page.GetChild("WeaponPreview") != null => page.GetChild("Scrim") as GGraph,
        _ => null
    };

    internal void Enter(GComponent active)
    {
        if (Scrim(active) == null) return;
        page = active;
        opened = Time.unscaledTime;
        effects = new GComponent { name = "LoadoutEffects", touchable = false };
        page.AddChild(effects);
        flags = page.GetChild("RaceRoster")?.asCom;
        if (flags != null)
        {
            lastScroll = flags.scrollPane.scrollingPosX;
            SwingFlags(0);
        }
        manuscript = page.GetChild("Manuscript") as GImage;
        if (HasScroll)
        {
            // Mirror just the rolled end of the authored parchment along the moving edge.
            scrollEdge = new GImage { name = "ParchmentRoll", touchable = false, texture = manuscript.texture,
                fillMethod = FillMethod.Horizontal, fillOrigin = (int)OriginHorizontal.Left, fillAmount = .114f };
            scrollEdge.size = manuscript.size;
            // The painted roll leans seven degrees. Straighten it against the clip boundary.
            scrollEdge.SetPivot(.06f, .5f, true);
            scrollEdge.rotation = 173;
            page.AddChild(scrollEdge);
            SetReveal(0);
        }
        if (page.GetChild("Catalog") is GComponent catalog)
        {
            ShowGrid(catalog, "icon", .11f);
            WeaponPreview(null);
        }
    }

    void SetReveal(float p)
    {
        reveal = p;
        scrollEdge.visible = p < 1;
        if (p >= 1) { page.rootContainer.clipRect = null; return; }
        float x = manuscript.x + manuscript.width * p;
        scrollEdge.SetXY(x - manuscript.width * .03f, manuscript.y + manuscript.height * .5f);
        scrollEdge.alpha = Clamp01((1 - p) * 9);
        page.rootContainer.clipRect = new Rect(0, 0, x, page.height);
        page.SetChildIndex(scrollEdge, page.numChildren - 1);
    }

    internal void RollBack(float p)
    {
        if (p == 0) closingWidth = reveal;
        SetReveal(closingWidth * (1 - p));
    }

    internal void Tick()
    {
        if (page == null) return;
        float elapsed = Time.unscaledTime - opened;
        if (HasScroll && reveal < 1) SetReveal(1 - Pow(1 - Clamp01(elapsed / .55f), 2));
        if (flags != null) SwingFlags(elapsed);
        UpdatePreview();
    }

    void UpdatePreview()
    {
        if (preview == null || preview.isDisposed) return;
        float t = Time.unscaledTime - previewAt;
        bool weapon = page.name == "WeaponPage";
        float k = FairyGuiCampMotion.Spring(t / (weapon ? .46f : .39f));
        preview.SetScale(previewScale.x * (weapon ? k : .82f + k * .18f), previewScale.y * k);
        preview.rotation = (weapon ? -14 : -5) * (1 - k) + (weapon ? Sin(t * 2) * 1.8f : 0);
        if (aura != null) aura.alpha = Clamp01(k) * (.58f + .10f * Sin(t * 5));
        if (arcs != null)
            for (int i = 0; i < arcs.Length; i++)
            {
                arcs[i].rotation = t * 96 + i * 120;
                arcs[i].alpha = Clamp01(k) * (.63f + .28f * Sin(i + Floor(t * 14) * 3.7f));
            }
    }

    void SwingFlags(float t)
    {
        // Derive the lag from the actual ScrollPane, including drags, arrow steps and inertia.
        float x = flags.scrollPane.scrollingPosX;
        float dt = Min(.04f, Time.unscaledDeltaTime);
        velocity -= (x - lastScroll) * .43f;
        lastScroll = x;
        velocity += (-155 * swing - 11 * velocity) * dt;
        swing = Clamp(swing + velocity * dt, -6, 6);
        for (int i = 0; i < flags.numChildren; i++)
        {
            var tile = flags.GetChildAt(i);
            float local = Max(0, t - .05f - .078f * i);
            tile.SetPivot(.5f, 0);
            tile.scaleY = FairyGuiCampMotion.Spring(local / .51f);
            tile.alpha = Clamp01(local / .22f);
            tile.rotation = 8 * Cos(local * 15) * Exp(-5 * local) + swing;
        }
    }

    // Dynamic cards can be rebuilt after a page appears. Only replay when the group changes.
    GComponent grid;
    int entries;
    internal void ShowGrid(GComponent group, string artName, float delay)
    {
        if (page == null || group == null || !group.onStage || (grid == group && entries == group.numChildren)) return;
        GTween.Kill(cards, true);
        grid = group;
        entries = grid.numChildren;
        var pane = grid.scrollPane;
        int visible = 0;
        for (int i = 0; i < entries; i++)
        {
            var card = grid.GetChildAt(i).asCom;
            if (card == null || !card.visible || (pane != null && !grid.IsChildInView(card))) continue;
            var art = card.GetChild(artName + "Assembly") ?? card.GetChild(artName);
            if (art == null) continue;
            var center = art.xy + Vector2.Scale(art.size, art.scale) * .5f;
            cards.Pop(delay + .044f * visible++, center, 5, art);
        }
    }

    Vector2 Center(GObject obj) => page.GlobalToLocal(obj.LocalToGlobal(obj.size * .5f));

    internal void Selected(GComponent button)
    {
        if (page == null || button == null || !button.onStage) return;
        Burst(effects, Center(button), 118, .02f, count: 13);
        // Animate the controller's own check so it follows a flag even during a drag.
        var mark = button.GetChild("Check");
        if (mark == null) return;
        mark.SetPivot(.5f, .5f);
        Animate(.39f, p =>
        {
            if (mark.isDisposed) return;
            float s = FairyGuiCampMotion.Spring(p) + .65f * Sin(PI * p);
            mark.SetScale(s, s);
        });
    }

    void Check(Vector2 at)
    {
        var check = new GLoader { touchable = false, url = "ui://cgpanl01lr_sprite004", fill = FillType.Scale };
        check.SetSize(51, 44);
        check.SetPivot(.5f, .5f, true);
        check.xy = at;
        effects.AddChild(check);
        Animate(.69f, p =>
        {
            float s = FairyGuiCampMotion.Spring(p * 2.8f);
            check.SetScale(s, s);
            check.alpha = Clamp01((1 - p) * 4);
        }, check.Dispose);
    }

    internal void Engineer(GObject art, GObject card, bool electric)
    {
        if (page?.name != "EngineerPage" || choice == card) return;
        bool changed = choice != null;
        choice = card;
        SetPreview(art, changed ? 0 : .12f, changed ? Ice : new Color(.26f, .94f, .71f));
        if (changed) Burst(effects, Center(art), 139, .09f, true, 14);
        if (electric) ElectricArcs(Center(art));
        UpdatePreview();
    }

    void ElectricArcs(Vector2 center)
    {
        arcs = new GGraph[3];
        for (int i = 0; i < arcs.Length; i++)
        {
            var arc = arcs[i] = new GGraph { touchable = false };
            var points = new Vector2[32];
            for (int j = 0; j < 16; j++)
            {
                float a = j * .11f;
                float r = 111 + Sin((j + i) * 31.77f) * 8 + Cos(j * 2.1f) * 6;
                var dir = new Vector2(Cos(a), Sin(a));
                points[j] = Vector2.one * 130 + dir * r;
                // FairyGUI expects a clockwise outline with distinct endpoints.
                points[31 - j] = points[j] - dir * (.65f + 3 * Sin(j * PI / 15));
            }
            arc.DrawPolygon(260, 260, points, Ice);
            arc.SetPivot(.5f, .5f, true);
            arc.xy = center;
            effects.AddChild(arc);
        }
    }

    internal void WeaponPreview(GObject card)
    {
        if (page?.name != "WeaponPage") return;
        var art = page.GetChild("WeaponPreviewAssembly") ?? page.GetChild("WeaponPreview");
        SetPreview(art, card == null ? .13f : 0, card == null ? Gold : Violet);
        if (card != null) Burst(effects, Center(art), 165, .1f, count: 14, color: Violet);
        UpdatePreview();
    }

    internal void EquippedWeapon(GObject button)
    {
        if (page?.name != "WeaponPage" || preview == null) return;
        Check(Center(button) + new Vector2(91, -34));
        var glint = StageSelectClickEffect.Spark(effects, 68, new Color(1, .84f, 1));
        Vector2 focus = Center(preview);
        Animate(.49f, p =>
        {
            glint.xy = focus + new Vector2(350 * (p - .5f), -90 * p);
            glint.rotation = 98 * p;
            glint.alpha = Max(0, Sin(PI * p));
        }, glint.Dispose, .08f);
    }

    internal void Spell(GObject art, GObject option)
    {
        if (page?.name != "SpellPage" || option == choice) return;
        bool changed = choice != null;
        choice = option;
        SetPreview(art, changed ? 0 : .24f, null);
        UpdatePreview();
    }

    void SetPreview(GObject art, float delay, Color? color)
    {
        RestorePreview();
        preview = art;
        previewAt = Time.unscaledTime + delay;
        previewScale = art.scale;
        // Compound weapon artwork has a non-unit scale. Preserve its fitted centre.
        if (art.pivot == Vector2.zero)
        {
            art.SetPivot(.5f, page.name == "EngineerPage" ? 1 : .5f);
            art.xy += Vector2.Scale(Vector2.Scale(art.size, art.pivot), previewScale - Vector2.one);
        }
        if (color.HasValue)
        {
            aura = Glow(page, Center(art), 402, color.Value);
            page.SetChildIndex(aura, page.GetChildIndex(art));
        }
    }

    void RestorePreview()
    {
        if (FairyGuiMotion.IsAlive(preview))
        {
            preview.scale = previewScale;
            preview.rotation = 0;
        }
        if (arcs != null) foreach (var arc in arcs) arc.Dispose();
        arcs = null;
        preview = null;
        aura?.Dispose();
        aura = null;
    }

    internal void StopFlight()
    {
        flight?.Kill(false);
        flight = null;
        flying?.Dispose();
        flying = null;
        if (receiving != null && !receiving.isDisposed) receiving.alpha = 1;
        receiving = null;
    }

    internal void FlySpell(GObject destination, NTexture texture)
    {
        StopFlight();
        if (page?.name != "SpellPage" || choice == null || choice.isDisposed || texture == null) return;
        var source = choice.asCom.GetChild("icon");
        // A card may still be springing in; its visible centre is the launch point.
        Vector2 start = Center(source), end = Center(destination);
        receiving = destination;
        destination.alpha = 0;
        flying = new GComponent { name = "SpellInFlight", touchable = false };
        effects.AddChild(flying);
        Glow(flying, Vector2.zero, 178, Gold);
        var icon = new GLoader { touchable = false, fill = FillType.Scale, texture = texture,
            align = AlignType.Center, verticalAlign = VertAlignType.Middle };
        icon.SetSize(116, 106);
        icon.SetXY(-58, -53);
        flying.AddChild(icon);
        var stars = new GGraph[8];
        for (int i = 0; i < stars.Length; i++)
            stars[i] = StageSelectClickEffect.Spark(flying, 24 - i * 2, i % 3 == 0 ? Color.white : Gold);
        Vector2 Path(float p) => Vector2.Lerp(start, end, p) + Vector2.down * (404 * p * (1 - p));
        flight = Animate(.56f, p =>
        {
            flying.xy = Path(p);
            icon.rotation = 12 * Sin(p * PI);
            for (int i = 0; i < stars.Length; i++)
            {
                stars[i].xy = Path(Max(0, p - (i + 1) * .034f)) - flying.xy;
                stars[i].alpha = Sin(p * PI);
            }
        }, () =>
        {
            flight = null;
            StopFlight();
            Burst(effects, end, 83, 0);
            Check(end + new Vector2(64, -19));
        });
    }

    internal void Reset()
    {
        if (page == null) return;
        StopFlight();
        bool live = FairyGuiMotion.IsAlive(page);
        GTween.Kill(cards, live);
        GTween.Kill(this, live);
        if (live)
        {
            RestorePreview();
            if (HasScroll) page.rootContainer.clipRect = null;
            if (flags != null)
                foreach (var tile in flags.GetChildren()) { tile.rotation = 0; tile.scaleY = tile.alpha = 1; }
            effects.Dispose();
            scrollEdge?.Dispose();
        }
        manuscript = scrollEdge = null;
        choice = null;
        grid = flags = effects = page = null;
        swing = velocity = 0;
    }
}
