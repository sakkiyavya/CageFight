using UnityEngine;

/// <summary>战场前景相对镜头定位，平移时稍微滞后，四边留出晃动余量。</summary>
[DefaultExecutionOrder(500)]
public sealed class BattleForegroundFollow : MonoBehaviour
{
    private SpriteRenderer left, right;
    private Camera view;
    private Vector2 lastCenter, drift;
    private bool hasCenter;

    public void SetArt(Sprite leftArt, Sprite rightArt)
    {
        SetSide(ref left, leftArt, "Foreground Left");
        SetSide(ref right, rightArt, "Foreground Right");
        hasCenter = false;
        UpdateView();
    }

    private void SetSide(ref SpriteRenderer side, Sprite sprite, string label)
    {
        if (sprite && !side)
        {
            var child = new GameObject(label) { layer = gameObject.layer };
            child.transform.SetParent(transform, false);
            side = child.AddComponent<SpriteRenderer>();
            side.sortingLayerName = "Player";
            side.sortingOrder = short.MaxValue;
        }
        if (side)
        {
            side.sprite = sprite;
            side.enabled = sprite;
        }
    }

    private void OnEnable() => hasCenter = false;
    private void LateUpdate() => UpdateView();

    private void UpdateView()
    {
        if (!view || !view.isActiveAndEnabled) view = Camera.main;
        if (!view || !view.orthographic) return;

        Vector2 center = view.transform.position;
        float height = 2f * view.orthographicSize;
        float width = height * view.aspect;
        if (height <= 0f || width <= 0f) return;
        Vector2 delta = center - lastCenter;
        if (!hasCenter || delta.sqrMagnitude > height * height)
            drift = Vector2.zero;
        else
            drift = Vector2.ClampMagnitude(drift * Mathf.Exp(-7f * Time.unscaledDeltaTime) - delta * (.23f / height), .016f);
        lastCenter = center;
        hasCenter = true;

        var frame = new Rect(center.x - width * .5f, center.y - height * .5f, width, height);
        Position(left, frame, false);
        Position(right, frame, true);
    }

    // Shared with the map editor. The caller supplies either world units or preview pixels.
    public static Rect CornerRect(Vector2 viewSize, Sprite sprite, bool rightSide)
    {
        float width = Mathf.Min(viewSize.x * .29f, viewSize.y * .74f);
        float bleed = viewSize.y * .023f;
        return new Rect(rightSide ? viewSize.x - width + bleed : -bleed, -bleed,
            width, width * sprite.rect.height / sprite.rect.width);
    }

    private void Position(SpriteRenderer side, Rect frame, bool rightSide)
    {
        if (!side || !side.sprite) return;
        Sprite sprite = side.sprite;
        Rect corner = CornerRect(frame.size, sprite, rightSide);
        float phase = Time.time * 1.45f + (rightSide ? 1.7f : 0f);
        var sway = new Vector2(Mathf.Sin(phase), Mathf.Cos(phase * .8f)) * .0025f;
        float unitsPerPixel = corner.width / sprite.rect.width;
        Vector2 pivot = frame.min + corner.min + sprite.pivot * unitsPerPixel + (drift + sway) * frame.height;
        float scale = unitsPerPixel * sprite.pixelsPerUnit;
        Vector3 parentScale = transform.lossyScale;
        side.transform.localScale = new Vector3(scale / parentScale.x, scale / parentScale.y, 1f);
        side.transform.position = new Vector3(pivot.x, pivot.y, transform.position.z);
    }
}
