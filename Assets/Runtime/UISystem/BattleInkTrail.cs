using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>Dry ink strokes follow the same curved flight path as the callout.</summary>
internal sealed class BattleInkTrail : IMeshFactory
{
    readonly GImage strokes;
    Vector2 start, end;
    float time, scale;
    bool enemy;

    internal BattleInkTrail(GComponent parent)
    {
        strokes = new GImage { name = "InkTrail", texture = NTexture.Empty, visible = false, touchable = false };
        strokes.displayObject.graphics.meshFactory = this;
        parent.AddChild(strokes);
    }

    internal static float Progress(float time)
    {
        float t = Clamp01((time - .11f) / .395f);
        return t * t * (2.5f - 1.5f * t);
    }

    internal static Vector2 Point(Vector2 start, Vector2 end, float scale, bool enemy, float p, float pull, float bounce)
    {
        float arc = Sin(PI * p);
        Vector2 offset = enemy
            ? new Vector2(-57 * pull + 34 * arc + 22 * bounce, 31 * pull + 46 * arc - 10 * bounce)
            : new Vector2(4 * pull - 87 * arc, 31 * pull - 10 * bounce);
        return Vector2.Lerp(start, end, p) + offset * scale;
    }

    internal void Hide() => strokes.visible = false;

    internal void Show(Vector2 from, Vector2 to, float ratio, bool isEnemy, float elapsed)
    {
        start = from;
        end = to;
        scale = ratio;
        enemy = isEnemy;
        time = elapsed;
        strokes.visible = true;
        strokes.displayObject.graphics.SetMeshDirty();
    }

    public void OnPopulateMesh(VertexBuffer vb)
    {
        // Sample once along the path. All bristles share the same vanishing point.
        const int steps = 16;
        const int bristles = 13, redStroke = 8;
        for (int j = 0; j <= steps; j++)
        {
            float u = j / (float)steps;
            float t = time - .19f * (1 - u);
            float p = Progress(t);
            float pull = SmoothStep(0, 1, t / .105f) * (1 - p);
            Vector2 point = Point(start, end, scale, enemy, p, pull, 0);
            float taper = scale * u * Max(0, Sin(PI * p));
            for (int i = 0; i < bristles; i++)
            {
                float spread = (i - 6) * (enemy ? 12 : 17) * scale * (1 - p * .44f);
                Vector2 position = point + new Vector2(spread, enemy ? spread * .68f : 0);
                float width = taper * (i == 6 ? 22 : i == redStroke ? 13 : 2 + i % 4);
                Vector2 edge = new Vector2(width, enemy ? width : 0);
                var color = i == redStroke ? new Color32(239, 61, 25, 255) : new Color32(9, 7, 6, 255);
                vb.AddVert(position - edge, color, Vector2.zero);
                vb.AddVert(position + edge, color, Vector2.zero);
            }
        }
        // Keep the vermilion stroke continuous across overlapping segments.
        const int stride = bristles * 2;
        for (int i = 0; i < bristles; i++)
        {
            int column = (i + redStroke + 1) % bristles;
            for (int j = 1; j <= steps; j++)
            {
                int k = j * stride + column * 2;
                vb.AddTriangle(k - stride, k, k + 1);
                vb.AddTriangle(k - stride, k + 1, k - stride + 1);
            }
        }
    }
}
