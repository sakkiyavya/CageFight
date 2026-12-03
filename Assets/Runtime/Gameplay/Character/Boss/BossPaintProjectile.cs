using UnityEngine;

[DisallowMultipleComponent]
public sealed class BossPaintProjectile : MonoBehaviour
{
    DamageSource damageSource;
    BossPaintPresentation source;
    SpriteRenderer original, art;
    bool previousVisibility, left, firstOnly, contacted;
    string slot;
    Vector3 origin;
    float distance, arc;
    internal void Bind(BossPaintPresentation boss, Sprite sprite, string attack, bool mech, bool facingLeft)
    {
        source = boss;
        slot = attack;
        left = facingLeft;
        firstOnly = !mech && attack == "C";
        contacted = false;
        damageSource = GetComponent<DamageSource>();
        damageSource.DamagingHit -= Contact;
        damageSource.DamagingHit += Contact;
        if (!sprite)
            return;
        original = GetComponent<SpriteRenderer>();
        if (!original)
            return;
        previousVisibility = original.forceRenderingOff;
        original.forceRenderingOff = true;
        if (!art)
        {
            art = new GameObject("弹体原画").AddComponent<SpriteRenderer>();
            art.transform.SetParent(transform, false);
        }
        art.sprite = sprite;
        art.enabled = true;
        art.sortingLayerID = original.sortingLayerID;
        art.sortingOrder = original.sortingOrder + 2;
        float width = mech ? 1.75f : 1.12f;
        float scale = width / (sprite.bounds.size.x * Mathf.Max(.01f, Mathf.Abs(transform.lossyScale.x)));
        art.transform.localScale = Vector3.one * scale;
        origin = transform.position;
        distance = damageSource.target ? Vector2.Distance(origin, damageSource.target.transform.position) : 5f;
        arc = mech ? .42f : .95f;
        LateUpdate();
    }
    void LateUpdate()
    {
        if (!art || !art.enabled)
            return;
        float t = Mathf.Clamp01(Vector2.Distance(origin, transform.position) / Mathf.Max(.1f, distance));
        art.transform.position = transform.position + Vector3.up * (4 * arc * t * (1 - t));
    }
    void Contact(Vector3 at)
    {
        if (source && (!firstOnly || !contacted))
        {
            var victim = damageSource.damage.target;
            if (firstOnly && victim)
                at.y = victim.transform.position.y;
            bool hitLeft = damageSource.RepelsAwayFromAttacker ? damageSource.damage.collideDir < 0 : left;
            source.Contact(slot, at, hitLeft, victim);
        }
        contacted = true;
    }
    void OnDisable()
    {
        if (damageSource)
            damageSource.DamagingHit -= Contact;
        if (original)
            original.forceRenderingOff = previousVisibility;
        if (art)
            art.enabled = false;
        original = null;
        source = null;
    }
}
