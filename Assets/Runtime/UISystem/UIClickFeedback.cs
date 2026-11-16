using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 轻量点击反馈静态入口（风格与 MenuClickFeedback 一致，保持克制）：
/// 对目标 Transform 做一次轻回弹缩放（1 → pressedScale → 1，正弦缓动，结束后恢复原始缩放），
/// 并经 AudioManager 播放 "UI Click"。
/// 供非 Button 组件复用（建造按钮、训练头像槽位、建筑本体点击等）；
/// 协程挂在调用方组件上，不新建运行时对象、不 AddComponent。
/// </summary>
public static class UIClickFeedback
{
    private static readonly Dictionary<Transform, Vector3> OriginalScales = new Dictionary<Transform, Vector3>();
    private static readonly Dictionary<MonoBehaviour, Coroutine> ActiveBounces = new Dictionary<MonoBehaviour, Coroutine>();

    /// <summary>轻回弹缩放 + 点击音效。</summary>
    public static void Play(MonoBehaviour host, Transform target, float pressedScale = 0.9f, float duration = 0.1f)
    {
        PlaySound(host);
        Bounce(host, target, pressedScale, duration);
    }

    /// <summary>仅播放点击音效（经 MenuClickFeedback 的静态复用入口，音频未就绪时静默跳过）。</summary>
    public static void PlaySound(MonoBehaviour host)
    {
        MenuClickFeedback.PlayUiClickSound(host);
    }

    /// <summary>仅做轻回弹缩放；host 未激活或 target 为空时静默跳过。</summary>
    public static void Bounce(MonoBehaviour host, Transform target, float pressedScale = 0.9f, float duration = 0.1f)
    {
        if (host == null || !host.isActiveAndEnabled || target == null)
            return;

        if (!OriginalScales.TryGetValue(target, out Vector3 original))
        {
            original = target.localScale;
            OriginalScales[target] = original;
        }

        if (ActiveBounces.TryGetValue(host, out Coroutine running) && running != null)
            host.StopCoroutine(running);

        ActiveBounces[host] = host.StartCoroutine(BounceRoutine(target, original, pressedScale, duration));
    }

    private static IEnumerator BounceRoutine(Transform target, Vector3 original, float pressedScale, float duration)
    {
        float t = 0f;
        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / Mathf.Max(0.02f, duration);
            float p = Mathf.Clamp01(t);
            float dip = 1f - (1f - pressedScale) * Mathf.Sin(Mathf.PI * p);   // 平滑下压再弹起。
            target.localScale = original * dip;
            yield return null;
        }

        target.localScale = original;
        OriginalScales.Remove(target);
    }
}
