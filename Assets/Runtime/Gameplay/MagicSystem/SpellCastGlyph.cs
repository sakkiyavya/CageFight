using UnityEngine;

public interface ISpellCastWindup
{
    void PlayWindup(SpriteRenderer host, float seconds);
}

public interface ISpellCastGlyphArt
{
    Sprite CastGlyph { get; }
    Material InkMaterial { get; }
}

// Reuses the pooled windup object's timing, with glyphs borrowed from the spell being cast.
public sealed class SpellCastGlyph : MonoBehaviour
{
    readonly SpriteRenderer[] marks = new SpriteRenderer[3];
    SpriteRenderer original;
    float started, duration;
    bool showing;

    public void Begin(ISpellCastGlyphArt spell, SpriteRenderer castRenderer, float seconds)
    {
        original = castRenderer;
        original.forceRenderingOff = true;
        duration = Mathf.Max(.01f, seconds);
        started = Time.time;
        showing = true;
        for (int i = 0; i < marks.Length; i++)
        {
            if (!marks[i])
            {
                var mark = new GameObject("Cast glyph");
                mark.transform.SetParent(transform, false);
                marks[i] = mark.AddComponent<SpriteRenderer>();
            }
            marks[i].sprite = spell.CastGlyph;
            marks[i].sharedMaterial = spell.InkMaterial;
            marks[i].sortingLayerID = original.sortingLayerID;
            marks[i].sortingOrder = original.sortingOrder;
            marks[i].enabled = true;
        }
        LateUpdate();
    }

    void LateUpdate()
    {
        if (!showing) return;
        float t = Mathf.Clamp01((Time.time - started) / duration);
        float reach = Mathf.Lerp(1.2f, .13f, t * t);
        for (int i = 0; i < marks.Length; i++)
        {
            float angle = i * 2.0944f + t * 3.8f;
            var mark = marks[i];
            var offset = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * .48f, 0) * reach;
            mark.transform.SetPositionAndRotation(transform.position + offset + Vector3.up * (.24f + .3f * t),
                Quaternion.Euler(0, 0, angle * Mathf.Rad2Deg - 90f));
            Vector3 bounds = mark.sprite.bounds.size;
            float span = (.35f + .12f * t) / Mathf.Max(bounds.x, bounds.y);
            var parentScale = transform.lossyScale;
            mark.transform.localScale = new Vector3(span / Mathf.Max(.01f, Mathf.Abs(parentScale.x)),
                span / Mathf.Max(.01f, Mathf.Abs(parentScale.y)), 1);
            mark.color = new Color(1, 1, 1, Mathf.SmoothStep(.15f, 1f, t * 4f));
        }
    }

    void OnDisable()
    {
        showing = false;
        if (original) original.forceRenderingOff = false;
        foreach (var mark in marks)
            if (mark) mark.enabled = false;
    }
}
