using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed class BattleSceneEditorWindow : EditorWindow
{
    internal const string TestScenePath = "Assets/Scenes/TEXT.unity";
    private const string ArtRoot = "Assets/RemoteResource/Map BackGround/";
    private enum Point { Friendly, Enemy, Respawn }

    private static readonly string[] PointLabels = { "我方大本营", "敌方大本营", "玩家复活点" };
    private static readonly Color[] PointColors =
        { new Color(.24f, .8f, 1f), new Color(1f, .42f, .35f), new Color(.54f, 1f, .52f) };

    [SerializeField] private int chapter = 1;
    [SerializeField] private StageConfig stage;
    private readonly HashSet<StageConfig> editedStages = new HashSet<StageConfig>();
    private StageConfig[] stages = System.Array.Empty<StageConfig>();
    private ChapterBattleMapSettings settings;
    private Texture2D road;
    private Texture2D backdrop;
    private Texture2D facades;
    private Vector2 scroll;
    private int tool = -1;
    private int dragGroup = -1;

    [MenuItem("工具/战场场景编辑器", false, 30)]
    public static void Open()
    {
        var window = GetWindow<BattleSceneEditorWindow>("战场场景编辑器");
        window.minSize = new Vector2(600, 410);
    }

    [MenuItem("工具/打开 TEXT 对撞测试场景", false, 31)]
    private static void OpenTestScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(TestScenePath);
        EditorApplication.ExecuteMenuItem("Window/General/Game");
    }

    private void OnEnable()
    {
        Reload();
        Undo.undoRedoPerformed += Repaint;
    }

    private void OnDisable() => Undo.undoRedoPerformed -= Repaint;
    private void OnProjectChange() => Reload();

    private void Reload()
    {
        settings = AssetDatabase.LoadAssetAtPath<ChapterBattleMapSettings>(ChapterBattleMapSettings.AssetPath);
        stages = AssetDatabase.FindAssets("t:StageConfig")
            .Select(guid => AssetDatabase.LoadAssetAtPath<StageConfig>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(config => config && config.chapterId == chapter).OrderBy(config => config.stageId).ToArray();
        if (!stages.Contains(stage)) stage = stages.FirstOrDefault();

        road = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtRoot + "Map-" + chapter + "-Lawn.png");
        backdrop = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtRoot + "Map-" + chapter + "-Backdrop.png");
        facades = chapter == 3 ? AssetDatabase.LoadAssetAtPath<Texture2D>(ArtRoot + "Map-3-Facades.png") : null;
        Repaint();
    }

    private void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            int next = GUILayout.Toolbar(chapter - 1, new[] { "第一章", "第二章", "第三章" }, EditorStyles.toolbarButton);
            if (next != chapter - 1)
            {
                chapter = next + 1;
                tool = -1;
                Reload();
            }
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("打开 TEXT", EditorStyles.toolbarButton)) OpenTestScene();
                if (GUILayout.Button("保存修改", EditorStyles.toolbarButton))
                {
                    if (settings) AssetDatabase.SaveAssetIfDirty(settings);
                    foreach (StageConfig edited in editedStages)
                        if (edited) AssetDatabase.SaveAssetIfDirty(edited);
                    editedStages.Clear();
                }
            }
        }

        if (!settings)
        {
            EditorGUILayout.HelpBox("未找到章节战场配置。", MessageType.Error);
            return;
        }

        scroll = EditorGUILayout.BeginScrollView(scroll);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            DrawGridSettings();
            DrawStageSettings();
        }
        Vector2Int size = settings.GridFor(chapter);
        DrawMap(size);
        DrawWarnings(size);
        EditorGUILayout.EndScrollView();
    }

    private void DrawGridSettings()
    {
        var serialized = new SerializedObject(settings);
        string prefix = chapter switch { 2 => "chapterTwo", 3 => "chapterThree", _ => "chapterOne" };
        var size = serialized.FindProperty(prefix);
        EditorGUI.BeginChangeCheck();
        var nextSize = EditorGUILayout.Vector2IntField("章节网格（宽 × 高）", size.vector2IntValue);
        if (EditorGUI.EndChangeCheck())
            size.vector2IntValue = new Vector2Int(Mathf.Max(1, nextSize.x), Mathf.Max(1, nextSize.y));
        EditorGUILayout.PropertyField(serialized.FindProperty("horizontalMargin"), new GUIContent("左右镜头留白（每侧格数）"));
        if (chapter != 3)
        {
            EditorGUILayout.PropertyField(serialized.FindProperty(prefix + "Left"), new GUIContent("左侧前景"));
            EditorGUILayout.PropertyField(serialized.FindProperty(prefix + "Right"), new GUIContent("右侧前景"));
        }
        serialized.ApplyModifiedProperties();
    }

    private void DrawStageSettings()
    {
        if (stages.Length == 0)
        {
            EditorGUILayout.HelpBox("这一章还没有可设置点位的关卡。", MessageType.Info);
            return;
        }

        int index = Mathf.Max(0, System.Array.IndexOf(stages, stage));
        int next = EditorGUILayout.Popup("关卡", index, stages.Select(config => config.stageId + " · " + config.name).ToArray());
        if (next != index)
        {
            stage = stages[next];
            tool = -1;
        }
        if (!stage) return;

        var serialized = new SerializedObject(stage);
        DrawPointField(serialized, Point.Friendly, "hasFriendlyMainBaseGridPosition", "friendlyMainBaseGridPosition", Vector2Int.zero);
        if (stage.stageType != UserGlobalInfo.StageType.Boss)
            DrawPointField(serialized, Point.Enemy, "hasEnemyMainBaseGridPosition", "enemyMainBaseGridPosition", stage.EnemyMainBaseGridPosition);
        DrawPointField(serialized, Point.Respawn, "hasPlayerSpawnGridPosition", "playerSpawnGridPosition", DefaultRespawn());
        if (serialized.ApplyModifiedProperties()) editedStages.Add(stage);
    }

    private void DrawPointField(SerializedObject source, Point point, string activeField, string valueField, Vector2Int fallback)
    {
        var active = source.FindProperty(activeField);
        var value = source.FindProperty(valueField);
        int index = (int)point;

        using (new EditorGUILayout.HorizontalScope())
        {
            bool custom = EditorGUILayout.ToggleLeft(PointLabels[index], active.boolValue, GUILayout.Width(135f));
            if (custom != active.boolValue)
            {
                active.boolValue = custom;
                if (custom) value.vector2IntValue = ClampToGrid(fallback, settings.GridFor(chapter));
                else if (tool == index) tool = -1;
            }

            using (new EditorGUI.DisabledScope(!custom))
            {
                Vector2Int current = custom ? value.vector2IntValue : fallback;
                EditorGUI.BeginChangeCheck();
                Vector2Int next = EditorGUILayout.Vector2IntField(GUIContent.none, current);
                if (EditorGUI.EndChangeCheck()) value.vector2IntValue = ClampToGrid(next, settings.GridFor(chapter));
            }

            bool selected = GUILayout.Toggle(tool == index, "在图上放置", EditorStyles.miniButton, GUILayout.Width(96f));
            if (selected != (tool == index)) tool = selected ? index : -1;
        }
    }

    private void DrawMap(Vector2Int size)
    {
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField(tool < 0 ? "战场预览" : "在网格上点选或拖动  ·  " + PointLabels[tool], EditorStyles.boldLabel);
        Rect canvas = GUILayoutUtility.GetRect(0, 224, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(canvas, new Color(.10f, .12f, .14f));
        float cellSize = Mathf.Min((canvas.width - 28f) / (size.x + 2f * settings.HorizontalMargin), 150f / size.y);
        if (cellSize <= 0f) return;

        var grid = new Rect(canvas.center.x - size.x * cellSize * .5f, canvas.yMax - 28f - size.y * cellSize,
            size.x * cellSize, size.y * cellSize);
        if (Event.current.type == EventType.Repaint)
        {
            if (backdrop) GUI.DrawTexture(new Rect(canvas.x, canvas.y, canvas.width, grid.yMax - canvas.y), backdrop, ScaleMode.ScaleAndCrop);
            float margin = settings.HorizontalMargin * cellSize;
            bool city = chapter == StageProgression.CityChapter;
            float topMargin = city ? ChapterBattleMapSettings.CityRoadTopMargin * cellSize : 0f;
            float bottomMargin = city ? ChapterBattleMapSettings.CityRoadBottomMargin * cellSize : 0f;
            Rect ground = Rect.MinMaxRect(grid.xMin - margin, grid.yMin - topMargin, grid.xMax + margin, grid.yMax + bottomMargin);
            if (facades)
            {
                float height = cellSize * ChapterBattleMapSettings.CityFacadeHeight;
                float overlap = cellSize * ChapterBattleMapSettings.CityFacadeRoadOverlap;
                var street = new Rect(ground.x, ground.y + overlap - height, ground.width, height);
                GUI.DrawTexture(street, facades, ScaleMode.StretchToFill);
            }
            if (road)
            {
                GUI.DrawTexture(ground, road, ScaleMode.StretchToFill);
                if (city)
                {
                    float edgeDepth = cellSize * ChapterBattleMapSettings.CityRoadEdgeDepth;
                    EditorGUI.DrawRect(new Rect(ground.x, ground.y, ground.width, edgeDepth),
                        Color.black * ChapterBattleMapSettings.CityRoadEdgeOpacity);
                }
            }
            EditorGUI.DrawRect(grid, new Color(.06f, .08f, .1f, .27f));
            Rect preview = Rect.MinMaxRect(canvas.xMin, canvas.yMin, canvas.xMax, grid.yMax);
            GUI.BeginGroup(preview);
            DrawForeground(preview.size, false);
            DrawForeground(preview.size, true);
            GUI.EndGroup();
            DrawGridLines(grid, size, cellSize);
        }

        if (stage)
        {
            if (stage.hasFriendlyMainBaseGridPosition) DrawMarker(grid, cellSize, size, stage.friendlyMainBaseGridPosition, Point.Friendly);
            if (stage.stageType != UserGlobalInfo.StageType.Boss)
                DrawMarker(grid, cellSize, size, stage.EnemyMainBaseGridPosition, Point.Enemy);
            if (stage.hasPlayerSpawnGridPosition) DrawMarker(grid, cellSize, size, stage.playerSpawnGridPosition, Point.Respawn);
            HandleMapInput(grid, size, cellSize);
        }
        GUI.Label(new Rect(canvas.x + 8, canvas.yMax - 23, canvas.width - 16, 20), $"可用网格 {size.x} × {size.y}　｜　左右各留 {settings.HorizontalMargin:0.##} 格镜头空间");
    }

    private void DrawForeground(Vector2 viewSize, bool right)
    {
        Sprite sprite = chapter == 3
            ? AssetDatabase.LoadAssetAtPath<Sprite>(ArtRoot + (right ? "Map-3-foregroundright.png" : "Map-3-foregroundleft.png"))
            : settings.ForegroundFor(chapter, right);
        if (!sprite) return;
        Rect target = BattleForegroundFollow.CornerRect(viewSize, sprite, right);
        target.y = viewSize.y - target.yMax;
        var source = UnityEditor.Sprites.SpriteUtility.GetSpriteTexture(sprite, false);
        if (!source) return;
        Rect pixels = sprite.rect;
        var uv = new Rect(pixels.x / source.width, pixels.y / source.height,
            pixels.width / source.width, pixels.height / source.height);
        GUI.DrawTextureWithTexCoords(target, source, uv, true);
    }

    private static void DrawGridLines(Rect grid, Vector2Int size, float step)
    {
        Handles.BeginGUI();
        Handles.color = new Color(.87f, .93f, 1f, .35f);
        int stride = Mathf.Max(1, Mathf.CeilToInt(3f / step));
        for (int x = 0; x < size.x; x += stride)
            Handles.DrawLine(new Vector3(grid.x + x * step, grid.y), new Vector3(grid.x + x * step, grid.yMax));
        for (int y = 0; y < size.y; y += stride)
            Handles.DrawLine(new Vector3(grid.x, grid.yMax - y * step), new Vector3(grid.xMax, grid.yMax - y * step));
        Handles.DrawSolidRectangleWithOutline(grid, Color.clear, new Color(.87f, .93f, 1f, .85f));
        Handles.EndGUI();
    }

    private static void DrawMarker(Rect grid, float step, Vector2Int size, Vector2Int cell, Point point)
    {
        if (!Contains(size, cell)) return;
        int index = (int)point;
        Vector2 center = new Vector2(grid.x + (cell.x + .5f) * step, grid.yMax - (cell.y + .5f) * step);
        Rect dot = new Rect(center.x - 4f, center.y - 4f, 8f, 8f);
        EditorGUI.DrawRect(dot, PointColors[index]);
        GUIContent label = new GUIContent(PointLabels[index], cell.x + ", " + cell.y);
        float width = EditorStyles.miniBoldLabel.CalcSize(label).x + 8f;
        float labelX = Mathf.Clamp(center.x - width * .5f, grid.x, Mathf.Max(grid.x, grid.xMax - width));
        Rect rect = new Rect(labelX, center.y - 21f - index * 17f, width, 17f);
        EditorGUI.DrawRect(rect, new Color(.08f, .10f, .13f, .90f));
        var oldColor = GUI.contentColor;
        GUI.contentColor = PointColors[index];
        GUI.Label(new Rect(rect.x + 4f, rect.y, rect.width - 4f, rect.height), label, EditorStyles.miniBoldLabel);
        GUI.contentColor = oldColor;
    }

    private void HandleMapInput(Rect grid, Vector2Int size, float cellSize)
    {
        Event evt = Event.current;
        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (tool < 0 || EditorApplication.isPlayingOrWillChangePlaymode) return;
        EditorGUIUtility.AddCursorRect(grid, MouseCursor.ArrowPlus);
        if (evt.type == EventType.MouseDown && evt.button == 0 && grid.Contains(evt.mousePosition))
        {
            GUIUtility.hotControl = id;
            Undo.IncrementCurrentGroup();
            dragGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("调整战场点位");
        }
        if (GUIUtility.hotControl != id) return;

        if (evt.type == EventType.MouseUp)
        {
            GUIUtility.hotControl = 0;
            if (dragGroup >= 0) Undo.CollapseUndoOperations(dragGroup);
            dragGroup = -1;
            evt.Use();
            return;
        }
        if (evt.type != EventType.MouseDown && evt.type != EventType.MouseDrag) return;
        Vector2 offset = evt.mousePosition - new Vector2(grid.x, grid.yMax);
        var cell = ClampToGrid(new Vector2Int(Mathf.FloorToInt(offset.x / cellSize),
            Mathf.FloorToInt(-offset.y / cellSize)), size);
        SetPoint((Point)tool, cell);
        evt.Use();
        Repaint();
    }

    private void SetPoint(Point point, Vector2Int cell)
    {
        Undo.RecordObject(stage, "调整战场点位");
        switch (point)
        {
            case Point.Friendly:
                stage.hasFriendlyMainBaseGridPosition = true;
                stage.friendlyMainBaseGridPosition = cell;
                break;
            case Point.Enemy:
                stage.hasEnemyMainBaseGridPosition = true;
                stage.enemyMainBaseGridPosition = cell;
                break;
            case Point.Respawn:
                stage.hasPlayerSpawnGridPosition = true;
                stage.playerSpawnGridPosition = cell;
                break;
        }
        EditorUtility.SetDirty(stage);
        editedStages.Add(stage);
    }

    private Vector2Int DefaultRespawn()
    {
        return stage.hasFriendlyMainBaseGridPosition
            ? stage.friendlyMainBaseGridPosition + new Vector2Int(4, 1) : new Vector2Int(2, 3);
    }

    private void DrawWarnings(Vector2Int size)
    {
        int affected = stages.Count(config => HasOutsidePoint(config, size));
        if (affected > 0)
            EditorGUILayout.HelpBox("本章有 " + affected + " 个关卡存在越界点位。检查基地、复活点、Boss、预摆物和敌方建筑槽。", MessageType.Warning);
        if (stage && HasOutsidePoint(stage, size))
            EditorGUILayout.HelpBox("当前关卡包含越界点位。移回网格或扩大章节网格后再测试。", MessageType.Warning);
        if (stage && stage.stageType != UserGlobalInfo.StageType.Boss &&
            stage.EnemyMainBaseGridPosition.x <= stage.friendlyMainBaseGridPosition.x)
            EditorGUILayout.HelpBox("敌方大本营应在我方大本营右侧，双方建造半场按这两个点计算。", MessageType.Warning);
    }

    private static bool HasOutsidePoint(StageConfig config, Vector2Int size)
    {
        return (config.hasFriendlyMainBaseGridPosition && !Contains(size, config.friendlyMainBaseGridPosition)) ||
            (config.hasPlayerSpawnGridPosition && !Contains(size, config.playerSpawnGridPosition)) ||
            (config.stageType != UserGlobalInfo.StageType.Boss && !Contains(size, config.EnemyMainBaseGridPosition)) ||
            (config.stageType == UserGlobalInfo.StageType.Boss && !Contains(size, config.bossGridPosition)) ||
            (config.objects != null && config.objects.Any(item => item != null &&
                !Contains(size, Vector2Int.FloorToInt((Vector2)item.transform.position)))) ||
            (config.enemyTeams != null && config.enemyTeams.Any(team => team != null &&
                (!Contains(size, team.homeGridPosition) || (team.buildSlots != null &&
                 team.buildSlots.Any(slot => slot != null && !Contains(size, slot.gridPosition))))));
    }

    private static bool Contains(Vector2Int size, Vector2Int cell) =>
        cell.x >= 0 && cell.y >= 0 && cell.x < size.x && cell.y < size.y;

    private static Vector2Int ClampToGrid(Vector2Int cell, Vector2Int size) =>
        new Vector2Int(Mathf.Clamp(cell.x, 0, size.x - 1), Mathf.Clamp(cell.y, 0, size.y - 1));
}
