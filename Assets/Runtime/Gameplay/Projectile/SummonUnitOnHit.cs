using UnityEngine;

[RequireComponent(typeof(DamageSource))]
public class SummonUnitOnHit : MonoBehaviour
{
    public GameObject[] unitPrefabs;

    [Tooltip("勾选后，从列表中随机召唤一个兵种")]
    public bool randomSummon;

    [Range(0.01f, 1f)]
    public float summonedHpPercent = 1f;

    [SerializeField, Tooltip("从 DamageSource 的有效伤害事件召唤，避免碰撞回调与弹幕回收之间的顺序问题。")]
    private bool requireDamagingHit;
    [SerializeField, Min(0), Tooltip("多个召唤单位沿 y 轴分开生成时的间距。")]
    private float summonSpacing;

    private DamageSource damageSource;
    private bool hasSummoned;
    private bool useConfirmedContact;

    private void Awake()
    {
        damageSource = GetComponent<DamageSource>();
    }

    private void OnEnable()
    {
        hasSummoned = false;
        if (requireDamagingHit) damageSource.DamagingHit += SummonAtHit;
    }

    private void OnDisable()
    {
        if (requireDamagingHit) damageSource.DamagingHit -= SummonAtHit;
        if (useConfirmedContact) damageSource.HitConfirmed -= SummonAtHit;
        useConfirmedContact = false;
    }

    internal void SummonOnConfirmedContact()
    {
        if (requireDamagingHit || useConfirmedContact) return;
        useConfirmedContact = true;
        damageSource.HitConfirmed += SummonAtHit;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (requireDamagingHit || useConfirmedContact || hasSummoned || unitPrefabs == null || unitPrefabs.Length == 0)
            return;

        CharacterHealth targetHealth =
            other.GetComponent<CharacterHealth>();

        if (targetHealth == null)
            return;

        if (targetHealth.IsFriendly(damageSource.damage))
            return;

        SummonAtHit(other.transform.position);
    }

    private void SummonAtHit(Vector3 position)
    {
        if (hasSummoned || unitPrefabs == null || unitPrefabs.Length == 0 || !GameObjectPool.Instance)
            return;

        hasSummoned = true;

        if (randomSummon)
        {
            int index = Random.Range(0, unitPrefabs.Length);
            Summon(unitPrefabs[index], position);
        }
        else
        {
            for (int i = 0; i < unitPrefabs.Length; i++)
            {
                float offset = (i - (unitPrefabs.Length - 1) * .5f) * summonSpacing;
                Summon(unitPrefabs[i], position + Vector3.up * offset);
            }
        }
    }

    private void Summon(GameObject prefab, Vector3 position)
    {
        if (prefab == null)
            return;

        GameObject unit = GameObjectPool.Instance.Get(prefab);

        if (unit == null)
            return;

        GameObjectProperty unitProp = unit.GetComponent<GameObjectProperty>();
        if (unitProp)
        {
            unitProp.side = damageSource.damage.side;
            if (requireDamagingHit || useConfirmedContact)
            {
                unitProp.isFacingLeft = transform.right.x < 0f;
                unitProp.ApplyFacingToScale();
                if (MapCells.Instance) position = MapCells.Instance.ClampToMap(position, unitProp.occupySpace);
            }
        }
        unit.transform.position = position;

        CharacterHealth health =
            unit.GetComponent<CharacterHealth>();

        if (health != null)
            health.SetPercentHp(summonedHpPercent);

        if (unitProp != null && TeamRules.IsEnemySide(unitProp.side))
            BookProgress.MarkEncountered(prefab.name);
    }
}
