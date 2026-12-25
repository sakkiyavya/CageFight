using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 选装解析入口。选择的唯一持久化归属是 UserGlobalInfo；本组件只负责
/// 通过 ResourceManager 的注册表解析 ID，并给局内与 UI 提供窄接口。
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerLoadoutManager : MonoBehaviour
{
    [SerializeField] private UserGlobalInfo userGlobalInfo;
    [SerializeField] private UserGlobalInfoPersistence persistence;

    private Coroutine readyRoutine;
    private bool readyNotified;

    public event Action Changed;

    /// <summary>存档读取完成后才允许用默认配置补全空选择，避免覆盖玩家存档。</summary>
    public bool IsReady => userGlobalInfo && (!persistence || persistence.IsLoaded) &&
        ResourceManager.Instance && ResourceManager.Instance.IsLoadoutRegistryReady;

    /// <summary>当前所选种族在选装界面配置的大本营预制体 Key；未配置时为空。</summary>
    public string SelectedRaceMainBasePrefabKey => userGlobalInfo
        ? userGlobalInfo.SelectedRaceMainBasePrefabKey
        : string.Empty;

    private void Awake()
    {
        if (!userGlobalInfo) userGlobalInfo = UserGlobalInfo.Instance;
        if (userGlobalInfo && !persistence)
            persistence = userGlobalInfo.GetComponent<UserGlobalInfoPersistence>();

        if (!userGlobalInfo)
            Debug.LogError("[PlayerLoadoutManager] 未配置 UserGlobalInfo。", this);
    }

    private void OnEnable()
    {
        if (userGlobalInfo) userGlobalInfo.Changed += HandleChanged;
        if (persistence) persistence.Loaded += HandleLoaded;
        StartReadyRoutine();
    }

    private void OnDisable()
    {
        if (userGlobalInfo) userGlobalInfo.Changed -= HandleChanged;
        if (persistence) persistence.Loaded -= HandleLoaded;
        if (readyRoutine != null) StopCoroutine(readyRoutine);
        readyRoutine = null;
    }

    /// <summary>将工程师选择写回全局 ID，不在场景对象上保存副本。</summary>
    public bool SelectEngineer(EngineerDefinition definition)
    {
        if (!definition || string.IsNullOrWhiteSpace(definition.Id) || !IsReady) return false;
        return userGlobalInfo.SetLoadoutSelection(
            definition.Id,
            userGlobalInfo.SelectedRaceId,
            userGlobalInfo.SelectedSpellSlot1Id,
            userGlobalInfo.SelectedSpellSlot2Id);
    }

    /// <summary>将种族选择写回全局 ID，不在场景对象上保存副本。</summary>
    public bool SelectRace(RaceDefinition definition) => SelectRace(definition, string.Empty);

    /// <summary>
    /// 将种族选择及其按钮配置的大本营预制体 Key 一并写回全局数据。
    /// 大本营 Key 属于选装配置快照，而非 <see cref="RaceDefinition"/> 的静态定义数据。
    /// </summary>
    public bool SelectRace(RaceDefinition definition, string mainBasePrefabKey)
    {
        if (!definition || string.IsNullOrWhiteSpace(definition.Id) || !IsReady) return false;
        return userGlobalInfo.SetLoadoutSelection(
            userGlobalInfo.SelectedEngineerId,
            definition.Id,
            userGlobalInfo.SelectedSpellSlot1Id,
            userGlobalInfo.SelectedSpellSlot2Id,
            mainBasePrefabKey);
    }

    /// <summary>将可选法术写入指定槽位；0、1 为普通槽，2 为背包槽。</summary>
    public bool SelectSpell(int slot, SpellDefinition definition)
    {
        if (!definition || string.IsNullOrWhiteSpace(definition.Id))
            return false;

        return SetSpellSlot(slot, definition.Id);
    }

    public bool UnequipSpell(int slot) => SetSpellSlot(slot, string.Empty);

    private bool SetSpellSlot(int slot, string spellId)
    {
        if (!IsReady || (uint)slot >= userGlobalInfo.SelectableSpellCount) return false;
        if (slot == 2) return userGlobalInfo.SetBackpackSpell(spellId);

        return userGlobalInfo.SetLoadoutSelection(
            userGlobalInfo.SelectedEngineerId,
            userGlobalInfo.SelectedRaceId,
            slot == 0 ? spellId : userGlobalInfo.SelectedSpellSlot1Id,
            slot == 1 ? spellId : userGlobalInfo.SelectedSpellSlot2Id);
    }

    /// <summary>
    /// 选择已装备的法术会卸下它，否则优先填入空位，满槽时替换最后一个。
    /// </summary>
    public bool SelectSpellSmart(SpellDefinition definition)
    {
        if (!definition || string.IsNullOrWhiteSpace(definition.Id) || !IsReady)
            return false;

        int firstEmpty = -1;
        int count = userGlobalInfo.SelectableSpellCount;
        for (int slot = 0; slot < count; slot++)
        {
            string equipped = userGlobalInfo.EquippedSpellId(slot);
            if (equipped == definition.Id) return UnequipSpell(slot);
            if (firstEmpty < 0 && string.IsNullOrEmpty(equipped)) firstEmpty = slot;
        }
        return SetSpellSlot(firstEmpty >= 0 ? firstEmpty : count - 1, definition.Id);
    }

    /// <summary>解析当前工程师；注册表或 ID 无效时返回 false。</summary>
    public bool TryGetSelectedEngineer(out EngineerDefinition definition)
    {
        definition = null;
        return IsReady && ResourceManager.Instance &&
            ResourceManager.Instance.TryGetEngineer(
                userGlobalInfo.SelectedEngineerId, out definition);
    }

    /// <summary>解析当前种族；注册表或 ID 无效时返回 false。</summary>
    public bool TryGetSelectedRace(out RaceDefinition definition)
    {
        definition = null;
        return IsReady && ResourceManager.Instance &&
            ResourceManager.Instance.TryGetRace(
                userGlobalInfo.SelectedRaceId, out definition);
    }

    /// <summary>按局内槽位解析法术：0 为工程师自带法术，1、2 为玩家选择法术。</summary>
    public bool TryGetGameplaySpell(int slot, out SpellDefinition definition)
    {
        definition = null;
        if (!IsReady || !ResourceManager.Instance || (uint)slot > userGlobalInfo.SelectableSpellCount) return false;

        string spellId;
        if (slot == 0)
        {
            if (!TryGetSelectedEngineer(out EngineerDefinition engineer)) return false;
            spellId = engineer.InnateSpellId;
        }
        else
        {
            spellId = userGlobalInfo.EquippedSpellId(slot - 1);
        }

        return ResourceManager.Instance.TryGetSpell(spellId, out definition);
    }

    /// <summary>
    /// 在 LoadingState 期间预载本局所选工程师、种族效果与法术预制体。
    /// 该协程只在关卡切换时运行，不位于攻击或帧循环热路径。
    /// </summary>
    public IEnumerator PreloadGameplayResources()
    {
        var resources = ResourceManager.Instance;
        if (!IsReady || !resources) yield break;
        var jobs = new List<IEnumerator>();
        var spells = new HashSet<SpellDefinition>();
        void AddSpell(SpellDefinition spell)
        {
            if (!spell || !spells.Add(spell)) return;
            jobs.Add(resources.LoadRegisteredGameObject(spell.CastPrefabKey));
            jobs.Add(resources.LoadRegisteredSprite(spell.IconKey));
            if (spell.ShowWarningCircle) jobs.Add(resources.LoadRegisteredSprite(spell.WarningCircleKey));
        }

        if (TryGetSelectedEngineer(out EngineerDefinition engineer))
        {
            jobs.Add(resources.LoadRegisteredGameObject(engineer.PrefabKey));
            if (resources.TryGetSpell(engineer.InnateSpellId, out SpellDefinition innate)) AddSpell(innate);
        }
        if (TryGetSelectedRace(out RaceDefinition race) && race.Buildings != null && userGlobalInfo.CanSelectRace(race.Id))
        {
            resources.BindBattleRace(race);
            jobs.Add(resources.LoadRegisteredGameObject(race.RuntimeEffectPrefabKey));
            // A stage's authored prefab list may only contain the enemy's buildings.
            foreach (var entry in race.Buildings)
                if (entry != null && entry.buildingType != BuildingType.None)
                    jobs.Add(resources.PreloadGameObjectWithDependencies(entry.prefabKey));
        }
        for (int slot = 1; slot <= userGlobalInfo.SelectableSpellCount; slot++)
            if (TryGetGameplaySpell(slot, out SpellDefinition spell)) AddSpell(spell);

        yield return resources.LoadTogether(jobs);
    }

    /// <summary>主菜单只需要当前存档的选装资源，完整目录在打开选装页时加载。</summary>
    public IEnumerator PreloadPresentationResources(bool selectedOnly = false)
    {
        if (!IsReady || !ResourceManager.Instance) yield break;

        var resources = ResourceManager.Instance;
        TryGetSelectedEngineer(out var selectedEngineer);
        TryGetSelectedRace(out var selectedRace);
        TryGetGameplaySpell(1, out var firstSpell);
        TryGetGameplaySpell(2, out var secondSpell);
        TryGetGameplaySpell(3, out var backpackSpell);
        foreach (EngineerDefinition engineer in resources.EngineerDefinitions)
        {
            if (!engineer || (selectedOnly && engineer != selectedEngineer)) continue;
            yield return resources.LoadPresentationSprite(engineer.IconKey);
            yield return resources.LoadPresentationSprite(engineer.PortraitFrameKey);
            foreach (string key in engineer.IdlePortraitFrameKeys)
                yield return resources.LoadPresentationSprite(key);
        }
        foreach (RaceDefinition race in resources.RaceDefinitions)
            if (race && (!selectedOnly || race == selectedRace))
                yield return resources.LoadPresentationSprite(race.IconKey);
        foreach (SpellDefinition spell in resources.SpellDefinitions)
            if (spell && (!selectedOnly || spell == firstSpell || spell == secondSpell || spell == backpackSpell))
                yield return resources.LoadPresentationSprite(spell.IconKey);
    }

    private void HandleChanged() => Changed?.Invoke();

    private void HandleLoaded()
    {
        StartReadyRoutine();
    }

    private void StartReadyRoutine()
    {
        if (readyNotified) return;
        if (IsReady)
        {
            NotifyReady();
            return;
        }

        if (readyRoutine == null) readyRoutine = StartCoroutine(WaitForReadyRoutine());
    }

    private IEnumerator WaitForReadyRoutine()
    {
        while (!IsReady) yield return null;
        readyRoutine = null;
        NotifyReady();
    }

    private void NotifyReady()
    {
        if (readyNotified) return;
        readyNotified = true;
        if (!EnsureDefaults()) Changed?.Invoke();
    }

    private bool EnsureDefaults()
    {
        if (!IsReady || !ResourceManager.Instance ||
            !ResourceManager.Instance.TryGetDefaultLoadout(
                out string engineerId,
                out string raceId,
                out string spellSlot1Id,
                out string spellSlot2Id))
            return false;

        string selectedRaceId = userGlobalInfo.SelectedRaceId;
        bool useDefaultRace = string.IsNullOrWhiteSpace(selectedRaceId) || !userGlobalInfo.CanSelectRace(selectedRaceId);
        return userGlobalInfo.SetLoadoutSelection(
            string.IsNullOrWhiteSpace(userGlobalInfo.SelectedEngineerId)
                ? engineerId : userGlobalInfo.SelectedEngineerId,
            useDefaultRace ? raceId : selectedRaceId,
            string.IsNullOrWhiteSpace(userGlobalInfo.SelectedSpellSlot1Id)
                ? spellSlot1Id : userGlobalInfo.SelectedSpellSlot1Id,
            string.IsNullOrWhiteSpace(userGlobalInfo.SelectedSpellSlot2Id)
                ? spellSlot2Id : userGlobalInfo.SelectedSpellSlot2Id,
            useDefaultRace ? string.Empty : userGlobalInfo.SelectedRaceMainBasePrefabKey);
    }
}
