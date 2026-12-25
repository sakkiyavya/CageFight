using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

#if UNITY_EDITOR
using UnityEditor;
#endif


public enum ResourceState
{
    None,
    Loading,
    LoadComplete,
    Unloading,
    UnloadComplete,
    LoadFailed
}

/// <summary>
/// 全局资源管理器
/// 负责所有动态资源的异步加载、缓存和释放
/// </summary>
public class ResourceManager : MonoBehaviour
{
    #if UNITY_EDITOR
    [FormerlySerializedAs("editorLevelConfig")]
    public StageConfig editorStageConfig;                                                                                                   // 编辑器中用于直接预览和加载的关卡配置。
    #endif
    public static ResourceManager Instance { get; private set; }

    [Header("各类注册表")]
    [Tooltip("Prefab 映射表，负责将纯文本的 prefabKey 映射到实际的 AssetReference")]
    [SerializeField] private PrefabRegistry prefabRegistry;                                                                                 // 预制体资源键到 Addressables 引用的注册表。

    [Tooltip("Texture 映射表")]
    [SerializeField] private TextureRegistry textureRegistry;                                                                               // 纹理资源键到 Addressables 引用的注册表。

    [Tooltip("Audio 映射表")]
    [SerializeField] private AudioRegistry audioRegistry;                                                                                   // 音频资源键到 Addressables 引用的注册表。

    [Tooltip("AnimationClip 映射表")]
    [SerializeField] private AnimationClipRegistry animationClipRegistry;                                                                   // 动画片段资源键到 Addressables 引用的注册表。

    [Tooltip("AnimatorController 映射表")]
    [SerializeField] private AnimatorControllerRegistry animatorControllerRegistry;                                                         // 动画控制器资源键到 Addressables 引用的注册表。

    [Tooltip("Sprite 映射表（支持多图切片子图）")]
    [SerializeField] private SpriteRegistry spriteRegistry;                                                                                 // 精灵资源键到 Addressables 引用的注册表。

    [Tooltip("工程师、种族与法术的稳定 ID 注册表")]
    [SerializeField] private LoadoutDefinitionRegistry loadoutDefinitionRegistry;

    [Header("局内公共资源（所有关卡自动预载）")]
    [SerializeField] private List<string> commonPrefabs = new List<string> { "Build Animation", "Cast spell", "Bullet-Arrow", "Bullet-Thunderstorm", "ConnectMasterCircle", "cheese", "UPanime", "UnitVisualFollower", "EngineerHealParticles", "LightningBeam", "attack punish", "move punish", "Bullet-Mass-produce mouse", "Bullet-BabaDoctor Believer" };
    [SerializeField] private List<string> commonAudios = new List<string> { "Build", "UP", "Arrow-Shoot" };
    [SerializeField] private List<string> persistentAudios = new List<string> { "Cage door", "Begin", "Huge buff", "Violent", "Zip buff", "False life", "Cold dbuff", "paralysed dbuff", "BOOM.LV.3", "BOOM.LV.1", "Mechanical reinforcement ore" };
    [SerializeField] private List<string> commonAnimatorControllers = new List<string> { "Build Animation AC" };
    [SerializeField] private List<string> commonSprites = new List<string> { "Build Animation_6", "State1 AP_1", "State1 AP_32", "State1 AP_6", "Bullet3 AP_1", "Buff1 AP_0" };

    private int _stageGeneration;
    private sealed class StageRequest
    {
        public UnityEngine.Object Result;
        public bool Done;
    }

    private readonly Dictionary<ResourceDependency, StageRequest> _loadingAssets =
        new Dictionary<ResourceDependency, StageRequest>();
    // One shared combat bundle serves both teams. Keep the handle while cached sprites and materials can outlive a stage.
    private AsyncOperationHandle<UniversalEngineerWeaponSettings> _weapons;
    private AsyncOperationHandle<AudioClip> _chapterMusic;
    private string _chapterMusicKey;
    internal UniversalEngineerWeaponSettings WeaponSettings =>
        _weapons.IsValid() && _weapons.Status == AsyncOperationStatus.Succeeded ? _weapons.Result : null;

    public ResourceState CurrentState { get; private set; } = ResourceState.None;                                                           // 当前关卡资源加载或卸载所处的阶段。
    public bool IsLoadoutRegistryReady => loadoutDefinitionRegistry != null;
    internal bool HasPendingStageAssets => _loadingAssets.Count != 0;
    private bool loadingRegistries = false;

    public event Action OnLoadComplete;                                                                                                     // 当前关卡所需资源全部进入缓存后触发。
    public event Action OnUnloadComplete;                                                                                                   // 已持有资源全部释放并清空缓存后触发。

    // --- 私有缓存字典 ---
    private Dictionary<string, GameObject> _gameObjectDict = new Dictionary<string, GameObject>();                                          // 已加载预制体按资源键建立的缓存。
    private Dictionary<string, AudioClip> _audioDict = new Dictionary<string, AudioClip>();                                                 // 已加载音频片段按资源键建立的缓存。
    private readonly Dictionary<string, AudioClip> _persistentAudioDict = new Dictionary<string, AudioClip>();
    private Dictionary<string, Texture2D> _textureDict = new Dictionary<string, Texture2D>();                                               // 已加载纹理按资源键建立的缓存。
    private Dictionary<string, AnimationClip> _animationDict = new Dictionary<string, AnimationClip>();                                     // 已加载动画片段按资源键建立的缓存。
    private Dictionary<string, RuntimeAnimatorController> _animatorControllerDict = new Dictionary<string, RuntimeAnimatorController>();    // 已加载动画控制器按资源键建立的缓存。
    private Dictionary<string, Sprite> _spriteDict = new Dictionary<string, Sprite>();                                                      // 已加载精灵按资源键建立的缓存。
    public List<string> _spriteKeys = new List<string>();                                                                                   // 当前缓存中可供调试或界面查询的精灵资源键。
    private readonly Dictionary<string, Sprite> _presentationSprites = new Dictionary<string, Sprite>();

    // 统一管理所有加载成功后的句柄，以便统一释放
    private List<AsyncOperationHandle> _handlesToRelease = new List<AsyncOperationHandle>();                                                // 由本管理器持有、卸载关卡时必须释放的 Addressables 句柄。
    private readonly List<AsyncOperationHandle> _persistentAudioHandles = new List<AsyncOperationHandle>();
    private readonly List<AsyncOperationHandle> _presentationSpriteHandles = new List<AsyncOperationHandle>();
    private readonly List<AsyncOperationHandle> _registryHandles = new List<AsyncOperationHandle>();
    private readonly List<AsyncOperationHandle> _pendingHandles = new List<AsyncOperationHandle>();

    // Register ownership before yielding, including multiple acquisitions of the same handle.
    private IEnumerator AwaitOwnedOperation(AsyncOperationHandle handle)
    {
        _pendingHandles.Add(handle);
        return AwaitCompletion(handle);
    }

    private IEnumerator AwaitCompletion(AsyncOperationHandle handle)
    {
        if (!handle.IsDone) yield return handle;
        _pendingHandles.Remove(handle);
    }

    private static IEnumerable<string> MergeKeys(List<string> stageKeys, List<string> commonKeys)
    {
        if (stageKeys != null)
            foreach (string key in stageKeys) yield return key;
        if (commonKeys != null)
            foreach (string key in commonKeys) yield return key;
    }

    /// <summary>按键和目标类型查询位置；缺失或类型不匹配时只警告，不发起必然失败的资源加载。</summary>
    private IEnumerator ResolveResourceLocation(
        string key, object addressableKey, Type resourceType, Action<IResourceLocation> onResolved)
    {
        var handle = Addressables.LoadResourceLocationsAsync(addressableKey, resourceType);
        yield return AwaitOwnedOperation(handle);
        IResourceLocation location = null;
        if (handle.Status == AsyncOperationStatus.Succeeded && handle.Result != null && handle.Result.Count > 0)
            location = handle.Result[0];

        if (location == null)
            Debug.LogWarning($"[ResourceManager] 未找到匹配的 Addressable 资源，已跳过。Key: {key}, Type: {resourceType.Name}", this);

        if (handle.IsValid()) Addressables.Release(handle);
        onResolved(location);
    }

    #region 生命周期与回调
    /// <summary>
    /// 建立资源管理器单例，并在编辑器中同步查找注册表，或在玩家构建中启动注册表异步加载。
    /// </summary>
    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        EnsureCommonResources();

        // 加载所有 Registry：Editor 下直接从文件系统加载，Runtime 通过 Addressables 加载
#if UNITY_EDITOR
        prefabRegistry           = LoadRegistryEditor<PrefabRegistry>();
        textureRegistry          = LoadRegistryEditor<TextureRegistry>();
        audioRegistry            = LoadRegistryEditor<AudioRegistry>();
        animationClipRegistry    = LoadRegistryEditor<AnimationClipRegistry>();
        animatorControllerRegistry = LoadRegistryEditor<AnimatorControllerRegistry>();
        spriteRegistry           = LoadRegistryEditor<SpriteRegistry>();
        loadoutDefinitionRegistry = LoadRegistryEditor<LoadoutDefinitionRegistry>();
        audioRegistry?.Initialize();
        StartCoroutine(PreloadPersistentAudios());

#else
        loadingRegistries = true;
        StartCoroutine(LoadAllRegistriesRuntime());
#endif
    }

    private void EnsureCommonResources()
    {
        if (commonPrefabs == null) commonPrefabs = new List<string>();
        if (commonAudios == null) commonAudios = new List<string>();
        if (commonAnimatorControllers == null) commonAnimatorControllers = new List<string>();
        if (commonSprites == null) commonSprites = new List<string>();

        if (!commonPrefabs.Contains("Build Animation")) commonPrefabs.Add("Build Animation");
        if (!commonPrefabs.Contains("Cast spell")) commonPrefabs.Add("Cast spell");
        if (!commonPrefabs.Contains("Bullet-Arrow")) commonPrefabs.Add("Bullet-Arrow");
        if (!commonPrefabs.Contains("Bullet-Thunderstorm")) commonPrefabs.Add("Bullet-Thunderstorm");
        if (!commonPrefabs.Contains("ConnectMasterCircle")) commonPrefabs.Add("ConnectMasterCircle");
        if (!commonPrefabs.Contains("cheese")) commonPrefabs.Add("cheese");
        if (!commonPrefabs.Contains("UPanime")) commonPrefabs.Add("UPanime");
        if (!commonPrefabs.Contains("UnitVisualFollower")) commonPrefabs.Add("UnitVisualFollower");
        if (!commonPrefabs.Contains("EngineerHealParticles")) commonPrefabs.Add("EngineerHealParticles");
        if (!commonPrefabs.Contains("LightningBeam")) commonPrefabs.Add("LightningBeam");
        if (!commonPrefabs.Contains("attack punish")) commonPrefabs.Add("attack punish");
        if (!commonPrefabs.Contains("move punish")) commonPrefabs.Add("move punish");
        if (!commonPrefabs.Contains("Bullet-Mass-produce mouse")) commonPrefabs.Add("Bullet-Mass-produce mouse");
        if (!commonPrefabs.Contains("Bullet-BabaDoctor Believer")) commonPrefabs.Add("Bullet-BabaDoctor Believer");
        if (!commonAudios.Contains("Build")) commonAudios.Add("Build");
        if (!commonAudios.Contains("UP")) commonAudios.Add("UP");
        // 暖木点击声随包加载，旧场景仍序列化了远程 UI Click，跳过重复下载。
        commonAudios.Remove("UI Click");
        if (!commonAudios.Contains("Arrow-Shoot")) commonAudios.Add("Arrow-Shoot");
        if (persistentAudios == null) persistentAudios = new List<string>();
        persistentAudios.Remove("UI Click");
        if (!persistentAudios.Contains("Cage door")) persistentAudios.Add("Cage door");
        if (!persistentAudios.Contains("Begin")) persistentAudios.Add("Begin");
        if (!persistentAudios.Contains("Huge buff")) persistentAudios.Add("Huge buff");
        if (!persistentAudios.Contains("Violent")) persistentAudios.Add("Violent");
        if (!persistentAudios.Contains("Zip buff")) persistentAudios.Add("Zip buff");
        if (!persistentAudios.Contains("False life")) persistentAudios.Add("False life");
        if (!persistentAudios.Contains("Cold dbuff")) persistentAudios.Add("Cold dbuff");
        if (!persistentAudios.Contains("paralysed dbuff")) persistentAudios.Add("paralysed dbuff");
        if (!persistentAudios.Contains("BOOM.LV.3")) persistentAudios.Add("BOOM.LV.3");
        if (!persistentAudios.Contains("BOOM.LV.1")) persistentAudios.Add("BOOM.LV.1");
        if (!persistentAudios.Contains("Mechanical reinforcement ore")) persistentAudios.Add("Mechanical reinforcement ore");
        if (!commonAnimatorControllers.Contains("Build Animation AC")) commonAnimatorControllers.Add("Build Animation AC");
        if (!commonSprites.Contains("Build Animation_6")) commonSprites.Add("Build Animation_6");
        if (!commonSprites.Contains("State1 AP_1")) commonSprites.Add("State1 AP_1");
        if (!commonSprites.Contains("State1 AP_32")) commonSprites.Add("State1 AP_32");
        if (!commonSprites.Contains("State1 AP_6")) commonSprites.Add("State1 AP_6");
        if (!commonSprites.Contains("Bullet3 AP_1")) commonSprites.Add("Bullet3 AP_1");
        if (!commonSprites.Contains("Buff1 AP_0")) commonSprites.Add("Buff1 AP_0");
        // 伤害跳字数字贴图（UIImage number_0..number_9）：随关卡资源预载，首条伤害即用贴图模式。
        // 全部来自同一图集，一次性缓存，开销可忽略。
        for (int i = 0; i < 10; i++)
        {
            string digitKey = "number_" + i;
            if (!commonSprites.Contains(digitKey)) commonSprites.Add(digitKey);
        }
    }

    /// <summary>
    /// 当前资源管理器销毁时清除静态单例引用。
    /// </summary>
    private void OnDestroy()
    {
        RemoteStartup.Instance?.HideLoading(this);
        StopAllCoroutines();
        ReleaseOwnedHandles(_pendingHandles);
        ReleaseOwnedHandles(_handlesToRelease);
        ReleaseOwnedHandles(_persistentAudioHandles);
        ReleaseOwnedHandles(_presentationSpriteHandles);
        ReleaseOwnedHandles(_registryHandles);
        if (_weapons.IsValid()) Addressables.Release(_weapons);
        if (_chapterMusic.IsValid()) Addressables.Release(_chapterMusic);
        _persistentAudioDict.Clear();
        if (Instance == this)
            Instance = null;
    }
    #endregion

    #region 注册表加载与初始化
#if UNITY_EDITOR
    /// <summary>
    /// 编辑器下：从 AssetDatabase 搜索并加载指定类型的 Registry SO。
    /// 文件名和类名相同（如 PrefabRegistry.asset）。
    /// </summary>
    /// <typeparam name="T">需要查找的注册表 ScriptableObject 类型。</typeparam>
    /// <returns>找到的第一个注册表资产；没有匹配资产或加载失败时返回 <see langword="null"/>。</returns>
    private static T LoadRegistryEditor<T>() where T : ScriptableObject
    {
        string typeName = typeof(T).Name;
        string[] guids = AssetDatabase.FindAssets($"{typeName} t:{typeName}");
        if (guids.Length == 0)
        {
            Debug.LogWarning($"[ResourceManager] Editor: 未找到 {typeName}！请确认资产已存在且文件名与类名一致。");
            return null;
        }
        string path = AssetDatabase.GUIDToAssetPath(guids[0]);
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null)
            Debug.LogWarning($"[ResourceManager] Editor: 加载 {typeName} 失败，路径：{path}");
        return asset;
    }
#else
    /// <summary>
    /// 在玩家构建中按类型名依次加载全部资源注册表，并在全部加载完成后初始化各注册表的键索引。
    /// </summary>
    /// <returns>等待所有注册表 Addressables 请求依次完成的协程。</returns>
    private IEnumerator LoadAllRegistriesRuntime()
    {
        // These registries share their bundles and have no ordering dependencies.
        yield return LoadTogether(new List<IEnumerator>
        {
            LoadRegistryRuntime<PrefabRegistry>(r => prefabRegistry = r),
            LoadRegistryRuntime<TextureRegistry>(r => textureRegistry = r),
            LoadRegistryRuntime<AudioRegistry>(r => audioRegistry = r),
            LoadRegistryRuntime<AnimationClipRegistry>(r => animationClipRegistry = r),
            LoadRegistryRuntime<AnimatorControllerRegistry>(r => animatorControllerRegistry = r),
            LoadRegistryRuntime<SpriteRegistry>(r => spriteRegistry = r),
            LoadRegistryRuntime<LoadoutDefinitionRegistry>(r => loadoutDefinitionRegistry = r)
        }, stageBound: false);

        // 初始化已加载的 Registry
        prefabRegistry?.Initialize();
        textureRegistry?.Initialize();
        audioRegistry?.Initialize();
        animationClipRegistry?.Initialize();
        animatorControllerRegistry?.Initialize();
        spriteRegistry?.Initialize();
        loadoutDefinitionRegistry?.Initialize();

        loadingRegistries = false;
        yield return PreloadPersistentAudios();

        Debug.Log("[ResourceManager] 所有 Registry 加载完成。");
    }

    /// <summary>
    /// 使用注册表类型名作为 Addressables 键加载单个注册表，保存成功句柄并通过回调返回结果。
    /// </summary>
    /// <typeparam name="T">需要加载的注册表 ScriptableObject 类型。</typeparam>
    /// <param name="onDone">加载完成后接收注册表实例或空值的回调。</param>
    /// <returns>等待单个注册表加载完成的协程。</returns>
    private IEnumerator LoadRegistryRuntime<T>(Action<T> onDone) where T : ScriptableObject
    {
        string key = typeof(T).Name;                                                                                                        // 注册表使用的 Addressables 键。
        var handle = Addressables.LoadAssetAsync<T>(key);
        yield return AwaitOwnedOperation(handle);
        if (handle.Status == AsyncOperationStatus.Succeeded)
        {
            _registryHandles.Add(handle);
            onDone?.Invoke(handle.Result);
        }
        else
        {
            Debug.LogError($"[ResourceManager] Runtime: 加载 {key} 失败！请确认 Addressables 中已配置该 Key。");
            if (handle.IsValid()) Addressables.Release(handle);
            onDone?.Invoke(null);
        }

    }
#endif
    #endregion


    
    #region 缓存资源查询
    // One loadout for the whole match. Enemy teams still use their own race IDs.
    internal RaceDefinition BattleRace { get; private set; }
    internal string PlayerRaceId => BattleRace ? BattleRace.Id : UserGlobalInfo.Instance?.SelectedRaceId;

    internal void BindBattleRace(RaceDefinition race) => BattleRace = race;

    /// <summary>
    /// 从当前关卡的预制体缓存中按资源键查询对象。
    /// </summary>
    /// <param name="key">预制体资源键。</param>
    /// <returns>已加载的预制体；缓存中不存在时返回 <see langword="null"/>。</returns>
    public GameObject GetGameObject(string key)
    {
        return _gameObjectDict.TryGetValue(key, out var res) ? res : null;
    }

    /// <summary>
    /// 从当前关卡的音频缓存中按资源键查询片段。
    /// </summary>
    /// <param name="key">音频资源键。</param>
    /// <returns>已加载的音频片段；缓存中不存在时返回 <see langword="null"/>。</returns>
    public AudioClip GetAudio(string key)
    {
        if (_audioDict.TryGetValue(key, out var res)) return res;
        return _persistentAudioDict.TryGetValue(key, out res) ? res : null;
    }

    private IEnumerator PreloadPersistentAudios(bool combat = false)
    {
        if (persistentAudios == null) yield break;
        while (loadingRegistries) yield return null;
        audioRegistry?.Initialize();
        var jobs = new List<IEnumerator>();
        foreach (string key in persistentAudios)
        {
            bool menuClip = key == "Cage door" || key == "Begin";
            if (menuClip == combat || string.IsNullOrEmpty(key) || _persistentAudioDict.ContainsKey(key)) continue;
            jobs.Add(LoadPersistentAudio(key));
        }
        yield return LoadTogether(jobs, stageBound: false);
    }

    private IEnumerator LoadPersistentAudio(string key)
    {
        IResourceLocation location = null;
        yield return ResolveResourceLocation(key, ResolveRegisteredKey<AudioClip>(key), typeof(AudioClip), result => location = result);
        if (location == null) yield break;
        var handle = Addressables.LoadAssetAsync<AudioClip>(location);
        yield return AwaitOwnedOperation(handle);
        if (handle.Status == AsyncOperationStatus.Succeeded)
        {
            _persistentAudioDict[key] = handle.Result;
            _persistentAudioHandles.Add(handle);
        }
        else
        {
            Debug.LogError($"[ResourceManager] 持久音频加载失败：{key}");
            if (handle.IsValid()) Addressables.Release(handle);
        }
    }

    // Wait for the home frame. No stage is selected, spawned or advanced by this work.
    internal IEnumerator WarmBattleAssets()
    {
        yield return null;
        if (!SceneFSM.Instance || SceneFSM.Instance.CurrentStateEnum != GameState.Menu) yield break;
        FairyGuiPackageLoader.EnsureReady("StageSelect");
        FairyGuiPackageLoader.EnsureReady("Battle");
        yield return null;
        if (CurrentState != ResourceState.None) yield break;
        BeginWeaponLoad();
        // Only predict chapter one for a new campaign. Returning players may select either chapter.
        if (UserGlobalInfo.Instance && !UserGlobalInfo.Instance.IsStageCleared(1, false))
            PrepareChapterMusic(SceneFSM.Instance?.BattleMusicKey);
    }

    private void BeginWeaponLoad()
    {
        if (_weapons.IsValid() && _weapons.Status == AsyncOperationStatus.Failed)
        {
            Addressables.Release(_weapons);
            _weapons = default;
        }
        if (!_weapons.IsValid())
            _weapons = Addressables.LoadAssetAsync<UniversalEngineerWeaponSettings>(UniversalEngineerWeaponSettings.ResourceName);
    }

    // Retain at most one track. The normal stage request uses the same Addressables location,
    // including its usual fallback and stage-scoped reference, even if a speculative load failed.
    private void PrepareChapterMusic(string key)
    {
#if !UNITY_EDITOR
        if (_chapterMusic.IsValid())
        {
            if (_chapterMusicKey == key && _chapterMusic.Status != AsyncOperationStatus.Failed) return;
            Addressables.Release(_chapterMusic);
            _chapterMusic = default;
        }
        _chapterMusicKey = key;
        if (!string.IsNullOrEmpty(key))
            _chapterMusic = Addressables.LoadAssetAsync<AudioClip>(ResolveRegisteredKey<AudioClip>(key));
#endif
    }

    /// <summary>
    /// 从当前关卡的纹理缓存中按资源键查询纹理。
    /// </summary>
    /// <param name="key">纹理资源键。</param>
    /// <returns>已加载的纹理；缓存中不存在时返回 <see langword="null"/>。</returns>
    public Texture2D GetTexture(string key)
    {
        return _textureDict.TryGetValue(key, out var res) ? res : null;
    }

    /// <summary>
    /// 从当前关卡的动画缓存中按资源键查询动画片段。
    /// </summary>
    /// <param name="key">动画片段资源键。</param>
    /// <returns>已加载的动画片段；缓存中不存在时返回 <see langword="null"/>。</returns>
    public AnimationClip GetAnimation(string key)
    {
        return _animationDict.TryGetValue(key, out var res) ? res : null;
    }

    /// <summary>
    /// 从当前关卡的动画控制器缓存中按资源键查询控制器。
    /// </summary>
    /// <param name="key">动画控制器资源键。</param>
    /// <returns>已加载的动画控制器；缓存中不存在时返回 <see langword="null"/>。</returns>
    public RuntimeAnimatorController GetAnimatorController(string key)
    {
        return _animatorControllerDict.TryGetValue(key, out var res) ? res : null;
    }

    /// <summary>
    /// 按资源键查询当前关卡或菜单展示缓存中的精灵。
    /// </summary>
    /// <param name="key">精灵资源键。</param>
    /// <returns>已加载的精灵；缓存中不存在时返回 <see langword="null"/>。</returns>
    public Sprite GetSprite(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        if (_spriteDict.TryGetValue(key, out var stageSprite) && stageSprite) return stageSprite;
        return _presentationSprites.TryGetValue(key, out var presentation) ? presentation : null;
    }

    #region 选装定义查询（负责人决议 2026-08-22：保留并正式接管为框架 API）
    /// <summary>
    /// 选装（工程师/种族/法术）定义查询入口。数据归属：全部选装定义来自 LoadoutDefinitionRegistry
    /// （编辑器构建生成、ResourceManager 初始化期解析缓存）。加载时机：仅菜单/出战准备期查询，
    /// 禁止在战斗热路径查询。失败策略：ID 未注册时返回 false/空，调用方须给出可定位警告。
    /// 调用边界：仅选装 UI、出战生成（PlayerLoadoutSpawner）与法术条可依赖本组 API。
    /// </summary>
    /// <summary>按稳定 ID 解析工程师定义；定义资源只从 LoadoutDefinitionRegistry 取得。</summary>
    public bool TryGetEngineer(string id, out EngineerDefinition definition)
    {
        definition = null;
        return loadoutDefinitionRegistry &&
            loadoutDefinitionRegistry.TryGetEngineer(id, out definition);
    }

    /// <summary>按稳定 ID 解析种族定义；定义资源只从 LoadoutDefinitionRegistry 取得。</summary>
    public bool TryGetRace(string id, out RaceDefinition definition)
    {
        definition = null;
        return loadoutDefinitionRegistry &&
            loadoutDefinitionRegistry.TryGetRace(id, out definition);
    }

    /// <summary>按稳定 ID 解析法术定义；定义资源只从 LoadoutDefinitionRegistry 取得。</summary>
    public bool TryGetSpell(string id, out SpellDefinition definition)
    {
        definition = null;
        return loadoutDefinitionRegistry &&
            loadoutDefinitionRegistry.TryGetSpell(id, out definition);
    }

    /// <summary>取得注册表定义的初始出战配置；缺少注册表时返回 false。</summary>
    public bool TryGetDefaultLoadout(
        out string engineerId,
        out string raceId,
        out string spellSlot1Id,
        out string spellSlot2Id)
    {
        engineerId = raceId = spellSlot1Id = spellSlot2Id = string.Empty;
        return loadoutDefinitionRegistry && loadoutDefinitionRegistry.TryGetDefaultLoadout(
            out engineerId,
            out raceId,
            out spellSlot1Id,
            out spellSlot2Id);
    }

    public IReadOnlyList<EngineerDefinition> EngineerDefinitions =>
        loadoutDefinitionRegistry ? loadoutDefinitionRegistry.EngineerDefinitions :
        Array.Empty<EngineerDefinition>();

    public IReadOnlyList<RaceDefinition> RaceDefinitions =>
        loadoutDefinitionRegistry ? loadoutDefinitionRegistry.RaceDefinitions :
        Array.Empty<RaceDefinition>();

    public IReadOnlyList<SpellDefinition> SpellDefinitions =>
        loadoutDefinitionRegistry ? loadoutDefinitionRegistry.SpellDefinitions :
        Array.Empty<SpellDefinition>();
    #endregion

    /// <summary>
    /// 通过 PrefabRegistry 预载一个预制体到当前缓存。该协程仅用于菜单和关卡加载期，
    /// 不应从攻击或逐帧逻辑调用。
    /// </summary>
    public IEnumerator LoadRegisteredGameObject(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || _gameObjectDict.ContainsKey(key)) yield break;
        if (!prefabRegistry)
        {
            Debug.LogWarning("[ResourceManager] PrefabRegistry 未就绪，已跳过选装资源预载。", this);
            yield break;
        }

#if UNITY_EDITOR
        GameObject editorPrefab = prefabRegistry.GetPrefab(key);
        if (editorPrefab)
        {
            _gameObjectDict[key] = editorPrefab;
            yield break;
        }
#endif

        AssetReferenceGameObject reference = prefabRegistry.GetReference(key);
        if (reference == null || !reference.RuntimeKeyIsValid())
        {
            Debug.LogWarning($"[ResourceManager] 未注册预制体，已跳过。Key：{key}", this);
            yield break;
        }

        yield return CoLoadExtraResource<GameObject>(key, null);
    }

    /// <summary>
    /// 通过 SpriteRegistry 预载一个图标到当前缓存。该协程仅用于菜单和关卡加载期。
    /// </summary>
    public IEnumerator LoadRegisteredSprite(string key) => LoadRegisteredSprite(key, false);

    /// <summary>保留菜单和选关使用的图标，直到资源管理器销毁。</summary>
    public IEnumerator LoadPresentationSprite(string key) => LoadRegisteredSprite(key, true);

    private IEnumerator LoadRegisteredSprite(string key, bool presentation)
    {
        if (string.IsNullOrWhiteSpace(key)) yield break;
        while (this && loadingRegistries) yield return null;
        if (!this) yield break;
        var cache = presentation ? _presentationSprites : _spriteDict;
        if (cache.TryGetValue(key, out var cached) && cached) yield break;
        if (!presentation && GetSprite(key)) yield break;
        if (!spriteRegistry)
        {
            Debug.LogWarning("[ResourceManager] SpriteRegistry 未就绪，已跳过选装图标预载。", this);
            yield break;
        }

#if UNITY_EDITOR
        Sprite editorSprite = spriteRegistry.GetAsset(key);
        if (editorSprite)
        {
            cache[key] = editorSprite;
            if (!presentation && !_spriteKeys.Contains(key)) _spriteKeys.Add(key);
            yield break;
        }
#endif

        AssetReferenceT<Sprite> reference = spriteRegistry.GetReference(key);
        if (reference == null || !reference.RuntimeKeyIsValid())
        {
            Debug.LogWarning($"[ResourceManager] 未注册 Sprite，已跳过。Key：{key}", this);
            yield break;
        }

        int generation = _stageGeneration;
        IResourceLocation location = null;
        yield return ResolveResourceLocation(key, reference, typeof(Sprite), result => location = result);
        if (location == null || (!presentation && generation != _stageGeneration)) yield break;
        var handle = Addressables.LoadAssetAsync<Sprite>(location);
        yield return AwaitOwnedOperation(handle);
        if (presentation || generation == _stageGeneration)
        {
            if (handle.Status == AsyncOperationStatus.Succeeded && handle.Result)
            {
                if (!cache.TryGetValue(key, out var existing) || !existing)
                {
                    cache[key] = handle.Result;
                    if (!presentation && !_spriteKeys.Contains(key)) _spriteKeys.Add(key);
                    (presentation ? _presentationSpriteHandles : _handlesToRelease).Add(handle);
                    yield break;
                }
            }
            else Debug.LogError($"[ResourceManager] 预载图标失败：{key}", this);
        }
        if (handle.IsValid()) Addressables.Release(handle);
    }
    #endregion

    // --- 生命周期管理 ---

    #region 关卡资源加载
    /// <summary>
    /// 清理上一关资源后启动当前关卡所需资源的异步预加载。
    /// 已处于加载状态或全部注册表均不可用时拒绝重复请求。
    /// </summary>
    /// <param name="stage">需要扫描并加载资源的关卡配置。</param>
    /// <returns>是否成功启动加载协程。</returns>
    /// <param name="battleMusicKey">进入战斗后播放的背景音乐资源键。</param>
    public bool LoadStageResources(StageConfig stage, string battleMusicKey = null)
    {
        if (stage == null || !isActiveAndEnabled)
        {
            Debug.LogWarning("[ResourceManager] 关卡配置为空或资源管理器未启用，无法开始加载。", this);
            return false;
        }
        if (CurrentState == ResourceState.Loading)
        {
            Debug.LogWarning("[ResourceManager] 当前正在加载中，请勿重复调用！");
            return false;
        }

        if (prefabRegistry == null && textureRegistry == null && audioRegistry == null && 
            animationClipRegistry == null && animatorControllerRegistry == null)
        {
            Debug.LogError("[ResourceManager] 所有 Registry 均未配置！无法预加载任何资源。");
            return false;
        }

        UnloadStageResource();
        CurrentState = ResourceState.Loading;
        RemoteStartup.GetForStageLoading()?.ShowLoading(this);
        StartCoroutine(CoLoadStageResourcesWithOverlay(stage, _stageGeneration, battleMusicKey));
        return true;
    }

    private IEnumerator CoLoadStageResourcesWithOverlay(StageConfig stage, int generation, string battleMusicKey)
    {
        try
        {
            // 先显示一帧加载动画，再开始目录检查和资源加载。
            yield return null;
            if (generation != _stageGeneration) yield break;
            yield return CoLoadStageResources(stage, generation, battleMusicKey);
        }
        finally
        {
            if (generation == _stageGeneration) RemoteStartup.Instance?.HideLoading(this);
        }
    }

    /// <summary>
    /// 检查并更新 Addressables Catalog，扫描关卡配置中的资源键和目标类型，
    /// 按对应注册表解析并加载资源，写入类型缓存后发布加载完成事件。
    /// </summary>
    /// <param name="stage">提供全部关卡对象及资源键的关卡配置。</param>
    /// <returns>等待 Catalog 更新和所有资源加载完成的协程。</returns>
    private IEnumerator CoLoadStageResources(StageConfig stage, int generation, string battleMusicKey)
    {
        // Use the catalog initialized at startup throughout the session.
        // Updating here would delay entry and could mix in-memory assets from different versions.
        if (generation != _stageGeneration) yield break;

        BeginWeaponLoad();
        PrepareChapterMusic(battleMusicKey);

        // 初始化所有已配置的注册表
        if (prefabRegistry != null) prefabRegistry.Initialize();
        if (textureRegistry != null) textureRegistry.Initialize();
        if (audioRegistry != null) audioRegistry.Initialize();
        if (animationClipRegistry != null) animationClipRegistry.Initialize();
        if (animatorControllerRegistry != null) animatorControllerRegistry.Initialize();
        if (spriteRegistry != null) spriteRegistry.Initialize();

        // A logical name may identify different types. Include the type in every
        // stage request key so (for example) a sound cannot replace a prefab.
        var requests = new HashSet<ResourceDependency>();
        AddStageRequests<GameObject>(requests, MergeKeys(stage.prefabs, commonPrefabs));
        AddStageRequests<AudioClip>(requests, MergeKeys(stage.audios, commonAudios));
        if (!string.IsNullOrEmpty(battleMusicKey))
            AddStageRequests<AudioClip>(requests, new[] { battleMusicKey });
        AddStageRequests<Texture2D>(requests, MergeKeys(stage.textures, null));
        AddStageRequests<AnimationClip>(requests, MergeKeys(stage.animationClips, null));
        AddStageRequests<RuntimeAnimatorController>(requests, MergeKeys(stage.animatorControllers, commonAnimatorControllers));
        AddStageRequests<Sprite>(requests, MergeKeys(stage.sprites, commonSprites));
        if (stage.stageId >= 1 && stage.stageId <= 8)
        {
            if (stage.stageId == 1) AddStageRequest<AudioClip>(requests, "DabaDoctor talk1");
            AddStageRequest<Sprite>(requests, "Guide_8");
            AddStageRequest<Sprite>(requests, "Guide_9");
        }
        if (stage.battleGuideDialogues != null)
        {
            foreach (var line in stage.battleGuideDialogues)
            {
                if (line == null || string.IsNullOrWhiteSpace(line.text)) continue;
                AddStageRequest<Sprite>(requests, line.avatarSpriteKey);
                AddStageRequest<AudioClip>(requests, line.audioKey);
            }
        }

        // Resolve and load in the same worker. Do not wait for every location
        // before the first request, or block unrelated requests on a large bundle.
        yield return LoadTogether(new List<IEnumerator> { LoadDependencies(requests), PreloadPersistentAudios(combat: true) });

        if (generation != _stageGeneration) yield break;
        if (!_weapons.IsDone) yield return _weapons;
        if (generation != _stageGeneration) yield break;
        if (!WeaponSettings || !WeaponSettings.IsComplete())
        {
            Debug.LogError($"[ResourceManager] 工程师武器资源加载失败，已取消进关。{_weapons.OperationException?.Message}");
            Addressables.Release(_weapons);
            _weapons = default;
            CurrentState = ResourceState.LoadFailed;
            yield break;
        }
        MessengerOfOrder.WarmDefaultFields(this, 4);
        DiceHandAbility.WarmBattle(this);
        DamageText.PrewarmDigits();
        if (DamageTextPool.Instance) DamageTextPool.Instance.WarmInstances();
        CurrentState = ResourceState.LoadComplete;
        Debug.Log("[ResourceManager] 关卡预加载完成！");
        OnLoadComplete?.Invoke();
    }
    private static void AddStageRequests<T>(HashSet<ResourceDependency> requests, IEnumerable<string> keys)
        where T : UnityEngine.Object
    {
        foreach (string key in keys)
            AddStageRequest<T>(requests, key);
    }

    private static void AddStageRequest<T>(HashSet<ResourceDependency> requests, string key)
        where T : UnityEngine.Object
    {
        if (!string.IsNullOrWhiteSpace(key))
            requests.Add(new ResourceDependency(typeof(T), key));
    }

    // WebGL runs on the main thread. Keep a small sliding window of independent
    // operations while Addressables applies its own limit to network transfers.
    internal IEnumerator LoadTogether(List<IEnumerator> jobs, bool stageBound = true)
    {
        if (jobs.Count == 0) yield break;
        int generation = _stageGeneration;
        int next = 0;
        int workers = Math.Min(8, jobs.Count);
        int remaining = workers;
        IEnumerator Worker()
        {
            try
            {
                while (next < jobs.Count && (!stageBound || generation == _stageGeneration))
                    yield return jobs[next++];
            }
            finally { remaining--; }
        }
        for (int i = 0; i < workers; ++i) StartCoroutine(Worker());
        while (remaining > 0 && (!stageBound || generation == _stageGeneration)) yield return null;
    }

    // Join cold-start requests before the player can open the barracks.
    internal IEnumerator LoadStartingTroops(BuildingTraining barracks)
    {
        var requests = new HashSet<ResourceDependency>();
        foreach (var troop in barracks.Troops)
        {
            if (!troop || troop.HeroOnly || troop.StageEnemyOnly || troop.UnlockLevel != 1 ||
                !BuildingTraining.ShouldPreloadForPlayer(troop)) continue;
            AddStageRequest<GameObject>(requests, troop.PrefabKey);
            AddStageRequest<Sprite>(requests, troop.IconKey);
            AddStageRequest<RuntimeAnimatorController>(requests, troop.AnimatorControllerKey);
            AddStageRequest<Sprite>(requests, troop.AnimationSpriteKey);
        }
        yield return LoadDependencies(requests);
    }

    private IEnumerator LoadDependencies(IEnumerable<ResourceDependency> requests)
    {
        var jobs = new List<IEnumerator>();
        foreach (var request in requests) jobs.Add(CoLoadResourceDependency(request));
        return LoadTogether(jobs);
    }
    #endregion

    #region 额外资源加载
    /// <summary>
    /// 预载指定预制体，以及该预制体和其子物体序列化数据中所有标记了
    /// <see cref="ResourceKeyAttribute"/> 的资源键。GameObject 类型的依赖会继续递归扫描，
    /// 用于保证不在 StageConfig 内的运行时预制体也能在实例化前取得完整资源缓存。
    /// </summary>
    /// <param name="prefabKey">PrefabRegistry 键或 Addressables 键。</param>
    public IEnumerator PreloadGameObjectWithDependencies(string prefabKey)
    {
        if (string.IsNullOrWhiteSpace(prefabKey))
            yield break;

        var pending = new Queue<ResourceDependency>();
        var visited = new HashSet<ResourceDependency>();
        pending.Enqueue(new ResourceDependency(typeof(GameObject), prefabKey));
        int generation = _stageGeneration;
        var wave = new List<ResourceDependency>();
        var scan = new ResourceDependencyScanContext();
        while (pending.Count > 0 && generation == _stageGeneration)
        {
            wave.Clear();
            while (pending.Count > 0)
            {
                var dependency = pending.Dequeue();
                if (visited.Add(dependency)) wave.Add(dependency);
            }
            yield return LoadDependencies(wave);
            if (generation != _stageGeneration) yield break;
            foreach (var dependency in wave)
            {
                if (dependency.ResourceType == typeof(GameObject))
                    QueuePrefabResourceDependencies(GetGameObject(dependency.Key), pending, scan);
            }
        }
    }

    /// <summary>按资源类型加载单项依赖；所有成功加载的资源都会进入当前关卡缓存。</summary>
    private IEnumerator CoLoadResourceDependency(ResourceDependency dependency)
    {
        if (dependency.ResourceType == typeof(GameObject))
            yield return CoLoadExtraResource<GameObject>(dependency.Key, null);
        else if (dependency.ResourceType == typeof(AudioClip))
            yield return CoLoadExtraResource<AudioClip>(dependency.Key, null);
        else if (dependency.ResourceType == typeof(Texture2D))
            yield return CoLoadExtraResource<Texture2D>(dependency.Key, null);
        else if (dependency.ResourceType == typeof(AnimationClip))
            yield return CoLoadExtraResource<AnimationClip>(dependency.Key, null);
        else if (dependency.ResourceType == typeof(RuntimeAnimatorController))
            yield return CoLoadExtraResource<RuntimeAnimatorController>(dependency.Key, null);
        else if (dependency.ResourceType == typeof(Sprite))
            yield return CoLoadExtraResource<Sprite>(dependency.Key, null);
        else
            Debug.LogWarning(
                $"[ResourceManager] 不支持预载资源 Key '{dependency.Key}' 的类型：{dependency.ResourceType}。");
    }

    /// <summary>
    /// 扫描一个预制体的组件、子组件及其可序列化配置对象，收集所有 ResourceKey 标记。
    /// 扫描规则与关卡导出器保持一致，但完全在运行时使用已经加载的 Prefab，不依赖 AssetDatabase。
    /// </summary>
    private static void QueuePrefabResourceDependencies(
        GameObject prefab,
        Queue<ResourceDependency> pending,
        ResourceDependencyScanContext context)
    {
        if (!prefab || !context.VisitedUnityObjects.Add(prefab.GetInstanceID()))
            return;
        foreach (Component component in prefab.GetComponentsInChildren<Component>(true))
        {
            if (component == null || !context.VisitedUnityObjects.Add(component.GetInstanceID()))
                continue;

            ScanResourceDependencyFields(component, context, pending);
            if (component is SummonUnitOnHit summon && summon.unitPrefabs != null)
            {
                foreach (GameObject unit in summon.unitPrefabs)
                    QueuePrefabResourceDependencies(unit, pending, context);
            }
        }
    }

    private static void ScanResourceDependencyFields(
        object owner,
        ResourceDependencyScanContext context,
        Queue<ResourceDependency> pending)
    {
        foreach (FieldInfo field in GetSerializableInstanceFields(owner.GetType()))
        {
            if (field.IsStatic)
                continue;

            ResourceKeyAttribute resourceKey = field.GetCustomAttribute<ResourceKeyAttribute>(true);
            if (resourceKey != null)
            {
                QueueAttributedResourceKeys(owner, field, resourceKey, pending);
                continue;
            }

            if (!IsUnitySerializedField(field))
                continue;

            // TroopPreloader applies ownership, stage trials and enemy whitelists.
            // Scanning the entire barracks roster here would bypass those filters.
            if (owner is BuildingTraining && field.FieldType == typeof(TroopDefinition[]))
                continue;
            ScanResourceDependencyValue(field.GetValue(owner), context, pending);
        }
    }

    private static void QueueAttributedResourceKeys(
        object owner,
        FieldInfo field,
        ResourceKeyAttribute resourceKey,
        Queue<ResourceDependency> pending)
    {
        object value = field.GetValue(owner);
        if (value is string key)
        {
            QueueResourceDependency(key, resourceKey.ResourceType, pending);
            return;
        }

        if (value is IEnumerable values)
        {
            foreach (object item in values)
            {
                if (item is string itemKey)
                    QueueResourceDependency(itemKey, resourceKey.ResourceType, pending);
            }
            return;
        }

        Debug.LogWarning(
            $"[ResourceManager] {owner.GetType().Name}.{field.Name} 标记了 ResourceKey，" +
            "但字段不是 string 或 string 集合，已跳过。",
            owner as UnityEngine.Object);
    }

    private static void QueueResourceDependency(
        string key,
        Type resourceType,
        Queue<ResourceDependency> pending)
    {
        if (!string.IsNullOrWhiteSpace(key) && resourceType != null)
            pending.Enqueue(new ResourceDependency(resourceType, key));
    }

    private static void ScanResourceDependencyValue(
        object value,
        ResourceDependencyScanContext context,
        Queue<ResourceDependency> pending)
    {
        if (value == null || value is string)
            return;

        if (value is UnityEngine.Object unityObject)
        {
            if (unityObject is ScriptableObject scriptableObject &&
                context.VisitedUnityObjects.Add(scriptableObject.GetInstanceID()))
            {
                ScanResourceDependencyFields(scriptableObject, context, pending);
            }
            return;
        }

        if (value is IList list)
        {
            if (!context.VisitedManagedObjects.Add(value))
                return;

            foreach (object item in list)
                ScanResourceDependencyValue(item, context, pending);
            return;
        }

        Type valueType = value.GetType();
        if (!ShouldTraverseManagedType(valueType))
            return;

        if (!valueType.IsValueType && !context.VisitedManagedObjects.Add(value))
            return;

        ScanResourceDependencyFields(value, context, pending);
    }

    private static IEnumerable<FieldInfo> GetSerializableInstanceFields(Type type)
    {
        for (Type current = type;
             current != null && !IsUnityBaseType(current);
             current = current.BaseType)
        {
            foreach (FieldInfo field in current.GetFields(
                         BindingFlags.Public |
                         BindingFlags.NonPublic |
                         BindingFlags.Instance |
                         BindingFlags.DeclaredOnly))
            {
                yield return field;
            }
        }
    }

    private static bool IsUnityBaseType(Type type)
    {
        return type == typeof(MonoBehaviour) ||
               type == typeof(ScriptableObject) ||
               type == typeof(Component) ||
               type == typeof(UnityEngine.Object) ||
               type == typeof(object);
    }

    private static bool IsUnitySerializedField(FieldInfo field)
    {
        return !field.IsStatic &&
               !field.IsLiteral &&
               !field.IsInitOnly &&
               !field.IsNotSerialized &&
               (field.IsPublic ||
                field.GetCustomAttribute<SerializeField>() != null ||
                field.GetCustomAttribute<SerializeReference>() != null);
    }

    private static bool ShouldTraverseManagedType(Type type)
    {
        if (!type.IsSerializable ||
            type.IsPrimitive ||
            type.IsEnum ||
            type == typeof(string) ||
            type == typeof(decimal) ||
            typeof(Delegate).IsAssignableFrom(type))
        {
            return false;
        }

        string typeNamespace = type.Namespace;
        return string.IsNullOrEmpty(typeNamespace) ||
               (typeNamespace != "System" &&
                !typeNamespace.StartsWith("System.") &&
                typeNamespace != "UnityEngine" &&
                !typeNamespace.StartsWith("UnityEngine."));
    }

    private readonly struct ResourceDependency : IEquatable<ResourceDependency>
    {
        public readonly Type ResourceType;
        public readonly string Key;

        public ResourceDependency(Type resourceType, string key)
        {
            ResourceType = resourceType;
            Key = key;
        }

        public bool Equals(ResourceDependency other)
        {
            return ResourceType == other.ResourceType &&
                   string.Equals(Key, other.Key, StringComparison.Ordinal);
        }

        public override bool Equals(object obj)
        {
            return obj is ResourceDependency other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return ((ResourceType != null ? ResourceType.GetHashCode() : 0) * 397) ^
                       (Key != null ? StringComparer.Ordinal.GetHashCode(Key) : 0);
            }
        }
    }

    private sealed class ResourceDependencyScanContext
    {
        public readonly HashSet<int> VisitedUnityObjects = new HashSet<int>();
        public readonly HashSet<object> VisitedManagedObjects =
            new HashSet<object>(ReferenceEqualityComparer.Instance);
    }

    private sealed class ReferenceEqualityComparer : IEqualityComparer<object>
    {
        public static readonly ReferenceEqualityComparer Instance = new ReferenceEqualityComparer();

        public new bool Equals(object x, object y) => ReferenceEquals(x, y);

        public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
    }

    /// <summary>
    /// 启动加载额外资源的协程，并在成功后写入相应类型缓存。
    /// 资源键优先按对应注册表解析；未注册时按原始 Addressables 键加载。
    /// </summary>
    /// <typeparam name="T">需要加载的 Unity 资源类型。</typeparam>
    /// <param name="key">资源注册表键或 Addressables 键；成功后以该键写入缓存。</param>
    /// <param name="onComplete">加载结束后接收资源实例或空值的可选回调。</param>
    public void LoadExtraResourceAsync<T>(string key, Action<T> onComplete = null) where T : UnityEngine.Object
    {
        StartCoroutine(CoLoadExtraResource(key, onComplete));
    }

    /// <summary>
    /// 异步加载单个额外资源，保存有效句柄，并根据泛型类型写入对应缓存后调用完成回调。
    /// 资源键优先按对应注册表解析为 AssetReference；未注册时按原始 Addressables 键加载（兼容既有调用）。
    /// </summary>
    /// <typeparam name="T">需要加载的 Unity 资源类型。</typeparam>
    /// <param name="key">资源注册表键或 Addressables 键；成功后以该键写入对应类型缓存。</param>
    /// <param name="onComplete">加载结束后接收资源实例或空值的回调。</param>
    /// <returns>等待 Addressables 加载完成的协程。</returns>
    private IEnumerator CoLoadExtraResource<T>(string key, Action<T> onComplete) where T : UnityEngine.Object
    {
        int generation = _stageGeneration;
        // 读档后菜单可能先于注册表请求已解锁兵种的图集子图。
        // 等待期间若已切关，不将旧请求的资源写入新关卡缓存。
        while (loadingRegistries && generation == _stageGeneration) yield return null;
        if (generation != _stageGeneration || string.IsNullOrWhiteSpace(key))
        {
            onComplete?.Invoke(null);
            yield break;
        }

        if (TryGetCachedAsset(key, out T cached))
        {
            onComplete?.Invoke(cached);
            yield break;
        }

#if UNITY_EDITOR
        // 编辑器：注册表直接引用可用时立即缓存并完成。
        // 多精灵图集必须按子对象精确解析；Addressables 引用未携带子对象名时只能取到
        // 图集主对象（第一张精灵），编辑器直引用路径可保证每个键命中正确的精灵。
        T direct = ResolveDirectAsset<T>(key);
        if (direct != null)
        {
            CacheLoadedAsset(key, direct);
            onComplete?.Invoke(direct);
            yield break;
        }
#endif

        // The same projectile, unit or sound can be requested by the stage,
        // loadout and both teams. Share one acquisition and preserve all callbacks.
        var dependency = new ResourceDependency(typeof(T), key);
        if (_loadingAssets.TryGetValue(dependency, out var active))
        {
            while (!active.Done && generation == _stageGeneration) yield return null;
            onComplete?.Invoke(generation == _stageGeneration ? active.Result as T : null);
            yield break;
        }
        var request = new StageRequest();
        _loadingAssets.Add(dependency, request);
        try
        {
            IResourceLocation location = null;
            yield return ResolveResourceLocation(key, ResolveRegisteredKey<T>(key), typeof(T), result => location = result);
            if (generation == _stageGeneration && location != null)
            {
                var handle = Addressables.LoadAssetAsync<T>(location);
                yield return AwaitOwnedOperation(handle);
                if (generation == _stageGeneration && handle.Status == AsyncOperationStatus.Succeeded)
                {
                    _handlesToRelease.Add(handle);
                    CacheLoadedAsset(key, handle.Result);
                    request.Result = handle.Result;
                }
                else
                {
                    if (generation == _stageGeneration)
                        Debug.LogError($"[ResourceManager] 加载额外资源失败！Key: {key}, Type: {typeof(T)}");
                    if (handle.IsValid()) Addressables.Release(handle);
                }
            }
        }
        finally
        {
            request.Done = true;
            if (generation == _stageGeneration) _loadingAssets.Remove(dependency);
        }
        onComplete?.Invoke(generation == _stageGeneration ? request.Result as T : null);
    }

    /// <summary>按泛型类型把加载结果写入对应缓存字典。</summary>
    private void CacheLoadedAsset<T>(string key, T result) where T : UnityEngine.Object
    {
        if (typeof(T) == typeof(GameObject)) _gameObjectDict[key] = result as GameObject;
        else if (typeof(T) == typeof(Sprite))
        {
            _spriteDict[key] = result as Sprite;
            if (!_spriteKeys.Contains(key)) _spriteKeys.Add(key);
        }
        else if (typeof(T) == typeof(AudioClip)) _audioDict[key] = result as AudioClip;
        else if (typeof(T) == typeof(Texture2D)) _textureDict[key] = result as Texture2D;
        else if (typeof(T) == typeof(AnimationClip)) _animationDict[key] = result as AnimationClip;
        else if (typeof(T) == typeof(RuntimeAnimatorController)) _animatorControllerDict[key] = result as RuntimeAnimatorController;
    }

    /// <summary>按泛型类型查询当前缓存，避免同一资源在额外预载流程中重复申请句柄。</summary>
    private bool TryGetCachedAsset<T>(string key, out T result) where T : UnityEngine.Object
    {
        result = null;
        if (typeof(T) == typeof(GameObject))
            result = GetGameObject(key) as T;
        else if (typeof(T) == typeof(Sprite))
            result = GetSprite(key) as T;
        else if (typeof(T) == typeof(AudioClip))
            result = GetAudio(key) as T;
        else if (typeof(T) == typeof(Texture2D))
            result = GetTexture(key) as T;
        else if (typeof(T) == typeof(AnimationClip))
            result = GetAnimation(key) as T;
        else if (typeof(T) == typeof(RuntimeAnimatorController))
            result = GetAnimatorController(key) as T;
        return result != null;
    }

#if UNITY_EDITOR
    /// <summary>编辑器专用：按类型从对应注册表取得资源的直接引用（无则返回 null）。</summary>
    private T ResolveDirectAsset<T>(string key) where T : UnityEngine.Object
    {
        if (typeof(T) == typeof(GameObject) && prefabRegistry != null)
            return prefabRegistry.GetPrefab(key) as T;
        if (typeof(T) == typeof(Sprite) && spriteRegistry != null)
            return spriteRegistry.GetAsset(key) as T;
        if (typeof(T) == typeof(AudioClip) && audioRegistry != null)
            return audioRegistry.GetAsset(key) as T;
        if (typeof(T) == typeof(Texture2D) && textureRegistry != null)
            return textureRegistry.GetAsset(key) as T;
        if (typeof(T) == typeof(AnimationClip) && animationClipRegistry != null)
            return animationClipRegistry.GetAsset(key) as T;
        if (typeof(T) == typeof(RuntimeAnimatorController) && animatorControllerRegistry != null)
            return animatorControllerRegistry.GetAsset(key) as T;
        if (typeof(T) == typeof(GlobalRulePool))
            return LoadRegistryEditor<GlobalRulePool>() as T;
        return null;
    }
#endif

    /// <summary>
    /// 按泛型类型从对应注册表把资源键解析为 AssetReference（经 RuntimeKeyIsValid 校验）；
    /// 未注册时回退为原始 Addressables 键。
    /// </summary>
    private object ResolveRegisteredKey<T>(string key)
    {
        if (typeof(T) == typeof(GameObject) && prefabRegistry != null)
        {
            AssetReferenceGameObject reference = prefabRegistry.GetReference(key);
            if (reference != null && reference.RuntimeKeyIsValid()) return reference;
        }
        else if (typeof(T) == typeof(Sprite) && spriteRegistry != null)
        {
            AssetReferenceT<Sprite> reference = spriteRegistry.GetReference(key);
            if (reference != null && reference.RuntimeKeyIsValid()) return reference;
        }
        else if (typeof(T) == typeof(AudioClip) && audioRegistry != null)
        {
            AssetReferenceT<AudioClip> reference = audioRegistry.GetReference(key);
            if (reference != null && reference.RuntimeKeyIsValid()) return reference;
        }
        else if (typeof(T) == typeof(Texture2D) && textureRegistry != null)
        {
            AssetReferenceT<Texture2D> reference = textureRegistry.GetReference(key);
            if (reference != null && reference.RuntimeKeyIsValid()) return reference;
        }
        else if (typeof(T) == typeof(AnimationClip) && animationClipRegistry != null)
        {
            AssetReferenceT<AnimationClip> reference = animationClipRegistry.GetReference(key);
            if (reference != null && reference.RuntimeKeyIsValid()) return reference;
        }
        else if (typeof(T) == typeof(RuntimeAnimatorController) && animatorControllerRegistry != null)
        {
            AssetReferenceT<RuntimeAnimatorController> reference = animatorControllerRegistry.GetReference(key);
            if (reference != null && reference.RuntimeKeyIsValid()) return reference;
        }

        return key;
    }
    #endregion

    #region 资源卸载
    /// <summary>
    /// 清空当前关卡的全部类型缓存，释放资源和注册表句柄，并发布卸载完成事件。
    /// </summary>
    public void UnloadStageResource()
    {
        if (CurrentState == ResourceState.Unloading)
        {
            return;
        }

        unchecked { _stageGeneration++; }
        _loadingAssets.Clear();
        RemoteStartup.Instance?.HideLoading(this);
        CurrentState = ResourceState.Unloading;
        Debug.Log("[ResourceManager] 开始卸载关卡资源...");

        BattleRace = null;
        // Destroy scene-owned batches before releasing their Addressables materials.
        CatMagicImpact.ReleaseStage();
        MeleeFeedbackBatch.ReleaseStage();
        SpellImpactBatch.ReleaseStage();

        // 空闲实例仍引用关卡 AssetBundle 中的贴图、动画等资源。
        // 释放句柄前移除这些实例，下一局使用重新加载的预制体。
        var pool = GameObjectPool.Instance;
        if (pool)
            foreach (var prefab in _gameObjectDict.Values)
                pool.ClearPool(prefab);

        // 清理缓存字典
        _gameObjectDict.Clear();
        _audioDict.Clear();
        _textureDict.Clear();
        _animationDict.Clear();
        _animatorControllerDict.Clear();
        _spriteDict.Clear();
        _spriteKeys.Clear();

        // 批量释放 Addressables 句柄，促使内部引用计数衰减，最终卸载内存
        ReleaseOwnedHandles(_handlesToRelease);

        CurrentState = ResourceState.UnloadComplete;
        Debug.Log("[ResourceManager] 资源卸载完成！");
        OnUnloadComplete?.Invoke();
    }

    private static void ReleaseOwnedHandles(List<AsyncOperationHandle> handles)
    {
        foreach (var handle in handles)
        {
            if (handle.IsValid())
            {
                Addressables.Release(handle);
            }
        }
        handles.Clear();
    }
    #endregion
}

