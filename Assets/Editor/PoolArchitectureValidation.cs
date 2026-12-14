using System;
using System.IO;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class PoolArchitectureValidation
{
    const string Key = "CageFight.PoolArchitectureValidation";
    const string Request = "Temp/PoolArchitectureValidation.request";
    static System.Collections.IEnumerator frameChecks;
    static UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle<System.Collections.Generic.IList<UnityEngine.Object>> failedUiHandle;
    sealed class PendingFixtureOperation : UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationBase<UnityEngine.Object>
    {
        protected override void Execute() {}
        public void Finish() => Complete(null,true,"");
    }
    static PoolArchitectureValidation() { EditorApplication.update += Tick; }
    static void Tick()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (frameChecks != null)
        {
            Application.runInBackground=true;
            EditorApplication.QueuePlayerLoopUpdate();
            try
            {
                if (!frameChecks.MoveNext()) { frameChecks=null; EditorApplication.ExitPlaymode(); }
            }
            catch(Exception error)
            {
                ((IDisposable)frameChecks).Dispose();frameChecks=null;
                File.AppendAllText("output/Architecture/pool-validation.txt","FAIL "+error+"\n");
                Debug.LogException(error);EditorApplication.ExitPlaymode();
            }
            return;
        }
        if (File.Exists(Request))
        {
            File.Delete(Request);
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Run pool validation from Edit Mode.");
            SessionState.SetBool(Key,true); EditorApplication.EnterPlaymode(); return;
        }
        if (!SessionState.GetBool(Key,false) || !EditorApplication.isPlaying) return;
        SessionState.SetBool(Key,false);
        var report = new System.Text.StringBuilder();
        GameObject prefab = null;
        try
        {
            foreach (string kind in new[] {"Prefab", "Audio", "Texture", "Sprite", "AnimationClip", "AnimatorController"})
                ValidateRegistry(kind, report);
            var emptyLoadout=ScriptableObject.CreateInstance<LoadoutDefinitionRegistry>();
            try
            {
                Check(!emptyLoadout.TryGetDefaultLoadout(out _,out _,out _,out _),"new empty loadout registry reports unavailable defaults without throwing",report);
            }
            finally{UnityEngine.Object.DestroyImmediate(emptyLoadout);}
            ValidatePackageOwnership(report);
            ValidateGuideTeardown(report);
            ValidateMineCollection(report);
            ValidateBuffIsolation(report);
            ValidateBattleState(report);
            ValidateResourceOwnership(report);
            var pool = GameObjectPool.Instance;
            if (!pool) pool = new GameObject("PoolValidationHost").AddComponent<GameObjectPool>();
            prefab = new GameObject("PoolValidationPrefab"); prefab.SetActive(false);
            pool.InitPool(prefab,1);
            var first=pool.Get(prefab);
            pool.Release(first); pool.Release(first);
            var second=pool.Get(prefab); var third=pool.Get(prefab);
            Check(second && third && second!=third,"duplicate release never returns the same instance to two callers",report);
            var previousParent=third.transform.parent;
            pool.ClearPool(prefab);
            Check(third && third.activeSelf && third.transform.parent!=previousParent && pool.GetPrefab(third)==prefab,
                "clearing idle objects preserves checked-out instances and ownership",report);
            pool.Release(second);
            second=pool.Get(prefab);
            pool.Release(second); UnityEngine.Object.DestroyImmediate(second);
            var replacement=pool.Get(prefab);
            Check(replacement && replacement!=third,"destroyed idle instances are skipped",report);
            pool.Release(replacement); pool.Release(third);
            pool.ClearPool(prefab);
            var afterClear=pool.Get(prefab);
            Check(afterClear && pool.GetPrefab(afterClear)==prefab,"pool recreates after clearing idle instances",report);
            pool.Release(afterClear); pool.ClearPool(prefab);
        }
        catch(Exception error) { report.AppendLine("FAIL "+error); Debug.LogException(error); }
        finally
        {
            if(prefab)UnityEngine.Object.DestroyImmediate(prefab);
            Directory.CreateDirectory("output/Architecture");
            File.WriteAllText("output/Architecture/pool-validation.txt",report.ToString());
            if(report.ToString().Contains("FAIL")) EditorApplication.ExitPlaymode();
            else frameChecks=ValidateCrossFrameBuff(report);
        }
    }
    static System.Collections.IEnumerator ValidateCrossFrameBuff(System.Text.StringBuilder report)
    {
        var target=new GameObject("CrossFrameBuffTarget");var source=new GameObject("CrossFrameBuffSource");
        try
        {
            var prop=target.AddComponent<GameObjectProperty>();prop.atkRate=2f;
            var health=target.AddComponent<CharacterHealth>();var precise=source.AddComponent<PreciseBuff>();
            health.ApplyBuff(precise);precise.CancelBuff(prop);health.ApplyBuff(precise);
            var crystal=source.AddComponent<CrystallizationDebuff>();
            var replacement=source.AddComponent<CrystallizationDebuff>();
            var originalType=prop.objectType;
            Func<BuffBase,bool> immune = incoming => incoming.isDeBuff;
            health.RegisterBuffFilter(immune);
            var trauma=source.AddComponent<TraumaDebuff>();
            Check(!crystal.ApplyBuff(prop) && !trauma.ApplyBuff(prop,Damage.DefaultDamage) &&
                prop.currentDebuff.Count==0 && prop.objectType==originalType,
                "property and damage entry points both respect immunity", report);
            health.UnregisterBuffFilter(immune);
            crystal.ApplyBuff(prop);crystal.CancelBuff(prop);health.ApplyBuff(crystal);
            int after=Time.frameCount+2;
            while(Time.frameCount<after)yield return null;
            foreach (var tick in ValidateLateCanvas(report)) yield return tick;
            Check(!failedUiHandle.IsValid(),"failed UI package operation releases after deferred callbacks",report);
            Check(prop.atkRate>2f,"precise buff survives cancel and reapply in the same frame",report);
            Check(prop.currentDebuff.Contains(crystal) && crystal.CancelBuff(prop) &&
                prop.objectType==originalType && !prop.currentDebuff.Contains(crystal),
                "crystallization survives same-frame reapplication and restores the target", report);
            health.ApplyBuff(crystal);health.ApplyBuff(replacement);
            Check(!crystal.CancelBuff(prop) && prop.currentDebuff.Contains(replacement) &&
                !prop.currentDebuff.Contains(crystal),"expired source cannot cancel its replacement", report);
            replacement.CancelBuff(prop);
            precise.CancelBuff(prop);
            Check(Mathf.Abs(prop.atkRate-2f)<.0001f&&!prop.currentBuff.Contains(precise),"precise cancellation restores base speed and removes its registration",report);
            var manager=ResourceManager.Instance;
            var operation=new PendingFixtureOperation();
            var pending=UnityEngine.AddressableAssets.Addressables.ResourceManager.StartOperation(operation,default);
            typeof(ResourceManager).GetMethod("AwaitOwnedOperation",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(manager,new object[]{(UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle)pending});
            Check(pending.IsValid()&&!pending.IsDone,"resource teardown fixture holds a genuinely pending operation",report);
            UnityEngine.Object.DestroyImmediate(manager);
            operation.Finish();
            Check(!pending.IsValid()&&ResourceManager.Instance==null,"destroying the resource owner releases its pending acquisition",report);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(source);
            File.WriteAllText("output/Architecture/pool-validation.txt",report.ToString());
        }
    }
    static System.Collections.IEnumerable ValidateLateCanvas(System.Text.StringBuilder report)
    {
        var stack = UIStack.Instance;
        Check(stack && UnityEngine.EventSystems.EventSystem.current, "scene has UI stack and event system", report);
        var canvas = new GameObject("LateCanvas", typeof(Canvas), typeof(UnityEngine.UI.GraphicRaycaster));
        var panel = new GameObject("TestPanel", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UISystemBase));
        int before = stack.Count;
        try
        {
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            panel.transform.SetParent(canvas.transform, false);
            var rect = (RectTransform)panel.transform;
            rect.sizeDelta = new Vector2(100,100);
            rect.anchoredPosition = Vector2.zero;
            int ready = Time.frameCount + 2;
            while (Time.frameCount < ready) yield return null;
            Canvas.ForceUpdateCanvases();
            stack.Push(panel.GetComponent<UISystemBase>());
            var press = typeof(UIStack).GetMethod("HandlePress", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var center = RectTransformUtility.WorldToScreenPoint(null, rect.position);
            press.Invoke(stack, new object[] { center });
            Check(stack.Count == before + 1, $"press inside a late-created canvas preserves the panel at {center}, depth {panel.GetComponent<UnityEngine.UI.Image>().depth}", report);
            press.Invoke(stack, new object[] { Vector2.one });
            Check(stack.Count == before, "press outside a late-created canvas closes the panel", report);
        }
        finally
        {
            if (stack.Count > before) stack.Pop();
            UnityEngine.Object.DestroyImmediate(canvas);
        }
    }

    static void ValidateGuideTeardown(System.Text.StringBuilder report)
    {
        var host=new GameObject("GuideTeardownValidation");
        var root=new FairyGUI.GComponent();
        try
        {
            var avatar=new FairyGUI.GLoader{name="Avatar"};root.AddChild(avatar);
            var bubble=new FairyGUI.GComponent{name="DialogueBubble"};root.AddChild(bubble);
            bubble.AddChild(new FairyGUI.GTextField{name="Text"});
            var guide=host.AddComponent<GuideDialoguePlayer>();guide.SetFairyGuiPresentation(root);
            avatar.displayObject.Dispose();
            Check(!avatar.isDisposed&&avatar.displayObject.cachedTransform==null,"guide fixture reproduces native teardown before managed disposal",report);
            typeof(GuideDialoguePlayer).GetMethod("HideAll",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(guide,null);
            guide.SetFairyGuiPresentation(false);
            Check(guide.FairyGuiPresentation==null,"guide detaches safely after its native avatar was destroyed",report);
        }
        finally{UnityEngine.Object.DestroyImmediate(host);root.Dispose();}
    }
    static void ValidatePackageOwnership(System.Text.StringBuilder report)
    {
        const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static;
        var type=typeof(FairyGuiPackageLoader).GetNestedType("PackageState",System.Reflection.BindingFlags.NonPublic);
        var complete=typeof(FairyGuiPackageLoader).GetMethod("Complete",flags);
        var states=(System.Collections.IDictionary)typeof(FairyGuiPackageLoader).GetField("States",flags).GetValue(null);
        var invalid=UnityEngine.AddressableAssets.Addressables.ResourceManager.CreateCompletedOperation<System.Collections.Generic.IList<UnityEngine.Object>>(new System.Collections.Generic.List<UnityEngine.Object>(),null);
        var state=Activator.CreateInstance(type,true);type.GetField("Handle").SetValue(state,invalid);
        // Complete ignores stale callbacks. Register the owner as Request does before delivery.
        states.Add("MalformedFixturePackage",state);
        complete.Invoke(null,new object[]{"MalformedFixturePackage",state,invalid});
        Check(!invalid.IsValid()&&(bool)type.GetField("Failed").GetValue(state),"malformed UI package releases its owned resource handle",report);
        var failed=UnityEngine.AddressableAssets.Addressables.ResourceManager.CreateCompletedOperation<System.Collections.Generic.IList<UnityEngine.Object>>(null,"Expected fixture package failure");
        state=Activator.CreateInstance(type,true);type.GetField("Handle").SetValue(state,failed);
        states.Add("FailedFixturePackage",state);
        complete.Invoke(null,new object[]{"FailedFixturePackage",state,failed});
        failedUiHandle=failed;
        var retained=(UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle<System.Collections.Generic.IList<UnityEngine.Object>>)type.GetField("Handle").GetValue(state);
        Check(!retained.IsValid()&&(bool)type.GetField("Failed").GetValue(state),"failed UI package load relinquishes its owned resource handle",report);
        var held=UnityEngine.AddressableAssets.Addressables.ResourceManager.CreateCompletedOperation<System.Collections.Generic.IList<UnityEngine.Object>>(new System.Collections.Generic.List<UnityEngine.Object>(),null);
        state=Activator.CreateInstance(type,true);type.GetField("Handle").SetValue(state,held);
        states.Add("HeldFixturePackage",state);
        typeof(FairyGuiPackageLoader).GetMethod("Reset",flags).Invoke(null,null);
        Check(!held.IsValid()&&states.Count==0,"UI package reset releases handles and clears retained state",report);
    }
    static void ValidateMineCollection(System.Text.StringBuilder report)
    {
        // Never attach persistence or run Awake on the test profile.
        var host = new GameObject("MineValidation");
        host.SetActive(false);
        try
        {
            var user = host.AddComponent<UserGlobalInfo>();
            long future = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 3600;
            var save = new UserGlobalInfoData
            {
                goldBarCount = int.MaxValue - 2,
                mineGoldPending = 8.5,
                mineDiamondPending = 4.25,
                mineLastCollectUtc = future
            };
            Check(user.TryDeserializeFromJson(JsonUtility.ToJson(save),out _),"isolated mine profile loads",report);
            int changes = 0;
            user.Changed += () => changes++;
            var paid = user.CollectMine();
            Check(paid.gold == 2 && paid.diamond == 4 && changes == 1 &&
                user.GoldBarCount == int.MaxValue && user.DiamondCount == 4,
                "a single mine transaction credits only available wallet space",report);
            var remaining = JsonUtility.FromJson<UserGlobalInfoData>(user.SerializeToJson());
            Check(remaining.mineLastCollectUtc == future && remaining.mineGoldPending == 6.5 &&
                remaining.mineDiamondPending == .25, "clock rollback and overflow preserve uncollected income",report);
            Check(user.CollectMine() == (0,0) && changes == 1, "a repeated empty harvest sends no change event",report);
            user.SetGoldBarCount(0);
            Check(user.CollectMine() == (6,0) && user.GetMineStatus().GoldPending == .5,
                "retained income can be collected once wallet space is available",report);
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }

    static void ValidateBuffIsolation(System.Text.StringBuilder report)
    {
        var source=new GameObject("BuffDefinitionValidation");
        var first=new GameObject("BuffTargetOne");
        var second=new GameObject("BuffTargetTwo");
        try
        {
            var a=first.AddComponent<GameObjectProperty>();var b=second.AddComponent<GameObjectProperty>();
            var ah=first.AddComponent<CharacterHealth>();var bh=second.AddComponent<CharacterHealth>();
            var heal=source.AddComponent<AttackHealBuff>();
            a.currentHp=b.currentHp=20;ah.ApplyBuff(heal);bh.ApplyBuff(heal);a.OnAtt?.Invoke();
            Check(a.currentHp==30&&b.currentHp==20,"shared attack-heal definition heals the attacking target only",report);
            heal.CancelBuff(a);a.OnAtt?.Invoke();b.OnAtt?.Invoke();
            Check(a.currentHp==30&&b.currentHp==30,"canceling attack-heal on one target preserves the other",report);
            ExpireBuffState(second,"AttackHealState");b.OnAtt?.Invoke();
            Check(b.currentHp==30&&!b.currentBuff.Contains(heal),"attack-heal expires and unregisters on its target",report);
            first.SetActive(false);first.SetActive(true);a.currentHp=20;ah.ApplyBuff(heal);a.OnAtt?.Invoke();
            Check(a.currentHp==30,"attack-heal reuse does not duplicate subscriptions",report);
            var drain=source.AddComponent<PhantomNightmareBuff>();
            a.suckBlood=.25f;
            float layer=drain.GetTotalSuck(a);
            ah.ApplyBuff(drain);ah.ApplyBuff(drain);
            Check(Mathf.Abs(a.suckBlood-(.25f+2*layer))<.0001f,"nightmare layers add independently",report);
            drain.CancelBuff(a);
            Check(Mathf.Abs(a.suckBlood-(.25f+layer))<.0001f,"removing one nightmare layer keeps the other",report);
            first.SetActive(false);
            Check(Mathf.Abs(a.suckBlood-.25f)<.0001f,"pooled target cleanup removes nightmare layers",report);
            bh.SetPercentHp(1f);
            const float baseAttackRate = 2f;
            b.atkRate = baseAttackRate;
            var rage = source.AddComponent<RageBuff>();
            var precise = source.AddComponent<PreciseBuff>();
            bh.ApplyBuff(rage);
            float rageOnly = b.atkRate;
            rage.CancelBuff(b);
            bh.ApplyBuff(precise);
            float preciseOnly = b.atkRate;
            bh.ApplyBuff(rage);
            Check(Mathf.Abs(b.atkRate - (rageOnly + preciseOnly - baseAttackRate)) < .0001f,
                "rage and precise stack additively", report);
            precise.CancelBuff(b);
            Check(Mathf.Abs(b.atkRate - rageOnly) < .0001f,
                "removing precise leaves rage active", report);
            bh.ApplyBuff(precise);
            rage.CancelBuff(b);
            Check(Mathf.Abs(b.atkRate - preciseOnly) < .0001f,
                "removing rage leaves precise active", report);

            var cold = source.AddComponent<ColdDebuff>();
            var wound = source.AddComponent<HeavyWoundDebuff>();
            bh.ApplyBuff(rage);
            bh.ApplyBuff(rage);
            bh.ApplyBuff(cold);
            bh.ApplyBuff(wound);
            // One layer of ordinary cold lowers attack speed by seven percentage points.
            float expectedRate = baseAttackRate * (1f + 2f * rage.GetTotalPercent(b) + precise.GetTotalPercent(b) - .07f - wound.AtkPenalty);
            Check(Mathf.Abs(b.atkRate - expectedRate) < .0001f,
                "attack speed bonuses and penalties cancel by percentage points", report);
            cold.CancelBuff(b);
            wound.CancelBuff(b);
            rage.CancelBuff(b);
            rage.CancelBuff(b);
            Check(Mathf.Abs(b.atkRate - preciseOnly) < .0001f,
                "removing mixed attack speed modifiers restores the remaining bonus", report);

            var sticky = source.AddComponent<StickyDebuff>();
            var power = source.AddComponent<FalsePowerBuff>();
            var nightmare = source.AddComponent<PhantomNightmareBuff>();
            float moveBefore = b.moveSpeed;
            float repelBefore = b.repel;
            float drainBefore = b.suckBlood;
            bh.ApplyBuff(sticky); bh.ApplyBuff(sticky);
            bh.ApplyBuff(power); bh.ApplyBuff(power);
            bh.ApplyBuff(nightmare); bh.ApplyBuff(nightmare);
            power.CancelBuff(b);
            Check(b.currentBuff.Contains(power), "status remains registered while a layer survives", report);
            nightmare.CancelBuff(b); nightmare.CancelBuff(b);
            Check(!b.currentBuff.Contains(nightmare) && Mathf.Abs(b.suckBlood - drainBefore) < .0001f,
                "last nightmare layer removes its bonus and registration", report);
            b.ResetRuntimeState();
            Check(b.currentBuff.Count == 0 && b.currentDebuff.Count == 0
                && Mathf.Abs(b.atkRate - 2f) < .0001f && Mathf.Abs(b.moveSpeed - moveBefore) < .0001f
                && Mathf.Abs(b.repel - repelBefore) < .0001f && !sticky.CancelBuff(b),
                "reset clears every layer while the target is active", report);
            var projectile=source.AddComponent<DamageSource>();projectile.target=second;projectile.damage.target=second;
            source.SetActive(false);source.SetActive(true);
            Check(projectile.target==null&&projectile.damage.target==null,"pooled projectile clears targets from the previous shot",report);
            projectile.target=second;projectile.Init();
            Check(projectile.target==second,"explicit projectile initialization preserves a newly assigned target",report);
        }
        finally { UnityEngine.Object.DestroyImmediate(first);UnityEngine.Object.DestroyImmediate(second);UnityEngine.Object.DestroyImmediate(source); }
    }
    static void ExpireBuffState(GameObject target,string name)
    {
        const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        var type=typeof(BuffBase).Assembly.GetType(name);var state=target.GetComponent(type);
        var layers=(System.Collections.IList)type.GetField("layers",flags).GetValue(state);
        for(int i=0;i<layers.Count;i++)
        {
            object row=layers[i];row.GetType().GetField("expires").SetValue(row,Time.time-1);layers[i]=row;
        }
        type.GetMethod("Update",flags).Invoke(state,null);
    }
    static void ValidateBattleState(System.Text.StringBuilder report)
    {
        var host=new GameObject("BattleStateValidation");
        var marker=new GameObject("PreviousEnemyBase");
        var config=ScriptableObject.CreateInstance<StageConfig>();
        try
        {
            var commander=host.AddComponent<TeamCommander>();
            commander.Configure(new EnemyTeamConfig{teamId=4002},config);
            Check(TeamCommander.GetForSide(4002)==commander,"commander registers its current side",report);
            commander.Configure(new EnemyTeamConfig{teamId=4004},config);
            Check(TeamCommander.GetForSide(4002)==null&&TeamCommander.GetForSide(4004)==commander,"commander reconfiguration removes its previous side",report);
            commander.Configure(null,null);
            Check(TeamCommander.GetForSide(4004)==null,"disabled commander removes its side registration",report);
            var rowsMethod=typeof(TeamCommander).GetMethod("BuildRowOrder",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var rows=(System.Collections.Generic.List<int>)rowsMethod.Invoke(commander,new object[]{3});
            var seen=new System.Collections.Generic.HashSet<int>(rows);
            int height=MapCells.Instance?MapCells.Instance.height:8;
            Check(rows.Count==seen.Count&&rows.Count==height&&rows[0]==3,"AI row scanning covers each row once and keeps the anchor first",report);
            Check(ReferenceEquals(rows,rowsMethod.Invoke(commander,new object[]{3})),"AI row scanning reuses its working list",report);
            var tracker=host.AddComponent<StageGoalTracker>();
            var lastBase=typeof(StageGoalTracker).GetProperty("LastEnemyMainBase");
            lastBase.SetValue(null,marker);tracker.Setup(null);
            Check(StageGoalTracker.LastEnemyMainBase==null&&!tracker.HasCountdown,"new goal setup clears the previous enemy base",report);
            typeof(StageGoalTracker).GetField("_config",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(tracker,config);
            typeof(StageGoalTracker).GetField("_timeLimit",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(tracker,10f);
            lastBase.SetValue(null,marker);tracker.Clear();
            Check(StageGoalTracker.LastEnemyMainBase==null&&!tracker.HasCountdown,"goal cleanup clears the match and countdown references",report);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);UnityEngine.Object.DestroyImmediate(marker);UnityEngine.Object.DestroyImmediate(config);
        }
    }
    static void ValidateResourceOwnership(System.Text.StringBuilder report)
    {
        var manager=ResourceManager.Instance;
        if (!manager) throw new Exception("ResourceManager is unavailable");
        const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        var dependency=typeof(ResourceManager).GetNestedType("ResourceDependency",System.Reflection.BindingFlags.NonPublic);
        var requests=(System.Collections.IDictionary)Activator.CreateInstance(typeof(System.Collections.Generic.Dictionary<,>).MakeGenericType(dependency,typeof(object)));
        var add=typeof(ResourceManager).GetMethod("AddStageRequests",flags);
        add.MakeGenericMethod(typeof(GameObject)).Invoke(manager,new object[]{requests,new[]{"shared-key","shared-key"}});
        add.MakeGenericMethod(typeof(AudioClip)).Invoke(manager,new object[]{requests,new[]{"shared-key"}});
        Check(requests.Count==2,"stage requests deduplicate within a type and preserve shared names across types",report);
        var registries=(System.Collections.Generic.List<UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle>)typeof(ResourceManager).GetField("_registryHandles",flags).GetValue(manager);
        var stage=(System.Collections.Generic.List<UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle>)typeof(ResourceManager).GetField("_handlesToRelease",flags).GetValue(manager);
        var registryHandle=UnityEngine.AddressableAssets.Addressables.ResourceManager.CreateCompletedOperation<UnityEngine.Object>(null,null);
        var stageHandle=UnityEngine.AddressableAssets.Addressables.ResourceManager.CreateCompletedOperation<UnityEngine.Object>(null,null);
        registries.Add(registryHandle);stage.Add(stageHandle);manager._spriteKeys.Add("stale-key");
        manager.UnloadStageResource();
        Check(registryHandle.IsValid()&&!stageHandle.IsValid()&&manager._spriteKeys.Count==0,"stage unload preserves registry handles and clears stage handles and sprite keys",report);
        registries.Remove(registryHandle);UnityEngine.AddressableAssets.Addressables.Release(registryHandle);
        var generation=(int)typeof(ResourceManager).GetField("_stageGeneration",flags).GetValue(manager);
        var config=ScriptableObject.CreateInstance<StageConfig>();
        try
        {
            var pending=(System.Collections.IEnumerator)typeof(ResourceManager).GetMethod("CoLoadStageResourcesWithOverlay",flags).Invoke(manager,new object[]{config,generation,null});
            Check(pending.MoveNext(),"stage load waits one frame before starting work",report);
            manager.UnloadStageResource();
            Check(!pending.MoveNext()&&manager.CurrentState==ResourceState.UnloadComplete,"unloaded stage cannot restart a stale delayed load",report);
        }
        finally { UnityEngine.Object.DestroyImmediate(config); }
    }
    static void ValidateRegistry(string kind,System.Text.StringBuilder report)
    {
        var type=typeof(PrefabRegistry).Assembly.GetType(kind+"Registry");
        var registry=ScriptableObject.CreateInstance(type);
        try
        {
            var list=(System.Collections.IList)type.GetField("mappings").GetValue(registry);
            var mappingType=list.GetType().GetGenericArguments()[0];
            var referenceField=Array.Find(mappingType.GetFields(),f=>f.Name.EndsWith("Reference",StringComparison.Ordinal));
            var keyField=mappingType.GetField("key");
            var row=Activator.CreateInstance(mappingType);
            keyField.SetValue(row,"test");
            var first=Activator.CreateInstance(referenceField.FieldType,new object[]{Guid.NewGuid().ToString("N")});
            referenceField.SetValue(row,first);list.Add(row);
            var lookup=type.GetMethod("GetReference");
            Check(ReferenceEquals(lookup.Invoke(registry,new object[]{"test"}),first),kind+" registry resolves original mapping",report);
            var second=Activator.CreateInstance(referenceField.FieldType,new object[]{Guid.NewGuid().ToString("N")});
            referenceField.SetValue(row,second);
            type.GetMethod("OnValidate",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(registry,null);
            Check(ReferenceEquals(lookup.Invoke(registry,new object[]{"test"}),second),kind+" registry invalidates edited mappings",report);
            Check(lookup.Invoke(registry,new object[]{null})==null,kind+" registry accepts an empty lookup key",report);
            var duplicate=Activator.CreateInstance(mappingType);keyField.SetValue(duplicate,"test");referenceField.SetValue(duplicate,first);list.Add(duplicate);
            ((IResourceRegistry)registry).InvalidateCache();
            Check(ReferenceEquals(lookup.Invoke(registry,new object[]{"test"}),second),kind+" registry keeps first mapping for duplicate keys",report);
        }
        finally { UnityEngine.Object.DestroyImmediate(registry); }
    }
    static void Check(bool passed,string name,System.Text.StringBuilder report)
    { if(!passed)throw new Exception(name);report.AppendLine("PASS "+name); }
}
