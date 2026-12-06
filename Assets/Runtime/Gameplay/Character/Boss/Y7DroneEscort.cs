using UnityEngine;

/// <summary>Y7's three orbiting emitters share its target and permanently switch to point defence at 40% HP.</summary>
[DisallowMultipleComponent]
public sealed class Y7DroneEscort : MonoBehaviour
{
    [SerializeField] private Sprite droneSprite;
    [SerializeField] private Sprite laserSprite;
    [SerializeField] private Vector2 orbitRadii = new Vector2(5.1f, 1.05f);
    [SerializeField] private float orbitHeight = 4.5f;
    [SerializeField, Min(.1f)] private float guardRadius = 8f;

    private const float AttackInterval = 2.2f;
    private const float GuardInterval = 1f;
    private const float ChargeStart = .76f;
    private const float BeamWidth = 1.2f;
    private const float BeamDuration = .36f;
    private const float BeamGap = .08f;
    private const float BeamFadeTime = .16f;
    private static readonly int ASpeed = Animator.StringToHash("Y7ASpeed");
    private static readonly Color Red = new Color(1f, .10f, .17f);
    private static readonly Color Violet = new Color(.70f, .14f, 1f);
    private static readonly Color Green = new Color(.20f, 1f, .40f);

    private sealed class Beam
    {
        internal SpriteRenderer halo, core;

        internal void Hide()
        {
            if (!halo.enabled) return;
            halo.enabled = core.enabled = false;
        }
    }

    private sealed class Drone
    {
        internal SpriteRenderer body, glow;
        internal Beam shot, repair;
        internal float flashUntil;
        internal Vector3 contact;
    }

    private readonly Drone[] drones = new Drone[3];
    private GameObjectProperty owner;
    private CharacterHealth health;
    private BossAttackBehaviour attacks;
    private Animator animator;
    private SpriteRenderer bossSprite;
    private Collider2D bossCollider;
    private Transform formation;
    private bool guarding;
    private int nextDrone;
    private float fireProgress;
    private GameObjectProperty attackTarget;
    private int attackTargetVersion;
    private float angle;
    private BossPaintPresentation paint;
    private float deathAge;

    private void Awake()
    {
        owner = GetComponent<GameObjectProperty>();
        paint = GetComponent<BossPaintPresentation>();
        health = GetComponent<CharacterHealth>();
        attacks = GetComponent<BossAttackBehaviour>();
        animator = GetComponent<Animator>();
        bossSprite = GetComponent<SpriteRenderer>();
        bossCollider = GetComponent<BoxCollider2D>();
        if (!droneSprite || !laserSprite || !owner || !health || !attacks || !animator || !bossSprite)
        {
            Debug.LogError("Y7 无人机需要机体与激光贴图，以及完整的 Boss 根节点组件。", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        guarding = false;
        angle = 0f;
        deathAge = 0f;
        if (formation) ResetFireSequence();
    }

    private void OnDisable()
    {
        if (formation) formation.gameObject.SetActive(false);
        if (attacks) attacks.SetCooldownOverride("A", null);
        if (guarding && animator && animator.isActiveAndEnabled && animator.isInitialized && owner)
            animator.SetFloat(ASpeed, owner.atkRate);
    }

    private void BuildFormation()
    {
        formation = new GameObject("Y7 无人机编队").transform;
        formation.SetParent(transform, false);
        for (int i = 0; i < drones.Length; i++)
        {
            var drone = drones[i] = new Drone();
            drone.body = MakeSprite("无人机 " + (i + 1), droneSprite, formation);
            // The drone sprite pivot is the central ruby, shared by the glow and both beams.
            drone.body.transform.localScale = Vector3.one * (1.65f / droneSprite.bounds.size.y);
            drone.glow = MakeSprite("蓄能核心", laserSprite, drone.body.transform);
            drone.shot = MakeBeam("攻击激光");
            drone.repair = MakeBeam("回复激光");
        }
        ResetFireSequence();
    }

    private Beam MakeBeam(string label)
    {
        var halo = MakeSprite(label, laserSprite, formation);
        var core = MakeSprite("光束内芯", laserSprite, halo.transform);
        core.transform.localScale = new Vector3(1f, .32f, 1f);
        return new Beam { halo = halo, core = core };
    }

    private SpriteRenderer MakeSprite(string label, Sprite sprite, Transform parent)
    {
        var renderer = new GameObject(label).AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(parent, false);
        renderer.sprite = sprite;
        renderer.sortingLayerID = bossSprite.sortingLayerID;
        return renderer;
    }

    private void ResetFireSequence()
    {
        nextDrone = 0;
        fireProgress = 0f;
        attackTarget = null;
        attackTargetVersion = 0;
        for (int i = 0; i < drones.Length; i++)
        {
            var d = drones[i];
            d.flashUntil = float.NegativeInfinity;
            d.body.flipX = false;
            d.body.color = Color.white;
            d.body.transform.localRotation = Quaternion.identity;
            d.glow.enabled = false;
            d.shot.Hide();
            d.repair.Hide();
        }
    }

    private void LateUpdate()
    {
        if (owner.isDead || owner.currentHp <= 0)
        {
            if (formation && paint)
            {
                deathAge += Time.deltaTime;
                for (int i=0;i<drones.Length;i++)
                {
                    var d=drones[i];
                    d.shot.Hide(); d.repair.Hide(); d.glow.enabled=false;
                    Vector3 p=d.body.transform.localPosition;
                    p.y=Mathf.Max(.3f,p.y-Time.deltaTime*(3f+15f*deathAge));
                    d.body.transform.localPosition=p;
                    d.body.transform.Rotate(0,0,(i%2==0?1:-1)*105f*Time.deltaTime);
                    d.body.color=Color.Lerp(Color.white,new Color(.26f,.24f,.25f),deathAge);
                }
            }
            else if (formation) formation.gameObject.SetActive(false);
            return;
        }
        if (!formation) BuildFormation();
        if (!formation.gameObject.activeSelf) formation.gameObject.SetActive(true);

        if (!guarding && (long)owner.currentHp * 100 <= (long)owner.maxHp * 40)
        {
            guarding = true;
            attacks.SetCooldownOverride("A", 3f);
            ResetFireSequence();
        }
        if (animator.isInitialized && animator.runtimeAnimatorController)
            animator.SetFloat(ASpeed, owner.AttackRateWithBonus(guarding ? .5f : 0f));

        float hp = health.GetHpPercent();
        float speed = guarding ? 2.5f : Mathf.Lerp(1f, 2.5f, Mathf.InverseLerp(1f, .4f, hp));
        float dt = Time.deltaTime;
        angle = Mathf.Repeat(angle + dt * speed * .95f, 2f * Mathf.PI);
        formation.localScale = new Vector3(Mathf.Sign(transform.lossyScale.x), 1f, 1f);
        Vector3 center = bossCollider ? bossCollider.bounds.center : transform.position;
        GameObjectProperty target = guarding ? null : GetAttackTarget();
        float interval = (guarding ? GuardInterval : AttackInterval / speed) / drones.Length;
        interval = Mathf.Max(interval, BeamDuration + BeamGap);
        bool canFire = guarding || target;
        if (canFire) fireProgress += dt / interval;

        int activeDrone = nextDrone;
        float charge = canFire ? Mathf.InverseLerp(ChargeStart, 1f, fireProgress) : 0f;
        bool fire = canFire && fireProgress >= 1f;
        if (fire)
        {
            // Advance only once, even when a long frame spans several firing windows.
            fireProgress = 0f;
            nextDrone = (nextDrone + 1) % drones.Length;
        }

        for (int i = 0; i < drones.Length; i++)
        {
            var d = drones[i];
            float phase = angle + i * (2f * Mathf.PI / drones.Length);
            float depth = Mathf.Sin(phase);
            d.body.transform.localPosition = new Vector3(orbitRadii.x * Mathf.Cos(phase),
                orbitHeight + depth * orbitRadii.y + .18f * Mathf.Sin(phase * 2f), 0f);
            d.body.sortingOrder = bossSprite.sortingOrder + (depth > .55f ? -1 : 2);
            d.glow.sortingOrder = d.body.sortingOrder + 1;

            SetCharge(d, i == activeDrone ? charge : 0f);
            if (i == activeDrone && charge > 0f)
            {
                if (guarding)
                {
                    if (fire) FireGuard(d, center);
                }
                else
                {
                    AimAttack(d, target, fire);
                }
            }
            if (!isActiveAndEnabled || owner.isDead) return;
            if (Time.time < d.flashUntil)
            {
                DrawBeam(d.shot, d.body.transform.position, d.contact, guarding ? Violet : Red, d.flashUntil);
                if (guarding) DrawBeam(d.repair, d.body.transform.position, center, Green, d.flashUntil);
            }
            else
            {
                d.shot.Hide();
                d.repair.Hide();
            }
        }
    }

    private GameObjectProperty GetAttackTarget()
    {
        GameObjectProperty target = null;
        if (owner.target) owner.target.TryGetComponent(out target);
        bool valid = target && target.isActiveAndEnabled &&
            !target.isDead && !target.isUntargetable && !TeamRules.IsSameAlliance(owner.side, target.side) &&
            BossAttackBehaviour.InAttackCells(owner, target);
        if (!valid || attackTarget != target || attackTargetVersion != target.SpawnVersion)
        {
            attackTarget = valid ? target : null;
            attackTargetVersion = valid ? target.SpawnVersion : 0;
            fireProgress = Mathf.Min(fireProgress, ChargeStart);
        }
        return attackTarget;
    }

    private void AimAttack(Drone d, GameObjectProperty target, bool fire)
    {
        var collider = target.GetComponent<Collider2D>();
        Vector3 aim = collider && collider.enabled ? collider.bounds.center : target.transform.position;
        float tilt = Mathf.Clamp((aim.y - d.body.transform.position.y) * 3f, -15f, 15f);
        d.body.flipX = aim.x < d.body.transform.position.x;
        d.body.transform.localRotation = Quaternion.Euler(0f, 0f, d.body.flipX ? -tilt : tilt);
        if (!fire) return;
        var receiver = target.GetComponent<ICollide>();
        if (receiver == null) return;
        var damage = Damage.DefaultDamage;
        damage.source = gameObject;
        damage.target = target.gameObject;
        damage.side = owner.side;
        damage.initialDamage = Mathf.RoundToInt(owner.atk * .2f);
        damage.collideDir = aim.x < d.body.transform.position.x ? -1 : 1;
        if (receiver.IsFriendly(damage)) return;
        d.flashUntil = Time.time + BeamDuration;
        d.contact = aim;
        if(paint) paint.DroneContact(aim,false);
        receiver.OnCollide(damage);
        if(paint && target && !target.isDead) BossPaintRecoil.Strike(target.gameObject,damage.collideDir<0,.26f,paint.SortingOrder);
    }

    private void FireGuard(Drone d, Vector3 center)
    {
        if (!InterceptableFlight.TryIntercept(owner.side, center, guardRadius,
            d.body.transform.position, out d.contact)) return;

        d.flashUntil = Time.time + BeamDuration;
        health.Heal(Mathf.RoundToInt(owner.maxHp * .003f));
        if(paint) paint.DroneContact(d.contact,true);
    }

    private void SetCharge(Drone d, float t)
    {
        d.glow.enabled = t > 0f;
        if (!d.glow.enabled) return;
        d.glow.color = new Color(1f, .04f + .23f * t, .10f, t);
        float size = droneSprite.bounds.size.y * Mathf.Lerp(.075f, .20f, t);
        if (paint && paint.Charge)
        {
            d.glow.sprite=paint.Charge;
            d.glow.color=new Color(1,1,1,t);
            size*=2f;
        }
        var bounds = d.glow.sprite.bounds.size;
        d.glow.transform.localScale = new Vector3(size / bounds.x, size / bounds.y, 1f);
    }

    private void DrawBeam(Beam beam, Vector3 start, Vector3 end, Color color, float until)
    {
        Vector3 a = formation.InverseTransformPoint(start);
        Vector3 b = formation.InverseTransformPoint(end);
        Vector3 delta = b - a;
        var halo = beam.halo;
        halo.enabled = beam.core.enabled = true;
        halo.sortingOrder = bossSprite.sortingOrder + 5;
        beam.core.sortingOrder = halo.sortingOrder + 1;
        halo.transform.localPosition = (a + b) * .5f;
        halo.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        if (paint)
        {
            float remaining=Mathf.Clamp01((until-Time.time)/BeamDuration);
            Sprite ink=paint.Beam(guarding, color==Green, remaining<.30f);
            if (ink)
            {
                halo.sprite=ink;
                beam.core.enabled=false;
                float pressure=Mathf.Min(1f,(1f-remaining)*15f+.16f)*Mathf.Min(1f,remaining*4f);
                halo.transform.localScale=new Vector3(delta.magnitude/ink.bounds.size.x,
                    BeamWidth*(guarding ? .72f : 1.55f)*pressure/ink.bounds.size.y,1);
                halo.color=new Color(1,1,1,Mathf.Clamp01(remaining*5));
                return;
            }
        }
        var bounds = laserSprite.bounds.size;
        halo.transform.localScale = new Vector3(delta.magnitude / bounds.x, BeamWidth / bounds.y, 1f);
        var coreColor = Color.Lerp(color, Color.white, .74f);
        color.a = coreColor.a = Mathf.Clamp01((until - Time.time) / BeamFadeTime);
        halo.color = color;
        beam.core.color = coreColor;
    }
}
