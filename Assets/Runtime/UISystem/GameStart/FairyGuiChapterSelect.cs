using System;
using System.Collections;
using FairyGUI;

/// <summary>按章节目录与关卡 chapterId 绑定章节卡片、进度和关卡列表。</summary>
public sealed class FairyGuiChapterSelect : IDisposable
{
    readonly GComponent host, panel;
    readonly GButton entry, enter;
    readonly GButton[] cards=new GButton[3];
    readonly float[] cardOrigins = new float[3];
    readonly GTextField[] counts=new GTextField[3];
    readonly GTextField heading,status;
    readonly Action enterFirst;
    readonly string[] titles={"地底矿洞","森林草地","歪钟商街"};
    readonly string[] numbers={"第一章","第二章","第三章"};
    StageConfigLoader loader;
    int selected, page;
    float nextProgressRefresh;
    readonly GObject[] routeControls=new GObject[6];
    readonly bool[] routeVisibility=new bool[6];
    readonly FairyGuiRouteMotion motion = new FairyGuiRouteMotion();
    bool routeSuppressed;
    [ResourceKey(typeof(UnityEngine.Sprite))]
    const string CityCoverKey = "ClockMarketChapter";
    NTexture cityArtwork;
    bool cityArtworkLoading;
    float cityRetryAt;
    public bool IsOpen=>!panel.isDisposed&&panel.visible;
    public FairyGuiChapterSelect(GComponent host,Action enterFirst)
    {
        this.host=host;this.enterFirst=enterFirst;
        entry=host.GetChild("ChooseChapter")?.asButton;
        panel=UIPackage.CreateObject("StageSelect","ChapterSelection")?.asCom;
        if(entry==null||panel==null)throw new InvalidOperationException("请重新发布包含章节页面的 StageSelect 包。");
        routeControls[0]=host.GetChild("DetailPanel");
        routeControls[1]=host.GetChild("Back");
        routeControls[2]=host.GetChild("ModeButton");
        routeControls[3]=entry;
        routeControls[4]=host.GetChild("Map");
        routeControls[5]=host.GetChild("StageTrack");
        panel.name="ChapterSelection";panel.visible=false;host.AddChild(panel);
        entry.onClick.Add(Open);panel.GetChild("CloseChapters").onClick.Add(Close);
        for(int i=0;i<3;i++)
        {
            int index=i;cards[i]=panel.GetChild("Chapter"+(i+1)).asButton;
            cardOrigins[i]=cards[i].x;
            cards[i].GetChild("Name").text=numbers[i]+" "+titles[i];
            cards[i].GetController("Locked").selectedIndex=i==0?0:1;
            counts[i]=cards[i].GetChild("Progress").asTextField;
            counts[i].autoSize=cards[i].GetChild("Name").asTextField.autoSize=AutoSizeType.Shrink;
            UIClickFeedback.SetCue(cards[i], ClickCue.Stage);
            cards[i].onClick.Add(()=>Select(page * 3 + index));
        }
        heading=panel.GetChild("SelectedChapter").asTextField;status=panel.GetChild("ChapterStatus").asTextField;
        heading.autoSize=status.autoSize=AutoSizeType.Shrink;
        heading.singleLine=status.singleLine=false;
        status.y=565;
        status.height=75;
        enter=panel.GetChild("EnterChapter").asButton;enter.onClick.Add(Enter);
        panel.opaque = true;
        panel.GetChild("PreviousChapters")?.Dispose();
        panel.GetChild("NextChapters")?.Dispose();
        if (panel.GetChild("Scroll") is GImage scroll)
            FairyGuiBookSwipe.Bind(panel, scroll, scroll.texture, CanTurn, Turn, () => IsOpen);
        Select(0);
    }
    public void Update(StageConfigLoader value)
    {
        bool changed = loader != value;
        loader = value;
        if (!IsOpen) return;
        if (!changed && UnityEngine.Time.unscaledTime < nextProgressRefresh) return;
        nextProgressRefresh = UnityEngine.Time.unscaledTime + .25f;
        FairyGuiStageSelectBridge.FitViewportBackground(panel);
        int chapters=loader!=null?loader.ChapterCount:2;
        int onPage = UnityEngine.Mathf.Clamp(chapters - page * 3, 1, 3);
        float offset = GlobalRuleManager.IsMasterMode ? 0 : (cardOrigins[2] - cardOrigins[onPage - 1]) * .5f;
        for(int i=0;i<3;i++)
        {
            int chapter=page*3+i+1,total=0,cleared=0;
            if(loader!=null) foreach(var config in loader.AllConfigs)
            {
                if(UnityEngine.Mathf.Max(1,config.chapterId)!=chapter || !StageProgression.IsPlayableStage(config.stageId))continue;
                total++;
                if(UserGlobalInfo.Instance!=null&&UserGlobalInfo.Instance.IsStageCleared(config.stageId,GlobalRuleManager.IsMasterMode))cleared++;
            }
            cards[i].visible=chapter<=chapters;
            cards[i].x=cardOrigins[i]+offset;
            if (cards[i].GetChild("Artwork") is GLoader artwork)
                SetArtwork(artwork, chapter, false);
            cards[i].GetChild("Name").text=Title(chapter-1);
            cards[i].GetController("Locked").selectedIndex=total>0 && ChapterUnlocked(chapter)?0:1;
            cards[i].GetController("Selected").selectedIndex=selected==chapter-1?1:0;
            counts[i].text=total>0?$"{cleared} / {total}":"暂无关卡";
        }
        bool available=false;
        if(loader!=null)foreach(var config in loader.AllConfigs)
            if(UnityEngine.Mathf.Max(1,config.chapterId)==selected+1){available=true;break;}
        bool locked = available && !ChapterUnlocked(selected+1);
        if (available && LocalContentPreview.Active) status.text="测试预览（不存档）";
        else if (locked) status.text=selected+1==StageProgression.CityChapter
            ? "普通模式通关前两章\n全部关卡后开放"
            : $"通关第一章普通模式\n第{StageProgression.CatUnlockStage}关后开放";
        else if (available && selected+1==StageProgression.CatChapter) status.text="猫族战役已开放";
        else status.text=available?"已开放":"暂无关卡";
        available &= !locked;
        enter.touchable=available;enter.alpha=available?1:.4f;
    }

    bool CanTurn(int delta)
    {
        int target = page + delta;
        return target >= 0 && target * 3 < (loader?.ChapterCount ?? 2);
    }

    static bool ChapterUnlocked(int chapter) => LocalContentPreview.Active ||
        StageProgression.IsChapterOpen(UserGlobalInfo.Instance, chapter);
    string Title(int index)=>index<numbers.Length?numbers[index]+" "+titles[index]:"第"+(index+1)+"章";
    void Turn(int delta)
    {
        int pages=((loader!=null?loader.ChapterCount:2)+2)/3;
        page=UnityEngine.Mathf.Clamp(page+delta,0,pages-1);Select(page*3);
    }

    public void Open()
    {
        if(!routeSuppressed)
        {
            for(int i=0;i<routeControls.Length;i++)
                if(routeControls[i]!=null&&!routeControls[i].isDisposed)
                {routeVisibility[i]=routeControls[i].visible;routeControls[i].visible=false;}
            routeSuppressed=true;
        }
        panel.visible=true;host.SetChildIndex(panel,host.numChildren-1);page=(loader!=null?loader.CurrentChapter-1:0)/3;Select(loader!=null?loader.CurrentChapter-1:0);
        if (!GlobalRuleManager.IsMasterMode) motion.Chapters(panel, cards);
    }
    public void Close()
    {
        bool live = FairyGuiMotion.IsAlive(panel);
        motion.Reset(live);
        if (live) panel.visible=false;
        if(!routeSuppressed)return;
        for(int i=0;i<routeControls.Length;i++)
            if(FairyGuiMotion.IsAlive(routeControls[i]))routeControls[i].visible=routeVisibility[i];
        routeSuppressed=false;
    }
    void Select(int index)
    {
        selected=index;heading.text=Title(index).Replace(' ', '\n');
        if (panel.GetChild("SelectedArtwork") is GLoader artwork)
            SetArtwork(artwork, index + 1, true);
        nextProgressRefresh = 0f;
        Update(loader);
    }
    void Enter()
    {
        if(loader==null)return;
        bool available=false;
        foreach(var config in loader.AllConfigs)if(UnityEngine.Mathf.Max(1,config.chapterId)==selected+1){available=true;break;}
        if(!available || !ChapterUnlocked(selected+1))return;
        loader.SelectChapter(selected+1);Close();enterFirst();
    }
    void SetArtwork(GLoader artwork, int chapter, bool detail)
    {
        if (chapter == StageProgression.CityChapter)
        {
            if (cityArtwork == null && !cityArtworkLoading &&
                UnityEngine.Time.unscaledTime >= cityRetryAt && ResourceManager.Instance)
            {
                cityArtworkLoading = true;
                var resources = ResourceManager.Instance;
                resources.StartCoroutine(LoadCityArtwork(resources));
            }
            if (artwork.texture != cityArtwork) artwork.texture = cityArtwork;
            return;
        }

        artwork.url = chapter switch
        {
            1 => detail ? "ui://cgstage1chminedetail" : "ui://cgstage1chminecard",
            2 => detail ? "ui://cgstage1chgrassdetail" : "ui://cgstage1chgrasscard",
            _ => null
        };
    }

    IEnumerator LoadCityArtwork(ResourceManager resources)
    {
        yield return resources.LoadPresentationSprite(CityCoverKey);
        cityArtworkLoading = false;
        cityRetryAt = UnityEngine.Time.unscaledTime + 5f;
        if (!resources || panel.isDisposed) yield break;
        var sprite = resources.GetSprite(CityCoverKey);
        if (!sprite) yield break;
        var rect = sprite.rect;
        rect.y = sprite.texture.height - rect.yMax;
        cityArtwork = new NTexture(sprite.texture, rect) { destroyMethod = DestroyMethod.None };
        nextProgressRefresh = 0f;
        if (!IsOpen) yield break;
        if (selected + 1 == StageProgression.CityChapter && panel.GetChild("SelectedArtwork") is GLoader detail)
            SetArtwork(detail, StageProgression.CityChapter, true);
        Update(loader);
    }

    public void Dispose(){Close();if(!entry.isDisposed)entry.onClick.Remove(Open);panel.Dispose();cityArtwork?.Dispose();}
}
