using UnityEngine;

/// <summary>Dice projectile with the same hit rules as DamageSource and a visual-only result reveal.</summary>
[DisallowMultipleComponent]
public sealed class DiceHandHitFace : DamageSource
{
    private SpriteRenderer _visual;
    private int _resolvedRoll;
    private int _sortingLayer;
    private int _sortingOrder;

    private void Awake() => _visual = GetComponentInChildren<SpriteRenderer>();

    protected override bool CaptureResolvedHit => true;

    protected override bool PrepareImpact(ICollide receiver, ref Damage impact)
    {
        // Capture before OnCollide: hit/death callbacks may reset state or return the shooter to its pool.
        var shooter = impact.source;
        _resolvedRoll = shooter && shooter.TryGetComponent(out DiceHandAbility dice) ? dice.CurrentRoll : 0;
        _sortingLayer = _visual ? _visual.sortingLayerID : 0;
        _sortingOrder = _visual ? _visual.sortingOrder : 0;
        return base.PrepareImpact(receiver, ref impact);
    }

    protected override void OnHitResolved(ICollide receiver, Damage result, int previousHp, Vector3 contact, bool lastHit)
    {
        if (result.finalDamage > 0 && !result.missed)
            DiceHandFacePool.Show(contact, _resolvedRoll, _sortingLayer, _sortingOrder + 12);
    }
}
