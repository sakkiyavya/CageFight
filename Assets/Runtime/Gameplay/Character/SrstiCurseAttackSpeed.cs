using UnityEngine;

/// <summary>Only the existing attack state is accelerated; locomotion and Animator freeze remain unchanged.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Animator), typeof(GameObjectProperty))]
[DefaultExecutionOrder(30)]
public sealed class SrstiCurseAttackSpeed : MonoBehaviour
{
    private static readonly int Speed = Animator.StringToHash("CurseAttackSpeed");
    private Animator animator;
    private GameObjectProperty prop;
    private GameObject lastTarget;
    private GameObjectProperty targetProperty;
    private bool boosted;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        prop = GetComponent<GameObjectProperty>();
    }

    private void Update()
    {
        var target = prop.isAttack && !prop.isDead && !prop.isUntargetable ? prop.target : null;
        if (target != lastTarget)
        {
            lastTarget = target;
            targetProperty = target ? target.GetComponent<GameObjectProperty>() : null;
        }
        // Resolve the current lease, not a pooled mark that may now belong to another troop.
        var curse = target ? RuneSummonerCurse.FindMark(targetProperty) : null;
        SetBoost(curse && curse.IsMarkedFor(prop.side));
    }

    private void SetBoost(bool value)
    {
        if (boosted == value) return;
        boosted = value;
        animator.SetFloat(Speed, value ? 3f : 1f);
    }

    private void OnDisable()
    {
        SetBoost(false);
        lastTarget = null;
        targetProperty = null;
    }
}
