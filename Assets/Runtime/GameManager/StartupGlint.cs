using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.Mathf;

/// <summary>Local canvas geometry, available before remote packages and fonts finish loading.</summary>
internal sealed class StartupGlint : Graphic
{
    bool logo;
    float time;

    internal static StartupGlint Create(RectTransform parent, bool logo)
    {
        var graphic = new GameObject("Amber glint", typeof(RectTransform), typeof(CanvasRenderer), typeof(StartupGlint))
            .GetComponent<StartupGlint>();
        graphic.useLegacyMeshGeneration = false;
        graphic.logo = logo;
        graphic.raycastTarget = false;
        var rect = graphic.rectTransform;
        rect.SetParent(parent, false);
        rect.anchorMin = logo ? Vector2.zero : new Vector2(1, .5f);
        rect.anchorMax = logo ? Vector2.one : rect.anchorMin;
        rect.sizeDelta = logo ? Vector2.zero : new Vector2(64, 64);
        rect.anchoredPosition3D = Vector3.zero;
        return graphic;
    }

    internal void Draw(float t)
    {
        time = t;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (!logo)
        {
            Shine(mesh, Vector2.zero, 16 + 3 * Sin(time * 7), time * 2);
            return;
        }
        Rect rect = rectTransform.rect;
        float p = Clamp01((time - .32f) / .56f);
        if (p > 0 && p < 1)
            for (int i = 0; i < 17; i++)
            {
                float angle = i * 2.4f;
                var dir = new Vector2(Cos(angle), Sin(angle));
                var pos = new Vector2(0, -.2f * rect.height) +
                    dir * (rect.width * (.25f + i % 4 * .06f) * p * (2 - p));
                pos.y += rect.height * p * (.47f - p * .76f);
                Shine(mesh, pos, rect.width * .022f * (1 - p), angle);
            }
        float sweep = Clamp01((time - .57f) / .83f);
        if (sweep > 0 && sweep < 1)
            Shine(mesh, new Vector2((sweep - .5f) * .79f * rect.width, rect.height * (.08f + .15f * sweep)),
                .082f * rect.width * Sin(sweep * PI), sweep * 1.6f);
    }

    static void Shine(VertexHelper mesh, Vector2 point, float size, float angle)
    {
        int index = mesh.currentVertCount;
        mesh.AddVert(point, new Color(1, 1, .87f), Vector2.zero);
        for (int i = 0; i <= 16; i++)
        {
            float a = angle + i * PI / 8;
            Vector2 unit = new Vector2(Cos(a), Sin(a));
            float radius = i % 4 == 0 ? size : size * .19f;
            mesh.AddVert(point + unit * radius, new Color(1, .87f, .34f, .96f), Vector2.zero);
            mesh.AddVert(point + unit * (radius + size * .96f), new Color(1, .43f, .04f, 0), Vector2.zero);
            if (i == 0) continue;
            int j = index + 2 * i;
            mesh.AddTriangle(index, j + 1, j - 1);
            mesh.AddTriangle(j - 1, j + 1, j);
            mesh.AddTriangle(j, j + 1, j + 2);
        }
    }
}
