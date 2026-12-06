using UnityEngine;

// Pointer-driven spells keep their pooled instance between aiming and release.
public abstract class HeldEngineerSpell : MonoBehaviour, IEngineerAimedSpellInstance
{
    public abstract Vector3 AimOrigin(EngineerController engineer);
    public virtual bool DrawsOwnAim => false;
    public virtual void AimAt(Vector3 point) { }
    public abstract void Initialize(EngineerController engineer, SpellDefinition spell, Vector3 point);
    public abstract void Hold(EngineerController engineer, SpellDefinition spell);
    public abstract void Suspend(bool value);
    public abstract bool TryLockAim(EngineerController engineer, SpellDefinition spell, Vector3 point);
    public virtual bool TryLockEcho(EngineerController engineer, SpellDefinition spell, Vector3 origin, Vector3 point)
    {
        Hold(engineer, spell);
        return TryLockAim(engineer, spell, point);
    }
    public abstract bool Discharge(EngineerController engineer, SpellDefinition spell, Vector3 point);
    public abstract void CancelHold();

    protected static bool IsCasterReady(EngineerController engineer) =>
        engineer && engineer.isActiveAndEnabled && engineer.CurrentHp > 0 && !engineer.IsStunned;
}
