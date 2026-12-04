public sealed class DarkMagicMonsterLifesteal : SuckBloodBuff
{
    public override float buffSustainTime => float.PositiveInfinity;

    protected override bool ApplyBuffInternal(GameObjectProperty target)
    {
        if (!target.TryGetComponent(out SuckBloodState state))
            state = target.gameObject.AddComponent<SuckBloodState>();

        state.Add(this, .2f, buffSustainTime);
        return true;
    }
}
