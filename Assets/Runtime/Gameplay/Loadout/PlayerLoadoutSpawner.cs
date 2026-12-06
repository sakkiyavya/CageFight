using System.Collections;
using UnityEngine;

/// <summary>
/// 由 GameplayState 明确调用的工程师生成点。所有可复用实例均经 GameObjectPool 获取和归还。
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerLoadoutSpawner : MonoBehaviour
{
    [SerializeField] private PlayerLoadoutManager loadout;
    [SerializeField] private Transform engineerSpawnPoint;
    [SerializeField] private bool doNotSpawnIfEngineerExists = true;

    private GameObject spawnedEngineer;
    private GameObject spawnedRaceEffect;

    /// <summary>等待存档准备完成后生成已选择的工程师；仅由 GameplayState 在入局时调用。</summary>
    public IEnumerator SpawnSelectedEngineerRoutine(StageConfig stage = null)
    {
        if (!loadout)
        {
            Debug.LogError("[PlayerLoadoutSpawner] 未配置 PlayerLoadoutManager。", this);
            yield break;
        }

        while (!loadout.IsReady) yield return null;
        SpawnSelectedEngineer(stage);
    }

    /// <summary>生成当前选择；资源未预载或配置无效时返回 false。</summary>
    public bool SpawnSelectedEngineer(StageConfig stage = null)
    {
        if (spawnedEngineer && spawnedEngineer.activeInHierarchy) return true;
        int totalLevel = UserGlobalInfo.Instance ? UserGlobalInfo.Instance.TotalLevel : 1;
        int weaponIndex = UserGlobalInfo.Instance
            ? UserGlobalInfo.Instance.EquippedEngineerWeaponIndex : EngineerWeaponEquipment.StarterCannonIndex;
        var active = EngineerController.Active;
        if (doNotSpawnIfEngineerExists && active && active.isActiveAndEnabled && !active.EnemyAI)
        {
            if (active.Level != totalLevel) active.AssignControl(null, totalLevel);
            EngineerWeaponEquipment.Apply(active, weaponIndex, playerStarter: true);
            return true;
        }
        if (!loadout || !loadout.TryGetSelectedEngineer(out EngineerDefinition engineer))
        {
            Debug.LogError("[PlayerLoadoutSpawner] 未能解析当前工程师。", this);
            return false;
        }

        ResourceManager resourceManager = ResourceManager.Instance;
        GameObjectPool pool = GameObjectPool.Instance;
        GameObject prefab = resourceManager ? resourceManager.GetGameObject(engineer.PrefabKey) : null;
        if (!pool || !prefab)
        {
            Debug.LogError("[PlayerLoadoutSpawner] 工程师预制体未预载或对象池未就绪。", this);
            return false;
        }

        spawnedEngineer = pool.Get(prefab);
        if (!spawnedEngineer)
        {
            Debug.LogError("[PlayerLoadoutSpawner] 对象池无法生成工程师。", this);
            return false;
        }
        EngineerController controller = spawnedEngineer.GetComponent<EngineerController>();
        if (!controller || !controller.isActiveAndEnabled)
        {
            Debug.LogError("[PlayerLoadoutSpawner] 工程师预制体缺少已启用的 EngineerController。", spawnedEngineer);
            pool.Release(spawnedEngineer);
            spawnedEngineer = null;
            return false;
        }

        // 出生点规则：大本营前（正面朝向敌方一侧的外沿 + 小间距）。
        // 场景配置的 engineerSpawnPoint 只在大本营缺失时作为兜底。
        Transform spawnTransform = engineerSpawnPoint ? engineerSpawnPoint : transform;
        Vector3 spawnPos = spawnTransform.position;
        Quaternion spawnRot = spawnTransform.rotation;

        GameObject mainBase = StageObjectInstantiator.LastFriendlyMainBase;
        if (mainBase && mainBase.activeInHierarchy)
        {
            GameObjectProperty baseProp = mainBase.GetComponent<GameObjectProperty>();
            float halfWidth = baseProp != null
                ? Mathf.Max(1, baseProp.occupySpace.x) * 0.5f
                : 1f;
            spawnPos = mainBase.transform.position + Vector3.right * (halfWidth + 0.9f);
            spawnRot = Quaternion.identity;
        }

        bool useStageSpawn = stage != null && stage.hasPlayerSpawnGridPosition;
        if (useStageSpawn)
        {
            Vector2Int cell = stage.playerSpawnGridPosition;
            spawnPos = new Vector3(cell.x + .5f, cell.y + .5f, spawnPos.z);
            if (MapCells.Instance) spawnPos = MapCells.Instance.ClampToMap(spawnPos);
            spawnRot = Quaternion.identity;
        }

        controller.AssignControl(null, totalLevel);
        controller.PlaceAtSpawn(spawnPos, spawnRot, useStageSpawn);

        // 等级上下文注入：出战单位按玩家成长等级结算 Buff 等级（队伍固定为 1）。
        GameObjectProperty engineerProp = spawnedEngineer.GetComponent<GameObjectProperty>();
        if (engineerProp != null)
        {
            engineerProp.side = 1;
            engineerProp.defenseMagicLevel = UserGlobalInfo.Instance ? Mathf.Max(1, UserGlobalInfo.Instance.DefenseMagicLevel) : 1;
            engineerProp.attackMagicLevel = UserGlobalInfo.Instance ? Mathf.Max(1, UserGlobalInfo.Instance.AttackMagicLevel) : 1;
        }

        // 图鉴“获得”标记：玩家出战该工程师即视为已获得，解锁对应图鉴。
        BookProgress.MarkOwned(engineer.PrefabKey);
        EngineerWeaponEquipment.Apply(controller, weaponIndex, playerStarter: true);
        SpawnRaceEffect(controller, resourceManager, pool);
        return true;
    }

    /// <summary>在退出局内状态时归还工程师和可选的种族效果。</summary>
    public void ReleaseSpawnedEngineer()
    {
        GameObjectPool pool = GameObjectPool.Instance;
        if (pool && spawnedRaceEffect) pool.Release(spawnedRaceEffect);
        if (pool && spawnedEngineer) pool.Release(spawnedEngineer);
        spawnedRaceEffect = null;
        spawnedEngineer = null;
    }

    private void OnDisable() => ReleaseSpawnedEngineer();

    private void SpawnRaceEffect(
        EngineerController engineer,
        ResourceManager resourceManager,
        GameObjectPool pool)
    {
        if (!loadout.TryGetSelectedRace(out RaceDefinition race) ||
            string.IsNullOrWhiteSpace(race.RuntimeEffectPrefabKey))
            return;

        GameObject effectPrefab = resourceManager.GetGameObject(race.RuntimeEffectPrefabKey);
        if (!effectPrefab)
        {
            Debug.LogWarning("[PlayerLoadoutSpawner] 种族效果预制体未预载。", this);
            return;
        }

        spawnedRaceEffect = pool.Get(effectPrefab);
        IRaceRuntimeEffect effect = spawnedRaceEffect.GetComponent(
            typeof(IRaceRuntimeEffect)) as IRaceRuntimeEffect;
        if (effect != null)
        {
            effect.Initialize(race, engineer);
            return;
        }

        Debug.LogError("[PlayerLoadoutSpawner] 种族效果根节点缺少 IRaceRuntimeEffect。", spawnedRaceEffect);
        pool.Release(spawnedRaceEffect);
        spawnedRaceEffect = null;
    }
}
