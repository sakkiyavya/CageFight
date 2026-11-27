using UnityEngine;

[RequireComponent(typeof(DamageSource))]
public sealed class TroopMeleeHitFeedback : MonoBehaviour
{
    private DamageSource source;

    private void Awake()
    {
        source = GetComponent<DamageSource>();
        source.DamagingHit += PlayImpact;
    }

    private void OnDestroy()
    {
        if (source) source.DamagingHit -= PlayImpact;
    }

    private void PlayImpact(Vector3 position)
    {
        var attacker = source.damage.source;
        if (attacker && attacker.TryGetComponent(out TroopMeleeFeedback feedback))
            feedback.PlayHit(position, transform.right);
    }
}
