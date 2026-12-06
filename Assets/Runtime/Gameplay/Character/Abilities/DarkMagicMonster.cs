using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterHealth), typeof(InnateNightmarePower))]
public sealed class DarkMagicMonster : MonoBehaviour
{
    private const float NaturalLifetime = 20f;
    private const float PounceDistance = 1.6f;
    private const float PounceDuration = .13f;
    private const float FlashTime = .3f;
    private static readonly int AttackSpeed = Animator.StringToHash("AttackSpeed");

    [SerializeField] private SpriteRenderer arrivalFlash;

    private CharacterHealth health;
    private GameObjectProperty unit;
    private InnateNightmarePower nightmare;
    private Animator animator;
    private SpriteRenderer body;
    private double born;
    private float initialScale;
    private int initialHp;
    private long decayed;
    private bool summoned;

    private void Awake()
    {
        health = GetComponent<CharacterHealth>();
        unit = GetComponent<GameObjectProperty>();
        nightmare = GetComponent<InnateNightmarePower>();
        animator = GetComponent<Animator>();
        body = GetComponent<SpriteRenderer>();
    }

    internal void Summon(Vector3 position, int side, bool faceLeft, int absorption, int defenseMagicLevel)
    {
        float strength = Mathf.Clamp01(absorption / (float)DarkDrainSpell.GrowthReference);
        unit.side = side;
        unit.defenseMagicLevel = defenseMagicLevel;
        unit.isFacingLeft = faceLeft;
        unit.atk = Mathf.RoundToInt(Mathf.Lerp(30f, 68f, strength));
        unit.armor = Mathf.RoundToInt(Mathf.Lerp(4f, 10f, strength));
        unit.defense = Mathf.RoundToInt(Mathf.Lerp(12f, 26f, strength));
        unit.magicDefense = Mathf.RoundToInt(Mathf.Lerp(9f, 20f, strength));
        unit.antiRepel = Mathf.Lerp(1.2f, 1.85f, strength);
        unit.moveSpeed = Mathf.Lerp(3.8f, 5f, strength);
        unit.atkRate = Mathf.Lerp(1.24f, 1.6f, strength);
        health.SetMaxHp(Mathf.Max(1, absorption * 2));
        health.RestoreFullHp();
        nightmare.Grant();

        if (MapCells.Instance) position = MapCells.Instance.ClampToMap(position, unit.occupySpace);
        transform.SetPositionAndRotation(position, Quaternion.identity);
        unit.ApplyFacingToScale();
        initialScale = Mathf.Lerp(.95f, 1.6f, strength);
        unit.SetScaleAnimationFactor(initialScale);
        animator.SetFloat(AttackSpeed, unit.atkRate);
        initialHp = unit.maxHp;
        decayed = 0;
        born = Time.timeAsDouble;
        summoned = true;
        DrawArrival(0f);
    }

    internal void HealFromPounce(int damage)
    {
        if (summoned) nightmare.HealFromDamage(damage);
    }

    // Runs during the wind-up so the damage event lands at the end of the leap.
    public void Pounce()
    {
        if (!summoned || unit.isDead || !unit.isAttack || unit.isRepel || unit.RootSpell ||
            unit.IsDarkTimeStopped || !unit.target ||
            !unit.target.TryGetComponent(out GameObjectProperty target) || !target.isActiveAndEnabled ||
            target.isDead || target.isUntargetable ||
            TeamRules.IsSameAlliance(unit.side, target.side)) return;

        Vector3 start = transform.position;
        float dx = target.transform.position.x - start.x;
        float distance = Mathf.Min(PounceDistance, Mathf.Abs(dx) - .65f);
        if (distance <= .001f) return;

        unit.isFacingLeft = dx < 0f;
        unit.ApplyFacingToScale();
        unit.StartRepel(start, Mathf.Sign(dx) * distance);
        if (!unit.isRepel) return;

        unit.repelDuration = PounceDuration;
        unit.repelControl = (unit.repelStart + unit.repelEnd) * .5f + Vector3.up * .26f;
        if (MapCells.Instance) unit.repelControl = MapCells.Instance.ClampToMap(unit.repelControl, unit.occupySpace);
    }

    private void LateUpdate()
    {
        if (!summoned) return;
        if (unit.isDead)
        {
            summoned = false;
            DrawArrival(FlashTime);
            return;
        }

        double age = Time.timeAsDouble - born;
        long totalDecay = (long)(initialHp * age / NaturalLifetime);
        long tick = totalDecay - decayed;
        decayed = totalDecay;

        if (tick >= health.HP)
        {
            unit.SetScaleAnimationFactor(initialScale * .42f);
            health.ReduceToZero();
            summoned = false;
        }
        else
        {
            if (tick > 0) health.SetHpKeepDeadState(health.HP - (int)tick);
            float healthFraction = health.GetHpPercent();
            unit.SetScaleAnimationFactor(initialScale * Mathf.Lerp(.42f, 1f, healthFraction));
        }

        DrawArrival((float)age);
    }

    private void DrawArrival(float age)
    {
        if (!arrivalFlash) return;
        bool visible = summoned && age < FlashTime && body.sprite;
        arrivalFlash.enabled = visible;
        if (!visible) return;
        arrivalFlash.sprite = body.sprite;
        arrivalFlash.flipX = body.flipX;
        arrivalFlash.flipY = body.flipY;
        arrivalFlash.sortingLayerID = body.sortingLayerID;
        arrivalFlash.sortingOrder = body.sortingOrder + 1;
        arrivalFlash.color = new Color(.9f, .81f, 1f, 1f - Mathf.SmoothStep(0f, 1f, age / FlashTime));
    }

    private void OnDisable()
    {
        summoned = false;
        DrawArrival(FlashTime);
        if (arrivalFlash) arrivalFlash.sprite = null;
        if (unit) unit.SetScaleAnimationFactor(1f);
    }
}
