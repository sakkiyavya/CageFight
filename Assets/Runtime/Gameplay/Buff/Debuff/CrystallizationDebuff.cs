using UnityEngine;

public class CrystallizationDebuff : BuffBase
{
    [SerializeField] private float duration = 5f;

    public override float buffSustainTime => duration;
    public override bool isDeBuff => true;

    protected override bool ApplyBuffInternal(GameObjectProperty prop)
    {
        if (prop == null)
            return false;

        CrystallizationState state =
            prop.GetComponent<CrystallizationState>();

        if (state == null)
        {
            state =
                prop.gameObject.AddComponent<
                    CrystallizationState>();
        }

        state.Apply(this, duration);
        return true;
    }

    public override bool CancelBuff(GameObjectProperty prop)
    {
        CrystallizationState state =
            prop != null
                ? prop.GetComponent<
                    CrystallizationState>()
                : null;

        if (state == null)
            return false;

        return state.Cancel(this);
    }
}

class CrystallizationState : MonoBehaviour
{
    private GameObjectProperty prop;
    private CharacterHealth health;
    private CrystallizationDebuff source;

    private GameObjectType originalType;

    private float expireTime;
    private bool active;

    private void Awake()
    {
        prop = GetComponent<GameObjectProperty>();
        health = GetComponent<CharacterHealth>();

    }

    public void Apply(CrystallizationDebuff buff, float duration)
    {
        if (active && source != buff && health) health.RemoveBuff(source);
        source = buff;
        expireTime = Time.time + duration;

        // 重复施加只刷新时间
        if (active)
            return;

        active = true;
        enabled = true;
        originalType = prop.objectType;

        prop.objectType |= GameObjectType.Building;
        prop.CrystalSpeed = 0.5f;

        // 晶化期间登记入伤修正器（减伤 70%），解除/禁用时对称注销。
        if (health != null)
            health.RegisterDamageModifier(ReduceDamage);

    }

    private void Update()
    {
        if (Time.time >= expireTime)
        {
            Remove();
        }
    }

    /// <summary>
    /// 入伤修正器（经 CharacterHealth 统一扩展点登记）：晶化期间非魔法伤害减免 70%，
    /// 在正式扣血前按已结算伤害修正，不预先回血抵消。
    /// </summary>
    private int ReduceDamage(Damage damage)
    {
        if (!active || damage.type == DamageType.magic || damage.finalDamage <= 0)
            return damage.finalDamage;

        return Mathf.Max(0, Mathf.RoundToInt(damage.finalDamage * 0.3f));
    }

    public bool Cancel(CrystallizationDebuff buff)
    {
        if (!active || source != buff) return false;
        Remove();
        return true;
    }

    private void Remove()
    {
        if (!active)
            return;

        active = false;
        // 延迟销毁会误删同一帧重新施加的晶化，因此只禁用并保留组件。
        enabled = false;
        if (health != null)
            health.UnregisterDamageModifier(ReduceDamage);
        if (prop != null)
        {
            prop.objectType = originalType;
            prop.CrystalSpeed = 1f;
        }
        var removed = source;
        source = null;
        if (removed != null && health != null)
            health.RemoveBuff(removed);
    }

    private void OnDisable()
    {
        Remove();
    }
}
