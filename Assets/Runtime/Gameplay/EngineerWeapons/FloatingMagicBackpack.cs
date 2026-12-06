using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
internal sealed class FloatingMagicBackpack : MonoBehaviour
{
    SpriteRenderer ownerBody, artwork;
    Vector3 followPosition, velocity, previousOwnerPosition;
    bool positioned;

    void Awake()
    {
        ownerBody = transform.parent.GetComponent<SpriteRenderer>();
        artwork = GetComponent<SpriteRenderer>();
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
    }
}
