using FairyGUI;
using UnityEngine;

/// <summary>Sample the shop atlas directly. The hinge cuts use the original 640px open illustrations.</summary>
internal sealed class ChestSlice : IMeshFactory
{
    internal enum Part { Whole, Lid, Body, Key }
    internal bool Opened;
    readonly Part part;
    readonly bool crystal;
    static readonly Vector2[] WoodHinge = { new(0,263), new(160,266), new(243,272), new(603,315), new(640,314) };
    static readonly Vector2[] GemHinge = { new(0,268), new(212,266), new(596,329), new(640,330) };
    static readonly Vector2[] Rim = { new(0,263), new(430,343), new(640,224) };

    internal ChestSlice(bool crystal, Part part)
    {
        this.part = part;
        this.crystal = crystal;
    }

    public void OnPopulateMesh(VertexBuffer vb)
    {
        if (part == Part.Key)
        {
            // The two keys share a narrow strip at the far right of the sheet.
            Rect key = crystal ? new Rect(1290,291,161,266) : new Rect(1311,29,159,269);
            float left = crystal ? 42 : 0;
            float right = crystal ? 248 : 211;
            Vertex(vb, key, 0,248,150,248);
            Vertex(vb, key, 0,left,150,248);
            Vertex(vb, key, 150,0,150,248);
            Vertex(vb, key, 150,right,150,248);
            vb.AddTriangles();
            return;
        }
        Rect crop = Opened ? new Rect(0,0,1470,577.35f) :
            crystal ? new Rect(0,0,628,576) : new Rect(629,0,631,576);
        if (part == Part.Whole)
        {
            Strip(vb,crop,0,640,0,0,640,640);
        }
        else
        {
            var cut = !Opened ? Rim : crystal ? GemHinge : WoodHinge;
            for (int i = 1; i < cut.Length; ++i)
            {
                Vector2 a = cut[i-1], b = cut[i];
                if (part == Part.Lid) Strip(vb,crop,a.x,b.x,0,0,a.y,b.y);
                else Strip(vb,crop,a.x,b.x,a.y,b.y,640,640);
            }
        }
        vb.AddTriangles();
    }

    static void Strip(VertexBuffer vb, Rect crop, float x0, float x1, float t0, float t1, float b0, float b1)
    {
        Vertex(vb,crop,x0,b0);
        Vertex(vb,crop,x0,t0);
        Vertex(vb,crop,x1,t1);
        Vertex(vb,crop,x1,b1);
    }

    static void Vertex(VertexBuffer vb, Rect crop, float x, float y, float w = 640, float h = 640)
    {
        Rect uv = vb.uvRect;
        float u = (crop.x + x / w * crop.width) / 1470f;
        float v = (crop.y + y / h * crop.height) / 577.35f;
        vb.AddVert(new Vector2(x,y), vb.vertexColor,
            new Vector2(uv.xMin + u * uv.width, uv.yMax - v * uv.height));
    }
}
