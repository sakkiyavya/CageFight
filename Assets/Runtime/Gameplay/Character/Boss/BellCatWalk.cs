using UnityEngine;

/// <summary>三更每七帧换脚，远侧和近侧的脚轮流从身下跨过。用世界距离驱动步态，换图集分辨率时保持脚步速度。</summary>
internal struct BellCatWalk
{
    const int HalfCycle = 7, Frames = HalfCycle * 2;
    const int FarBrace = Frames, NearBrace = Frames + 1;
    const float StepDistance = 7f / 26f;
    public const float LandingX = 35f / 26f; // 两只脚都在身体前方落地。
    const float StopDelay = .08f, SettleTime = .14f;
    float progress, stationary;
    int frame;
    bool playing;

    public int Sample(Vector2 travel, float scale, int idle, bool interrupted, out bool landing)
    {
        landing = false;
        float distance = travel.magnitude;
        if (interrupted || distance >= 1.5f || scale < .001f)
        {
            this = default;
            return idle;
        }
        if (distance <= .0002f)
        {
            if (!playing) return idle;
            stationary += Time.deltaTime;
            if (stationary <= StopDelay) return frame;
            if (stationary >= StopDelay + SettleTime) this = default;
            return Settle((stationary - StopDelay) / SettleTime, idle);
        }

        stationary = 0;
        // 起步先从宽站姿收进来。只在静止后播一次，循环时两脚直接交替。
        if (!playing) progress = -.85f;
        progress += distance / (scale * StepDistance);
        if (progress >= Frames) progress = Mathf.Repeat(progress, Frames);
        int next = progress < 0 ? FarBrace : Mathf.FloorToInt(progress);
        landing = playing && next / HalfCycle != frame / HalfCycle;
        frame = next;
        playing = true;
        return frame;
    }

    // 14、15 是两种收步姿势。后脚越过支撑脚之后，顺势跨完这一步，避免倒放或跨过另一整步。
    public int Settle(float fraction, int idle)
    {
        if (!playing || fraction >= .88f) return idle;
        if (frame == FarBrace) return FarBrace;
        int phase = frame % HalfCycle;
        bool advancing = phase >= 3;
        if (advancing && fraction < .45f)
            return (frame + Mathf.RoundToInt((HalfCycle - phase) * fraction / .45f)) % Frames;
        bool nearFootForward = frame >= HalfCycle;
        if (advancing) nearFootForward = !nearFootForward;
        return nearFootForward ? NearBrace : FarBrace;
    }
}
