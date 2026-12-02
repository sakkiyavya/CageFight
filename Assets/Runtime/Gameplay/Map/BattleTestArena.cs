#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class BattleTestArena : MonoBehaviour
{
    private const string RegistryPath = "Assets/RemoteResource/PrefabRegistry.asset";
    private const float CloseViewWidth = 38f;

    private sealed class Unit
    {
        public string Key;
        public string Label;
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
        public Vector2 Scroll;
        public Vector2 RosterScroll;
        public string Filter = "";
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
    private bool gridVisible = true;
    private bool overview;
    private int chapter = 1;
    private Bounds authoredBackdrop;
    private string status = "选择双方兵种后开始对撞";
    private Camera battleCamera;
    private Vector2 cameraCenter;
    private Vector3 lastPointer;
    private bool draggingCamera;
    private bool editingRosterSearch;
    private GUIStyle titleStyle;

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

        units = LoadUnits();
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
        if (!environment || next == chapter) return;
        ClearRound();
        ResetBackdrop();
        chapter = next;
        environment.Apply(chapter);
        CenterCamera();
    }

    private void CenterCamera() => cameraCenter = new Vector2(grid.width * .5f, grid.height * .5f + 1f);

    private void PanCamera(Vector2 delta)
    {
        cameraCenter += delta;
        cameraCenter.x = Mathf.Clamp(cameraCenter.x, 0f, grid.width);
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
        battleCamera.orthographicSize = Mathf.Max(grid.height * .5f + 2f,
            (visibleWidth * .5f + 1f) / Mathf.Max(.1f, battleCamera.aspect));
        float unitsPerPixel = 2f * battleCamera.orthographicSize / Mathf.Max(1, battleCamera.pixelHeight);
        PanCamera(direction.normalized * (12f * Time.unscaledDeltaTime) + (Vector2)drag * unitsPerPixel);
        cameraFollow.SetPresentationPosition(new Vector3(cameraCenter.x, cameraCenter.y, -20f), false);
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

            string path = AssetDatabase.GetAssetPath(prefab);
            string category = prefab.GetComponentInChildren<BossAttackBehaviour>(true) ? "Boss" :
                System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path));
            result.Add(new Unit
            {
                Key = mapping.key,
                Label = mapping.key + "  ·  " + category,
                Footprint = new Vector2Int(Mathf.Max(1, prop.occupySpace.x), Mathf.Max(1, prop.occupySpace.y))
            });
        }
        return result.OrderBy(unit => unit.Label, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private void OnGUI()
    {
        if (!Application.isPlaying) return;
        Event input = Event.current;
        if ((input.type == EventType.KeyDown && input.keyCode == KeyCode.Escape) ||
            (input.type == EventType.MouseDown && input.button == 2))
            GUI.FocusControl(null);
        DrawGrid();
        titleStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
        GUILayout.BeginArea(new Rect(12, 10, Screen.width - 24, Screen.height - 20));
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(controlsVisible ? "收起配置" : "展开配置", GUILayout.Width(100)))
            controlsVisible = !controlsVisible;
        GUILayout.FlexibleSpace();
        GUILayout.Label("左队 " + Alive(left) + "　·　右队 " + Alive(right), titleStyle);
        GUILayout.FlexibleSpace();
        bool previousGui = GUI.enabled;
        GUI.enabled = !preparing;
        if (GUILayout.Button(paused ? "继续" : "暂停", GUILayout.Width(66)))
        {
            paused = !paused;
            ApplyTimeScale();
        }
        if (GUILayout.Button(speed == 1f ? "1×" : "0.25×", GUILayout.Width(58)))
        {
            speed = speed == 1f ? .25f : 1f;
            ApplyTimeScale();
        }
        GUI.enabled = previousGui;
        GUILayout.EndHorizontal();
        GUILayout.Space(5);

        if (battleCamera)
        {
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            GUI.enabled = !preparing;
            int next = GUILayout.Toolbar(chapter - 1, new[] { "第一章", "第二章" }, GUILayout.Width(146)) + 1;
            if (next != chapter) SelectChapter(next);
            GUI.enabled = previousGui;
            if (GUILayout.Button(overview ? "战斗近景" : "查看全图", GUILayout.Width(80)))
            {
                overview = !overview;
                CenterCamera();
                ResetBackdrop();
            }
            gridVisible = GUILayout.Toggle(gridVisible, $"网格 {grid.width} × {grid.height}", GUILayout.Width(114));
            if (GUILayout.Button("镜头归中", GUILayout.Width(76)))
            {
                GUI.FocusControl(null);
                CenterCamera();
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            DrawCameraDirection("←", new Vector2(-4f, 0f));
            DrawCameraDirection("↑", new Vector2(0f, 2f));
            DrawCameraDirection("↓", new Vector2(0f, -2f));
            DrawCameraDirection("→", new Vector2(4f, 0f));
            GUILayout.Label("Game 视图可用 WASD、方向键和中键拖动");
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }
        GUILayout.Space(5);

        if (controlsVisible)
        {
            float available = Screen.width - 24f;
            float inset = Mathf.Max(0f, (available - Mathf.Clamp(available * .84f, 440f, 1120f)) * .5f);
            float width = Mathf.Clamp(available * .24f, 145f, 280f);
            GUILayout.BeginHorizontal();
            GUILayout.Space(inset);
            DrawTeam(left, "左队 · 队伍 1", width);
            GUILayout.FlexibleSpace();
            DrawTeam(right, "右队 · 队伍 2", width);
            GUILayout.Space(inset);
            GUILayout.EndHorizontal();
        }

        if (input.type == EventType.MouseDown && input.button == 0 && GUIUtility.hotControl == 0)
            GUI.FocusControl(null);
        string focused = GUI.GetNameOfFocusedControl();
        editingRosterSearch = controlsVisible && !string.IsNullOrEmpty(focused) && focused.StartsWith("ArenaSearch", StringComparison.Ordinal);

        GUILayout.FlexibleSpace();
        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        GUILayout.BeginVertical(GUI.skin.box, GUILayout.MinWidth(270));
        GUILayout.Label(status);
        GUILayout.BeginHorizontal();
        GUI.enabled = !preparing && left.Lines.Count > 0 && right.Lines.Count > 0;
        if (GUILayout.Button(running ? "重开对撞" : "开始对撞", GUILayout.Height(29))) BeginRound();
        GUI.enabled = !preparing;
        if (GUILayout.Button("清场", GUILayout.Height(29))) ClearRound();
        GUI.enabled = previousGui;
        GUILayout.EndHorizontal();
        GUILayout.EndVertical();
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }

    private void DrawCameraDirection(string label, Vector2 delta)
    {
        if (!GUILayout.Button(label, GUILayout.Width(36f), GUILayout.Height(23f))) return;
        GUI.FocusControl(null);
        if (overview)
        {
            overview = false;
            ResetBackdrop();
        }
        PanCamera(delta);
    }

    private void DrawTeam(Team team, string title, float width)
    {
        GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(width));
        GUILayout.Label(title, titleStyle);
        bool previousGui = GUI.enabled;
        GUI.enabled = !preparing;
        GUILayout.Label("已选编队");
        team.RosterScroll = GUILayout.BeginScrollView(team.RosterScroll,
            GUILayout.Height(Mathf.Clamp(Screen.height * .18f, 70f, 130f)));
        Line remove = null;
        foreach (Line line in team.Lines)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(line.Unit.Key);
            if (GUILayout.Button("−", GUILayout.Width(24))) line.Count = Mathf.Max(1, line.Count - 1);
            GUILayout.Label(line.Count.ToString(), GUILayout.Width(27));
            if (GUILayout.Button("+", GUILayout.Width(24))) line.Count++;
            if (GUILayout.Button("×", GUILayout.Width(24))) remove = line;
            GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView();
        GUILayout.Space(6);
        GUILayout.Label("搜索并加入兵种");
        GUI.SetNextControlName(team == left ? "ArenaSearchLeft" : "ArenaSearchRight");
        team.Filter = GUILayout.TextField(team.Filter);
        team.Scroll = GUILayout.BeginScrollView(team.Scroll,
            GUILayout.Height(Mathf.Clamp(Screen.height * .24f, 85f, 190f)));
        Unit add = null;
        string query = team.Filter.Trim();
        foreach (Unit unit in units)
        {
            if (unit.Label.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 && GUILayout.Button(unit.Label))
                add = unit;
        }
        GUILayout.EndScrollView();
        GUI.enabled = previousGui;
        GUILayout.EndVertical();
        if (remove != null) team.Lines.Remove(remove);
        if (add != null) AddUnit(team, add);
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
