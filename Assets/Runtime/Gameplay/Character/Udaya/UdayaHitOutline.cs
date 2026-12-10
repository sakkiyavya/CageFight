using System.Collections.Generic;
using UnityEngine;

/// <summary>A pooled persistent contour with a brighter pulse for resolved Udaya damage.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
public sealed class UdayaHitOutline : MonoBehaviour
{
    private const float LinkedIntensity = .60f;
    private const float PulseSeconds = .26f;
    private static readonly int Ink = Shader.PropertyToID("_ChargeInk");
    private static readonly int InkSize = Shader.PropertyToID("_ChargeInkSize");
    private static readonly Color Violet = new Color(.83f, .33f, 1f, 1f);
    private static readonly Dictionary<CharacterHealth, UdayaHitOutline> Active =
        new Dictionary<CharacterHealth, UdayaHitOutline>(16);

    private CharacterHealth host;
    private GameObjectProperty property;
    private int hostLife;
    private SpriteRenderer body;
    private SpriteRenderer contour;
    private MaterialPropertyBlock properties;
    private Sprite inkSprite;
    private float startedAt;
    private bool linked;

    private void Awake()
    {
        contour = GetComponent<SpriteRenderer>();
        properties = new MaterialPropertyBlock();
        contour.enabled = false;
    }

    internal static void BeginLinked(CharacterHealth victim, GameObject prefab)
    {
        var effect = GetOrBind(victim, prefab);
        if (!effect) return;
        effect.linked = true;
        effect.UpdateContour(LinkedIntensity);
    }

    internal static void EndLinked(CharacterHealth victim)
    {
        if (ReferenceEquals(victim, null) || !Active.TryGetValue(victim, out var effect) || !effect || !effect.linked)
            return;
        effect.linked = false;
        if (GameObjectPool.Instance) GameObjectPool.Instance.Release(effect.gameObject);
    }

    internal static void Pulse(CharacterHealth victim, GameObject prefab)
    {
        var flash = GetOrBind(victim, prefab);
        if (!flash) return;
        flash.startedAt = Time.time;
        flash.UpdateContour(1f);
    }

    private static UdayaHitOutline GetOrBind(CharacterHealth victim, GameObject prefab)
    {
        var pool = GameObjectPool.Instance;
        if (!pool || !prefab || !victim || !victim.isActiveAndEnabled || victim.IsDead()) return null;
        if (!Active.TryGetValue(victim, out var flash) || !flash || !flash.isActiveAndEnabled ||
            (flash.property && flash.property.SpawnVersion != flash.hostLife))
        {
            if (flash && flash.isActiveAndEnabled) pool.Release(flash.gameObject);
            var effect = pool.Get(prefab);
            if (!effect) return null;
            if (!effect.TryGetComponent(out flash) || !flash.Bind(victim))
            {
                pool.Release(effect);
                return null;
            }
            Active[victim] = flash;
        }
        return flash;
    }

    private bool Bind(CharacterHealth victim)
    {
        body = victim.GetComponent<SpriteRenderer>();
        if (!body || !body.sprite) body = victim.GetComponentInChildren<SpriteRenderer>();
        if (!body || !body.sprite) return false;
        host = victim;
        startedAt = float.NegativeInfinity;
        victim.TryGetComponent(out property);
        hostLife = property ? property.SpawnVersion : 0;
        gameObject.layer = body.gameObject.layer;
        return true;
    }

    private void LateUpdate()
    {
        float t = (Time.time - startedAt) / PulseSeconds;
        if ((!linked && t >= 1f) || !host || !host.isActiveAndEnabled || host.IsDead() || !body ||
            (property && property.SpawnVersion != hostLife))
        {
            if (GameObjectPool.Instance) GameObjectPool.Instance.Release(gameObject);
            return;
        }
        float pulse = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.23f, 1f, t));
        UpdateContour(Mathf.Lerp(linked ? LinkedIntensity : 0f, 1f, pulse));
    }

    private void UpdateContour(float intensity)
    {
        if (!body.enabled || !body.sprite || !body.gameObject.activeInHierarchy) { contour.enabled = false; return; }
        var sprite = body.sprite;
        if (inkSprite != sprite)
        {
            inkSprite = sprite;
            var tex = sprite.texture;
            float thickness = Mathf.Clamp(sprite.rect.height / 65f, 3.5f, 5.3f) / 2.8f;
            contour.sprite = sprite;
            properties.SetTexture(Ink, tex);
            properties.SetVector(InkSize, new Vector4(thickness / tex.width, thickness / tex.height, 0f, 0f));
            contour.SetPropertyBlock(properties);
        }
        var sourceTransform = body.transform;
        transform.SetPositionAndRotation(sourceTransform.position, sourceTransform.rotation);
        transform.localScale = sourceTransform.lossyScale;
        contour.sortingLayerID = body.sortingLayerID;
        contour.sortingOrder = Mathf.Min(body.sortingOrder + 1, short.MaxValue);
        contour.maskInteraction = body.maskInteraction;
        contour.flipX = body.flipX;
        contour.flipY = body.flipY;
        var color = Violet;
        color.a = intensity * body.color.a;
        contour.color = color;
        contour.enabled = true;
    }

    private void OnDisable()
    {
        if (!ReferenceEquals(host, null) && Active.TryGetValue(host, out var current) && current == this) Active.Remove(host);
        linked = false;
        host = null;
        body = null;
        property = null;
        inkSprite = null;
        if (!contour) return;
        contour.enabled = false;
        contour.sprite = null;
        contour.SetPropertyBlock(null);
        properties?.Clear();
    }
}
