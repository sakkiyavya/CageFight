#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

[DisallowMultipleComponent]
public sealed partial class BattleTestArena : MonoBehaviour
{
    private const string RegistryPath = "Assets/RemoteResource/PrefabRegistry.asset";
    private const float CloseViewWidth = 32f;

    private sealed class Unit
    {
        public string Key;
        public string Label;
        public string Group;
        public Sprite Portrait;
        public int PortraitOrder;
        public Vector2Int Footprint;
    }

    private sealed class Line
    {
        public Unit Unit;
        public int Count = 1;
    }

    private sealed class Team
    {
        public readonly List<Line> Lines = new List<Line>();
        public readonly List<GameObjectProperty> AliveCandidates = new List<GameObjectProperty>();
        public int Page;
    }

    private struct Placement
    {
        public GameObject Prefab;
        public Vector3 Position;
    }

    [SerializeField] private MapCells grid;
    [SerializeField] private ChapterBattleEnvironment environment;
    [SerializeField] private EngineerCameraFollow cameraFollow;

    private readonly Team left = new Team();
    private readonly Team right = new Team();
    private Unit[] units = Array.Empty<Unit>();
    private float previousTimeScale;
    private float speed = 1f;
    private bool paused;
    private bool preparing;
    private bool running;
    private bool controlsVisible = true;
    private bool gridVisible;
    private bool overview;
    private int chapter = 1;
    private Bounds authoredBackdrop;
    private string status = "选择双方兵种后开始对撞";
    private Camera battleCamera;
    private Vector2 cameraCenter;
    private Vector3 lastPointer;
    private bool draggingCamera;
    private bool editingRosterSearch;



    private const int SpellTestSide = 1;
    private SpellDefinition[] testSpells = Array.Empty<SpellDefinition>();
    private SpellDefinition selectedTestSpell;
    private readonly List<EngineerController> spellTestCasters = new List<EngineerController>();
    private Coroutine spellLoad;
    private string spellTestStatus = "选择法术，再点击战场。";

    private void LoadTestSpells()
    {
        testSpells = AssetDatabase.FindAssets("t:SpellDefinition", new[] { "Assets" })
            .Select(guid => AssetDatabase.LoadAssetAtPath<SpellDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(spell => spell && !string.IsNullOrWhiteSpace(spell.CastPrefabKey))
            .OrderBy(spell => spell.DisplayName, StringComparer.Ordinal)
            .ThenBy(spell => spell.Id, StringComparer.Ordinal)
            .ToArray();
    }

    private void RequestTestSpell(Vector2 screenPoint)
    {
        if (!selectedTestSpell || !battleCamera || !grid || preparing || spellLoad != null) return;
        Vector3 target = battleCamera.ScreenToWorldPoint(new Vector3(screenPoint.x, screenPoint.y, -battleCamera.transform.position.z));
        target.z = 0f;
        if (target.x < 0 || target.x >= grid.width || target.y < 0 || target.y >= grid.height)
        {
            spellTestStatus = "请点击战场范围内。";
            return;
        }
        spellLoad = StartCoroutine(CastTestSpell(selectedTestSpell, target));
    }

    private IEnumerator CastTestSpell(SpellDefinition spell, Vector3 target)
    {
        spellTestStatus = "正在加载 " + spell.DisplayName;
        try
        {
            var resources = ResourceManager.Instance;
            yield return resources.PreloadGameObjectWithDependencies(spell.CastPrefabKey);
            var prefab = resources.GetGameObject(spell.CastPrefabKey);
            if (!prefab)
            {
                spellTestStatus = "法术资源未加载：" + spell.CastPrefabKey;
                yield break;
            }
            if (spell.DeliveryType == SpellDeliveryType.DirectSpawn &&
                !prefab.TryGetComponent<ISpellWarningSequence>(out _))
            {
                yield return resources.PreloadGameObjectWithDependencies("Cast spell");
                if (!resources.GetGameObject("Cast spell"))
                {
                    spellTestStatus = "缺少施法动画资源。";
                    yield break;
                }
            }

            // Keep one invisible source per cast so ongoing effects keep their original origin.
            bool needsApproach = spell.DragAim && (!prefab.TryGetComponent<GoatProfessorSpell>(out _));
            Vector3 origin = target;
            if (needsApproach)
                origin.x = Mathf.Max(.05f, target.x - Mathf.Min(2f, spell.MaxDistance * .5f));
            EngineerController caster = CreateTestSpellCaster(origin);
            bool cast = spell.DragAim ? EngineerSpellCaster.Cast(spell, caster, target) :
                EngineerSpellCaster.Cast(spell, caster);
            if (cast) spellTestCasters.Add(caster);
            else
            {
                caster.gameObject.SetActive(false);
                Destroy(caster.gameObject);
            }
            spellTestStatus = cast ? "已施放 " + spell.DisplayName + (paused ? "（恢复后结算）" : "") :
                "无法施放：请检查目标阵营和落点。";
        }
        finally { spellLoad = null; }
    }

    private EngineerController CreateTestSpellCaster(Vector3 origin)
    {
        var host = new GameObject("TEXT 左方法术来源");
        host.SetActive(false);
        host.transform.SetParent(transform, false);
        host.transform.position = origin;
        host.AddComponent<SpriteRenderer>();
        host.AddComponent<BoxCollider2D>().enabled = false;
        var property = host.AddComponent<GameObjectProperty>();
        property.side = SpellTestSide;
        var caster = host.AddComponent<EngineerController>();
        caster.buildingHealParticles = false;
        caster.buildingHealPercentPerSecond = 0f;
        caster.buildingHealRadius = 0f;
        host.SetActive(true);
        property.isUntargetable = true;
        return caster;
    }

    private void ClearTestSpells()
    {
        if (spellLoad != null)
        {
            StopCoroutine(spellLoad);
            spellLoad = null;
        }
        foreach (var caster in spellTestCasters)
        {
            if (!caster) continue;
            caster.gameObject.SetActive(false);
            Destroy(caster.gameObject);
        }
        spellTestCasters.Clear();
        spellTestStatus = "选择法术，再点击战场。";
    }

    private void Start()
    {
        previousTimeScale = Time.timeScale;
        Time.timeScale = 1f;

        if (!grid || !environment || !environment.road || !environment.backdrop || !cameraFollow)
        {
            status = "TEXT 缺少战场网格、场景美术或镜头引用。";
            return;
        }
        if (!GameObjectPool.Instance) new GameObject("GameObjectPool").AddComponent<GameObjectPool>();
        if (!ResourceManager.Instance) gameObject.AddComponent<ResourceManager>();

        battleCamera = cameraFollow.GetComponent<Camera>();
        authoredBackdrop = environment.backdrop.bounds;
        environment.Apply(chapter);
        CenterCamera();

        LoadTestSpells();
        RefilterSpells();
        for (int i = 0; i < 10; i++)
            ResourceManager.Instance.LoadExtraResourceAsync<Sprite>("number_" + i);
        units = LoadUnits();
        BuildLibrary();
        if (units.Length == 0)
        {
            status = "无法从 PrefabRegistry 找到可对撞兵种。";
            return;
        }
        AddUnit(left, units.FirstOrDefault(unit => unit.Key == "Three hand") ?? units[0]);
        AddUnit(right, units.FirstOrDefault(unit => string.Equals(unit.Key, "Cat son", StringComparison.OrdinalIgnoreCase)) ??
            units[Mathf.Min(1, units.Length - 1)]);
    }

    private void LateUpdate()
    {
        SamplePerformance();
        if (battleCamera) UpdateCamera();

        if (!running || preparing) return;
        int leftAlive = Alive(left);
        int rightAlive = Alive(right);
        if (leftAlive == 0 || rightAlive == 0)
        {
            running = false;
            status = leftAlive == 0 && rightAlive == 0 ? "双方同时退场" : leftAlive == 0 ? "右队获胜" : "左队获胜";
        }
    }

    private void OnDestroy()
    {
        if (!Application.isPlaying) return;
        Time.timeScale = previousTimeScale;
    }

    private void SelectChapter(int next)
    {
        if (!environment || next == chapter || preparing) return;
        StartCoroutine(ApplyChapter(next));
    }

    private IEnumerator ApplyChapter(int next)
    {
        preparing = true;
        ClearRound();
        ResetBackdrop();
        try
        {
            yield return environment.ApplyForStage(next);
            if (environment.AppliedChapter == next) chapter = next;
            CenterCamera();
        }
        finally { preparing = false; }
    }

    private void CenterCamera() => cameraCenter = new Vector2(grid.width * .5f, grid.height * .5f + 1f);

    private void PanCamera(Vector2 delta)
    {
        cameraCenter += delta;
        cameraCenter.x = cameraFollow.ClampHorizontalCenter(cameraCenter.x);
        cameraCenter.y = Mathf.Clamp(cameraCenter.y, 0f, grid.height);
    }

    private void UpdateCamera()
    {
        Vector2 direction = Vector2.zero;
        if (!editingRosterSearch)
        {
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) direction.x--;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) direction.x++;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) direction.y--;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) direction.y++;
        }

        Vector3 pointer = Input.mousePosition;
        bool middleHeld = Input.GetMouseButton(2);
        Vector3 drag = middleHeld && draggingCamera ? lastPointer - pointer : Vector3.zero;
        draggingCamera = middleHeld;
        lastPointer = pointer;

        if (overview && (direction != Vector2.zero || drag != Vector3.zero))
        {
            overview = false;
            ResetBackdrop();
        }

        float visibleWidth = overview ? grid.width : Mathf.Min(grid.width, CloseViewWidth);
        battleCamera.orthographicSize = cameraFollow.LimitHorizontalZoom(Mathf.Max(grid.height * .5f + 2f,
            (visibleWidth * .5f + 1f) / Mathf.Max(.1f, battleCamera.aspect)));
        float unitsPerPixel = 2f * battleCamera.orthographicSize / Mathf.Max(1, battleCamera.pixelHeight);
        PanCamera(direction.normalized * (12f * Time.unscaledDeltaTime) + (Vector2)drag * unitsPerPixel);
        float dockOffset = controlsVisible && !overview ? battleCamera.orthographicSize * .17f : 0f;
        cameraFollow.SetPresentationPosition(new Vector3(cameraCenter.x, cameraCenter.y - dockOffset, -20f), false);
    }

    private void ResetBackdrop()
    {
        SpriteRenderer backdrop = environment.backdrop;
        Vector3 size = backdrop.bounds.size;
        if (size.x > 0f && size.y > 0f)
        {
            Vector3 scale = backdrop.transform.localScale;
            backdrop.transform.localScale = new Vector3(scale.x * authoredBackdrop.size.x / size.x,
                scale.y * authoredBackdrop.size.y / size.y, scale.z);
            backdrop.transform.position += authoredBackdrop.center - backdrop.bounds.center;
        }
        cameraFollow.RefreshBattleBackground();
    }

    private void DrawGrid()
    {
        if (!gridVisible || !battleCamera || Event.current.type != EventType.Repaint) return;

        Vector3 lower = battleCamera.WorldToScreenPoint(Vector3.zero);
        Vector3 upper = battleCamera.WorldToScreenPoint(new Vector3(grid.width, grid.height, 0f));
        float minX = Mathf.Max(0f, lower.x);
        float maxX = Mathf.Min(Screen.width, upper.x);
        float top = Mathf.Max(0f, Screen.height - upper.y);
        float bottom = Mathf.Min(Screen.height, Screen.height - lower.y);
        if (minX >= maxX || top >= bottom) return;

        float stepX = (upper.x - lower.x) / grid.width;
        float stepY = (upper.y - lower.y) / grid.height;
        var oldColor = GUI.color;
        var line = new Color(.76f, .95f, .98f, .28f);
        var boundary = new Color(.52f, 1f, .88f, .90f);

        int strideX = Mathf.Max(1, Mathf.CeilToInt(4f / stepX));
        int strideY = Mathf.Max(1, Mathf.CeilToInt(4f / stepY));
        for (int x = 0; x <= grid.width; x += strideX)
        {
            float at = lower.x + x * stepX;
            if (at < minX || at > maxX) continue;
            GUI.color = line;
            GUI.DrawTexture(new Rect(at, top, 1, bottom - top), Texture2D.whiteTexture);
        }
        for (int y = 0; y <= grid.height; y += strideY)
        {
            float at = Screen.height - lower.y - y * stepY;
            if (at < top || at > bottom) continue;
            GUI.color = line;
            GUI.DrawTexture(new Rect(minX, at, maxX - minX, 1), Texture2D.whiteTexture);
        }

        GUI.color = boundary;
        if (lower.x >= minX) GUI.DrawTexture(new Rect(minX, top, 2, bottom - top), Texture2D.whiteTexture);
        if (upper.x <= maxX) GUI.DrawTexture(new Rect(maxX - 2, top, 2, bottom - top), Texture2D.whiteTexture);
        if (Screen.height - upper.y >= top) GUI.DrawTexture(new Rect(minX, top, maxX - minX, 2), Texture2D.whiteTexture);
        if (Screen.height - lower.y <= bottom) GUI.DrawTexture(new Rect(minX, bottom - 2, maxX - minX, 2), Texture2D.whiteTexture);
        GUI.color = oldColor;
    }

    private static Unit[] LoadUnits()
    {
        var registry = AssetDatabase.LoadAssetAtPath<PrefabRegistry>(RegistryPath);
        if (!registry) return Array.Empty<Unit>();

        var definitions = new Dictionary<string, TroopDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (string guid in AssetDatabase.FindAssets("t:TroopDefinition"))
        {
            var definition = AssetDatabase.LoadAssetAtPath<TroopDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (definition && !string.IsNullOrWhiteSpace(definition.PrefabKey))
                definitions[definition.PrefabKey] = definition;
        }
        var book = AssetDatabase.LoadAssetAtPath<BookCatalog>("Assets/Resource/LocalResource/Book/BookCatalog.asset");
        var sprites = AssetDatabase.LoadAssetAtPath<SpriteRegistry>("Assets/RemoteResource/SpriteRegistry.asset");
        var result = new List<Unit>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mapping in registry.mappings)
        {
            if (mapping == null || string.IsNullOrWhiteSpace(mapping.key) || !seen.Add(mapping.key)) continue;
            GameObject prefab = mapping.prefab;
            if (!prefab && mapping.prefabReference != null)
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(mapping.prefabReference.AssetGUID));
            if (!prefab || !prefab.TryGetComponent(out CharacterAI _) || !prefab.TryGetComponent(out GameObjectProperty prop))
                continue;
            if (prefab.TryGetComponent(out CageEnvoyFusion _)) continue;

            string path = AssetDatabase.GetAssetPath(prefab);
            definitions.TryGetValue(mapping.key, out var definition);
            var entry = book ? book.GetEntryByPrefabKey(mapping.key) : null;
            Sprite portrait = definition ? definition.EditorIcon : null;
            if (!portrait && definition && sprites && !string.IsNullOrEmpty(definition.IconKey))
                portrait = sprites.GetAsset(definition.IconKey);
            if (!portrait && entry != null) portrait = entry.avatarSprite;
            if (!portrait && sprites && !string.IsNullOrEmpty(entry?.avatarSpriteKey))
                portrait = sprites.GetAsset(entry.avatarSpriteKey);
            if (!portrait)
                portrait = prefab.GetComponentsInChildren<SpriteRenderer>(true).Select(renderer => renderer.sprite).FirstOrDefault(sprite => sprite);

            string label = definition ? definition.DisplayName : null;
            if ((string.IsNullOrWhiteSpace(label) || string.Equals(label, mapping.key, StringComparison.OrdinalIgnoreCase))
                && !string.IsNullOrWhiteSpace(entry?.displayName)) label = entry.displayName;
            if (string.IsNullOrWhiteSpace(label) && prefab.TryGetComponent(out RuifaMirror _)) label = "瑞法镜像";
            string iconKey = definition ? definition.IconKey : entry?.avatarSpriteKey;
            int iconOrder = int.MaxValue;
            int suffix = iconKey?.LastIndexOf('_') ?? -1;
            if (suffix >= 0 && int.TryParse(iconKey.Substring(suffix + 1), out int ordinal)) iconOrder = ordinal;
            result.Add(new Unit
            {
                Key = mapping.key,
                Label = string.IsNullOrWhiteSpace(label) ? mapping.key : label,
                Group = Classify(path, entry, prefab),
                Portrait = portrait,
                PortraitOrder = iconOrder,
                Footprint = new Vector2Int(Mathf.Max(1, prop.occupySpace.x), Mathf.Max(1, prop.occupySpace.y))
            });
        }
        return result.OrderBy(unit => unit.PortraitOrder).ThenBy(unit => unit.Label, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static string Classify(string path, BookEntry entry, GameObject prefab)
    {
        // 三更等自定义首领有独立的攻击行为，共用 BossBlackboard 标记。
        if (prefab.TryGetComponent<BossBlackboard>(out _) ||
            prefab.GetComponentInChildren<BossAttackBehaviour>(true)) return "首领";
        string folder = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path));
        string race = (entry?.raceId ?? "").ToLowerInvariant();
        switch (folder.ToLowerInvariant())
        {
            case "mouse": return "鼠族";
            case "cat": return "猫族";
            case "chicken": return "鸡族";
            case "dog": return "犬族";
            case "enemy": return "敌军";
        }
        switch (race)
        {
            case "mouse": return "鼠族";
            case "cat": return "猫族";
            case "chicken": return "鸡族";
            case "dog": return "犬族";
            default: return "其他";
        }
    }

    private static void AddUnit(Team team, Unit unit)
    {
        Line existing = team.Lines.Find(line => line.Unit == unit);
        if (existing != null) existing.Count++;
        else team.Lines.Add(new Line { Unit = unit });
    }

    private void ApplyTimeScale() => Time.timeScale = paused ? 0f : speed;

    private void BeginRound()
    {
        if (!battleCamera || preparing || left.Lines.Count == 0 || right.Lines.Count == 0) return;
        StartCoroutine(PrepareRound());
    }

    private IEnumerator PrepareRound()
    {
        preparing = true;
        status = "正在加载双方兵种及战斗资源…";
        try
        {
            var resources = ResourceManager.Instance;
            foreach (var unit in left.Lines.Concat(right.Lines).Select(line => line.Unit).Distinct())
            {
                yield return resources.PreloadGameObjectWithDependencies(unit.Key);
                if (!resources.GetGameObject(unit.Key))
                {
                    status = "加载失败  " + unit.Key;
                    yield break;
                }
            }

            if (!TryPlan(left, false, out List<Placement> leftPlan) || !TryPlan(right, true, out List<Placement> rightPlan))
            {
                status = "编队超出可用出场区域，请减少数量或换小体型单位。";
                yield break;
            }

            ClearRound();
            int messengers = leftPlan.Concat(rightPlan).Count(p => p.Prefab.GetComponent<MessengerOfOrder>());
            if (messengers > 0)
            {
                // Both ward prefab keys were loaded as dependencies of the selected unit.
                MessengerOfOrder.WarmDefaultFields(resources, Mathf.Clamp(messengers * 3 + 1, 4, 24));
            }

            bool hasDiceHand = resources.GetGameObject(DiceHandAbility.ProjectileKey) &&
                leftPlan.Concat(rightPlan).Any(p => p.Prefab.GetComponent<DiceHandAbility>());
            if (hasDiceHand) DiceHandAbility.WarmBattle(resources);
            if (messengers > 0 || hasDiceHand)
            {
                for (int digit = 0; digit < 10; digit++)
                {
                    string key = "number_" + digit;
                    if (!resources.GetSprite(key)) yield return resources.LoadRegisteredSprite(key);
                }
                DamageText.PrewarmDigits();
                if (DamageTextPool.Instance) DamageTextPool.Instance.WarmInstances();
            }

            Spawn(left, leftPlan, 1);
            Spawn(right, rightPlan, 2);
            paused = false;
            ApplyTimeScale();
            running = true;
            status = "对撞中";
        }
        finally { preparing = false; }
    }

    private bool TryPlan(Team team, bool enemy, out List<Placement> plan)
    {
        plan = new List<Placement>();
        int depth = 0;
        int y = 1;
        int columnWidth = 0;
        int startX = grid.width / 2 - 3;

        foreach (Line line in team.Lines)
        {
            GameObject prefab = ResourceManager.Instance.GetGameObject(line.Unit.Key);
            Vector2Int size = line.Unit.Footprint;
            if (size.y > grid.height - 2) return false;
            for (int i = 0; i < line.Count; i++)
            {
                if (y + size.y >= grid.height)
                {
                    depth += columnWidth + 1;
                    columnWidth = 0;
                    y = 1;
                }
                if (startX - depth - size.x < 1) return false;

                // Single-unit lines start near the center lane. Larger groups pack in columns.
                int cellY = team.Lines.Count == 1 && line.Count == 1 ? (grid.height - size.y) / 2 : y;
                float x = startX - depth - size.x * .5f;
                plan.Add(new Placement
                {
                    Prefab = prefab,
                    Position = new Vector3(enemy ? grid.width - x : x, cellY + size.y * .5f, 0f)
                });
                columnWidth = Mathf.Max(columnWidth, size.x);
                y += size.y;
            }
        }
        return true;
    }

    private static void Spawn(Team team, List<Placement> plan, int side)
    {
        var pool = GameObjectPool.Instance;
        foreach (Placement placement in plan)
        {
            GameObject instance = pool.Get(placement.Prefab);
            if (!instance) continue;
            instance.transform.position = placement.Position;
            var property = instance.GetComponent<GameObjectProperty>();
            property.side = side;
            property.isFacingLeft = side == 2;
            property.ApplyFacingToScale();
            instance.GetComponent<CharacterBase>()?.RefreshOccupancy();
            team.AliveCandidates.Add(property);
        }
    }

    private void ClearRound()
    {
        ClearTestSpells();
        if (GameObjectPool.Instance) GameObjectPool.Instance.ReleaseAllActive();
        left.AliveCandidates.Clear();
        right.AliveCandidates.Clear();
        running = false;
        status = "等待开始对撞";
    }

    private static int Alive(Team team) =>
        team.AliveCandidates.Count(unit => unit && unit.gameObject.activeInHierarchy && !unit.isDead);
}
#endif
