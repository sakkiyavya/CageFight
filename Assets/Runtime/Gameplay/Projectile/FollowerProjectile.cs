using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(ProjectileDirector), typeof(BoxCollider2D))]
public sealed class FollowerProjectile : DamageSource
{
    private const float PullDistance = 1.8f;
    private const float PullDuration = .28f;
    private const float GripDuration = .36f;
    private const float GraspIn = .095f;
    private const float ImpactHandLife = .20f;
    private static readonly int HandTextureId = Shader.PropertyToID("_HandTex");
    private static readonly int HandUvId = Shader.PropertyToID("_HandUV");
    private static readonly int HandPoseId = Shader.PropertyToID("_HandPose");

    [SerializeField] private SpriteRenderer visual;
    [SerializeField] private Sprite grabHand;
    [SerializeField] private bool contactMelee;
    internal bool ContactMelee => contactMelee;

    private ProjectileDirector flight;
    private Collider2D triggerCollider;
    private Sprite flightSprite;
    private Vector3 flightScale;
    private Color flightColor;
    private bool flightFlipX;
    private GameObjectProperty shooter;
    private int shooterSpawn;
    private EternalFollowAbility eternal;
    private Component grabbed;
    private GameObjectProperty grabbedUnit;
    private int grabbedSpawn;
    private Vector3 gripOffset;
    private float releaseAt;
    private float poseStarted;
    private Vector4 handUv;
    private MaterialPropertyBlock handProperties;
    private ImpactHand[] impactHands;

    private struct ImpactHand
    {
        internal SpriteRenderer renderer;
        internal Component target;
        internal GameObjectProperty unit;
        internal int spawn;
        internal Vector3 offset;
        internal float began;
    }

    protected override bool CaptureResolvedHit => true;

    private void Awake()
    {
        flight = GetComponent<ProjectileDirector>();
        triggerCollider = GetComponent<Collider2D>();
        flightSprite = visual.sprite;
        flightScale = visual.transform.localScale;
        flightColor = visual.color;
        flightFlipX = visual.flipX;
        if (!grabHand) return;

        handUv = UnityEngine.Sprites.DataUtility.GetOuterUV(grabHand);
        handProperties = new MaterialPropertyBlock();
        handProperties.SetTexture(HandTextureId, grabHand.texture);
        impactHands = new ImpactHand[Mathf.Max(0, collideTimes - 1)];
        for (int i = 0; i < impactHands.Length; i++)
        {
            var hand = new GameObject("Spectral impact hand");
            hand.layer = visual.gameObject.layer;
            hand.transform.SetParent(transform, false);
            var renderer = hand.AddComponent<SpriteRenderer>();
            renderer.sharedMaterial = visual.sharedMaterial;
            renderer.sprite = grabHand;
            renderer.sortingLayerID = visual.sortingLayerID;
            renderer.sortingOrder = 1;
            renderer.enabled = false;
            impactHands[i].renderer = renderer;
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        shooter = null;
        eternal = null;
        grabbed = null;
        grabbedUnit = null;
        visual.sprite = flightSprite;
        visual.transform.localScale = flightScale;
        visual.color = flightColor;
        visual.flipX = flightFlipX;
        visual.flipY = false;
        visual.sortingOrder = 0;
        if (grabHand)
        {
            visual.sprite = grabHand;
            visual.flipX = false;
            visual.transform.localRotation = Quaternion.identity;
            poseStarted = Time.time;
            SetHandPose(visual, 0f, 0f, 0f, flightColor.a);
            foreach (var hand in impactHands)
                hand.renderer.enabled = false;
        }
        triggerCollider.enabled = true;
        flight.enabled = !contactMelee;
    }

    internal void BindShooter(GameObjectProperty unit)
    {
        shooter = unit;
        shooterSpawn = unit.SpawnVersion;
        if (!grabHand) unit.TryGetComponent(out eternal);
        if (contactMelee) visual.flipY = transform.right.x < 0f;
    }

    protected override bool CanHit(ICollide receiver)
    {
        if (contactMelee)
        {
            if (!target || receiver is not Component hit) return false;
            if (target.TryGetComponent(out CharacterHealth health) && health.EffectReceiver is CharacterHealth guard)
                return receiver == (ICollide)guard;
            if (hit.gameObject != target && !hit.transform.IsChildOf(target.transform)) return false;
        }

        return receiver is not Component component ||
            !component.TryGetComponent(out GameObjectProperty unit) || (!unit.isDead && !unit.isUntargetable);
    }

    protected override void OnHitResolved(ICollide receiver, Damage result, int previousHp, Vector3 contact, bool lastHit)
    {
        bool validShooter = shooter && shooter.isActiveAndEnabled && shooter.SpawnVersion == shooterSpawn &&
            result.source == shooter.gameObject;
        bool landed = !result.missed && result.finalDamage > 0;
        if (!grabHand)
        {
            if (validShooter && landed && eternal && receiver is CharacterHealth health)
                eternal.StealMaxHp(health, Mathf.Min(previousHp, result.finalDamage));
            return;
        }

        if (receiver is not Component hit) return;
        if (!lastHit)
        {
            if (landed) ShowImpactHand(hit, contact);
            return;
        }

        grabbed = hit;
        hit.TryGetComponent(out grabbedUnit);
        if (grabbedUnit) grabbedSpawn = grabbedUnit.SpawnVersion;
        if (validShooter && landed && receiver is CharacterHealth && grabbedUnit &&
            !grabbedUnit.isDead && !grabbedUnit.isUntargetable && !grabbedUnit.RootSpell)
            PullTowardShooter(grabbedUnit);

        bool facesRight = transform.right.x >= 0f;
        gripOffset = GripOffset(hit, contact, facesRight);
        transform.SetPositionAndRotation(hit.transform.position + gripOffset, Quaternion.identity);
        triggerCollider.enabled = false;
        flight.enabled = false;
        visual.sprite = grabHand;
        visual.transform.localScale = Vector3.one;
        visual.transform.localRotation = Quaternion.identity;
        visual.flipX = !facesRight;
        visual.flipY = false;
        visual.sortingOrder = 1;
        poseStarted = Time.time;
        releaseAt = poseStarted + GripDuration;
        SetHandPose(visual, 0f, .26f, 0f, .87f);
    }

    private static Vector3 GripOffset(Component hit, Vector3 contact, bool facesRight) =>
        contact - hit.transform.position - Vector3.right * (facesRight ? .6f : -.6f);

    private void SetHandPose(SpriteRenderer renderer, float phase, float grip, float strain, float opacity)
    {
        Color tint = flightColor;
        tint.a = opacity;
        renderer.color = tint;
        handProperties.SetVector(HandUvId, handUv);
        handProperties.SetVector(HandPoseId, new Vector4(phase, grip, strain, 0f));
        renderer.SetPropertyBlock(handProperties);
    }

    private void ShowImpactHand(Component target, Vector3 contact)
    {
        for (int i = 0; i < impactHands.Length; i++)
        {
            ref ImpactHand hand = ref impactHands[i];
            if (hand.renderer.enabled) continue;
            bool facesRight = transform.right.x >= 0f;
            hand.target = target;
            target.TryGetComponent(out hand.unit);
            hand.spawn = hand.unit ? hand.unit.SpawnVersion : 0;
            hand.offset = GripOffset(target, contact, facesRight);
            hand.began = Time.time;
            hand.renderer.flipX = !facesRight;
            hand.renderer.enabled = true;
            DrawImpactHand(ref hand, hand.began);
            return;
        }
    }

    private void DrawImpactHand(ref ImpactHand hand, float now)
    {
        float age = now - hand.began;
        if (age >= ImpactHandLife || !hand.target || !hand.target.gameObject.activeInHierarchy ||
            (hand.unit && hand.unit.SpawnVersion != hand.spawn))
        {
            hand.renderer.enabled = false;
            hand.target = null;
            hand.unit = null;
            return;
        }

        hand.renderer.transform.SetPositionAndRotation(hand.target.transform.position + hand.offset, Quaternion.identity);
        float grip = Mathf.SmoothStep(.35f, 1f, Mathf.Clamp01(age / GraspIn));
        float alpha = .85f * Mathf.Clamp01((ImpactHandLife - age) / .09f);
        SetHandPose(hand.renderer, age * 18f, grip, 0f, alpha);
    }

    private void PullTowardShooter(GameObjectProperty victim)
    {
        Vector3 start = victim.transform.position;
        Vector2 offset = shooter.transform.position - start;
        float clearance = .5f * (shooter.occupySpace.x + victim.occupySpace.x);
        float distance = Mathf.Min(PullDistance, offset.magnitude - clearance);
        if (distance <= .001f) return;

        Vector3 end = start + (Vector3)(offset.normalized * distance);
        if (MapCells.Instance) end = MapCells.Instance.ClampToMap(end, victim.occupySpace);
        if ((end - start).sqrMagnitude < .000001f) return;

        victim.StartRepel(start, end.x - start.x);
        victim.repelEnd = end;
        victim.repelControl = (victim.repelStart + end) * .5f;
        victim.repelDuration = PullDuration;
        victim.isRepel = true;
    }

    protected override void FinishHitLimit()
    {
        if (!grabbed) base.FinishHitLimit();
    }

    protected override void Update()
    {
        if (contactMelee || flight.enabled) base.Update();
    }

    private void LateUpdate()
    {
        if (contactMelee) return;
        if (impactHands != null)
            for (int i = 0; i < impactHands.Length; i++)
                if (impactHands[i].renderer.enabled) DrawImpactHand(ref impactHands[i], Time.time);

        if (flight.enabled)
        {
            bool facesLeft = transform.right.x < 0f;
            visual.flipY = facesLeft;
            if (grabHand)
            {
                float age = Time.time - poseStarted;
                float phase = age * 21f;
                float sway = Mathf.Sin(phase) * (facesLeft ? -1f : 1f);
                Vector3 direction = transform.right;
                float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
                visual.transform.rotation = Quaternion.Euler(0f, 0f, angle + sway * 8f);
                visual.transform.localScale = flightScale * (1f + .055f * Mathf.Sin(phase + .8f));
                SetHandPose(visual, phase, .08f + .08f * Mathf.Sin(phase + .4f), 0f,
                    flightColor.a * (.94f + .10f * Mathf.Sin(phase - .3f)));
            }
            return;
        }

        if (!grabbed || !grabbed.gameObject.activeInHierarchy || Time.time >= releaseAt ||
            (grabbedUnit && grabbedUnit.SpawnVersion != grabbedSpawn))
        {
            base.FinishHitLimit();
            return;
        }

        transform.position = grabbed.transform.position + gripOffset;
        float gripAge = Time.time - poseStarted;
        float grip = Mathf.SmoothStep(.26f, 1f, Mathf.Clamp01(gripAge / GraspIn));
        float strain = grip * (.5f + .5f * Mathf.Sin(gripAge * 20f));
        float opacity = .88f * Mathf.Clamp01((releaseAt - Time.time) / (GripDuration - PullDuration));
        SetHandPose(visual, gripAge * 17f, grip, strain, opacity);
    }
}
