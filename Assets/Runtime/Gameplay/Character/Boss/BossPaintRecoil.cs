using UnityEngine;

/// <summary>Lift only the struck sprite. Occupied cells, hitboxes and the game's repel path remain
/// authoritative.</summary>
[DefaultExecutionOrder(100)]
public sealed class BossPaintRecoil : MonoBehaviour
{
    SpriteRenderer original, echo;
    MaterialPropertyBlock properties;
    float began, height, travel, duration;
    int inFrontOf;

    internal static void Strike(GameObject victim, bool left, float lift, int attackerOrder, float delay = 0f,
                                float duration = .44f, float travel = .20f)
    {
        if (!victim || !victim.activeInHierarchy || !victim.TryGetComponent<SpriteRenderer>(out var sprite) ||
            !sprite.enabled || !sprite.sprite || victim.TryGetComponent<BossPaintPresentation>(out _))
            return;
        if (!victim.TryGetComponent<BossPaintRecoil>(out var recoil))
            recoil = victim.AddComponent<BossPaintRecoil>();
        if (sprite.forceRenderingOff && !recoil.enabled)
            return;
        recoil.original = sprite;
        if (!recoil.echo)
        {
            if (sprite.forceRenderingOff)
            {
                recoil.enabled = false;
                return;
            }
            recoil.echo = new GameObject("受击姿态").AddComponent<SpriteRenderer>();
            recoil.echo.transform.SetParent(sprite.transform, false);
            recoil.properties = new MaterialPropertyBlock();
        }
        recoil.echo.sharedMaterial = sprite.sharedMaterial;
        recoil.height = lift;
        recoil.inFrontOf = attackerOrder + 4;
        recoil.travel = left ? -travel : travel;
        recoil.began = Time.time + delay;
        recoil.duration = duration;
        recoil.enabled = true;
        recoil.LateUpdate();
    }
    void LateUpdate()
    {
        if (!echo || !original)
        {
            enabled = false;
            return;
        }
        float t = (Time.time - began) / duration;
        if (t >= 1 || !original.enabled)
        {
            enabled = false;
            return;
        }
        original.forceRenderingOff = t >= 0;
        echo.enabled = t >= 0;
        if (t < 0)
            return;
        float arc = 4 * t * (1 - t);
        echo.sprite = original.sprite;
        echo.color = original.color;
        echo.flipX = original.flipX;
        echo.flipY = original.flipY;
        echo.sortingLayerID = original.sortingLayerID;
        echo.sortingOrder = Mathf.Max(original.sortingOrder, inFrontOf);
        original.GetPropertyBlock(properties);
        echo.SetPropertyBlock(properties);
        echo.transform.position = original.transform.position + new Vector3(travel * arc, height * arc);
        echo.transform.rotation = original.transform.rotation * Quaternion.Euler(0, 0, -Mathf.Sign(travel) * 13f * arc);
    }
    void OnDisable()
    {
        if (!echo)
            return;
        echo.enabled = false;
        if (original)
            original.forceRenderingOff = false;
    }
}
