using System;
using System.Collections;
using System.Collections.Generic;
using FairyGUI;
using FairyGUI.Utils;
using UnityEngine;

/// <summary>将注册表里的每个种族对应到一张可横向滑动的旗帜卡。</summary>
internal sealed class FairyGuiRaceRoster
{
    const string BoardKey = "Race Banner Board Four";
    const string BannerKey = "Race Banner Cloth";
    const float CardStride = 372f;
    const float CardScale = .78f;
    const float TrackWidth = 1260f;
    const float TrackHeight = 518f;

    readonly GComponent track;
    readonly GLoader boardArt;
    readonly GObject previous, next;
    readonly GTextField story;
    readonly Func<Sprite, NTexture> texture;
    readonly Action<string> select;
    readonly FairyGuiLoadoutMotion motion;
    readonly List<(RaceDefinition Race, GButton Button, GLoader Banner)> cards = new();

    public FairyGuiRaceRoster(GComponent page, Func<Sprite, NTexture> texture, Action<string> select,
        FairyGuiLoadoutMotion motion = null)
    {
        this.motion = motion;
        this.texture = texture;
        this.select = select;
        var authoredTrack = page.GetChild("RaceRoster")?.asCom;
        if (authoredTrack?.scrollPane != null)
        {
            track = authoredTrack;
        }
        else
        {
            // 已发布的 MenuPanels 可能仍带独立旗帜和固定按钮。
            foreach (string name in new[] { "RaceOption1", "RaceOption2", "RaceOption3", "RaceOption4", "RaceLocked",
                "MysteryShadow", "MysteryMedallion", "MysteryInset", "Question", "LockedPlate", "LockedLabel" })
                page.GetChild(name)?.Dispose();
            var board = page.GetChild("RaceBoard");
            board.visible = false;
            boardArt = MakeLoader("RaceBoardArt", board.x, board.y, board.width, board.height);
            page.AddChildAt(boardArt, page.GetChildIndex(board) + 1);

            track = new HorizontalTrack { name = "RaceRoster", opaque = true };
            track.SetXY(330f, 158f);
            track.SetSize(TrackWidth, TrackHeight);
            page.AddChildAt(track, page.GetChildIndex(page.GetChild("CloseButton")));
        }

        track.scrollPane.mouseWheelEnabled = true;
        track.scrollPane.scrollStep = CardStride;
        previous = AddNavigation(page, "RacePrevious", "ui://cgpanl01lr_btn3", 262f, -1);
        next = AddNavigation(page, "RaceNext", "ui://cgpanl01lr_btn4", 1600f, 1);
        track.scrollPane.onScroll.Add(UpdateNavigation);
        UpdateNavigation();

        story = page.GetChild("RaceStory")?.asTextField;
        if (story == null)
        {
            var heading = page.GetChild("Heading").asTextField.textFormat;
            story = new GTextField
            {
                name = "RaceStory", touchable = false, autoSize = AutoSizeType.None,
                align = AlignType.Center, verticalAlign = VertAlignType.Middle
            };
            story.textFormat = new TextFormat { font = heading.font, color = heading.color, size = 27, align = AlignType.Center };
            story.SetXY(420f, 688f);
            story.SetSize(1080f, 47f);
            page.AddChild(story);
        }
    }

    public IEnumerator PreloadArt(ResourceManager resources)
    {
        if (boardArt != null) yield return resources.LoadPresentationSprite(BoardKey);
        yield return resources.LoadPresentationSprite(BannerKey);
        foreach (var race in resources.RaceDefinitions)
            if (race && LegacyPortrait(race.Id) == null)
                yield return resources.LoadPresentationSprite(race.IconKey);
    }

    public void Refresh(ResourceManager resources, UserGlobalInfo info, string viewedRaceId, bool ready)
    {
        if (cards.Count == 0) AddCards(resources.RaceDefinitions);
        if (boardArt != null) SetTexture(boardArt, texture(resources.GetSprite(BoardKey)));
        var banner = texture(resources.GetSprite(BannerKey));
        string descriptionRaceId = viewedRaceId ?? info.SelectedRaceId;
        string description = string.Empty;
        foreach (var item in cards)
        {
            var race = item.Race;
            var card = item.Button;
            var icon = card.GetChild("icon").asLoader;
            if (LegacyPortrait(race.Id) == null)
                SetTexture(icon, texture(resources.GetSprite(race.IconKey)));
            SetTexture(item.Banner, banner);
            card.touchable = ready && icon.texture != null;
            bool unlocked = info.CanSelectRace(race.Id);
            icon.alpha = unlocked || race.PreviewOnly ? 1f : .55f;

            var choose = card.GetChild("Choose").asTextField;
            choose.text = race.PreviewOnly ? $"{race.UnlockDiamondPrice} 钻石解锁\n（暂不能获取）"
                : unlocked ? "选择" : $"累计观看广告\n{info.RewardedVideoCompletedCount}/{UserGlobalInfo.CatRaceVideoGoal} 次解锁";
            card.GetController("Equipped").selectedIndex = !race.PreviewOnly && info.SelectedRaceId == race.Id ? 1 : 0;
            if (descriptionRaceId == race.Id) description = race.Description ?? string.Empty;
        }
        // Engineers are equipped separately and do not identify the building roster.
        string deployed = info.SelectedRaceId switch { "Cat" => "猫族", "mouse_race_1" => "鼠族", _ => null };
        story.text = deployed == null || descriptionRaceId != info.SelectedRaceId
            ? description : $"{description}　出战：{deployed}（建筑和兵种随种族切换，工程师独立）";
    }

    void AddCards(IReadOnlyList<RaceDefinition> definitions)
    {
        foreach (var race in definitions)
        {
            if (!race || string.IsNullOrWhiteSpace(race.Id)) continue;
            var button = UIPackage.CreateObject("MenuPanels", "RaceBannerOption")?.asButton;
            if (button == null) break;

            var tile = new GComponent { name = $"RaceTile_{race.Id}" };
            tile.SetXY(cards.Count * CardStride, 0);
            tile.SetSize(CardStride, TrackHeight);
            track.AddChild(tile);

            var banner = MakeLoader("Banner", 15f, 0f, 342f, 508f);
            banner.color = race.BannerTint;
            tile.AddChild(banner);

            button.name = "Choice";
            button.SetPivot(0f, 0f);
            button.SetScale(CardScale, CardScale);
            button.SetXY((CardStride - button.width * CardScale) * .5f, 56f);
            button.touchable = false;
            button.GetChild("Choose").asTextField.autoSize = AutoSizeType.Shrink;
            string icon = LegacyPortrait(race.Id);
            if (icon != null) button.icon = icon;
            string id = race.Id;
            button.onClick.Add(() =>
            {
                var user = UserGlobalInfo.Instance;
                string before = user?.SelectedRaceId;
                select(id);
                if (user && before != id && user.SelectedRaceId == id) motion?.Selected(button);
            });
            tile.AddChild(button);
            cards.Add((race, button, banner));
        }
        track.EnsureBoundsCorrect();
        UpdateNavigation();
    }

    GObject AddNavigation(GComponent page, string name, string url, float x, int direction)
    {
        var button = page.GetChild(name);
        if (button == null)
        {
            button = UIPackage.CreateObjectFromURL(url);
            if (button == null) return null;
            button.name = name;
            button.SetXY(x, 360f);
            button.SetScale(.8f, .8f);
            page.AddChild(button);
        }
        button.onClick.Add(() => track.scrollPane.SetPosX(track.scrollPane.posX + CardStride * direction, true));
        return button;
    }

    void UpdateNavigation()
    {
        var pane = track.scrollPane;
        bool scrollable = pane.contentWidth > pane.viewWidth;
        UpdateArrow(previous, scrollable, pane.posX > .5f);
        UpdateArrow(next, scrollable, !pane.isRightMost);
    }

    static void UpdateArrow(GObject arrow, bool visible, bool enabled)
    {
        if (arrow == null) return;
        arrow.visible = visible;
        arrow.touchable = visible && enabled;
        arrow.alpha = enabled ? 1f : .35f;
    }

    static GLoader MakeLoader(string name, float x, float y, float width, float height)
    {
        var loader = new GLoader { name = name, fill = FillType.ScaleFree, touchable = false };
        loader.SetXY(x, y);
        loader.SetSize(width, height);
        return loader;
    }

    static void SetTexture(GLoader loader, NTexture art)
    {
        if (loader.texture != art) loader.texture = art;
        loader.visible = art != null;
    }

    static string LegacyPortrait(string raceId) => raceId switch
    {
        "mouse_race_1" => "ui://cgpanl01lr_sprite003",
        "Cat" => "ui://cgpanl01lr_sprite001",
        _ => null
    };

    sealed class HorizontalTrack : GComponent
    {
        public HorizontalTrack()
        {
            // FairyGUI ScrollPane 配置依次为方向、滚动条、标志、边距和四个空资源引用。
            SetupScroll(new ByteBuffer(new byte[]
            {
                (byte)ScrollType.Horizontal, (byte)ScrollBarDisplayType.Hidden,
                0, 0, 0, 16, 0,
                255, 254, 255, 254, 255, 254, 255, 254
            }));
        }
    }
}
