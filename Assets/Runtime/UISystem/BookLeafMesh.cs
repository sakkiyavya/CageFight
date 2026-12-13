using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>FairyGUI mesh in Tome design units, with the binding at (0,0).</summary>
internal sealed class BookLeafMesh : IMeshFactory
{
    internal enum Face { Cover, Inside, Page, PageShadow, CoverShadow }
    readonly Face face;
    readonly GImage image;
    readonly bool rigid, shadow;
    float angle, swing;

    internal BookLeafMesh(GComponent parent, Face face, NTexture art)
    {
        this.face = face;
        rigid = face == Face.Cover || face == Face.Inside || face == Face.CoverShadow;
        shadow = face == Face.PageShadow || face == Face.CoverShadow;
        image = new GImage { name = face.ToString(), touchable = false, texture = art, visible = false };
        image.SetSize(1336, 630);
        image.displayObject.graphics.meshFactory = this;
        parent.AddChild(image);
    }

    internal void Pose(float progress, float opacity = 1)
    {
        image.visible = opacity > .001f;
        if (!image.visible) return;
        image.alpha = Clamp01(opacity);
        angle = PI * progress;
        swing = Sin(angle);
        image.displayObject.graphics.SetMeshDirty();
    }

    // Integrate a tangent angle that varies linearly across the sheet. Its free edge
    // trails the binding, and the bottom corner leads the top during the turn.
    Vector2 Project(float u, float y)
    {
        float twist = rigid ? 0 : swing * y / 1030;
        float curl = rigid ? 0 : 1.17f * swing;
        float halfArc = (twist - curl) * u * .5f;
        float mid = angle + .3f * twist + .54f * curl + halfArc;
        float length = u * (rigid ? 668 : 548);
        if (Abs(halfArc) > .0001f) length *= Sin(halfArc) / halfArc;
        float x = length * Cos(mid), depth = length * Sin(mid);
        if (shadow) return new Vector2(x + depth * .30f, y + depth * .11f);

        float perspective = 1 / (1 - depth / 3750);
        x *= perspective;
        y = y * perspective - depth * .055f;
        if (face == Face.Cover) return new Vector2(x * 1.036f - 13 * Cos(angle), y * 1.084f + 15);
        if (!rigid) y -= Sin(u * PI) * swing * 19;
        return new Vector2(x, y);
    }

    // Project the centre and local axes of a printed FairyGUI control onto the verso.
    internal void Place(GObject control, Vector2 rest, float scale)
    {
        float u = -rest.x / 548;
        Vector2 point = Project(u, rest.y);
        Vector2 across = (Project(u - .02f, rest.y) - Project(u + .02f, rest.y)) / 21.92f;
        Vector2 down = (Project(u, rest.y + 5) - Project(u, rest.y - 5)) / 10;
        // Hide the print as the sheet becomes edge-on. A rectangular control
        // would otherwise extend beyond the curl at the free corner.
        control.alpha = SmoothStep(0, 1, (across.x - .25f) / .27f);
        if (control.alpha == 0) return;
        control.xy = point;
        control.rotation = LerpAngle(Atan2(-down.x, down.y) * Rad2Deg,
            Atan2(across.y, across.x) * Rad2Deg, across.x * .55f);
        control.SetScale(scale * across.x, scale * down.magnitude);
    }

    public void OnPopulateMesh(VertexBuffer vb)
    {
        int columns = rigid && !shadow ? 2 : 32;
        int rows = rigid && !shadow ? 2 : 16;
        // Draw strips from the binding outwards so the folded lip occludes
        // the entire row beneath it, including where the sheet twists.
        for (int i = 0; i <= columns; i++)
        {
            float u = (float)i / columns;
            float bend = Pow(1 - u, 7);
            for (int j = 0; j <= rows; j++)
            {
                float v = (float)j / rows;
                float y = rigid ? Lerp(-315, 315, v) : Lerp(-291 + 32 * bend, 214 + 36 * bend, v);
                if (!rigid && i == columns) y += 8 * (Pow(1 - v, 22) - Pow(v, 22));
                Vector2 p = Project(u, y);
                float s = face == Face.Cover ? u : (1 - u) * .5f;
                if (!rigid)
                {
                    // Exclude the brass corner fittings from loose paper.
                    float corner = SmoothStep(0, 1, (u - .725f) / .275f) * SmoothStep(0, 1, (-y - 214) / 58);
                    s = .5f + (u * 548 - corner * 77) * .972f / 1336;
                }
                var uv = new Vector2(vb.uvRect.x + s * vb.uvRect.width,
                    vb.uvRect.yMax - (rigid ? v : (y + 315) / 630) * vb.uvRect.height);
                float b = 1 - (rigid ? .23f : .28f) * swing;
                if (!rigid) b += swing * (.19f * Cos((u - angle / PI) * 5.3f) + .15f * Exp(-Pow((u - .75f) * 7, 2)));
                var tint = new Color(b, b - (1 - b) * .16f, b - (1 - b) * .32f);
                if (!rigid && (i == columns || j == 0 || j == rows)) tint *= new Color(.83f, .66f, .5f);
                if (shadow)
                    tint = new Color(.17f, .062f, .012f, .51f * swing * (1 - u * .56f) *
                        Clamp01((1 - u) * 5) * Clamp01(v * 12) * Clamp01((1 - v) * 12));
                vb.AddVert(p, tint, uv);
                if (i == 0 || j == 0) continue;
                int d = vb.currentVertCount - 1, a = d - rows - 2;
                bool front = p.x > vb.vertices[a + 1].x;
                if (face == Face.Cover && !front || face == Face.Inside && front) continue;
                vb.AddTriangle(a, front ? d - 1 : d, front ? d : d - 1);
                vb.AddTriangle(a, front ? d : a + 1, front ? a + 1 : d);
            }
        }
    }
}
