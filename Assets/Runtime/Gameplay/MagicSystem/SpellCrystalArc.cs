using UnityEngine;
using static SpellVfxMesh;

// The dash and the diamond are slices of the scene's Aiming line_0 sprite.
// Sample the exact projectile trajectory by arc length so short throws keep the same spacing.
internal sealed class SpellCrystalArc
{
    internal static Sprite Source;
    const int Steps = 48;
    const float Pitch = .51f;
    // Original 546 x 23 sprite, with four cut crystal facets and a diamond.
    static readonly Vector2Int[] Facets = {
        new Vector2Int(74, 48), new Vector2Int(226, 53),
        new Vector2Int(285, 59), new Vector2Int(444, 45)
    };
    readonly float[] lengths = new float[Steps + 1];
    readonly Collider2D[] contacts = new Collider2D[32];
    readonly Bounds[] heads = new Bounds[32];
    readonly SpellVfxMesh gems, glow;
    readonly MaterialPropertyBlock paint = new MaterialPropertyBlock();
    Texture texture;
    int headCount;

    internal SpellCrystalArc(Transform parent, Material material)
    {
        gems = new SpellVfxMesh(parent, material, null, 0, initialCapacity:256, indexBudget:720);
        glow = new SpellVfxMesh(parent, material, null, 0, initialCapacity:1280, indexBudget:3600);
        int layer = SortingLayer.NameToID("Player");
        gems.SetSorting(layer, 32759);
        glow.SetSorting(layer, 32760);
        paint.SetTexture("_MainTex", Texture2D.whiteTexture);
        glow.SetProperties(paint);
    }

    internal void Hide() { gems.Hide(); glow.Hide(); }
    internal void Dispose() { gems.Dispose(); glow.Dispose(); }

    internal void Draw(SpellWarningFrame f)
    {
        Vector3 start = f.origin, end = f.area.center;
        start.z = end.z;
        Vector3 prior = start;
        var bounds = new Bounds(start, Vector3.zero);
        for (int i=1; i<=Steps; i++)
        {
            Vector3 p = EngineerSpellCaster.ArcPoint(start,end,f.height,i/(float)Steps);
            lengths[i] = lengths[i-1] + Vector3.Distance(p,prior);
            prior = p;
            bounds.Encapsulate(p);
        }

        float length = lengths[Steps];
        if (length < .12f) { Hide(); return; }
        if (Source && texture != Source.texture)
        {
            texture = Source.texture;
            paint.SetTexture("_MainTex", texture);
            gems.SetProperties(paint);
        }
        Rect rect = Source ? Source.rect : default;
        FindHeads(bounds);
        // Keep the phase independent of the cursor. Changing the range must not
        // multiply the elapsed play time by a different pitch on every drag.
        float spacing = Mathf.Clamp(Pitch, length / 55f, length / 3f);
        int count = Mathf.CeilToInt(length / spacing);
        float seconds = Time.time;
        float offset = Mathf.Repeat(seconds * (1.5f / Pitch), 20f);
        float phase = Mathf.Repeat(seconds*.78f, 1);
        float travelled = f.flight * Steps;
        int last = Mathf.Min(Steps - 1, (int)travelled);
        float cutoff = f.flight > 0f ? Mathf.Lerp(lengths[last], lengths[last + 1], travelled - last) + .43f : 0f;
        int index=1;
        glow.Begin();
        gems.Begin();
        Vector3 previous = EngineerSpellCaster.ArcPoint(start, end, f.height, f.flight);
        for (int step = last + 1; step <= Steps; step++)
        {
            Vector3 next = EngineerSpellCaster.ArcPoint(start, end, f.height, step / (float)Steps);
            if (lengths[step - 1] >= cutoff)
            {
                float alpha = Visibility(next);
                var shade = new Color(.22f, .08f, .32f, .31f * alpha);
                glow.Strip(previous, next, .026f, .026f, shade, shade);
                var line = new Color(.87f, .72f, 1f, .52f * alpha);
                glow.Strip(previous, next, .012f, .012f, line, line);
            }
            previous = next;
        }
        for (int i = 0; i < count; i++)
        {
            float distance = (i + Mathf.Repeat(offset,1f))*spacing;
            if (distance >= length) break;
            while (index < Steps && lengths[index] < distance) index++;
            float t = (index-1 + Mathf.InverseLerp(lengths[index-1], lengths[index], distance))/Steps;
            if (distance < cutoff) continue;
            Vector3 p = EngineerSpellCaster.ArcPoint(start,end,f.height,t);
            Vector3 tangent = (end-start + Vector3.up*(4*f.height*(1-2*t))).normalized;
            if (tangent.sqrMagnitude < .1f) continue;
            float fade = Mathf.Clamp01(Mathf.Min(distance-cutoff, length-distance)/.35f) * Visibility(p);
            float pulse = Mathf.SmoothStep(1,0, Mathf.Abs(distance/length - phase)*6);
            int facet = Mathf.Abs(i - Mathf.FloorToInt(offset));
            bool diamond = facet % 5 == 0;
            float height = Mathf.SmoothStep(.334f,.22f,t)*(1+.14f*pulse);
            float width = Mathf.Min(spacing*.78f, diamond ? height*1.12f : .45f);
            Piece(rect, p, tangent, width, height, diamond, fade, facet);
            if (!diamond)
            {
                Vector3 shine = p + new Vector3(-tangent.y, tangent.x) * (height * .115f);
                var glint = Alpha(Color.white, fade * (.28f + .68f * pulse));
                glow.Strip(shine - tangent * (.29f * width), shine + tangent * (.23f * width),
                    .014f, .014f, glint, glint);
            }
            if (pulse > .02f || diamond)
            {
                glow.Glow(p,.26f,.18f,Alpha(new Color(.79f,.61f,1),fade*pulse*.58f));
                Spark(p, .027f+.059f*pulse, fade);
            }
        }
        if (length > cutoff)
        {
            Piece(rect,end,Vector3.right,.35f,.29f,true,1);
            Spark(end,.088f,1);
        }
        gems.Submit(); glow.Submit();
    }

    void Piece(Rect rect, Vector3 p, Vector3 d, float width, float height, bool diamond, float fade, int facet = 0)
    {
        Vector3 u = d * (.5f*width), v = new Vector3(-d.y,d.x) * (.5f*height);
        if (!texture || !Source)
        {
            // Standalone battle tests may have no HUD or atlas.
            if (diamond)
            {
                glow.TexturedQuad(p-u, p+v, p+u, p-v, 0, 1, 0, 1, new Color(.22f,.08f,.32f,fade));
                glow.TexturedQuad(p-u*.8f, p+v*.8f, p+u*.8f, p-v*.8f, 0, 1, 0, 1, new Color(.78f,.59f,1f,fade));
                return;
            }
            glow.Strip(p-u,p+u,height*.31f,height*.31f,Alpha(Color.black,fade),Alpha(Color.black,fade));
            glow.Strip(p-u,p+u,height*.22f,height*.22f,Alpha(new Color(.63f,.42f,.9f),fade),Alpha(Color.white,fade));
            return;
        }
        var slice = diamond ? new Vector2Int(0, 27) : Facets[facet % Facets.Length];
        float x = rect.x + rect.width * slice.x / 546f;
        float w = rect.width * slice.y / 546f;
        gems.TexturedQuad(p-u-v,p-u+v,p+u+v,p+u-v,x/texture.width,(x+w)/texture.width,
            rect.yMin/texture.height,rect.yMax/texture.height,Alpha(Color.white,fade));
    }

    void Spark(Vector3 p, float size, float opacity)
    {
        Color c = Alpha(Color.white,opacity);
        glow.FeatheredStrip(p-Vector3.up*size*1.6f,p+Vector3.up*size*1.6f,.024f,.024f,c);
        glow.FeatheredStrip(p-Vector3.right*size,p+Vector3.right*size,.023f,.023f,c);
    }

    void FindHeads(Bounds box)
    {
        headCount=0;
        int count = Physics2D.OverlapBox(box.center,(Vector2)box.size + Vector2.one*.32f,0,
            new ContactFilter2D { useTriggers=true },contacts);
        for(int i=0;i<count;i++)
        {
            var collider=contacts[i];
            contacts[i]=null;
            if(!collider || !collider.TryGetComponent<GameObjectProperty>(out var unit) || unit.isDead) continue;
            var b=collider.bounds;
            b.center+=Vector3.up*b.size.y*.26f;
            b.size=new Vector3(b.size.x,b.size.y*.52f,1);
            heads[headCount++]=b;
        }
    }

    float Visibility(Vector3 p)
    {
        float opacity=1;
        for(int i=0;i<headCount;i++)
        {
            var b=heads[i];
            p.z=b.center.z;
            opacity=Mathf.Min(opacity,Mathf.Lerp(.44f,1,b.SqrDistance(p)*9));
        }
        return opacity;
    }
}
