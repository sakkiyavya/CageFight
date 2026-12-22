using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using FairyGUI;
using UnityEngine;

/// <summary>Shared menu motion. Owns only its own tweens and never moves hit targets.</summary>
public static class FairyGuiMotion
{
    // During scene teardown Unity can destroy the native transform before FairyGUI disposes its wrapper.
    internal static bool IsAlive(GObject target) =>
        target != null && !target.isDisposed && target.displayObject != null && target.displayObject.cachedTransform;

    static readonly ConditionalWeakTable<GComponent,Scope> Scopes=new ConditionalWeakTable<GComponent,Scope>();
    static readonly string[] MenuPages={"","SettingsPage","ShopPage","BookPage","MinePage","UpgradePage","DailyLoginPage","SidebarPage","StageSelectPage","RacePage","SpellPage","EngineerPage","HelpPage","MagicUpgradePage","WeaponPage"};
    public static void Install(GComponent root,bool menu=false)
        => Install(root,menu,null);
    internal static void Install(GComponent root,bool menu,FairyGuiCampMotion camp, Action<int> openPage = null)
    {
        if(root==null||Scopes.TryGetValue(root,out _))return;
        var scope=new Scope(root,menu,camp);Scopes.Add(root,scope);scope.Scan(root);
        root.onAddedToStage.Add(()=>scope.Enter(root));
        root.onRemovedFromStage.Add(scope.Reset);
        if(menu)
        {
            var controller=root.GetController("MenuPage");
            foreach(var child in root.GetChildren())
            {
                var button=child.asButton;if(button==null||button.relatedController!=controller)continue;
                int target=-1;
                for(int i=0;i<controller.pageCount;i++)if(controller.GetPageId(i)==button.relatedPageId){target=i;break;}
                if(target<0)continue;
                button.relatedController=null;
                // These two commands use the FSM and the separate shop presenter.
                if(button.name=="BeginButton"||button.name=="ShooppingButton")continue;
                button.onClick.Add(() =>
                {
                    if (openPage != null) openPage(target);
                    else NavigateMenu(root, target);
                });
            }
            controller.onChanged.Add(()=>
            {
                if(controller.selectedIndex!=0)return;
                // Older published packages replay the home entrance on every
                // modal close. Finish it before rendering, keeping the existing
                // background and home controls continuously visible.
                scope.RestoreHomeEntries();
            });
        }
    }
    public static int ButtonCount(GComponent root)=>Scopes.TryGetValue(root,out var scope)?scope.Buttons:0;
    public static void Reset(GComponent root){if(root!=null&&Scopes.TryGetValue(root,out var scope))scope.Reset();}
    public static void Close(GComponent root,Action completed)
    {
        if(root==null){completed?.Invoke();return;}
        if(!Scopes.TryGetValue(root,out var scope)){scope=new Scope(root);Scopes.Add(root,scope);}
        scope.Exit(root,completed);
    }
    public static void NavigateMenu(GComponent root,int target)
    {
        var controller=root.GetController("MenuPage");int previous=controller.selectedIndex;
        if(previous==target)return;
        if(!Scopes.TryGetValue(root,out var scope)||previous==0||previous>=MenuPages.Length)
        {controller.selectedIndex=target;return;}
        var page=root.GetChild(MenuPages[previous])?.asCom;
        if(page==null||(target>0&&target<MenuPages.Length&&SharesWorkshopFrame(page,root.GetChild(MenuPages[target])?.asCom)))
        {controller.selectedIndex=target;return;}
        scope.Exit(page,()=>controller.selectedIndex=target);
    }
    static bool SharesWorkshopFrame(GComponent first,GComponent second)
        => first?.GetChild("WorkshopFrame") != null && second?.GetChild("WorkshopFrame") != null;

    sealed class Scope
    {
        readonly GComponent root;
        readonly bool mainMenu;
        readonly FairyGuiCampMotion camp;
        readonly Dictionary<GComponent,GTweener> enters=new Dictionary<GComponent,GTweener>();
        readonly List<Action> buttonResets=new List<Action>();
        GTweener exit;
        GComponent exiting;
        bool exitTouchable;
        public int Buttons{get;private set;}
        public Scope(GComponent root,bool mainMenu=false,FairyGuiCampMotion camp=null)
        {this.root=root;this.mainMenu=mainMenu;this.camp=camp;}
        public void RestoreHomeEntries()
        {
            if(!mainMenu||root.isDisposed)return;
            // A stopped/unmounted home transition can leave individual entries at
            // alpha zero. Completing an already stopped transition does not apply
            // its end values, so restore the authored resting state explicitly.
            root.GetTransition("UiHomeEnter")?.Stop(true,false);
            root.alpha=1;
            foreach(var child in root.GetChildren())
            {
                if(!(child is GButton button))continue;
                button.GetTransition("UiPress")?.Stop(true,false);
                button.alpha=1;
            }
        }
        public void Scan(GComponent component)
        {
            if(component is GButton button)BindButton(button);
            foreach(var child in component.GetChildren())
            {
                if(child.asCom==null&&!child.onClick.isEmpty)BindFade(child);
                var nested=child.asCom;if(nested==null)continue;
                if(!(nested is GButton)&&(nested.name.EndsWith("Page",StringComparison.Ordinal)||nested.name.EndsWith("Panel",StringComparison.Ordinal)))
                    nested.onAddedToStage.Add(()=>Enter(nested));
                Scan(nested);
            }
        }
        void BindButton(GButton button)
        {
            Buttons++;
            // Newly published buttons own their touch press animation in FairyGUI.
            if(button.GetTransition("UiPress")!=null||button.GetTransition("ClickFeedback")!=null||button.GetTransition("PressPulse")!=null)return;
            BindFade(button);
        }
        void BindFade(GObject button)
        {
            GTweener tween=null;float original=button.alpha;bool active=false;
            // FairyGUI recycles completed tweeners. The token belongs to this press binding
            // even when a tween was cancelled externally without a completion callback.
            var owner = new object();
            void StopPress()
            {
                if (tween?.userData == owner) tween.Kill(false);
                tween = null;
            }
            Action restore=()=>{StopPress();if(active&&!button.isDisposed)button.alpha=original;active=false;};
            Action<float,float> fade=(value,duration)=>
            {
                if(button.isDisposed||button.grayed||!button.touchable||button.alpha<.55f)return;
                if(!active&&button.alpha<.99f)return; // do not capture a card's entrance opacity as its resting value
                if(!active){original=button.alpha;active=true;}
                StopPress();
                tween=button.TweenFade(original*value,duration).SetUserData(owner)
                    .SetIgnoreEngineTimeScale(true).OnComplete(() => tween = null);
            };
            button.onTouchBegin.Add(()=>fade(.88f,.055f));
            button.onTouchEnd.Add(()=>fade(1,.1f));
            button.onRemovedFromStage.Add(()=>restore());buttonResets.Add(restore);
        }
        void StopEntrance(GComponent page)
        {
            if (!enters.TryGetValue(page, out var tween)) return;
            enters.Remove(page);
            if (tween.userData == this && tween.target == page) tween.Kill(false);
        }
        public void Enter(GComponent page)
        {
            if(page.isDisposed)return;
            StopEntrance(page);
            page.alpha=1;
            if(mainMenu&&ReferenceEquals(page,root)){RestoreHomeEntries();return;}
            bool sharedFrame = false;
            if (mainMenu && page.parent == root && page.GetChild("WorkshopFrame") != null)
            {
                int previous = root.GetController("MenuPage").previousIndex;
                sharedFrame = previous > 0 && previous < MenuPages.Length &&
                    SharesWorkshopFrame(root.GetChild(MenuPages[previous])?.asCom, page);
            }
            if ((camp != null && camp.Enter(page, sharedFrame)) || sharedFrame) return;
            // Native component transitions keep editor preview and player identical.
            if(page.GetTransition("UiEnter")!=null||page.GetTransition("UiHomeEnter")!=null)return;
            page.alpha=0;
            enters[page]=page.TweenFade(1,.18f).SetEase(EaseType.QuadOut).SetUserData(this)
                .SetIgnoreEngineTimeScale(true).OnComplete(() => enters.Remove(page));
        }
        public void Exit(GComponent page,Action completed)
        {
            if (exit != null && exit.userData == this && exit.target == exiting && GTween.IsTweening(exiting, TweenPropType.Alpha))
                return;
            RestoreExit();
            StopEntrance(page);
            exiting=page;exitTouchable=page.touchable;page.touchable=false;
            page.GetTransition("UiEnter")?.Stop(false,false);
            bool board = camp != null && camp.BeginExit(page);
            if (!board) page.GetTransition("UiExit")?.Play();
            exit=page.TweenFade(0,board ? .21f : .12f).SetUserData(this).SetEase(EaseType.QuadIn).SetIgnoreEngineTimeScale(true).OnComplete(()=>
            {
                RestoreExit();
                completed?.Invoke();
            });
            if (board)
            {
                float startAlpha = Mathf.Max(page.alpha, .001f);
                exit.OnUpdate(() => camp.ExitPose(1f - page.alpha / startAlpha));
            }
        }
        void RestoreExit()
        {
            if (exiting != null && !exiting.isDisposed)
            {
                exiting.GetTransition("UiExit")?.Stop(false, false);
                exiting.alpha = 1;
                exiting.touchable = exitTouchable;
            }
            exit = null;
            exiting = null;
        }

        public void Reset()
        {
            if (exit != null && exit.userData == this && exit.target == exiting) exit.Kill(false);
            RestoreExit();
            camp?.Reset();
            foreach (var item in enters)
            {
                if (item.Value.userData == this && item.Value.target == item.Key) item.Value.Kill(false);
                if (!item.Key.isDisposed) item.Key.alpha=1;
            }
            enters.Clear();
            foreach(var reset in buttonResets)reset();
            if(!root.isDisposed)root.alpha=1;
            RestoreHomeEntries();
        }
    }
}
