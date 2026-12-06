using UnityEngine;
using Clip = CageEnvoyMothArt.Clip;

/// <summary>A reusable quad for one independently positioned layer of the spell.</summary>
internal sealed class CageEnvoyMothPlayer
{
    private readonly Transform node;
    private readonly Mesh mesh;
    private readonly MeshRenderer renderer;
    private readonly Vector3[] vertices = new Vector3[4];
    private readonly Vector2[] uv = new Vector2[4];
    private readonly CageEnvoyMothArt art;
    private int page = -1;

    internal CageEnvoyMothPlayer(Transform parent, CageEnvoyMothArt art, int layer, int order, string name)
    {
        this.art = art;
        node = new GameObject(name).transform;
        node.SetParent(parent, false);
        mesh = new Mesh { name = name };
        mesh.MarkDynamic();
        mesh.vertices = vertices;
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.colors32 = new Color32[] { Color.white, Color.white, Color.white, Color.white };
        node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        renderer = node.gameObject.AddComponent<MeshRenderer>();
        renderer.sortingLayerID = layer;
        renderer.sortingOrder = order;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        Hide();
    }

    internal void Show(Clip clip, float age, Vector2 anchor, float facing, float size = 1f, float angle = 0f)
    {
        if (!art) { Hide(); return; }
        var seq = art.Get(clip);
        int i = Mathf.FloorToInt(age * seq.fps);
        if (i < 0 || i >= seq.frames.Length || seq.frames[i].page < 0) { Hide(); return; }
        var cel = seq.frames[i];
        var bounds = cel.geometry;
        float a = angle * Mathf.Deg2Rad;
        Vector2 right = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (facing * size);
        Vector2 up = new Vector2(-Mathf.Sin(a), Mathf.Cos(a)) * size;
        Vector2 center = anchor + right * bounds.x + up * bounds.y;
        right *= bounds.z * .5f;
        up *= bounds.w * .5f;
        var m = node.worldToLocalMatrix;
        vertices[0] = m.MultiplyPoint3x4(center - right - up);
        vertices[1] = m.MultiplyPoint3x4(center + right - up);
        vertices[2] = m.MultiplyPoint3x4(center + right + up);
        vertices[3] = m.MultiplyPoint3x4(center - right + up);
        Vector4 r = cel.uv;
        uv[0] = new Vector2(r.x, r.y); uv[1] = new Vector2(r.x + r.z, r.y);
        uv[2] = new Vector2(r.x + r.z, r.y + r.w); uv[3] = new Vector2(r.x, r.y + r.w);
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.RecalculateBounds();
        if (page != cel.page) { page = cel.page; renderer.sharedMaterial = art.Page(page); }
        renderer.enabled = true;
    }

    internal void Hide() => renderer.enabled = false;
    internal void Dispose() => Object.Destroy(mesh);
}
