using System;
using System.Collections;
using System.Collections.Generic;
using FairyGUI;
using TMPro;
using UnityEngine;

internal sealed class BattleResultPresentation
{
    const float Width = 1920f;
    const float Height = 824f;
    const float DropTime = .38f;
    const float MinimumImpactTime = 1.03f;
    const float TitleWidth = 780f;
    const float TitleBottom = 545f;
    const string Art = "FairyGUI/Victory/";
    const string Font = "Noto Sans SC Medium";

    static BattleResultPresentation active;

    readonly GComponent viewport = new GComponent { opaque = true, sortingOrder = 9500 };
    readonly GComponent layout = new GComponent();
    readonly List<NTexture> textures = new List<NTexture>();
    readonly GGraph shade;
    readonly GImage title;
    readonly GGraph shadow;
    readonly GGraph[] dust = new GGraph[8];
    readonly List<EngineerDrop> engineers = new List<EngineerDrop>();
    readonly Camera camera;
    readonly EngineerCameraFollow followCamera;
    Vector3 cameraOrigin;
    bool followWasEnabled;
    float previousTimeScale;
    bool frozen;
    readonly BattleDefeatReason defeatReason;
    BuildingHealth collapsedBase;
    Action releaseBattle;
    GComponent controls, rewardStrip, gold, diamond, doubleOffer;
    GTextField goldCount, diamondCount, doubleCaption;
    GameOverRewards rewards;
    float titleHeight;

    public static bool IsOpen => active != null;

    BattleResultPresentation(Texture2D titleArt, BattleDefeatReason reason = BattleDefeatReason.None)
    {
        defeatReason = reason;
        viewport.name = reason == BattleDefeatReason.None ? "VictoryResult" : "DefeatResult";
        var root = GRoot.inst;
        viewport.SetSize(root.width, root.height);
        viewport.AddRelation(root, RelationType.Size);
        shade = new GGraph { touchable = false, alpha = 0f };
        viewport.AddChild(shade);
        viewport.AddChild(layout);

        shadow = Ellipse(TitleWidth * .82f, 30, new Color(.06f, .04f, .025f, .68f));
        shadow.SetXY((Width - shadow.width) * .5f, TitleBottom - 15);
        shadow.alpha = 0;
        layout.AddChild(shadow);
        for (int i = 0; i < dust.Length; i++)
        {
            dust[i] = Ellipse(85 + i * 4, 32 + i * 3, new Color(.72f, .54f, .38f, .7f));
            dust[i].SetPivot(.5f, .5f, true);
            dust[i].visible = false;
            layout.AddChild(dust[i]);
        }

        titleHeight = TitleWidth * titleArt.height / titleArt.width;
        title = AddImage(layout, titleArt, (Width - TitleWidth) * .5f, -titleHeight, TitleWidth, titleHeight);
        title.SetPivot(.5f, 1f, false);
        layout.SetSize(Width, Height);
        Fit(null);
        Timers.inst.AddUpdate(Fit);
        root.AddChild(viewport);
        FairyGuiCameraVisibility.Refresh();

        camera = Camera.main;
        followCamera = camera != null ? camera.GetComponent<EngineerCameraFollow>() : null;
    }

    public static bool TryShowVictory(Action releaseBattle)
    {
        Close();
        var art = Resources.Load<Texture2D>(Art + "VictoryTitle");
        if (art == null) return false;

        var view = new BattleResultPresentation(art) { releaseBattle = releaseBattle };
        active = view;
        view.FreezeBattle();
        view.title.y = TitleBottom - view.titleHeight;
        view.shade.alpha = .85f;
        // 不播放砸落及倒地；战场随结算一起停住，Close 时统一恢复和清理。
        return true;
    }

    public static IEnumerator PlayDefeat(BattleDefeatReason reason, BuildingHealth focus, Action releaseBattle)
    {
        Close();
        var art = Resources.Load<Texture2D>("FairyGUI/Defeat/DefeatTitle");
        if (art == null) yield break;

        var view = new BattleResultPresentation(art, reason)
        {
            collapsedBase = reason == BattleDefeatReason.FriendlyMainBaseDestroyed ? focus : null,
            releaseBattle = releaseBattle
        };
        active = view;
        view.FreezeBattle();
        if (reason == BattleDefeatReason.AttackTimedOut)
        {
            view.AddTimeoutClock();
            if (focus != null && focus.isActiveAndEnabled)
                yield return view.PanToBase(focus.DefeatOrigin, -.48f);
            else
                yield return new WaitForSecondsRealtime(.22f);
        }
        else if (focus != null && focus.isActiveAndEnabled)
        {
            yield return view.PanToBase(focus.DefeatOrigin, .48f);
            yield return focus.PlayDefeatCollapse();
        }

        yield return view.RevealDefeat();
    }

    private void AddTimeoutClock()
    {
        var clock = new GComponent { name = "DefeatClock", touchable = false };
        clock.SetXY(800, 62);
        layout.AddChild(clock);
        AddImage(clock, Resources.Load<Texture2D>(Art + "RewardPlate"), 0, 0, 320, 72);
        AddText(clock, "00:00", 16, 0, 288, 72, 43);
    }

    private IEnumerator PanToBase(Vector3 position, float offset)
    {
        if (camera == null || followCamera == null || !camera.orthographic) yield break;

        Vector3 destination = new Vector3(position.x + camera.orthographicSize * camera.aspect * offset,
            position.y + camera.orthographicSize * .12f, cameraOrigin.z);
        for (float elapsed = 0; elapsed < .25f; elapsed += Time.unscaledDeltaTime)
        {
            float ease = Mathf.SmoothStep(0, 1, elapsed / .25f);
            followCamera.SetPresentationPosition(Vector3.Lerp(cameraOrigin, destination, ease));
            yield return null;
        }
        followCamera.SetPresentationPosition(destination);
    }

    private IEnumerator RevealDefeat()
    {
        float target = TitleBottom - titleHeight;
        title.alpha = 0;
        for (float elapsed = 0; elapsed < .28f; elapsed += Time.unscaledDeltaTime)
        {
            float ease = Mathf.SmoothStep(0, 1, elapsed / .28f);
            title.y = target - (1f - ease) * 35;
            title.alpha = ease;
            shadow.alpha = ease;
            shade.alpha = .85f * ease;
            yield return null;
        }
        title.y = target;
        title.alpha = shadow.alpha = 1;
        shade.alpha = .85f;
    }

    private void FreezeBattle()
    {
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0;
        frozen = true;
        if (camera != null) cameraOrigin = camera.transform.position;
        if (followCamera != null)
        {
            followWasEnabled = followCamera.enabled;
            followCamera.enabled = false;
        }
    }

    private void ResumeBattle()
    {
        if (!frozen) return;

        frozen = false;
        if (followCamera != null)
        {
            if (defeatReason != BattleDefeatReason.None)
                followCamera.SetPresentationPosition(cameraOrigin);
            else if (camera != null)
                camera.transform.position = cameraOrigin;
            followCamera.enabled = followWasEnabled;
        }
        else if (camera != null)
            camera.transform.position = cameraOrigin;
        Time.timeScale = previousTimeScale;
        foreach (var engineer in engineers)
            engineer.Restore();
    }

    private IEnumerator Drop()
    {
        float landed = TitleBottom - titleHeight;
        for (float elapsed = 0f; elapsed < DropTime; elapsed += Time.unscaledDeltaTime)
        {
            float phase = elapsed / DropTime;
            float falling = phase * phase * phase;
            title.y = Mathf.Lerp(-titleHeight - 12, landed, falling);
            shade.alpha = Mathf.Lerp(0f, .85f, phase);
            shadow.alpha = falling * .75f;
            yield return null;
        }
        title.y = landed;
        shade.alpha = .85f;
        shadow.alpha = 1;
    }

    private float Impact(Vector3 center)
    {
        float duration = MinimumImpactTime;
        foreach (var unit in UnityEngine.Object.FindObjectsByType<CharacterHealth>(FindObjectsSortMode.None))
            duration = Mathf.Max(duration, unit.PlayVictoryDrop(unit.transform.position.x < center.x ? -1 : 1));
        foreach (var engineer in UnityEngine.Object.FindObjectsByType<EngineerController>(FindObjectsSortMode.None))
            if (engineer.isActiveAndEnabled && engineer.GetComponent<CharacterHealth>() == null)
                engineers.Add(new EngineerDrop(engineer, center.x));

        var audio = Resources.Load<AudioClip>("FairyGUI/EngineerWeapons/StormOrbImpact");
        if (audio != null && AudioManager.Instance != null)
            AudioManager.Instance.PlayEffectClip(audio, 80, camera != null ? camera.transform : null, .75f, .7f);

        for (int i = 0; i < dust.Length; i++)
            dust[i].visible = true;
        return duration + .04f;
    }

    private IEnumerator PlayImpact(float duration)
    {
        float landed = TitleBottom - titleHeight;
        float shakeSize = camera != null ? camera.orthographicSize * .025f : 0f;
        for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            float bounce = Mathf.Clamp01(elapsed / .22f);
            title.y = landed - 18f * Mathf.Sin(bounce * Mathf.PI) * (1f - bounce);
            if (camera != null)
            {
                float shake = 1f - Mathf.Clamp01(elapsed / .19f);
                camera.transform.position = cameraOrigin + new Vector3(
                    Mathf.Sin(elapsed * 100f), Mathf.Cos(elapsed * 133f) * .65f) * (shake * shakeSize);
            }
            UpdateDust(elapsed);
            foreach (var engineer in engineers)
                engineer.Apply(elapsed);
            yield return null;
        }

        title.y = landed;
        UpdateDust(1f);
    }

    private void UpdateDust(float elapsed)
    {
        float progress = Mathf.Clamp01(elapsed / .48f);
        for (int i = 0; i < dust.Length; i++)
        {
            float direction = i < 4 ? -1f : 1f;
            int layer = i % 4;
            var cloud = dust[i];
            cloud.alpha = (1f - progress) * (.5f - layer * .045f);
            cloud.SetXY(Width * .5f + direction * (TitleWidth * .34f + (125f + layer * 32f) * progress),
                TitleBottom - layer * 9f - progress * (34 + layer * 8f));
            float scale = .35f + progress * (1f + layer * .12f);
            cloud.SetScale(scale, scale);
        }
    }

    public static void ShowSettlement(GameOverRewards result)
    {
        if (active != null) active.OpenSettlement(result);
    }

    private void OpenSettlement(GameOverRewards result)
    {
        rewards = result;
        var configuredFont = FairyGuiMenuServices.Ensure().Data?.fontAsset;
        if (configuredFont != null && !FontManager.sFontFactory.ContainsKey("CageFightMenuFont"))
            FontManager.RegisterFont(new TMPFont { name = "CageFightMenuFont", fontAsset = configuredFont,
                fontWeight = FontWeight.Bold }, Font);

        controls = new GComponent { alpha = 0f, touchable = false };
        controls.y = 12f;
        layout.AddChild(controls);

        if (defeatReason == BattleDefeatReason.None)
            AddVictoryRewards(result);
        else
            AddDefeatReason();

        AddButton(controls, "返回主菜单", 467, 676, 410, 88, null, () =>
        {
            var fsm = SceneFSM.Instance;
            if (fsm != null && !fsm.IsTransitioning) fsm.LoadState(GameState.Menu);
        });
        if (defeatReason == BattleDefeatReason.None)
        {
            var stage = SceneFSM.Instance?.CurrentStageConfig;
            bool releaseFinal = stage != null && StageProgression.IsReleaseFinalStage(stage.stageId);
            AddButton(controls, releaseFinal ? "章节已通关 · 返回选关" : "下一关", 905, 676, 548, 88,
                new Color(.48f, .92f, .87f), GameOverActionButton.TryStartNextStage);
        }
        else
        {
            AddButton(controls, "重试本关", 905, 676, 548, 88, new Color(1f, .45f, .43f),
                () => SceneFSM.Instance?.RestartCurrentStage());
        }
        GTween.To(0f, 1f, .18f).SetIgnoreEngineTimeScale(true).SetTarget(controls)
            .OnUpdate(tween =>
            {
                controls.alpha = tween.value.x;
                controls.y = 12f * (1f - tween.value.x);
            })
            .OnComplete(() => controls.touchable = true);
    }

    private void AddDefeatReason()
    {
        string cause = defeatReason == BattleDefeatReason.AttackTimedOut ? "进攻超时" : "我方大本营被摧毁";
        AddImage(controls, Resources.Load<Texture2D>(Art + "RewardPlate"), 595, 572, 730, 74);
        var label = AddText(controls, cause, 617, 572, 686, 74, 36);
        label.name = "DefeatReason";
    }

    private void AddVictoryRewards(GameOverRewards result)
    {
        rewardStrip = new GComponent { touchable = true };
        rewardStrip.SetXY(488, 573);
        rewardStrip.SetSize(944, 74);
        controls.AddChild(rewardStrip);
        AddImage(rewardStrip, Resources.Load<Texture2D>(Art + "RewardPlate"), 0, 0, 944, 74);
        gold = AddReward("Gold", 65, out goldCount);
        diamond = AddReward("Diamond", 375, out diamondCount);
        doubleOffer = AddButton(rewardStrip, "", 606, 8, 310, 58,
            new Color(1f, .88f, .59f), () => rewards?.TryDouble());
        doubleOffer.name = "DoubleVictoryReward";
        doubleCaption = doubleOffer.GetChild("Caption").asTextField;
        RefreshRewards(result);
        if (result != null && !string.IsNullOrEmpty(result.ChestKeyRewardLabel))
            AddText(controls, result.ChestKeyRewardLabel, 488, 646, 944, 28, 23).name = "ChestKeyVictoryReward";
    }

    public static void RefreshRewards(GameOverRewards source)
    {
        if (active == null || active.rewardStrip == null || active.rewards != source)
            return;

        long goldAmount = source != null ? source.GoldReward : 0;
        long diamondAmount = source != null ? source.DiamondReward : 0;
        bool showDoubleOffer = source != null && source.ShowDoubleOffer;
        bool canRequest = showDoubleOffer && source.CanRequestDouble;
        active.rewardStrip.visible = goldAmount > 0 || diamondAmount > 0;
        active.gold.visible = goldAmount > 0;
        active.diamond.visible = diamondAmount > 0;
        active.doubleOffer.visible = showDoubleOffer;
        active.doubleOffer.touchable = canRequest;
        active.doubleOffer.alpha = canRequest ? 1f : .7f;
        active.doubleCaption.text = showDoubleOffer ? source.DoubleCaption : string.Empty;
        active.goldCount.text = "+" + goldAmount.ToString("N0");
        active.diamondCount.text = "+" + diamondAmount.ToString("N0");
        float center = showDoubleOffer ? 306f : 472f;
        active.gold.x = center - (diamondAmount > 0 ? 250 : 125);
        active.diamond.x = center + (goldAmount > 0 ? 0 : -125);
    }

    private GComponent AddReward(string currency, float x, out GTextField label)
    {
        var group = new GComponent { touchable = false };
        group.SetXY(x, 7);
        group.SetSize(250, 60);
        rewardStrip.AddChild(group);
        AddImage(group, Resources.Load<Texture2D>(Art + currency), 12, 9, 44, 45);
        label = AddText(group, "", 65, 0, 154, 60, 32);
        return group;
    }

    private GComponent AddButton(GComponent parent, string caption, float x, float y, float w, float h,
        Color? tint, Action pressed)
    {
        var button = new GComponent { opaque = true };
        button.SetXY(x, y);
        button.SetSize(w, h);
        parent.AddChild(button);
        var image = AddImage(button, Resources.Load<Texture2D>(Art + "ActionPlate"), 0, 0, w, h);
        if (tint.HasValue && image != null)
            image.color = tint.Value;
        AddText(button, caption, 12, 1, w - 24, h - 2, h * .47f).name = "Caption";
        button.onClick.Add(() =>
        {
            if (GameOverManager.Instance != null) MenuClickFeedback.PlayUiClickSound(GameOverManager.Instance);
            pressed();
        });
        return button;
    }

    private GImage AddImage(GComponent parent, Texture2D art, float x, float y, float w, float h)
    {
        if (art == null) return null;

        var texture = new NTexture(art) { destroyMethod = DestroyMethod.None };
        textures.Add(texture);
        var image = new GImage { texture = texture, touchable = false };
        image.SetXY(x, y);
        image.SetSize(w, h);
        parent.AddChild(image);
        return image;
    }

    private static GTextField AddText(GComponent parent, string text, float x, float y, float w, float h, float fontSize)
    {
        var label = new GTextField { align = AlignType.Center, verticalAlign = VertAlignType.Middle,
            touchable = false, autoSize = AutoSizeType.Shrink };
        var format = label.textFormat;
        format.font = Font;
        format.size = Mathf.RoundToInt(fontSize);
        format.color = new Color(1f, .92f, .74f);
        label.textFormat = format;
        label.SetXY(x, y);
        label.SetSize(w, h);
        label.text = text;
        parent.AddChild(label);
        return label;
    }

    private static GGraph Ellipse(float w, float h, Color color)
    {
        var graph = new GGraph { touchable = false };
        graph.DrawEllipse(w, h, color);
        return graph;
    }

    Rect lastSafe;
    private void Fit(object unused)
    {
        Rect safe = FairyGuiViewport.RootSafe;
        if (safe != lastSafe)
        {
            lastSafe = safe;
            FairyGuiViewport.FitCentered(layout, safe);
        }
        if (shade.size != viewport.size)
            shade.DrawRect(viewport.width, viewport.height, 0, Color.clear, new Color(.055f, .045f, .035f, .24f));
    }

    public static void Close()
    {
        var view = active;
        active = null;
        if (view == null) return;

        view.ResumeBattle();
        if (view.collapsedBase != null)
            view.collapsedBase.RestoreDeathPose();
        view.releaseBattle?.Invoke();
        if (view.controls != null) GTween.Kill(view.controls);
        Timers.inst.Remove(view.Fit);
        view.viewport.Dispose();
        foreach (var texture in view.textures)
            texture.Dispose();
        FairyGuiCameraVisibility.Refresh();
    }

    sealed class EngineerDrop
    {
        readonly Transform target;
        readonly Vector3 start;
        readonly Quaternion rotation;
        readonly SpriteRenderer[] sprites;
        readonly Color[] colors;
        readonly int direction;

        public EngineerDrop(EngineerController engineer, float center)
        {
            target = engineer.transform;
            start = target.position;
            rotation = target.rotation;
            direction = start.x < center ? -1 : 1;
            sprites = engineer.GetComponentsInChildren<SpriteRenderer>();
            colors = new Color[sprites.Length];
            for (int i = 0; i < sprites.Length; i++) colors[i] = sprites[i].color;
        }

        public void Apply(float elapsed)
        {
            if (target == null) return;

            float time = Mathf.Clamp01(elapsed);
            target.position = start + CharacterHealth.DeathDropOffset(3.2f * direction, 6f, -14f, time);
            target.rotation = rotation * Quaternion.Euler(0, 0, direction * -180f * time);
            for (int i = 0; i < sprites.Length; i++)
            {
                if (sprites[i] == null) continue;
                Color baseColor = colors[i];
                sprites[i].color = Color.Lerp(baseColor,
                    new Color(baseColor.r * .4f, baseColor.g * .4f, baseColor.b * .4f, baseColor.a * .5f), time);
            }
        }

        public void Restore()
        {
            if (target == null) return;

            target.SetPositionAndRotation(start, rotation);
            for (int i = 0; i < sprites.Length; i++)
                if (sprites[i] != null) sprites[i].color = colors[i];
        }
    }
}

