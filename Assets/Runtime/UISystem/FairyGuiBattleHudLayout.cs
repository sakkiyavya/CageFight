using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;

/// <summary>Uses published HUD positions for both art and native pointer targets.</summary>
public sealed class FairyGuiBattleHudLayout : IDisposable
{
    sealed class RectState
    {
        public RectTransform rect;
        public Vector2 min,max,pivot,size,pos;
        public Vector3 scale;
        public Quaternion rotation;
        public void Restore() { if(!rect)return; rect.anchorMin=min;rect.anchorMax=max;rect.pivot=pivot;rect.sizeDelta=size;rect.anchoredPosition=pos;rect.localScale=scale;rect.localRotation=rotation; }
    }
    sealed class Target { public RectTransform rect; public Rect design; }
    sealed class ButtonMotion
    {
        public GObject art;
        public BattleHudPointerTarget input;
        public bool held;
        public float releasedAt=-10;
    }
    readonly List<ButtonMotion> buttonMotions=new List<ButtonMotion>();
    float fanAmount,fanFrom,fanStarted=-10;
    bool FanVisible=>Expanded||fanAmount>.001f;
    readonly Transform root;
    readonly GComponent view;
    readonly List<Target> targets = new List<Target>();
    readonly List<RectState> saved = new List<RectState>();
    readonly List<BattleHudPointerTarget> inputs = new List<BattleHudPointerTarget>();
    readonly Dictionary<GObject,Rect> decorations = new Dictionary<GObject,Rect>();
    readonly Dictionary<GTextField,int> textSizes=new Dictionary<GTextField,int>();
    public float TextScale=>Fit(new Rect(0,0,1920,824)).width/1920f;
    readonly Dictionary<Behaviour,bool> disabled = new Dictionary<Behaviour,bool>();
    readonly Controller fan;
    readonly GameplaySpellBar spells;
    readonly StageGoalTracker goal;
    readonly float enteredAt;
    readonly Dictionary<int,NTexture> spellTextures = new Dictionary<int,NTexture>();
    readonly List<GGraph> masks = new List<GGraph>();
    readonly GComponent resourcePlate;
    readonly GObject resourceArtwork;
    readonly Rect resourceArtRect;
    readonly GImage upgradeArt,removeArt;
    float countdownAlpha = 1;
    readonly GTextField battleTimer;
    readonly GTextField[] cooldownLabels = new GTextField[3];
    readonly int[] displayedCooldowns = { int.MinValue, int.MinValue, int.MinValue };
    int displayedTimer = -1;
    public bool Expanded { get; private set; }
    public int BuildingPointer = int.MinValue, SpellPointer = int.MinValue;

    public FairyGuiBattleHudLayout(Transform root,GComponent view,FairyGuiBattleBridge.Item[] items)
    {
        this.root=root;this.view=view;enteredAt=Time.time;
        fan=view.GetController("BuildFan");
        battleTimer=view.GetChild("BattleTimer")?.asTextField;
        for (int i = 0; i < cooldownLabels.Length; i++)
        {
            var label = view.GetChild("CooldownText" + (i + 1))?.asTextField;
            cooldownLabels[i] = label;
            if (label == null) continue;
            label.sortingOrder = 1;
            label.touchable = false;
        }
        foreach(var item in items)
        {
            if(!Managed(item.relativePath))continue;
            var source=root.Find(item.relativePath) as RectTransform;
            var art=view.GetChild(item.target);
            if(source==null||art==null)continue;
            saved.Add(new RectState{rect=source,min=source.anchorMin,max=source.anchorMax,pivot=source.pivot,size=source.sizeDelta,pos=source.anchoredPosition,scale=source.localScale,rotation=source.localRotation});
            targets.Add(new Target{rect=source,design=new Rect(art.x,art.y,art.width,art.height)});
        }
        resourcePlate=view.GetChild("BG_25")?.asCom;
        foreach(var item in items)
        {
            if(item.relativePath=="Building/BuildUpgrade")upgradeArt=view.GetChild(item.target)?.asImage;
            if(item.relativePath=="Building/RemoveBuild")removeArt=view.GetChild(item.target)?.asImage;
        }
        resourceArtwork=resourcePlate?.GetChild("Artwork");
        if(resourceArtwork!=null)resourceArtRect=new Rect(resourceArtwork.x,resourceArtwork.y,resourceArtwork.width,resourceArtwork.height);
        foreach(string name in new[]{"FanPlate","BuildMain","SpellFrame1","SpellFrame2","SpellFrame3","BattleTimer","ResourceLabel1","ResourceLabel2","CooldownText1","CooldownText2","CooldownText3"})
        {
            var art=view.GetChild(name);
            if(art!=null)decorations.Add(art,new Rect(art.x,art.y,art.width,art.height));
            if(art is GTextField text)
            {
                var format=text.textFormat;textSizes[text]=format.size;
                // FairyGUI editor outlines are pixels; TMP's shader expects a
                // normalized SDF width. Passing 1/2 directly fills the glyphs.
                if(format.outline>0)
                {format.outline=Mathf.Clamp(format.outline/Mathf.Max(1,format.size),0,.12f);text.textFormat=format;}
            }
        }
        foreach(var triangle in root.GetComponentsInChildren<TriangleButton>(true))Disable(triangle);
        foreach(var edge in root.GetComponentsInChildren<EdgeSlotLayout>(true))Disable(edge);
        spells=root.GetComponentInChildren<GameplaySpellBar>(true);
        if(spells)spells.SetExternalLayout(true);
        goal=UnityEngine.Object.FindObjectOfType<StageGoalTracker>();
        if(goal&&goal.CountdownLabel)countdownAlpha=goal.CountdownLabel.canvasRenderer.GetAlpha();
        for(int i=0;i<3;i++)
        {
            var clip=new GComponent{name="SpellClip"+(i+1),touchable=false};clip.SetSize(1920,824);view.AddChild(clip);
            var mask=new GGraph{name="CircleMask",touchable=false};clip.AddChild(mask);masks.Add(mask);
            foreach(var item in items)
                if(item.relativePath=="Item/Magic"+(i+1)||item.relativePath=="Item/Magic"+(i+1)+"/CooldownMask")
                {
                    var image = view.GetChild(item.target);
                    if (image == null) continue;
                    clip.AddChild(image);
                    if (item.relativePath.EndsWith("/CooldownMask", StringComparison.Ordinal))
                        image.sortingOrder = 1;
                }
            clip.mask=mask.displayObject;
        }
        AddInput("BuildMain",decorationsRect("BuildMain"),null,null,false,true);
        AddInput("Camp",new Rect(1165,590,195,200),root.Find("Building/CampButton"),new[]{new Vector2(0,200),new Vector2(5,105),new Vector2(90,0),new Vector2(195,110),new Vector2(170,190)},false,false);
        AddInput("DarkCamp",new Rect(1260,525,190,185),root.Find("Building/DarkCampButton"),new[]{new Vector2(0,70),new Vector2(105,0),new Vector2(190,0),new Vector2(160,160),new Vector2(105,185)},false,false);
        AddInput("Tower",new Rect(1430,535,180,195),root.Find("Building/Tower"),new[]{new Vector2(30,0),new Vector2(100,35),new Vector2(180,120),new Vector2(65,195),new Vector2(0,155)},false,false);
        for(int i=0;i<3;i++)AddInput("Spell"+i,decorationsRect("SpellFrame"+(i+1)),root.Find("Item/Magic"+(i+1)),null,true,false);
        foreach(var input in inputs)
        {
            if(input.IsSpell)continue;
            GObject art=null;
            if(input.IsToggle)art=view.GetChild("BuildMain");
            else foreach(var item in items)
                if(root.Find(item.relativePath)==input.Source?.transform){art=view.GetChild(item.target);break;}
            if(art==null)continue;
            buttonMotions.Add(new ButtonMotion{art=art,input=input});
        }
        // The source sheet bakes a permanent gold selection into its middle sector.
        // Keep resting metal neutral without adding a selection outline.
        if(view.GetChild("FanPlate") is GImage plate)
        {var filter=new ColorFilter();filter.AdjustSaturation(-1);plate.filter=filter;}
        SetExpanded(false);
    }

    Rect decorationsRect(string name){foreach(var pair in decorations)if(pair.Key.name==name)return pair.Value;return new Rect();}
    void Disable(Behaviour component){disabled[component]=component.enabled;component.enabled=false;}
    static bool Managed(string path)=>path.StartsWith("Coins/",StringComparison.Ordinal)||path=="Building/CampButton"||path=="Building/DarkCampButton"||path=="Building/Tower"||path=="Building/BuildUpgrade"||path=="Building/RemoveBuild"||path=="Item/Magic1"||path=="Item/Magic2"||path=="Item/Magic3"||path.EndsWith("/CooldownMask",StringComparison.Ordinal);
    public bool Hidden(string path)
    {
        if(path.EndsWith("/Triangle1",StringComparison.Ordinal)||path.StartsWith("Test/",StringComparison.Ordinal))return true;
        if(path.StartsWith("Building/",StringComparison.Ordinal)&&path.Contains("/Image"))return true;
        if(path.StartsWith("Item/Magic",StringComparison.Ordinal)&&path.Contains("/Image"))return true;
        return !FanVisible&&(path=="Building/CampButton"||path=="Building/DarkCampButton"||path=="Building/Tower");
    }
    public bool ProxyOwns(string path)=>path=="Building/CampButton"||path=="Building/DarkCampButton"||path=="Building/Tower"||path.StartsWith("Item/Magic",StringComparison.Ordinal);
    public void Toggle(){if(BuildingPointer==int.MinValue)SetExpanded(!Expanded);}
    public void SetExpanded(bool expanded)
    {
        fanFrom=fanAmount;fanStarted=Time.unscaledTime;
        Expanded=expanded;
        if(fan!=null)fan.selectedIndex=FanVisible?1:0;
        foreach(var input in inputs)if(input.IsBuilding)input.gameObject.SetActive(expanded);
    }
    public void Press(BattleHudPointerTarget input)
    {foreach(var motion in buttonMotions)if(motion.input==input)motion.held=true;}
    public void ReleasePress(BattleHudPointerTarget input)
    {foreach(var motion in buttonMotions)if(motion.input==input&&motion.held){motion.held=false;motion.releasedAt=Time.unscaledTime;}}
    void AddInput(string name,Rect rect,Transform source,Vector2[] polygon,bool spell,bool toggle)
    {
        if(!toggle&&source==null)return;
        var host=new GameObject("BattleInput_"+name,typeof(RectTransform),typeof(Image),typeof(BattleHudPointerTarget));
        host.transform.SetParent(root,false);
        var input=host.GetComponent<BattleHudPointerTarget>();
        input.Owner=this;input.Source=source?source.gameObject:null;input.Design=rect;input.Polygon=polygon;input.IsSpell=spell;input.IsToggle=toggle;
        inputs.Add(input);
    }
    Rect Fit(Rect design)
    {
        Rect safe=Screen.safeArea;
        float sx=GRoot.inst.width/Screen.width,sy=GRoot.inst.height/Screen.height;
        var area=new Rect(safe.x*sx,(Screen.height-safe.yMax)*sy,safe.width*sx,safe.height*sy);
        float scale=Mathf.Min(area.width/1920,area.height/824);
        float x=design.x>960?area.xMax-(1920-design.x)*scale:area.x+design.x*scale;
        float y=design.y>412?area.yMax-(824-design.y)*scale:area.y+design.y*scale;
        if(design.x==840)x=area.center.x-design.width*scale*.5f;
        return new Rect(x,y,design.width*scale,design.height*scale);
    }
    static void SetNativeRect(RectTransform rect,Rect gui)
    {
        if(!rect||!(rect.parent is RectTransform parent))return;
        var canvas=rect.GetComponentInParent<Canvas>();
        var camera=canvas&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
        Vector2 screen=new Vector2(gui.center.x/GRoot.inst.width*Screen.width,Screen.height-gui.center.y/GRoot.inst.height*Screen.height);
        if(!RectTransformUtility.ScreenPointToWorldPointInRectangle(parent,screen,camera,out var world))return;
        Vector2 a=RectTransformUtility.WorldToScreenPoint(camera,parent.position);
        float ux=Vector2.Distance(a,RectTransformUtility.WorldToScreenPoint(camera,parent.TransformPoint(Vector3.right)));
        float uy=Vector2.Distance(a,RectTransformUtility.WorldToScreenPoint(camera,parent.TransformPoint(Vector3.up)));
        if(ux<.0001f||uy<.0001f)return;
        rect.pivot=new Vector2(.5f,.5f);rect.localScale=Vector3.one;rect.rotation=Quaternion.identity;
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,gui.width/GRoot.inst.width*Screen.width/ux);
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,gui.height/GRoot.inst.height*Screen.height/uy);
        rect.position=world;
    }
    public void Update(bool visible)
    {
        float t=Mathf.Clamp01((Time.unscaledTime-fanStarted)/(Expanded?.3f:.18f));
        float eased=1-Mathf.Pow(1-t,3);
        fanAmount=Mathf.Lerp(fanFrom,Expanded?1:0,eased);
        if(fan!=null)fan.selectedIndex=FanVisible?1:0;
        foreach(var target in targets)SetNativeRect(target.rect,Fit(target.design));
        foreach(var pair in decorations)
        {Rect r=Fit(pair.Value);pair.Key.SetXY(r.x,r.y);pair.Key.SetSize(r.width,r.height);}
        float textScale=TextScale;
        foreach(var pair in textSizes)
        {
            var format=pair.Key.textFormat;
            int size=Mathf.Max(1,Mathf.RoundToInt(pair.Value*textScale));
            if(format.size!=size){format.size=size;pair.Key.textFormat=format;}
        }
        for(int i=0;i<masks.Count;i++)
        {
            Rect r=Fit(decorationsRect("SpellFrame"+(i+1)));
            var mask=masks[i];mask.SetXY(r.x,r.y);
            if(mask.width!=r.width||mask.height!=r.height)mask.DrawEllipse(r.width,r.height,Color.white);
            mask.parent.SetSize(GRoot.inst.width,GRoot.inst.height);
            view.GetChild("SpellFrame"+(i+1)).visible=SpellTexture("Item/Magic"+(i+1))==null;
            var cooldown=cooldownLabels[i];
            if(cooldown!=null)
            {
                float remaining=spells?spells.RemainingCooldown(i):0;
                int seconds=remaining>.05f?Mathf.CeilToInt(remaining):0;
                if(seconds!=displayedCooldowns[i])
                {
                    displayedCooldowns[i]=seconds;
                    cooldown.text=seconds>0?seconds.ToString():"";
                }
            }
        }
        foreach(var input in inputs)
        {
            bool wanted=visible&&(!input.IsBuilding||Expanded);
            if(input.gameObject.activeSelf!=wanted)input.gameObject.SetActive(wanted);
            SetNativeRect((RectTransform)input.transform,Fit(input.Design));
        }
        if(battleTimer!=null)
        {
            float seconds=goal&&goal.HasCountdown?goal.RemainingSeconds:Time.time-enteredAt;
            int whole=Mathf.Max(0,Mathf.CeilToInt(seconds));
            if(whole!=displayedTimer)
            {
                displayedTimer=whole;
                battleTimer.text=$"{whole/60:00}:{whole%60:00}";
            }
        }
    }
    // Called after graphic mirroring, so presentation motion is never overwritten
    // by the legacy RectTransforms or applied to their drag/placement coordinates.
    public void Animate()
    {
        if(upgradeArt!=null&&BuildingUpgradeButton.Active)upgradeArt.color*=new Color(.65f,.92f,1f);
        if(removeArt!=null&&BuildingRemoveButton.Active)removeArt.color*=new Color(1f,.58f,.48f);
        if(resourcePlate!=null&&resourceArtwork!=null)
        {
            float sx=resourcePlate.width/resourcePlate.sourceWidth,sy=resourcePlate.height/resourcePlate.sourceHeight;
            resourceArtwork.SetXY(resourceArtRect.x*sx,resourceArtRect.y*sy);
            resourceArtwork.SetSize(resourceArtRect.width*sx,resourceArtRect.height*sy);
        }
        Vector2 origin=(Vector2)view.GetChild("BuildMain").position+view.GetChild("BuildMain").size*.5f;
        float openTime=Time.unscaledTime-fanStarted;
        var plate=view.GetChild("FanPlate");
        float plateSpread=.15f+.85f*(Expanded?Mathf.LerpUnclamped(fanFrom,1,Pop(openTime/.3f)):fanAmount);
        if(plate!=null){TransformArt(plate,origin,plateSpread,1);plate.alpha=fanAmount;}
        foreach(var motion in buttonMotions)
        {
            float release=Mathf.Clamp01((Time.unscaledTime-motion.releasedAt)/.22f);
            float pressScale=motion.held?.91f:1+Mathf.Sin(release*Mathf.PI*2)*.045f*(1-release);
            float reveal=1;
            if(!motion.input.IsToggle)
            {
                int index=buttonMotions.IndexOf(motion)-1;
                float stagger=Mathf.Clamp01((openTime-Mathf.Max(0,index)*.035f)/.25f);
                reveal=Expanded?1-Mathf.Pow(1-stagger,3):fanAmount;
                float spread=Expanded?.15f+.85f*Mathf.LerpUnclamped(fanFrom,1,Pop(stagger)):.15f+.85f*reveal;
                TransformArt(motion.art,origin,spread,pressScale);
                motion.art.alpha*=reveal;
            }
            else TransformArt(motion.art,origin,1,pressScale);
        }
    }
    static void TransformArt(GObject art,Vector2 origin,float spread,float localScale)
    {
        Vector2 center=(Vector2)art.position+art.size*.5f;
        Vector2 size=art.size*spread*localScale;
        center=origin+(center-origin)*spread;
        art.SetSize(size.x,size.y);art.SetXY(center.x-size.x*.5f,center.y-size.y*.5f);
    }
    static float Pop(float progress)
    {float t=Mathf.Clamp01(progress)-1;return 1+2.70158f*t*t*t+1.70158f*t*t;}
    public static bool TryGetSpellLayer(string path, out int slot, out bool isCooldownFill)
    {
        const string prefix = "Item/Magic";
        slot = -1;
        isCooldownFill = false;
        if (!path.StartsWith(prefix, StringComparison.Ordinal) || path.Length <= prefix.Length)
            return false;
        slot = path[prefix.Length] - '1';
        if (slot < 0 || slot > 2) return false;
        isCooldownFill = path.EndsWith("/CooldownMask", StringComparison.Ordinal);
        return path.Length == prefix.Length + 1 ||
            (isCooldownFill && path.Length == prefix.Length + 1 + "/CooldownMask".Length);
    }

    public Rect SpellIconRect(int slot, bool framed, float aspect)
    {
        Rect frame = Fit(decorationsRect("SpellFrame" + (slot + 1)));
        float diameter = Mathf.Min(frame.width, frame.height);
        // Framed atlas entries already include a ring. For raw sprites, fit the
        // entire rectangle inside the visible inner circle, including its corners.
        if (framed)
        {
            float size = diameter * .88f;
            return new Rect(frame.center - Vector2.one * (size * .5f), Vector2.one * size);
        }
        aspect = Mathf.Max(.01f, aspect);
        Vector2 scale = aspect >= 1f ? new Vector2(1f, 1f / aspect) : new Vector2(aspect, 1f);
        Vector2 fit = scale.normalized * (diameter * .78f);
        return new Rect(frame.center - fit * .5f, fit);
    }

    public NTexture SpellTexture(string path)
    {
        if (!TryGetSpellLayer(path, out int slot, out _)) return null;
        var loadout=FairyGuiMenuServices.Instance?.Loadout;
        if(slot<0||slot>2||loadout==null||!loadout.TryGetGameplaySpell(slot,out var definition))return null;
        string key=definition.IconKey;
        if(key==null||!key.StartsWith("Magic UI_",StringComparison.Ordinal)||!int.TryParse(key.Substring(9),out int index)||index<0||index>=35)return null;
        if(spellTextures.TryGetValue(index,out var cached))return cached;
        var package=UIPackage.GetByName("Battle");
        var item=package?.GetItem("designSpellAtlas");
        if(item==null)return null;
        package.GetItemAsset(item);
        var atlas=item.texture;
        if(atlas==null)return null;
        var rect=new Rect(15+(index%5)*201-atlas.offset.x,15+(index/5)*202-atlas.offset.y,190,190);
        var texture=new NTexture(atlas,rect,atlas.rotated){destroyMethod=DestroyMethod.None};
        spellTextures.Add(index,texture);return texture;
    }
    public void HideNative(){foreach(var input in inputs)if(input)input.GetComponent<Image>().canvasRenderer.SetAlpha(0);if(goal&&goal.CountdownLabel)goal.CountdownLabel.canvasRenderer.SetAlpha(0);}
    public void Dispose()
    {
        foreach(var input in inputs)if(input)UnityEngine.Object.Destroy(input.gameObject);
        foreach(var state in saved)state.Restore();
        foreach(var pair in disabled)if(pair.Key)pair.Key.enabled=pair.Value;
        if(spells)spells.SetExternalLayout(false);
        if(goal&&goal.CountdownLabel)goal.CountdownLabel.canvasRenderer.SetAlpha(countdownAlpha);
        foreach(var texture in spellTextures.Values)texture.Dispose();
        BuildingUpgradeButton.CloseAll();BuildingRemoveButton.CloseAll();
    }
}

/// <summary>Preserves native EventSystem capture and pointer IDs for the new hit shapes.</summary>
public sealed class BattleHudPointerTarget : MonoBehaviour,IPointerDownHandler,IPointerUpHandler,IDragHandler,IPointerClickHandler,ICanvasRaycastFilter
{
    public FairyGuiBattleHudLayout Owner;
    public GameObject Source;
    public Rect Design;
    public Vector2[] Polygon;
    public bool IsSpell,IsToggle;
    public bool IsBuilding=>!IsSpell&&!IsToggle;
    int pointer=int.MinValue;
    public bool IsRaycastLocationValid(Vector2 screenPoint,Camera eventCamera)
    {
        var rect=(RectTransform)transform;
        if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,screenPoint,eventCamera,out var point))return false;
        var bounds=rect.rect;
        Vector2 unit=new Vector2((point.x-bounds.xMin)/bounds.width,(bounds.yMax-point.y)/bounds.height);
        if(IsSpell)return (unit-new Vector2(.5f,.5f)).sqrMagnitude<=.25f;
        if(Polygon==null)return true;
        point=new Vector2(unit.x*Design.width,unit.y*Design.height);
        bool inside=false;
        for(int i=0,j=Polygon.Length-1;i<Polygon.Length;j=i++)
        {var a=Polygon[i];var b=Polygon[j];if((a.y>point.y)!=(b.y>point.y)&&point.x<(b.x-a.x)*(point.y-a.y)/(b.y-a.y)+a.x)inside=!inside;}
        return inside;
    }
    public void OnPointerDown(PointerEventData data)
    {
        if(pointer!=int.MinValue)return;
        if(IsToggle){pointer=data.pointerId;Owner.Press(this);return;}
        if(!Source||!Source.activeInHierarchy)return;
        if(IsBuilding&&Owner.BuildingPointer!=int.MinValue||IsSpell&&Owner.SpellPointer!=int.MinValue)return;
        pointer=data.pointerId;
        Owner.Press(this);
        if(IsBuilding)Owner.BuildingPointer=pointer;else Owner.SpellPointer=pointer;
        ExecuteEvents.Execute(Source,data,ExecuteEvents.pointerDownHandler);
    }
    public void OnDrag(PointerEventData data){if(pointer==data.pointerId&&Source)ExecuteEvents.Execute(Source,data,ExecuteEvents.dragHandler);}
    public void OnPointerUp(PointerEventData data)
    {
        if(pointer!=data.pointerId)return;
        if(Source)ExecuteEvents.Execute(Source,data,ExecuteEvents.pointerUpHandler);
        Release();
    }
    public void OnPointerClick(PointerEventData data){if(IsToggle)Owner.Toggle();}
    void Release(){if(Owner!=null){Owner.ReleasePress(this);if(IsBuilding)Owner.BuildingPointer=int.MinValue;else if(IsSpell)Owner.SpellPointer=int.MinValue;}pointer=int.MinValue;}
    void OnDisable(){if(pointer!=int.MinValue&&IsSpell&&Source)Source.GetComponentInParent<GameplaySpellBar>()?.CancelAim();Release();}
}
