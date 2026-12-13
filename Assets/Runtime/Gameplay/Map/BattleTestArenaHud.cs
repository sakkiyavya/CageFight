#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Profiling;

public sealed partial class BattleTestArena
{
    private static readonly Color Ink = new Color32(21, 28, 38, 248);
    private static readonly Color Slate = new Color32(40, 49, 62, 255);
    private static readonly Color Border = new Color32(134, 108, 72, 255);
    private static readonly Color Gold = new Color32(233, 184, 102, 255);
    private static readonly Color Blue = new Color32(44, 95, 136, 255);
    private static readonly Color Red = new Color32(143, 62, 64, 255);
    private static readonly Color Mint = new Color32(125, 218, 170, 255);

    private string group = "全部";
    private string query = "";
    private string[] groups = Array.Empty<string>();
    private readonly List<Unit> matches = new List<Unit>();
    private int libraryPage;
    private bool assignRight;
    private bool showViewOptions;
    private GUIStyle heading, caption, small, prominent, searchStyle, statusStyle, actionStyle;
    private GUIStyle longName;
    private readonly GUIContent unitNameContent = new GUIContent();

    private readonly float[] frameHistory = new float[52];
    private int historyHead, historyCount, sampleFrames;
    private float sampleSeconds;
    private string frameLabel = "采样中", memoryLabel = "";

    private void BuildLibrary()
    {
        string[] order = { "鼠族", "猫族", "鸡族", "犬族", "敌军", "首领", "其他" };
        groups = new[] { "全部" }.Concat(order.Where(name => units.Any(unit => unit.Group == name))).ToArray();
        if (Array.IndexOf(groups, "鼠族") >= 0) group = "鼠族";
        Refilter();
    }

    private void Refilter()
    {
        matches.Clear();
        string term = query.Trim();
        foreach (Unit unit in units)
            if ((group == "全部" || group == unit.Group) &&
                (unit.Label.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                 unit.Key.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0))
                matches.Add(unit);
        libraryPage = 0;
    }

    private void SamplePerformance()
    {
        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f) return;
        sampleSeconds += dt;
        sampleFrames++;
        frameHistory[historyHead] = dt * 1000f;
        historyHead = (historyHead + 1) % frameHistory.Length;
        historyCount = Mathf.Min(historyCount + 1, frameHistory.Length);
        if (sampleSeconds < .4f) return;
        frameLabel = $"{sampleFrames / sampleSeconds:0} FPS   ·   {1000f * sampleSeconds / sampleFrames:0.0} ms/帧";
        memoryLabel = $"Unity 已分配  {Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f):0} MiB";
        sampleSeconds = 0;
        sampleFrames = 0;
    }

    private static GUIStyle TextStyle(int size, bool bold, TextAnchor anchor)
    {
        var style = new GUIStyle(GUI.skin.label)
        {
            fontSize = size, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
            alignment = anchor, clipping = TextClipping.Clip, wordWrap = false,
            padding = new RectOffset(0, 0, 0, 0)
        };
        style.normal.textColor = new Color32(247, 238, 219, 255);
        return style;
    }

    private void OnGUI()
    {
        if (!Application.isPlaying) return;
        DrawGrid();
        if (heading == null)
        {
            heading = TextStyle(23, true, TextAnchor.MiddleLeft);
            prominent = TextStyle(20, true, TextAnchor.MiddleCenter);
            actionStyle = new GUIStyle(prominent);
            actionStyle.normal.textColor = actionStyle.hover.textColor = actionStyle.active.textColor = Ink;
            caption = TextStyle(16, false, TextAnchor.MiddleCenter);
            longName = TextStyle(14, false, TextAnchor.MiddleCenter);
            small = TextStyle(14, false, TextAnchor.MiddleLeft);
            statusStyle = new GUIStyle(small) { wordWrap = true };
            searchStyle = new GUIStyle(GUI.skin.textField) { fontSize = 16, alignment = TextAnchor.MiddleLeft };
        }
        var input = Event.current;
        if ((input.type == EventType.KeyDown && input.keyCode == KeyCode.Escape) ||
            (input.type == EventType.MouseDown && input.button == 2)) GUI.FocusControl(null);

        Rect safe = Screen.safeArea;
        if (safe.width < 1 || safe.height < 1) safe = new Rect(0, 0, Screen.width, Screen.height);
        float scale = Mathf.Max(.1f, Mathf.Min(safe.width / 1200f, safe.height / 555f));
        float w = safe.width / scale, h = safe.height / scale;
        var original = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x, Screen.height - safe.yMax, 0), Quaternion.identity,
            new Vector3(scale, scale, 1)) * original;
        bool enabled = GUI.enabled;
        try
        {
            DrawHeader(w);
            if (controlsVisible)
            {
                DrawRoster(left, false, w);
                DrawRoster(right, true, w);
            }
            DrawDock(w, h);
            if (showViewOptions && battleCamera) DrawViewOptions();
            string focused = GUI.GetNameOfFocusedControl();
            editingRosterSearch = controlsVisible && (focused == "ArenaSearch" || focused == "ArenaSpellSearch");
        }
        finally { GUI.enabled = enabled; GUI.matrix = original; }
    }

    private static void Fill(Rect rect, Color color)
    {
        if (Event.current.type != EventType.Repaint) return;
        var before = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = before;
    }

    private static void Panel(Rect r, Color inside, Color edge)
    {
        Fill(r, edge);
        Fill(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), inside);
    }

    private bool Button(Rect r, string label, Color fill, bool strong = false)
    {
        bool hover = GUI.enabled && r.Contains(Event.current.mousePosition);
        Panel(r, GUI.enabled ? (hover ? Color.Lerp(fill, Color.white, .1f) : fill) : Ink,
            hover || strong ? Gold : Border);
        GUI.Label(r, label, strong ? (GUI.enabled ? actionStyle : prominent) : caption);
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    private void DrawHeader(float w)
    {
        Panel(new Rect(10, 8, 420, 42), Ink, Border);
        Fill(new Rect(11, 9, 3, 40), Gold);
        GUI.Label(new Rect(20, 8, 105, 42), "对撞演练", heading);
        if (Button(new Rect(125, 13, 82, 32), chapter switch { 1 => "第一章 ▾", 2 => "第二章 ▾", _ => "第三章 ▾" }, Slate))
            showViewOptions = !showViewOptions;
        if (Button(new Rect(213, 13, 90, 32), "镜头 / 网格", Slate)) showViewOptions = !showViewOptions;
        if (Button(new Rect(309, 13, 114, 32), controlsVisible ? "收起编队" : "展开编队", Slate))
        {
            controlsVisible = !controlsVisible;
            GUI.FocusControl(null);
        }
        if (Button(new Rect(437, 13, 114, 32), spellTab ? "返回兵种库" : "法术测试", spellTab ? Blue : Slate))
        {
            spellTab = !spellTab;
            controlsVisible = true;
            GUI.FocusControl(null);
        }
        Rect perf = new Rect(w - 413, 8, 403, 53);
        Panel(perf, Ink, Border);
        GUI.Label(new Rect(perf.x + 10, 11, 70, 25), "实时性能", small);
        GUI.Label(new Rect(perf.x + 78, 10, 174, 26), frameLabel, caption);
        GUI.Label(new Rect(perf.x + 254, 11, 145, 25), memoryLabel, small);
        float step = (perf.width - 20) / frameHistory.Length;
        for (int i = 0; i < historyCount; i++)
        {
            int index = (historyHead - historyCount + i + frameHistory.Length) % frameHistory.Length;
            float ms = frameHistory[index];
            float bar = Mathf.Clamp(ms / 50f * 18f, 1, 18);
            Fill(new Rect(perf.x + 10 + (frameHistory.Length - historyCount + i) * step,
                perf.yMax - 5 - bar, step - 1, bar), ms > 33.4f ? Gold : Mint);
        }
    }

    private void DrawViewOptions()
    {
        Panel(new Rect(10, 53, 420, 88), Ink, Border);
        GUI.enabled = !preparing;
        if (Button(new Rect(16, 60, 78, 30), "第一章", chapter == 1 ? Blue : Slate)) SelectChapter(1);
        if (Button(new Rect(100, 60, 78, 30), "第二章", chapter == 2 ? Blue : Slate)) SelectChapter(2);
        if (Button(new Rect(184, 60, 78, 30), "第三章", chapter == 3 ? Blue : Slate)) SelectChapter(3);
        GUI.enabled = true;
        if (Button(new Rect(267, 60, 74, 30), overview ? "战斗近景" : "查看全图", Slate))
        {
            overview = !overview; CenterCamera(); ResetBackdrop();
        }
        if (Button(new Rect(346, 60, 77, 30), gridVisible ? "隐藏网格" : "显示网格", Slate))
            gridVisible = !gridVisible;
        if (Button(new Rect(16, 98, 95, 30), "镜头归中", Slate)) CenterCamera();
        DrawPanButton(119, "←", Vector2.left * 4);
        DrawPanButton(169, "↑", Vector2.up * 2);
        DrawPanButton(219, "↓", Vector2.down * 2);
        DrawPanButton(269, "→", Vector2.right * 4);
        if (Button(new Rect(324, 98, 99, 30), "收起", Slate)) showViewOptions = false;
    }

    private void DrawPanButton(float x, string label, Vector2 delta)
    {
        if (!Button(new Rect(x, 98, 45, 30), label, Slate)) return;
        if (overview) { overview = false; ResetBackdrop(); }
        PanCamera(delta);
    }

    private static void Portrait(Rect r, Unit unit)
    {
        var sprite = unit.Portrait;
        if (!sprite || Event.current.type != EventType.Repaint) return;
        Rect source = sprite.rect;
        var texture = sprite.texture;
        float ratio = Mathf.Min(r.width / source.width, r.height / source.height);
        var dest = new Rect(0, 0, source.width * ratio, source.height * ratio) { center = r.center };
        GUI.DrawTextureWithTexCoords(dest, texture, new Rect(source.x / texture.width, source.y / texture.height,
            source.width / texture.width, source.height / texture.height));
    }

    private void DrawRoster(Team team, bool enemy, float w)
    {
        const int slots = 3;
        int pages = Mathf.Max(1, Mathf.CeilToInt(team.Lines.Count / (float)slots));
        team.Page = Mathf.Clamp(team.Page, 0, pages - 1);
        int visible = Mathf.Clamp(team.Lines.Count - team.Page * slots, 1, slots);
        float width = Mathf.Max(151, visible * 86 + 12);
        float x = enemy ? w - width - 10 : 10;
        float y = !enemy && showViewOptions ? 146 : 69;
        Rect roster = new Rect(x, y, width, 140);
        if (enemy) rightRosterRect = roster; else leftRosterRect = roster;
        Panel(roster, Ink, enemy ? Red : Blue);
        Fill(new Rect(x + 1, y + 1, width - 2, 29), enemy ? Red : Blue);
        string label = enemy ? "右队" : "左队";
        if (team.AliveCandidates.Count > 0) label += " · 存活 " + Alive(team);
        GUI.Label(new Rect(x + 8, y, width - 66, 30), label, small);
        if (pages > 1)
        {
            if (Button(new Rect(x + width - 59, y + 2, 26, 26), "‹", Slate)) team.Page = (team.Page + pages - 1) % pages;
            if (Button(new Rect(x + width - 30, y + 2, 26, 26), "›", Slate)) team.Page = (team.Page + 1) % pages;
        }
        if (team.Lines.Count == 0) GUI.Label(new Rect(x, y + 55, width, 35), "尚未编入兵种", caption);
        GUI.enabled = !preparing;
        for (int i = 0; i < slots && team.Page * slots + i < team.Lines.Count; i++)
        {
            int index = team.Page * slots + i;
            Line line = team.Lines[index];
            float cx = x + (width - visible * 86) / 2 + i * 86;
            Portrait(new Rect(cx + 10, y + 32, 58, 58), line.Unit);
            if (Button(new Rect(cx + 59, y + 32, 22, 22), "×", Ink))
            {
                team.Lines.RemoveAt(index);
                break;
            }
            UnitName(new Rect(cx, y + 87, 81, 21), line.Unit);
            bool minus = Button(new Rect(cx, y + 109, 25, 26), "−", Slate);
            GUI.Label(new Rect(cx + 25, y + 108, 32, 27), line.Count.ToString(), caption);
            if (Button(new Rect(cx + 56, y + 109, 25, 26), "+", Slate)) line.Count++;
            if (minus)
            {
                line.Count--;
                if (line.Count == 0) { team.Lines.RemoveAt(index); break; }
            }
        }
        GUI.enabled = true;
    }


    private bool spellTab;
    private string spellQuery = "";
    private int spellPage;
    private SpellDefinition[] spellResults = Array.Empty<SpellDefinition>();

    private void RefilterSpells()
    {
        string term = spellQuery.Trim();
        spellResults = testSpells.Where(spell =>
            (spell.DisplayName ?? "").IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
            (spell.Id ?? "").IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
        spellPage = 0;
    }
    private Rect leftRosterRect, rightRosterRect;

    private void DrawSpellLibrary(Rect area)
    {
        GUI.Label(new Rect(area.x, area.y, 205, 32), "法术测试 · 左队", heading);
        GUI.SetNextControlName("ArenaSpellSearch");
        string next = GUI.TextField(new Rect(area.x + 205, area.y, 190, 31), spellQuery, searchStyle);
        if (next != spellQuery) { spellQuery = next; RefilterSpells(); }
        var results = spellResults;
        int columns = Mathf.Max(1, Mathf.FloorToInt((area.width - 72f) / 130f));
        int pageSize = columns * 2;
        int pages = Mathf.Max(1, Mathf.CeilToInt(results.Length / (float)pageSize));
        spellPage = Mathf.Clamp(spellPage, 0, pages - 1);
        float width = (area.width - 72f) / columns;
        for (int i = 0; i < pageSize && spellPage * pageSize + i < results.Length; i++)
        {
            var spell = results[spellPage * pageSize + i];
            Rect slot = new Rect(area.x + i % columns * width, area.y + 39 + i / columns * 33, width - 5, 30);
            if (Button(slot, string.IsNullOrWhiteSpace(spell.DisplayName) ? spell.Id : spell.DisplayName,
                    selectedTestSpell == spell ? Blue : Slate))
            {
                selectedTestSpell = spell;
                spellTestStatus = "已选 " + spell.DisplayName + " · 点击战场施放（左队）";
                GUI.FocusControl(null);
            }
        }
        float px = area.xMax - 67;
        GUI.Label(new Rect(px, area.y + 36, 67, 25), $"{spellPage + 1} / {pages}", caption);
        GUI.enabled = spellPage > 0;
        if (Button(new Rect(px, area.y + 63, 31, 30), "‹", Slate)) spellPage--;
        GUI.enabled = spellPage + 1 < pages;
        if (Button(new Rect(px + 35, area.y + 63, 31, 30), "›", Slate)) spellPage++;
        GUI.enabled = true;
        string hint = results.Length == 0 ? "没有匹配的法术" : spellTestStatus;
        GUI.Label(new Rect(area.x, area.y + 110, area.width, 22), hint, small);
    }

    private void HandleSpellAim(float dockY)
    {
        if (!spellTab || !controlsVisible || !selectedTestSpell || preparing || spellLoad != null) return;
        var input = Event.current;
        if (input.type == EventType.KeyDown && input.keyCode == KeyCode.Escape)
        {
            selectedTestSpell = null;
            spellTestStatus = "已取消选中。";
            input.Use();
            return;
        }
        if (input.type != EventType.MouseDown || input.button != 0) return;
        Vector2 point = input.mousePosition;
        if (point.y < 66f || point.y >= dockY || leftRosterRect.Contains(point) || rightRosterRect.Contains(point) ||
            (showViewOptions && new Rect(10, 53, 420, 88).Contains(point))) return;
        RequestTestSpell(Input.mousePosition);
        input.Use();
    }

    private void DrawDock(float w, float h)
    {
        float height = controlsVisible ? Mathf.Clamp(h * .32f, 177, 215) : 52;
        float y = h - height - 6;
        Panel(new Rect(6, y, w - 12, height), Ink, Border);
        float actionX = w - 181;
        if (!controlsVisible) actionX = w - 425;
        else if (spellTab)
        {
            DrawSpellLibrary(new Rect(18, y + 7, actionX - 32, height - 14));
            Fill(new Rect(actionX - 6, y + 8, 1, height - 16), Border);
        }
        else
        {
            GUI.Label(new Rect(18, y + 5, 82, 36), "兵种库", heading);
            if (Button(new Rect(100, y + 6, 88, 32), "编入左队", assignRight ? Slate : Blue)) assignRight = false;
            if (Button(new Rect(193, y + 6, 88, 32), "编入右队", assignRight ? Red : Slate)) assignRight = true;
            for (int i = 0; i < groups.Length; i++)
            {
                string name = groups[i];
                if (Button(new Rect(295 + i * 56, y + 6, 53, 32), name, name == group ? Blue : Slate))
                { group = name; Refilter(); }
            }
            GUI.Label(new Rect(actionX - 202, y + 6, 40, 32), "搜索", small);
            GUI.SetNextControlName("ArenaSearch");
            string next = GUI.TextField(new Rect(actionX - 163, y + 6, 150, 32), query, searchStyle);
            if (next != query) { query = next; Refilter(); }
            DrawLibrary(new Rect(18, y + 46, actionX - 32, height - 53));
            Fill(new Rect(actionX - 6, y + 8, 1, height - 16), Border);
        }
        DrawActions(actionX, y, height, controlsVisible);
        HandleSpellAim(y);
    }

    private void UnitName(Rect rect, Unit unit)
    {
        // 编队槽只有 81 像素，按实际字宽缩小长名，保留“镇夜钟魁·三更”的末尾。
        unitNameContent.text = unit.Label;
        GUIStyle style = caption;
        if (unit.Label.Length > 5)
        {
            style = longName;
            style.fontSize = 14;
            while (style.fontSize > 10 && style.CalcSize(unitNameContent).x > rect.width)
                style.fontSize--;
        }
        GUI.Label(rect, unitNameContent, style);
    }

    private void DrawLibrary(Rect area)
    {
        float cardHeight = area.height - 2;
        int slots = Mathf.Max(1, Mathf.FloorToInt((area.width - 75) / (cardHeight * .85f + 8)));
        float stride = (area.width - 75) / slots;
        int pages = Mathf.Max(1, Mathf.CeilToInt(matches.Count / (float)slots));
        libraryPage = Mathf.Clamp(libraryPage, 0, pages - 1);
        GUI.enabled = !preparing;
        for (int i = 0; i < slots && libraryPage * slots + i < matches.Count; i++)
        {
            Unit unit = matches[libraryPage * slots + i];
            Rect card = new Rect(area.x + i * stride, area.y, stride - 6, cardHeight);
            bool hover = card.Contains(Event.current.mousePosition);
            Panel(card, hover ? Slate : Ink, hover ? Gold : Border);
            float size = Mathf.Min(card.width - 8, card.height - 30);
            Portrait(new Rect(card.center.x - size / 2, card.y + 3, size, size), unit);
            UnitName(new Rect(card.x + 2, card.yMax - 27, card.width - 4, 25), unit);
            if (GUI.Button(card, GUIContent.none, GUIStyle.none))
            {
                Team team = assignRight ? right : left;
                AddUnit(team, unit);
                team.Page = team.Lines.FindIndex(line => line.Unit == unit) / 3;
                GUI.FocusControl(null);
            }
        }
        GUI.enabled = true;
        if (matches.Count == 0) GUI.Label(area, "没有匹配的兵种", caption);
        float px = area.xMax - 72;
        GUI.Label(new Rect(px, area.center.y - 37, 72, 30), $"{libraryPage + 1} / {pages}", caption);
        GUI.enabled = libraryPage > 0;
        if (Button(new Rect(px, area.center.y, 32, 34), "‹", Slate)) libraryPage--;
        GUI.enabled = libraryPage + 1 < pages;
        if (Button(new Rect(px + 38, area.center.y, 32, 34), "›", Slate)) libraryPage++;
        GUI.enabled = true;
    }

    private void DrawActions(float x, float y, float height, bool expanded)
    {
        if (expanded) GUI.Label(new Rect(x + 3, y + 3, 164, 42), status, statusStyle);
        else GUI.Label(new Rect(18, y + 6, x - 30, 40), status, small);
        float top = expanded ? y + 48 : y + 8;
        GUI.enabled = !preparing && battleCamera && left.Lines.Count > 0 && right.Lines.Count > 0;
        if (Button(new Rect(x, top, 161, expanded ? 47 : 36), running ? "重开对撞" : "开始对撞",
                Gold, true)) BeginRound();
        GUI.enabled = !preparing;
        float axis = expanded ? x : x + 169;
        float row = expanded ? top + 55 : top;
        if (Button(new Rect(axis, row, 77, 34), "清场", Slate)) ClearRound();
        if (Button(new Rect(axis + 83, row, 78, 34), speed == 1 ? "1×" : "0.25×", Slate))
        { speed = speed == 1 ? .25f : 1; ApplyTimeScale(); }
        if (Button(new Rect(expanded ? x : axis + 168, expanded ? row + 39 : row, expanded ? 161 : 72, 32),
                paused ? "继续" : "暂停", Slate)) { paused = !paused; ApplyTimeScale(); }
        GUI.enabled = true;
    }
}
#endif
