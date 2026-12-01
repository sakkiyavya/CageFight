using UnityEngine;

/// <summary>一套标识随兵种实例复用，阵营和可见性由战斗 AI 决定。</summary>
internal sealed class EnemyTroopMarker
{
    private static Sprite triangleSprite;
    private static Sprite ringSprite;
    private readonly Transform unit;
    private readonly SpriteRenderer body;
    private readonly Collider2D hitbox;
    private readonly Transform healthBar;
    private readonly SpriteRenderer triangle;
    private readonly SpriteRenderer ring;

    internal EnemyTroopMarker(CharacterAI owner, CharacterHealth health)
    {
        unit = owner.transform;
        body = owner.GetComponent<SpriteRenderer>();
        if (!body) body = owner.GetComponentInChildren<SpriteRenderer>();
        hitbox = owner.GetComponent<Collider2D>();
        if (health && health.HpBarBottom) healthBar = health.HpBarBottom.transform;
        if (!triangleSprite) triangleSprite = Resources.Load<Sprite>("EnemyTroopTriangle");
        if (!ringSprite) ringSprite = Resources.Load<Sprite>("EnemyTroopRing");
        triangle = CreateRenderer("EnemyHeadMarker", triangleSprite);
        ring = CreateRenderer("EnemyFootMarker", ringSprite);
    }

    private SpriteRenderer CreateRenderer(string name, Sprite sprite)
    {
        var child = new GameObject(name);
        child.layer = unit.gameObject.layer;
        child.transform.SetParent(unit, false);
        var renderer = child.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        if (body) renderer.sortingLayerID = body.sortingLayerID;
        return renderer;
    }

    internal void Refresh(float ringTimeLeft)
    {
        if (!body || !body.enabled || !body.gameObject.activeInHierarchy)
        {
            Hide();
            return;
        }

        Bounds bounds = hitbox && hitbox.enabled ? hitbox.bounds : body.bounds;
        float top = bounds.max.y;
        if (healthBar && healthBar.gameObject.activeInHierarchy)
            top = Mathf.Max(top, healthBar.position.y + .08f);
        Vector3 position = unit.position;
        float width = Mathf.Clamp(bounds.size.x + .24f, .78f, 2.3f);
        Vector3 scale = unit.lossyScale;
        float sx = Mathf.Max(.001f, Mathf.Abs(scale.x));
        float sy = Mathf.Max(.001f, Mathf.Abs(scale.y));

        triangle.enabled = true;
        triangle.sortingOrder = body.sortingOrder + 40;
        triangle.transform.position = new Vector3(position.x, top + .20f, position.z);
        triangle.transform.localScale = new Vector3(.32f / sx, .32f / sy, 1f);

        ring.enabled = ringTimeLeft > 0f;
        if (!ring.enabled) return;
        ring.sortingOrder = body.sortingOrder - 1;
        ring.color = new Color(1f, 1f, 1f, Mathf.Clamp01(ringTimeLeft / .15f));
        ring.transform.position = position;
        ring.transform.localScale = new Vector3(width / sx, width / sy, 1f);
    }

    internal void Hide()
    {
        triangle.enabled = false;
        ring.enabled = false;
    }
}
