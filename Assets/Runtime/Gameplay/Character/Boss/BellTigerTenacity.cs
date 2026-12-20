using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 寅三专属抗性。记录各个减益来源的退出时间，只调用原状态的逐层取消接口，
/// 不修改同一法术施加给其他单位的时长。冻结中也由宿主的状态回调推进。
/// </summary>
internal sealed class BellTigerTenacity
{
    private struct Entry
    {
        public BuffBase Source;
        public float End;
    }

    private readonly List<Entry> _active = new List<Entry>(32);
    private readonly GameObjectProperty _owner;
    private readonly CharacterHealth _health;
    private readonly UnitFreezeLock _control;
    private bool _strong;

    internal BellTigerTenacity(GameObjectProperty owner, CharacterHealth health, UnitFreezeLock control)
    {
        _owner = owner;
        _health = health;
        _control = control;
    }

    internal void Enable() => _health.RegisterBuffFilter(Observe);

    internal void Disable()
    {
        _health.UnregisterBuffFilter(Observe);
        _active.Clear();
        _strong = false;
        if (_control) _control.AllowActionUnderIce(false);
    }

    /// <summary>首次进入愤怒时，所有已经生效的减益只折半剩余时间，不清除硬控叠层。</summary>
    internal void Enrage()
    {
        if (_strong) return;
        _strong = true;
        _control.AllowActionUnderIce(true);
        float now = Time.time;
        for (int i = 0; i < _active.Count; i++)
        {
            Entry entry = _active[i];
            entry.End = now + (entry.End - now) * .5f;
            _active[i] = entry;
        }
    }

    /// <summary>监听统一状态入口。刷新型减益每个来源只保留一个时限，各层独立的减益依次结算。</summary>
    private bool Observe(BuffBase incoming)
    {
        if (!incoming.isDeBuff || incoming.IsPermanent) return false;
        bool refresh = incoming is ParalysisDebuff || incoming is CrystallizationDebuff ||
            incoming is HeavyWoundDebuff || incoming is RuneSummonerCurse || incoming is DarkMageDebuff;
        if (refresh || !_owner.currentDebuff.Contains(incoming))
            for (int i = _active.Count - 1; i >= 0; i--)
                if (_active[i].Source == incoming) _active.RemoveAt(i);
        float now = Time.time;
        float duration = incoming is DarkMageDebuff dark && dark.AbsoluteEnd >= 0f
            ? Mathf.Max(0f, dark.AbsoluteEnd - now) : incoming.buffSustainTime;
        _active.Add(new Entry { Source = incoming, End = now + duration * (_strong ? .5f : 1f) });
        return false;
    }

    internal void Tick()
    {
        float now = Time.time;
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            Entry entry = _active[i];
            bool live = entry.Source && _owner.currentDebuff.Contains(entry.Source);
            if (live && entry.End > now) continue;
            _active.RemoveAt(i);
            if (_strong && live) entry.Source.CancelBuff(_owner);
        }
    }
}
