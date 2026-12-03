using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterHealth), typeof(CharacterBase))]
public sealed class EternalFollowAbility : MonoBehaviour
{
    private const float ReformDuration = 20f;
    private const float GhostOpacity = .12f;
    private const float RoamWidth = 1.35f;
    private const float RoamDepth = .42f;
    private const float RoamPeriod = 8f;
    private const float RevivalFlashDuration = .26f;
    private static readonly Color RevivalFlashColor = new Color(.81f, .96f, 1f);
    private static readonly int Attack = Animator.StringToHash("IsAtt");
    private static readonly int RoamState = Animator.StringToHash("Base Layer.Eternal follow-move");

    [SerializeField] private AnimationClip roamingClip;
    [SerializeField] private SpriteRenderer revivalFlash;

    private GameObjectProperty unit;
    private CharacterHealth health;
    private CharacterBase occupancy;
    private SpriteRenderer body;
    private Animator animator;
    private Collider2D[] colliders;
    private bool[] enabledColliders;
    private bool wasUntargetable;
    private bool occupancyWasEnabled;
    private bool normalFlipX;
    private float normalOpacity;
    private double reformStart;
    private double flashEnds;
    private Vector3 roamOrigin;
    private float roamCenterX;
    private float roamRadiusX;
    private float roamStartAngle;
    private int damageRemainder;

    private void Awake()
    {
        unit = GetComponent<GameObjectProperty>();
        health = GetComponent<CharacterHealth>();
        occupancy = GetComponent<CharacterBase>();
        body = GetComponent<SpriteRenderer>();
        animator = GetComponent<Animator>();
        colliders = GetComponentsInChildren<Collider2D>(true);
        enabledColliders = new bool[colliders.Length];
    }

    private void OnEnable()
    {
        damageRemainder = 0;
        health.RegisterDeathReviver(BeginReform);
        health.RegisterBuffFilter(UsesOwnReform);
    }

    private void OnDisable()
    {
        health.UnregisterDeathReviver(BeginReform);
        health.UnregisterBuffFilter(UsesOwnReform);
        if (health.IsReforming) RestoreBody();
        StopRevivalFlash();
    }

    private static bool UsesOwnReform(BuffBase buff) => buff is FalseLifeBuff;

    internal void StealMaxHp(CharacterHealth target, int damageDealt)
    {
        if (damageDealt <= 0 || health.IsReforming || unit.isDead) return;

        // Keep fractional health in tenths so weak hits still contribute exactly 10% over time.
        long tenths = (long)damageDealt + damageRemainder;
        damageRemainder = (int)(tenths % 10);
        target.TransferMaxHpTo(health, (int)(tenths / 10));
    }

    private bool BeginReform(Damage damage)
    {
        if (health.IsReforming) return true;

        StopRevivalFlash();
        health.IsReforming = true;
        health.SetHpKeepDeadState(0);
        reformStart = Time.timeAsDouble;
        PrepareRoam();
        wasUntargetable = unit.isUntargetable;
        unit.isUntargetable = true;
        unit.isAttack = false;
        unit.isRepel = false;
        unit.target = null;
        unit.path.Clear();

        // Keep the unit in the army for victory checks while removing its combat presence.
        occupancyWasEnabled = occupancy.enabled;
        occupancy.enabled = false;
        for (int i = 0; i < colliders.Length; i++)
        {
            enabledColliders[i] = colliders[i].enabled;
            colliders[i].enabled = false;
        }

        if (animator && animator.runtimeAnimatorController)
        {
            animator.SetBool(Attack, false);
            if (animator.HasState(0, RoamState)) animator.Play(RoamState, 0, 0f);
        }
        if (body)
        {
            normalFlipX = body.flipX;
            normalOpacity = body.color.a;
            SetOpacity(normalOpacity * GhostOpacity);
        }
        return true;
    }

    private void LateUpdate()
    {
        if (!health.IsReforming)
        {
            UpdateRevivalFlash();
            return;
        }

        float elapsed = (float)(Time.timeAsDouble - reformStart);
        float progress = Mathf.Clamp01(elapsed / ReformDuration);
        health.SetHpKeepDeadState(Mathf.FloorToInt(unit.maxHp * progress));
        if (body) SetOpacity(normalOpacity * Mathf.Lerp(GhostOpacity, 1f, progress));
        if (progress < 1f)
        {
            Roam(elapsed);
            return;
        }

        health.RestoreFullHp();
        RestoreBody();
        if (revivalFlash && body)
        {
            flashEnds = Time.timeAsDouble + RevivalFlashDuration;
            revivalFlash.enabled = true;
            UpdateRevivalFlash();
        }
    }

    private void PrepareRoam()
    {
        roamOrigin = transform.position;
        float left = BoundToMap(roamOrigin - Vector3.right * RoamWidth).x;
        float right = BoundToMap(roamOrigin + Vector3.right * RoamWidth).x;
        roamCenterX = (left + right) * .5f;
        roamRadiusX = (right - left) * .5f;
        float originOffset = (roamOrigin.x - roamCenterX) / Mathf.Max(roamRadiusX, .001f);
        float angle = Mathf.Asin(Mathf.Clamp(originOffset, -1f, 1f));
        roamStartAngle = unit.isFacingLeft ? Mathf.PI - angle : angle;
    }

    private void Roam(float elapsed)
    {
        // A shallow figure-eight starts at the fallen unit and stays inside the local battlefield.
        float phase = elapsed * (2f * Mathf.PI / RoamPeriod);
        Vector3 position = roamOrigin;
        position.x = roamCenterX + Mathf.Sin(roamStartAngle + phase) * roamRadiusX;
        position.y += Mathf.Sin(2f * phase) * RoamDepth;
        position = BoundToMap(position);
        float stepX = position.x - transform.position.x;
        transform.position = position;

        // Hard control may still hold the combat animator. Use the same move clip for the ghost.
        if (roamingClip && (!animator || !animator.enabled || animator.speed <= 0f))
            roamingClip.SampleAnimation(gameObject, Mathf.Repeat(elapsed, roamingClip.length));
        if (body && Mathf.Abs(stepX) > .0005f)
            body.flipX = (stepX < 0f) != (transform.localScale.x < 0f);
    }

    private Vector3 BoundToMap(Vector3 position)
    {
        MapCells map = MapCells.Instance;
        return map ? map.ClampToMap(position, unit.occupySpace) : position;
    }

    private void RestoreBody()
    {
        health.IsReforming = false;
        unit.isUntargetable = wasUntargetable;
        for (int i = 0; i < colliders.Length; i++)
            if (colliders[i]) colliders[i].enabled = enabledColliders[i];

        if (body)
        {
            body.flipX = normalFlipX;
            SetOpacity(normalOpacity);
        }
        occupancy.enabled = occupancyWasEnabled;
    }

    private void SetOpacity(float opacity)
    {
        Color tint = body.color;
        tint.a = opacity;
        body.color = tint;
    }

    private void UpdateRevivalFlash()
    {
        if (!revivalFlash || !revivalFlash.enabled) return;

        float remaining = (float)(flashEnds - Time.timeAsDouble);
        if (remaining <= 0f)
        {
            StopRevivalFlash();
            return;
        }

        revivalFlash.sprite = body.sprite;
        revivalFlash.flipX = body.flipX;
        revivalFlash.flipY = body.flipY;
        revivalFlash.sortingLayerID = body.sortingLayerID;
        revivalFlash.sortingOrder = body.sortingOrder + 1;
        Color tint = RevivalFlashColor;
        tint.a = Mathf.SmoothStep(0f, 1f, remaining / RevivalFlashDuration);
        revivalFlash.color = tint;
    }

    private void StopRevivalFlash()
    {
        if (!revivalFlash) return;
        revivalFlash.enabled = false;
        revivalFlash.sprite = null;
    }
}
