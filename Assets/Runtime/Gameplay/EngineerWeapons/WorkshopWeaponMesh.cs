using UnityEngine;
using UnityEngine.Rendering;

// Each equipped companion owns these two small meshes. Positions for the blade trail
// are recorded in world space so turning or moving the engineer cannot drag old marks.
internal sealed class WorkshopWeaponMesh
{
    const int Samples = 32;
    const int Columns = 4;
    const int Sectors = 64;
    static readonly float[] FanRadii = { .055f, .11f, .25f, .48f, .85f };
    static readonly Vector2 Hub = new Vector2(.63f, .294f);
    readonly Transform root;
    readonly SpriteRenderer reference;
    readonly Mesh trail, fan;
    readonly MeshRenderer trailRenderer, fanRenderer;
    readonly Vector3[] history = new Vector3[Samples];
    readonly float[] times = new float[Samples], widths = new float[Samples];
    readonly Vector3[] ribbon = new Vector3[Samples * Columns];
    readonly Color32[] colors = new Color32[Samples * Columns];
    readonly int[] ribbonTriangles = new int[(Samples - 1) * (Columns - 1) * 6];
    readonly Vector3[] fanVertices = new Vector3[1 + (Sectors + 1) * FanRadii.Length];
    readonly Vector2[] fanUV;
    readonly MaterialPropertyBlock fanTexture = new MaterialPropertyBlock();
    Texture2D fanArt;
    int count;
    bool cool;
    float lastOpen = -1;

    public WorkshopWeaponMesh(Transform root, SpriteRenderer reference, Material material)
    {
        this.root = root;
        this.reference = reference;
        trailRenderer = Create("Edge Ribbon", material, out trail);
        fanRenderer = Create("Articulated Fan", material, out fan);
        for (int row = 0, at = 0; row < Samples - 1; row++)
            for (int col = 0; col < Columns - 1; col++)
            {
                int n = row * Columns + col;
                ribbonTriangles[at++] = n; ribbonTriangles[at++] = n + Columns; ribbonTriangles[at++] = n + 1;
                ribbonTriangles[at++] = n + 1; ribbonTriangles[at++] = n + Columns; ribbonTriangles[at++] = n + Columns + 1;
            }
        trail.vertices = ribbon;
        fanUV = new Vector2[fanVertices.Length];
    }

    MeshRenderer Create(string name, Material material, out Mesh mesh)
    {
        var node = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        node.transform.SetParent(root, false);
        mesh = new Mesh { name = name };
        mesh.MarkDynamic();
        node.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = node.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.enabled = false;
        return renderer;
    }

    void Sort(Renderer renderer, int order)
    {
        renderer.sortingLayerID = reference ? reference.sortingLayerID : 0;
        renderer.sortingOrder = (reference ? reference.sortingOrder : 0) + order;
    }

    public void SetFan(Texture2D art)
    {
        fanArt = art;
        fanRenderer.enabled = false;
        lastOpen = -1;
        if (!art) return;
        float aspect = (float)art.height / art.width;
        fanUV[0] = Hub;
        int[] triangles = new int[Sectors * (1 + (FanRadii.Length - 1) * 2) * 3];
        for (int ring = 0, at = 0; ring < FanRadii.Length; ring++)
            for (int s = 0; s <= Sectors; s++)
            {
                int v = 1 + ring * (Sectors + 1) + s;
                float a = SourceAngle(s);
                var ray = new Vector2(Mathf.Cos(a), Mathf.Sin(a) / aspect);
                fanUV[v] = Hub + ray * FanRadii[ring];
                if (s == Sectors) continue;
                if (ring == 0) { triangles[at++] = 0; triangles[at++] = v; triangles[at++] = v + 1; }
                else
                {
                    int inner = v - Sectors - 1;
                    triangles[at++] = inner; triangles[at++] = v; triangles[at++] = v + 1;
                    triangles[at++] = inner; triangles[at++] = v + 1; triangles[at++] = inner + 1;
                }
            }
        fan.vertices = fanVertices;
        fan.uv = fanUV;
        fan.triangles = triangles;
        fanTexture.SetTexture("_MainTex", art);
        fanRenderer.SetPropertyBlock(fanTexture);
    }

    static float SourceAngle(int s) => (118f + (float)s / Sectors * 360f - 180f) * Mathf.Deg2Rad;

    public void Fan(Vector3 position, float angle, float size, float open)
    {
        if (!fanArt) return;
        if (Mathf.Abs(open - lastOpen) > .001f)
        {
            for (int ring = 0; ring < FanRadii.Length; ring++)
                for (int s = 0; s <= Sectors; s++)
                {
                    float spread = Mathf.Lerp(1f, open, Mathf.InverseLerp(.055f, .21f, FanRadii[ring]));
                    float a = Mathf.Lerp(118f * Mathf.Deg2Rad, SourceAngle(s), spread);
                    fanVertices[1 + ring * (Sectors + 1) + s] = new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * FanRadii[ring];
                }
            fan.vertices = fanVertices;
            fan.RecalculateBounds();
            lastOpen = open;
        }
        fanRenderer.transform.SetPositionAndRotation(position, Quaternion.Euler(0, 0, angle));
        fanRenderer.transform.localScale = Vector3.one * size;
        Sort(fanRenderer, 10);
        fanRenderer.enabled = true;
    }

    public void ResetTrail() { count = 0; trailRenderer.enabled = false; }
    public void Clear() { ResetTrail(); fanRenderer.enabled = false; }

    public void Sample(Vector3 point, float width, bool returning, float now)
    {
        if (count > 0 && (point - history[count - 1]).sqrMagnitude < .00012f) return;
        if (count == Samples) Drop(1);
        history[count] = point; times[count] = now; widths[count++] = width;
        cool = returning;
    }

    void Drop(int n)
    {
        count -= n;
        System.Array.Copy(history, n, history, 0, count);
        System.Array.Copy(times, n, times, 0, count);
        System.Array.Copy(widths, n, widths, 0, count);
    }

    public void DrawTrail(float now)
    {
        const float life = .16f;
        int expired = 0;
        while (expired < count && now - times[expired] >= life) expired++;
        if (expired > 0) Drop(expired);
        trailRenderer.enabled = count >= 2;
        if (!trailRenderer.enabled) return;
        var inverse = root.worldToLocalMatrix;
        for (int n = 0; n < count; n++)
        {
            Vector2 delta = history[Mathf.Min(n + 1, count - 1)] - history[Mathf.Max(0, n - 1)];
            Vector3 normal = Vector2.Perpendicular(delta.normalized);
            float fade = Mathf.Clamp01(1f - (now - times[n]) / life);
            float width = widths[n] * (.16f + .84f * fade);
            int v = n * Columns;
            ribbon[v] = inverse.MultiplyPoint3x4(history[n] - normal * width);
            ribbon[v + 1] = inverse.MultiplyPoint3x4(history[n] - normal * width * .16f);
            ribbon[v + 2] = inverse.MultiplyPoint3x4(history[n] + normal * width * .35f);
            ribbon[v + 3] = inverse.MultiplyPoint3x4(history[n] + normal * width);
            colors[v] = new Color32(212, 83, 22, 0);
            colors[v + 1] = new Color32(255, 174, 59, (byte)(fade * (cool ? 125 : 214)));
            colors[v + 2] = new Color32(255, 239, 172, (byte)(fade * 238));
            colors[v + 3] = new Color32(245, 150, 45, 0);
        }
        trail.vertices = ribbon;
        trail.colors32 = colors;
        trail.SetTriangles(ribbonTriangles, 0, (count - 1) * (Columns - 1) * 6, 0, false);
        trail.RecalculateBounds();
        Sort(trailRenderer, 7);
    }

    public void Dispose()
    {
        Object.Destroy(trail);
        Object.Destroy(fan);
    }
}
