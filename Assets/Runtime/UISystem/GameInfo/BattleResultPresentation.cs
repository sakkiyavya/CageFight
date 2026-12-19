using System;
using System.Collections;
using System.Collections.Generic;
using FairyGUI;
using TMPro;
using UnityEngine;

internal sealed partial class BattleResultPresentation : FairyGuiPanelEffects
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
    GComponent controls, doubleOffer;
    GImage offerPlate, claimedPlate;
    GGraph playIcon, claimedTick;
    GTextField goldCount, diamondCount, doubleCaption;
    GameOverRewards rewards;
    BattleRecordingShare recording;
    VictoryKeyDrop keyDrop;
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
        view.RevealVictory();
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
        if (active != this) yield break;
        var clock = layout.GetChild("DefeatClock");
        Animate(.52f, p =>
        {
            float fall = Mathf.Pow(1 - p, 3);
            title.y = TitleBottom - titleHeight - 610 * fall;
            title.rotation = -9 * fall;
            shadow.alpha = 1 - fall;
            shade.alpha = .85f * (1 - fall);
            if (clock != null) clock.alpha = Mathf.Clamp01(1 - p * 3);
        });
        Landing(false, .46f);
        yield return new WaitForSecondsRealtime(.63f);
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
        if (controls != null) return;
        rewards = result;
        var configuredFont = FairyGuiMenuServices.Ensure().Data?.fontAsset;
        if (configuredFont != null && !FontManager.sFontFactory.ContainsKey("CageFightMenuFont"))
            FontManager.RegisterFont(new TMPFont { name = "CageFightMenuFont", fontAsset = configuredFont,
                fontWeight = FontWeight.Bold }, Font);

        controls = new GComponent { touchable = false };
        layout.AddChild(controls);

        if (defeatReason == BattleDefeatReason.None)
            AddVictoryRewards(result);
        else
            AddDefeatReason();

        var player = UserGlobalInfo.Instance;
        var stage = SceneFSM.Instance?.CurrentStageConfig;
        if (player && stage && stage.stageId >= 1 && stage.stageId <= 8 &&
            !GlobalRuleManager.IsMasterMode && !player.Learned(Lesson.Skip))
        {
            bool defeat = defeatReason != BattleDefeatReason.None;
            Lesson lesson = defeat ? Lesson.Defeat : Lesson.Rewards;
            if (!player.Learned(lesson) && (defeat || (stage.stageId == 1 && result && !result.FirstClearAlreadyClaimed)))
            {
                string tip = defeat ? (defeatReason == BattleDefeatReason.AttackTimedOut ?
                    "博士：时间不够？早点换上高阶兵，集中攻破敌营！" :
                    "博士：实验失败也是实验的一部分。下次用哨塔掩护兵营，靠近受损建筑就能维修。") :
                    "博士：金条能强化兵营，钻石能招募新兵。回主菜单看看吧！";
                AddImage(controls, Resources.Load<Texture2D>(Art + "RewardPlate"), 408, 484, 1104, 64);
                AddText(controls,tip,425,484,1070,64,26).name = "SettlementLesson";
                player.Learn(lesson);
            }
        }

        var back = AddButton(controls, "返回主菜单", 467, 676, 410, 88, null, () =>
        {
            var fsm = SceneFSM.Instance;
            if (fsm != null && !fsm.IsTransitioning) fsm.LoadState(GameState.Menu);
        }, cue: ClickCue.Back);
        if (defeatReason == BattleDefeatReason.None)
        {
            bool releaseFinal = stage != null && StageProgression.IsReleaseFinalStage(stage.stageId);
            primary = AddButton(controls, releaseFinal ? "章节已通关 · 返回选关" : "下一关", 905, 676, 548, 88,
                new Color(.48f, .92f, .87f), GameOverActionButton.TryStartNextStage,
                cue: releaseFinal ? ClickCue.Back : ClickCue.Start);
        }
        else
        {
            primary = AddButton(controls, "重试本关", 905, 676, 548, 88, new Color(1f, .45f, .43f),
                () => SceneFSM.Instance?.RestartCurrentStage(), cue: ClickCue.Start);
        }
        // Only a mounted settlement takes ownership. Stage one's first win goes straight
        // to the menu reward panel, even when the victory animation was already visible.
        long recordingId = DouyinBattleRecorder.CurrentId;
        if (recordingId != 0)
        {
            recording = new BattleRecordingShare(recordingId);
            // Center all three plates before the entrance animation. The 28-unit gaps
            // and fixed positions keep the primary action rightmost during generation.
            back.x = 286;
            primary.x = 1086;
            recordingButton = AddButton(controls, "", 724, 676, 334, 88,
                new Color(.78f, .86f, 1f), null, 36);
            var caption = recordingButton.GetChild("Caption").asTextField;
            caption.singleLine = true;
            recording.Bind(recordingButton, caption);
        }
        // The previous share can still be closing after a fast restart without a new clip.
        if (doubleOffer != null) DouyinBattleRecorder.Changed += RefreshShareLock;
        EnterControls(back);
    }

    private void RefreshShareLock() => RefreshRewards(rewards);

    private void AddDefeatReason()
    {
        string cause = defeatReason == BattleDefeatReason.AttackTimedOut ? "进攻超时" : "我方大本营被摧毁";
        var ink = Resources.Load<Texture2D>("FairyGUI/BattleOpening/Ink");
        if (ink != null)
        {
            var sheet = new NTexture(ink) { destroyMethod = DestroyMethod.None };
            var stroke = new NTexture(sheet, new Rect(0, 518, 1024, 138), false);
            textures.Add(stroke);
            textures.Add(sheet);
            controls.AddChild(new GImage { texture = stroke, touchable = false,
                xy = new Vector2(600, 561), size = new Vector2(720, 96) });
        }
        else AddImage(controls, Resources.Load<Texture2D>(Art + "RewardPlate"), 595, 572, 730, 74);
        var label = AddText(controls, cause, 617, 572, 686, 74, 36);
        label.name = "DefeatReason";
    }

    private void AddVictoryRewards(GameOverRewards result)
    {
        if (result == null) return;
        var wood = Resources.Load<Texture2D>(Art + "ActionPlate");
        bool hasGold = result.GoldReward > 0, hasDiamond = result.DiamondReward > 0;
        bool brass = result.BrassKeyReward > 0, crystal = result.CrystalKeyReward > 0;
        int keys = (brass ? 1 : 0) + (crystal ? 1 : 0);
        bool currency = hasGold || hasDiamond;
        if (!currency && keys == 0)
        {
            if (result.FirstClearAlreadyClaimed)
            {
                AddImage(controls, wood, 719, 569, 482, 78);
                AddText(controls, "首通奖励已领取", 719, 569, 482, 78, 31).name = "FirstClearAlreadyClaimed";
            }
            return;
        }

        // Keep the ad offer separate from the key slots. Only currencies can double.
        var strip = new GComponent { name = "VictoryRewards" };
        float plateWidth = currency ? 624 : 206 + 72 * keys;
        float stripWidth = currency ? 986 : plateWidth;
        strip.SetXY((Width - stripWidth) / 2, 562);
        strip.SetSize(stripWidth, 92);
        controls.AddChild(strip);
        AddImage(strip, wood, 0, 0, plateWidth, 92);
        float start = keys == 0 ? 222 : 164;
        AddText(strip, "本局奖励", 32, 0, start - 42, 92, keys == 0 ? 32 : 27).color = new Color32(252, 213, 145, 255);
        AddDivider(strip, start);
        float end = plateWidth - (currency ? 36 : 42) - 72 * keys;
        if (currency)
        {
            float cell = (end - start) / (hasGold && hasDiamond ? 2 : 1);
            if (hasGold && hasDiamond) AddDivider(strip, start + cell);
            if (hasGold)
                goldCount = AddReward(strip, "Gold", start, cell, new Color32(255, 223, 138, 255));
            if (hasDiamond)
                diamondCount = AddReward(strip, "Diamond", end - cell, cell, new Color32(190, 239, 255, 255));
        }
        if (keys > 0)
        {
            if (currency) AddDivider(strip, end - 5);
            brassIcon = brass ? AddKey(strip, "BrassKey", end + 38) : null;
            crystalIcon = crystal ? AddKey(strip, "CrystalKey", end + 38 + (brass ? 72 : 0)) : null;
        }
        if (!currency) return;

        doubleOffer = AddButton(strip, "", 646, 0, 340, 92, null, () => rewards?.TryDouble(), 38);
        doubleOffer.name = "DoubleVictoryReward";
        doubleCaption = doubleOffer.GetChild("Caption").asTextField;
        doubleCaption.singleLine = true;
        doubleCaption.SetSize(226, 92);
        claimedPlate = doubleOffer.GetChild("Plate")?.asImage;
        if (claimedPlate != null) claimedPlate.color = new Color(.82f, .85f, .74f);
        // The recruit button artwork has transparent margins around its gold rim.
        offerPlate = AddImage(doubleOffer, Resources.Load<Texture2D>(Art + "DoubleOffer"), -19, -15, 362, 125);
        doubleOffer.SetChildIndex(doubleCaption, doubleOffer.numChildren - 1);
        playIcon = new GGraph { touchable = false };
        playIcon.DrawPolygon(24, 30, new[] { Vector2.zero, new Vector2(24, 15), new Vector2(0, 30) },
            new Color32(82, 36, 8, 255));
        playIcon.SetXY(52, 31);
        doubleOffer.AddChild(playIcon);
        claimedTick = new GGraph { touchable = false };
        claimedTick.DrawPolygon(35, 28, new[] { new Vector2(0, 13), new Vector2(5, 8), new Vector2(14, 16),
            new Vector2(30, 0), new Vector2(35, 5), new Vector2(14, 28) }, new Color32(255, 206, 103, 255));
        claimedTick.SetXY(49, 32);
        doubleOffer.AddChild(claimedTick);
        RefreshRewards(result);
    }

    public static void RefreshRewards(GameOverRewards source)
    {
        if (active == null || active.doubleOffer == null || source == null || active.rewards != source)
            return;

        active.UpdateAmounts(source);
        bool ready = source.CanRequestDouble;
        active.doubleOffer.touchable = ready;
        active.doubleOffer.alpha = ready || source.Doubled ? 1f : .75f;
        bool showGold = !source.Doubled && active.offerPlate != null;
        if (active.claimedPlate != null) active.claimedPlate.visible = !showGold;
        if (active.offerPlate != null) active.offerPlate.visible = showGold;
        active.playIcon.visible = ready;
        active.claimedTick.visible = source.Doubled;
        active.SetLoading(source.DoublePending);
        active.doubleCaption.SetXY(ready || source.Doubled || source.DoublePending ? 80 : 57, 0);
        active.doubleCaption.color = showGold ? new Color32(76, 32, 5, 255) : new Color32(255, 220, 143, 255);
        active.doubleCaption.text = source.DoubleCaption;
    }

    private static void AddDivider(GComponent strip, float x)
    {
        var line = new GGraph { touchable = false };
        line.DrawRect(2, 42, 0, Color.clear, new Color32(182, 134, 79, 145));
        line.SetXY(x, 25);
        strip.AddChild(line);
        var stud = new GGraph { touchable = false };
        stud.DrawRect(9, 9, 0, Color.clear, new Color32(211, 164, 102, 255));
        stud.SetPivot(.5f, .5f, true);
        stud.SetXY(x + 1, 46);
        stud.rotation = 45;
        strip.AddChild(stud);
    }

    private GImage AddKey(GComponent strip, string name, float x)
    {
        var rim = Ellipse(62, 62, new Color32(144, 94, 59, 255));
        rim.SetXY(x - 31, 15);
        strip.AddChild(rim);
        var socket = Ellipse(58, 58, new Color32(33, 19, 18, 255));
        socket.SetXY(x - 29, 17);
        strip.AddChild(socket);
        var key = AddImage(strip, Resources.Load<Texture2D>(Art + name), x - 18, 17, 36, 58);
        if (key != null)
        {
            key.name = name;
            key.visible = false;
        }
        return key;
    }

    private GTextField AddReward(GComponent strip, string currency, float left, float cell, Color color)
    {
        bool gold = currency == "Gold";
        bool compact = cell < 165;
        float icon = gold ? 45 : compact ? 44 : 55;
        float width = Mathf.Min(cell - 14, icon + 103);
        float x = left + (cell - width) / 2;
        float height = gold ? 55 : compact ? 41 : 49;
        var picture = AddImage(strip, Resources.Load<Texture2D>(Art + currency), x, (92 - height) / 2, icon, height);
        if (picture != null) picture.name = currency;
        var label = AddText(strip, "", x + icon, 0, width - icon, 92, compact ? 32 : 38);
        label.name = currency + "Count";
        label.singleLine = true;
        label.color = color;
        return label;
    }

    private GComponent AddButton(GComponent parent, string caption, float x, float y, float w, float h,
        Color? tint, Action pressed, float? fontSize = null, ClickCue cue = ClickCue.Menu)
    {
        var button = new GComponent { opaque = true };
        button.SetXY(x, y);
        button.SetSize(w, h);
        parent.AddChild(button);
        var image = AddImage(button, Resources.Load<Texture2D>(Art + "ActionPlate"), 0, 0, w, h);
        if (image != null)
        {
            image.name = "Plate";
            if (tint.HasValue) image.color = tint.Value;
        }
        AddText(button, caption, 12, 1, w - 24, h - 2, fontSize ?? h * .47f).name = "Caption";
        UIClickFeedback.SetCue(button, cue);
        button.SetPivot(.5f, .5f);
        button.onTouchBegin.Add(context =>
        {
            context.CaptureTouch();
            button.SetScale(.94f, .94f);
        });
        button.onTouchEnd.Add(() => button.SetScale(1, 1));
        if (pressed != null) button.onClick.Add(() => pressed());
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
            keyDrop?.Fit(layout);
        }
        if (shade.size != viewport.size)
            shade.DrawRect(viewport.width, viewport.height, 0, Color.clear, new Color(.04f, .025f, .04f, .6f));
    }

    public static void Close()
    {
        var view = active;
        active = null;
        if (view == null) return;

        DouyinBattleRecorder.Changed -= view.RefreshShareLock;
        view.recording?.Dispose();
        GTween.Kill(view);
        if (view.controls != null) GTween.Kill(view.controls);
        view.keyDrop?.Dispose();
        view.ResumeBattle();
        if (view.collapsedBase != null)
            view.collapsedBase.RestoreDeathPose();
        view.releaseBattle?.Invoke();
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

