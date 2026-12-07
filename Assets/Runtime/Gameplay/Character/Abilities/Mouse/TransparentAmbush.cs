using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterAI), typeof(CharacterBase), typeof(CharacterHealth))]
public sealed class TransparentAmbush : BehaviourBase
{
    [SerializeField, Min(.1f)] private float leapDistance = 2.8f;
    [SerializeField, Min(.1f)] private float strikeReach = 1.1f;
    [SerializeField, Min(1f)] private float repelMultiplier = 1.5f;
    [SerializeField] private Material impactMaterial;

    private CharacterAI ai;
    private CharacterBase body;
    private CharacterHealth health;
    private GameObjectProperty unit;
    private Animator animator;
    private GameObjectProperty lockedEnemy;
    private ICollide receiver;
    private int targetVersion;
    private int attackState;
    private float takeoffTime, contactTime, leapProgress;
    private bool leaping, swingShown, finishing;

    private void Awake()
    {
        ai = GetComponent<CharacterAI>();
        body = GetComponent<CharacterBase>();
        health = GetComponent<CharacterHealth>();
        unit = GetComponent<GameObjectProperty>();
        animator = GetComponent<Animator>();
    }

    private void OnDisable()
    {
        ClearLock();
        finishing = false;
    }

    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        // Let CharacterAI observe the recovery before its normal attack behavior can rearm.
        if (!finishing) return false;
        finishing = false;
        ai.StopShoot();
        return true;
    }

    // Called at the start of the attack clip. Later events use this spawn of this target.
    public void LockAmbushTarget()
    {
        ClearLock();
        if (!CanAttack() || !unit.target ||
            !unit.target.TryGetComponent(out GameObjectProperty enemy) ||
            !enemy.TryGetComponent(out receiver)) return;
        lockedEnemy = enemy;
        targetVersion = enemy.SpawnVersion;
        if (!HasTarget()) ClearLock();
    }

    // The event's float parameter is the clip time from takeoff to contact.
    public void BeginAmbushLeap(AnimationEvent marker)
    {
        if (!CanAttack() || !HasTarget()) return;
        float length = marker.animatorClipInfo.clip.length;
        if (length <= 0f || marker.floatParameter <= 0f) return;
        attackState = marker.animatorStateInfo.fullPathHash;
        takeoffTime = marker.time / length;
        contactTime = takeoffTime + marker.floatParameter / length;
        leapProgress = 0f;
        leaping = true;
    }

    private void LateUpdate()
    {
        if (!lockedEnemy) return;
        if (!CanAttack() || !HasTarget())
        {
            ClearLock();
            return;
        }
        FaceTarget();
        if (!leaping) return;

        var state = animator.GetCurrentAnimatorStateInfo(0);
        if (state.fullPathHash != attackState)
        {
            ClearLock();
            return;
        }
        AdvanceLeap(Mathf.InverseLerp(takeoffTime, contactTime, Mathf.Repeat(state.normalizedTime, 1f)));
    }

    public void StrikeAmbush()
    {
        if (!leaping || !CanAttack() || !HasTarget())
        {
            ClearLock();
            return;
        }

        AdvanceLeap(1f);
        Vector2 contact = GroundContact(transform.position);
        Vector3 facing = unit.isFacingLeft ? Vector3.left : Vector3.right;
        bool inReach = (contact - (Vector2)transform.position).sqrMagnitude <= strikeReach * strikeReach;
        Vector3 landing = transform.position + facing * .66f;
        MeleeFeedbackBatch.Show(impactMaterial, TroopMeleeFeedback.Style.Club,
            MeleeFeedbackBatch.Cue.Ground, landing, facing);

        var victim = lockedEnemy;
        int version = targetVersion;
        var hitReceiver = receiver;
        ClearLock();
        unit.OnAtt?.Invoke();
        if (!inReach || !CanAttack() || !victim || victim.SpawnVersion != version || !victim.isActiveAndEnabled || victim.isDead ||
            victim.isUntargetable || TeamRules.IsSameAlliance(unit.side, victim.side)) return;

        int direction = facing.x < 0f ? -1 : 1;
        Damage hit = Damage.DefaultDamage;
        hit.source = gameObject;
        hit.target = victim.gameObject;
        hit.side = unit.side;
        hit.initialDamage = unit.atk;
        hit.collideDir = direction;
        hit.repel = unit.repel * repelMultiplier;
        hit.groundLaunch = new GroundLaunch { duration = .23f, height = .23f, tilt = -14f * direction };
        hit.useRepelPathOnDeath = true;
        Damage result = hitReceiver.OnCollide(hit);
        if (result.finalDamage > 0 && !result.missed)
        {
            Vector3 impact = new Vector3(contact.x, contact.y + .55f, landing.z);
            MeleeFeedbackBatch.Show(impactMaterial, TroopMeleeFeedback.Style.Club,
                MeleeFeedbackBatch.Cue.Hit, impact, facing);
        }
    }

    public void FinishAmbush()
    {
        ClearLock();
        ai.StopShoot();
        finishing = true;
    }

    private void AdvanceLeap(float progress)
    {
        if (progress <= leapProgress) return;
        float step = leapDistance * (Travel(progress) - Travel(leapProgress));
        leapProgress = progress;

        Vector3 start = transform.position;
        Vector2 contact = GroundContact(start);
        Vector2 approach = Vector2.MoveTowards(contact, start, .62f);
        Vector2 next = Vector2.MoveTowards(start, approach, step);
        Vector3 destination = new Vector3(next.x, next.y, start.z);
        if (MapCells.Instance) destination = MapCells.Instance.ClampToMap(destination, unit.occupySpace);
        if (destination != start)
        {
            transform.position = destination;
            body.RefreshOccupancy();
        }
        FaceTarget();

        if (!swingShown && progress >= .78f)
        {
            swingShown = true;
            Vector3 facing = unit.isFacingLeft ? Vector3.left : Vector3.right;
            MeleeFeedbackBatch.Show(impactMaterial, TroopMeleeFeedback.Style.Club,
                MeleeFeedbackBatch.Cue.Swing, destination, facing);
        }
    }

    // Keep the baked jump and ground shadow together. Only the ground position moves.
    private static float Travel(float progress) => progress * (.7f + .3f * progress);

    private Vector2 GroundContact(Vector2 origin)
    {
        Vector2 center = lockedEnemy.transform.position;
        Vector2 half = Vector2.Max(Vector2.zero, ((Vector2)lockedEnemy.occupySpace - Vector2.one) * .5f);
        return new Vector2(Mathf.Clamp(origin.x, center.x - half.x, center.x + half.x),
            Mathf.Clamp(origin.y, center.y - half.y, center.y + half.y));
    }

    private void FaceTarget()
    {
        float dx = lockedEnemy.transform.position.x - transform.position.x;
        if (Mathf.Abs(dx) < .05f || unit.isFacingLeft == (dx < 0f)) return;
        unit.isFacingLeft = dx < 0f;
        unit.ApplyFacingToScale();
    }

    private bool CanAttack() =>
        isActiveAndEnabled && ai.isActiveAndEnabled && unit.isAttack && !unit.isDead && !unit.isRepel &&
        !unit.RootSpell && !unit.IsDarkTimeStopped && !unit.MinecartCarrier && !health.IsReforming &&
        !ai.IsInPortalPassage && !ai.CollapseWinch && !MainBaseHeroSummoning.IsSelectionPending;

    private bool HasTarget() =>
        lockedEnemy && lockedEnemy.isActiveAndEnabled && lockedEnemy.SpawnVersion == targetVersion &&
        !lockedEnemy.isDead && !lockedEnemy.isUntargetable && !TeamRules.IsSameAlliance(unit.side, lockedEnemy.side);

    private void ClearLock()
    {
        lockedEnemy = null;
        receiver = null;
        leaping = false;
        swingShown = false;
    }
}
