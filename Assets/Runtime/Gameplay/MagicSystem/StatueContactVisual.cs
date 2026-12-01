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
    readonly CelBrush ink;

    internal StatueContactVisual(SpriteRenderer sprite, BoxCollider2D collider, Material outline)
    {
        body = sprite;
        hitBox = collider;
        var node = new GameObject("Statue contact rim");
        node.transform.SetParent(body.transform, false);
        rim = node.AddComponent<SpriteRenderer>();
        rim.sharedMaterial = outline;
        rim.enabled = false;
        arcs = new SpellVfxMesh(body.transform, StatusArt.Ink, body, 2, initialCapacity: 600, indexBudget: 6000);
        ink=new CelBrush(arcs);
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
        Bounds b=Bounds;
        float h=Mathf.Max(.1f,b.size.y);
        ink.Place(new Vector3(b.center.x,b.min.y,body.transform.position.z),h,body.flipX?-1:1);
        Color blue=CelBrush.ColorOf(0x6693ec),white=CelBrush.ColorOf(0xe2fff6);
        float frame=Mathf.Floor(age*22f), ripple=Mathf.Sin(frame*1.79f);
        arcs.SetSorting(body.sortingLayerID,body.sortingOrder+2);
        arcs.Begin();
        float burst=Mathf.Clamp01(1-age/.16f);
        ink.Cel(4,new Vector2(-.13f,.64f),.48f*burst,.37f*burst,.37f,.27f,age*18,blue,white,Color.white,burst);
        ink.Light(new Vector2(-.13f,.66f),.19f*burst,blue,.42f*burst);
        ink.Flash(new Vector2(-.13f,.67f),.34f*burst,.24f,blue,white,burst);
        ink.Fork(new Vector2(-.22f,.79f),.27f+.065f*ripple,-.38f,frame,.95f,blue,white);
        ink.Fork(new Vector2(.22f,.52f),-.19f-.06f*ripple,-.28f,frame+3,.88f,blue,white);
        if(age<.27f)ink.Stroke(new Vector2(-.28f,.64f),new Vector2(-.43f,.58f),new Vector2(-.28f,.40f),new Vector2(-.37f,.32f),.012f,blue,1-age/.27f);
        arcs.Submit();
    }

    internal void Hide() { if (rim) rim.enabled = false; arcs.Hide(); }
    internal void Dispose() { arcs.Dispose(); if (rim) Object.Destroy(rim.gameObject); }
}
