using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>跟随工程师；背景依据镜头的最终位置产生视差，地平线保持与战场衔接。</summary>
[RequireComponent(typeof(Camera))]
public class EngineerCameraFollow : MonoBehaviour
{
    public EngineerController target;
    public Transform background;
    public bool autoFindBackground = true;
    public string backgroundNameKeyword = "BackGround";
    [Header("镜头手感")]
    [Min(0f)] public float cameraSmoothTime = .25f;

    [Header("只允许地图上方额外视野")]
    [Min(0f)] public float topExtraView = 5f;
    [Min(0f)] public float horizontalExtraView = 5f;
    [Min(0f)] public float backgroundEdgeMargin = 3f;
    [Min(0f)] public float backgroundTopSafetyMargin = 1f;
    [Header("背景视差（1 = 随镜头移动，0 = 固定在世界中）")]
    [Range(0f, 1f)] public float backgroundFollowRatio = .85f;
    [HideInInspector] public float backgroundSmoothTime = .8f; // 兼容已有场景，不再叠加第二次缓动。
    public float backgroundYOffset = 6f; // 相对于地图中线的固定高度偏移，不随角色上下移动。
    public SpriteRenderer backgroundRenderer;
    public Vector2 mapOrigin = new Vector2(0f, 1f);

    [Min(0f)] public float skylineExtraView = .6f;

    internal float BottomExtraView { get; set; }

    Camera cam;
    EngineerController followTarget;
    Vector3 cameraVelocity;
    Vector3 backgroundStart, cameraStart;
    Vector3 backgroundMinOffset, backgroundMaxOffset;
    bool backgroundReady;
    float backgroundBottom;
    Sprite lastBackgroundSprite;
    Vector3 heavyImpactOffset;
    float heavyImpactTime = float.NegativeInfinity;

    void Awake()
    {
        cam = GetComponent<Camera>();
        cameraStart = transform.position;
        if (background) SetBackground(backgroundRenderer
            ? backgroundRenderer : background.GetComponentInChildren<SpriteRenderer>());
        else FindBackground();
    }

    void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        RemoveImpactOffset();
        heavyImpactTime = float.NegativeInfinity;
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!background && autoFindBackground) FindBackground();
    }

    void LateUpdate()
    {
        RemoveImpactOffset();
        var current = target && target.isActiveAndEnabled ? target : EngineerController.Active;
        if (followTarget != current)
        {
            followTarget = current;
            cameraVelocity = Vector3.zero;
        }
        if (!current) return;

        cam.orthographicSize = Mathf.Lerp(
            cam.orthographicSize, current.cameraViewSize, 1f - Mathf.Exp(-8f * Time.deltaTime));

        cam.orthographicSize = LimitHorizontalZoom(cam.orthographicSize);
        Vector3 desired = ClampCamera(current.transform.position + Vector3.up * skylineExtraView);
        desired.z = transform.position.z;
        transform.position = Vector3.SmoothDamp(
            transform.position, desired, ref cameraVelocity, cameraSmoothTime);

        // Clamp again after smoothing: zoom/aspect changes can put yesterday's
        // valid camera position outside today's smaller legal range.
        transform.position = ClampCamera(transform.position);
        UpdateBackground();
        ApplyImpactShake();
    }

    void UpdateBackground()
    {
        if (!background) return;
        if (backgroundRenderer && (backgroundRenderer.sprite != lastBackgroundSprite || !backgroundReady))
            SetBackground(backgroundRenderer);
        if (!backgroundReady) return;

        if (backgroundRenderer)
        {
            // Preserve the authored ground overlap. Extend upward only if needed;
            // moving the whole backdrop up would expose a gap at the horizon.
            float horizon = MapCells.Instance ? mapOrigin.y + MapCells.Instance.height : backgroundBottom;
            float bottom = Mathf.Min(backgroundBottom, horizon);
            Bounds bounds = backgroundRenderer.bounds;
            float requiredWidth = 2f * (cam.orthographicSize * cam.aspect + backgroundEdgeMargin);
            float visibleTop = transform.position.y + cam.orthographicSize;
            float mapTop = MapCells.Instance ? mapOrigin.y + MapCells.Instance.height + topExtraView : visibleTop;
            float requiredHeight = Mathf.Max(visibleTop, mapTop) + backgroundTopSafetyMargin - bottom;
            Vector3 scale = background.localScale;
            float growX = bounds.size.x > .001f ? Mathf.Max(1f, requiredWidth / bounds.size.x) : 1f;
            float growY = bounds.size.y > .001f ? Mathf.Max(1f, requiredHeight / bounds.size.y) : 1f;
            // Uniform scaling preserves the artwork's proportions. Never shrink on
            // a later frame: changing zoom must not make the mountains breathe.
            float grow = Mathf.Max(growX, growY);
            if (grow > 1f) background.localScale = new Vector3(scale.x * grow, scale.y * grow, scale.z);
            backgroundMinOffset = backgroundRenderer.bounds.min - background.position;
            backgroundMaxOffset = backgroundRenderer.bounds.max - background.position;
            backgroundStart.y = bottom - backgroundMinOffset.y;
        }

        // A fixed map-centre anchor makes the same camera position produce the
        // same background position, regardless of travel direction or spawn point.
        float anchorX = MapCells.Instance ? mapOrigin.x + MapCells.Instance.width * .5f : cameraStart.x;
        float centreOffset = (backgroundMinOffset.x + backgroundMaxOffset.x) * .5f;
        float baseX = MapCells.Instance ? anchorX - centreOffset : backgroundStart.x;
        Vector3 position = backgroundStart;
        position.x = baseX + (transform.position.x - anchorX) * Mathf.Clamp01(backgroundFollowRatio);
        if (backgroundRenderer)
        {
            float halfWidth = cam.orthographicSize * cam.aspect;
            float minX = transform.position.x + halfWidth + backgroundEdgeMargin - backgroundMaxOffset.x;
            float maxX = transform.position.x - halfWidth - backgroundEdgeMargin - backgroundMinOffset.x;
            position.x = Mathf.Clamp(position.x, minX, Mathf.Max(minX, maxX));
        }
        // The camera already smooths. A second spring makes scenery slide after
        // the player stops and separates landmarks from the battlefield.
        background.position = position;
    }

    void FindBackground()
    {
        if (!autoFindBackground) return;
        SpriteRenderer[] renderers = Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
        SpriteRenderer best = null;
        float bestArea = 0f;
        for (int i = 0; i < renderers.Length; i++)
        {
            SpriteRenderer renderer = renderers[i];
            if (renderer.name.IndexOf(backgroundNameKeyword,
                    System.StringComparison.OrdinalIgnoreCase) < 0) continue;
            float area = renderer.bounds.size.x * renderer.bounds.size.y;
            if (area <= bestArea) continue;
            best = renderer;
            bestArea = area;
        }
        if (best) SetBackground(best);
    }

    void SetBackground(SpriteRenderer renderer)
    {
        if (!renderer) return;
        if (!cam) cam = GetComponent<Camera>();
        backgroundRenderer = renderer;
        background = renderer.transform;
        backgroundStart = background.position;
        cameraStart = transform.position;
        backgroundMinOffset = renderer.bounds.min - background.position;
        backgroundMaxOffset = renderer.bounds.max - background.position;
        lastBackgroundSprite = renderer.sprite;
        backgroundReady = true;
        // Use a stable map-height anchor, rather than the engineer's current Y.
        // The authored backdrop starts above the initial viewport in both scenes;
        // retaining that editor placement would crop away the distant skyline.
        backgroundBottom = MapCells.Instance
            ? mapOrigin.y + MapCells.Instance.height * .5f + backgroundYOffset + backgroundMinOffset.y
            : renderer.bounds.min.y;
    }

    internal void RefreshBattleBackground() => backgroundReady = false;

    internal void SetPresentationPosition(Vector3 position, bool constrainToGameplayView = true)
    {
        transform.position = constrainToGameplayView ? ClampCamera(position) : position;
        UpdateBackground();
    }

    internal void KickOnImpact()
    {
        // The existing damped follow absorbs the impulse and returns to its target.
        cameraVelocity = new Vector3(-2.5f, -4.5f, 0f);
    }

    internal float LimitHorizontalZoom(float zoom) => MapCells.Instance
        ? Mathf.Min(zoom, (MapCells.Instance.width * .5f + horizontalExtraView) / Mathf.Max(.01f, cam.aspect))
        : zoom;

    internal void ShakeOnHeavyImpact() => heavyImpactTime = Time.unscaledTime;

    void RemoveImpactOffset()
    {
        if (heavyImpactOffset == Vector3.zero) return;
        transform.position -= heavyImpactOffset;
        heavyImpactOffset = Vector3.zero;
    }

    void ApplyImpactShake()
    {
        const float duration = .58f;
        float age = Time.unscaledTime - heavyImpactTime;
        if (age >= duration) return;
        float decay = 1f - age / duration;
        float strength = cam.orthographicSize * .095f * decay * decay;
        heavyImpactOffset = new Vector3(
            .72f * Mathf.Cos(age * 77f) + .28f * Mathf.Sin(age * 127f),
            .64f * Mathf.Cos(age * 98f) + .26f * Mathf.Sin(age * 54f), 0f) * strength;
        transform.position += heavyImpactOffset;
    }

    internal float ClampHorizontalCenter(float x)
    {
        if (!MapCells.Instance) return x;
        float halfWidth = cam.orthographicSize * cam.aspect;
        float min = mapOrigin.x - horizontalExtraView + halfWidth;
        float max = mapOrigin.x + MapCells.Instance.width + horizontalExtraView - halfWidth;
        return min >= max ? mapOrigin.x + MapCells.Instance.width * .5f : Mathf.Clamp(x, min, max);
    }

    Vector3 ClampCamera(Vector3 desired)
    {
        if (!MapCells.Instance) return desired;
        float halfHeight = cam.orthographicSize;
        float minY = mapOrigin.y - BottomExtraView + halfHeight;
        float maxY = mapOrigin.y + MapCells.Instance.height + topExtraView - halfHeight;

        desired.x = ClampHorizontalCenter(desired.x);
        desired.y = minY > maxY ? mapOrigin.y + MapCells.Instance.height * .5f
            : Mathf.Clamp(desired.y, minY, maxY);
        return desired;
    }

}
