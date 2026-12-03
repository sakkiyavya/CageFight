using UnityEngine;

/// <summary>每次施放为羊叫兽添加一层独立计时的充电效果。</summary>
public sealed class GoatProfessorSpell : MonoBehaviour, IEngineerDirectSpellInstance, ISpellLandingPoint, ISpellWarningArea
{
    public Vector2 WarningRadii => GoatProfessorCharge.StrikeRadii;
    public Vector3 GetLandingPoint(EngineerController caster, SpellDefinition spell, Vector3 aim) => caster.transform.position;

    public void Initialize(EngineerController caster, SpellDefinition definition, Vector3 target)
    {
        if (caster.TryGetComponent(out GoatProfessorCharge charge)) charge.Activate();
    }

    private void Update()
    {
        if (GameObjectPool.Instance) GameObjectPool.Instance.Release(gameObject);
        else gameObject.SetActive(false);
    }
}
