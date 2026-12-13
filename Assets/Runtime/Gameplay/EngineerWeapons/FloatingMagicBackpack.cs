using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
internal sealed class FloatingMagicBackpack : MonoBehaviour
{
    SpriteRenderer ownerBody, artwork, glint;
    Vector3 followPosition, velocity, previousOwnerPosition;
    bool positioned;

    void Awake()
    {
        ownerBody = transform.parent.GetComponent<SpriteRenderer>();
        artwork = GetComponent<SpriteRenderer>();
        glint = new GameObject("Backpack gem light").AddComponent<SpriteRenderer>();
        glint.transform.SetParent(transform, false);
        glint.gameObject.layer = gameObject.layer;
        glint.sharedMaterial = artwork.sharedMaterial;
        glint.sprite = WeaponStrokePlayer.Brush(WeaponStroke.GemShine);
        // Anchor the glint to the upper left facet of the amethyst.
        var bounds = artwork.sprite.bounds;
        glint.transform.localPosition = bounds.center + Vector3.Scale(bounds.size, new Vector3(-.09f, .15f));
    }

    void OnEnable()
    {
        positioned = false;
        LateUpdate();
    }

    void LateUpdate()
    {
        artwork.enabled = ownerBody.enabled && ownerBody.sprite;
        if (!artwork.enabled)
        {
            glint.enabled = false;
            positioned = false;
            return;
        }

        Bounds bounds = ownerBody.bounds;
        float height = bounds.size.y;
        bool facingLeft = ownerBody.flipX ^ (ownerBody.transform.lossyScale.x < 0f);
        float behind = facingLeft ? 1f : -1f;
        float wave = Mathf.Sin(Time.time * 3.5f);
        Vector3 target = bounds.center + new Vector3(behind * (bounds.extents.x + height * .16f),
            height * (.30f + .085f * wave));
        Vector3 ownerPosition = ownerBody.transform.position;
        float snapDistance = Mathf.Max(2f, height * 2f);
        if (!positioned || (ownerPosition - previousOwnerPosition).sqrMagnitude > snapDistance * snapDistance)
        {
            transform.localScale = Vector3.one * (.38f * ownerBody.localBounds.size.y / artwork.sprite.bounds.size.y);
            followPosition = target;
            velocity = Vector3.zero;
            positioned = true;
        }
        else if (Time.deltaTime > 0f)
            followPosition = Vector3.SmoothDamp(followPosition, target, ref velocity, .15f);

        previousOwnerPosition = ownerPosition;
        float tilt = 4f * wave - Mathf.Clamp(velocity.x * 2f, -10f, 10f);
        transform.SetPositionAndRotation(followPosition, Quaternion.Euler(0f, 0f, tilt));
        artwork.sortingLayerID = ownerBody.sortingLayerID;
        artwork.sortingOrder = ownerBody.sortingOrder + 1;

        float t = Mathf.Repeat(GlobalRuleManager.WeaponTime, 1.95f) / .52f;
        glint.enabled = t < 1f;
        if (!glint.enabled) return;
        float pulse = Mathf.Sin(t * Mathf.PI);
        glint.sortingLayerID = artwork.sortingLayerID;
        glint.sortingOrder = artwork.sortingOrder + 1;
        glint.color = new Color(1f, 1f, 1f, pulse);
        glint.transform.localScale = Vector3.one * ((.1f + pulse * .33f) * artwork.sprite.bounds.size.y);
        glint.transform.localRotation = Quaternion.Euler(0, 0, 49f * t - 18f);
    }
}
