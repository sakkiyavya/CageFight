using UnityEngine;
using static SpellVfxMesh;

// Attached graphics follow the unit and live exactly as long as this source of paralysis.
internal sealed class StatueContactVisual
{
    static readonly int MainTexture = Shader.PropertyToID("_MainTex");
    static readonly int RimStep = Shader.PropertyToID("_RimStep");
    readonly SpriteRenderer body, rim;
    readonly BoxCollider2D hitBox;
    readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
    readonly SpellVfxMesh arcs;
    float hit, nextDraw;

    internal StatueContactVisual(SpriteRenderer sprite, BoxCollider2D collider, Material atlas, Material outline)
    {
        body = sprite;
        hitBox = collider;
        var node = new GameObject("Statue contact rim");
        node.transform.SetParent(body.transform, false);
        rim = node.AddComponent<SpriteRenderer>();
        rim.sharedMaterial = outline;
        rim.enabled = false;
        arcs = new SpellVfxMesh(body.transform,atlas,body,2,ClockworkDancerVisual.WhiteUV,100);
    }

    Bounds Bounds => hitBox && hitBox.enabled ? hitBox.bounds : body.bounds;
    internal Vector3 ContactPoint => Bounds.center;

    internal void Strike()
    {
        hit = Time.time;
        nextDraw = hit;
        Draw();
    }

    internal void Draw()
    {
        if (!body || !body.enabled || body.forceRenderingOff || !body.sprite) { Hide(); return; }
        float now = Time.time;
        if (now < nextDraw) return;
        nextDraw = now + .05f - .0001f;
        float age = now - hit;
        rim.enabled = age < .145f;
        if (rim.enabled)
        {
            Sprite sprite = body.sprite;
            var texture = sprite.texture;
            float pixels = Mathf.Clamp(sprite.rect.height*.022f, 1.5f, 7f);
            properties.SetTexture(MainTexture,texture);
            properties.SetVector(RimStep, new Vector4(pixels/texture.width,pixels/texture.height,0,0));
            rim.sprite = sprite;
            rim.flipX = body.flipX;
            rim.flipY = body.flipY;
            rim.sortingLayerID = body.sortingLayerID;
            rim.sortingOrder = body.sortingOrder + 1;
            rim.color = Alpha(Color.white,1f-age/.145f);
            rim.SetPropertyBlock(properties);
        }
        Bounds b = Bounds;
        float h = Mathf.Max(.1f,b.size.y);
        float w = Mathf.Min(h*.42f, b.size.x*.54f);
        Vector3 p = b.center;
        float flick = Mathf.Sin(Mathf.Floor(age*20f)*1.7f);
        arcs.SetSorting(body.sortingLayerID,body.sortingOrder+2);
        arcs.Begin();
        Spark(p + new Vector3(-.63f*w,.28f*h), p + new Vector3((-.13f+.13f*flick)*w,.13f*h),
              p + new Vector3(-.52f*w,.12f*h),p + new Vector3(-.05f*w,-.03f*h),h);
        Spark(p + new Vector3(.64f*w,.03f*h),p + new Vector3((.21f-.12f*flick)*w,-.09f*h),
              p + new Vector3(.57f*w,-.08f*h),p + new Vector3(.15f*w,-.25f*h),h);
        arcs.Submit();
    }

    void Spark(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float h)
    {
        Color blue = new Color(.24f,.71f,1f,.85f), core = new Color(.9f,.99f,1f);
        float w = Mathf.Clamp(h*.014f,.012f,.043f);
        arcs.Strip(a,b,0,w*1.55f,blue,blue);
        arcs.Strip(b,c,w*1.55f,w*1.45f,blue,blue);
        arcs.Strip(c,d,w*1.45f,0,blue,blue);
        arcs.Strip(a,b,0,w*.60f,core,core);
        arcs.Strip(b,c,w*.60f,w*.60f,core,core);
        arcs.Strip(c,d,w*.60f,0,core,core);
    }

    internal void Hide() { if (rim) rim.enabled = false; arcs.Hide(); }
    internal void Dispose() { arcs.Dispose(); if (rim) Object.Destroy(rim.gameObject); }
}
