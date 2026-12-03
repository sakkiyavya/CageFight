using UnityEngine;

/// <summary>Bind one pooled bolt to the caster that actually fired it.</summary>
[DisallowMultipleComponent]
public sealed class DarkMageBoltTrail : MonoBehaviour
{
    private DarkMageVisuals caster;
    private DamageSource source;
    internal float Started { get; private set; }
    internal int Ordinal { get; set; }

    internal void Launch(DarkMageVisuals newCaster, DamageSource newSource)
    {
        Detach();
        caster = newCaster;
        source = newSource;
        Started = Time.time;
        caster.RegisterBolt(this);
        source.DamagingHit += OnImpact;
    }

    private void OnImpact(Vector3 point)
    {
        if (caster)
            caster.Impact(point, false, false);
    }

    private void OnDisable() => Detach();
    internal void Detach()
    {
        if (source)
            source.DamagingHit -= OnImpact;
        if (caster)
            caster.ForgetBolt(this);
        source = null;
        caster = null;
    }
}
