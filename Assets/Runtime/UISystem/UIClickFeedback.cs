using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using FairyGUI;
using UnityEngine;

public enum ClickCue { Menu, Tab, Back, Stage, Start, Buy, Train, Build, Spell }

/// <summary>
/// 轻量点击反馈静态入口（风格与 MenuClickFeedback 一致，保持克制）：
/// 对目标 Transform 做一次轻回弹缩放（1 → pressedScale → 1，正弦缓动，结束后恢复原始缩放），
/// 并经 AudioManager 播放对应操作的暖木声。
/// 供非 Button 组件复用（建造按钮、训练头像槽位、建筑本体点击等）；
/// 协程挂在调用方组件上，不新建运行时对象、不 AddComponent。
/// </summary>
public static class UIClickFeedback
{
    private static readonly Dictionary<Transform, Vector3> OriginalScales = new Dictionary<Transform, Vector3>();
    private static readonly Dictionary<MonoBehaviour, Coroutine> ActiveBounces = new Dictionary<MonoBehaviour, Coroutine>();
    private static readonly Dictionary<ClickCue, AudioClip> Clips = new Dictionary<ClickCue, AudioClip>();
    private static readonly ConditionalWeakTable<GObject, object> Overrides = new ConditionalWeakTable<GObject, object>();
    private static readonly float[] Pitches = { 1f, .962f, 1.033f, 1f };
    private static ClickCue lastCue;
    private static float lastTime;
    private static int pitchIndex;

    // 同名按钮可在不同弹窗执行不同操作。弱引用不会延长弹窗的生命周期。
    internal static void SetCue(GObject target, ClickCue cue)
    {
        Overrides.Remove(target);
        Overrides.Add(target, cue);
    }

    private static ClickCue ResolveCue(GObject target)
    {
        if (Overrides.TryGetValue(target, out var cue)) return (ClickCue)cue;
        string name = target.name ?? string.Empty;
        if (name == "Back" || name == "Cancel" || name == "ReturnToMenuButton" ||
            name.StartsWith("Close", System.StringComparison.Ordinal)) return ClickCue.Back;
        if (name == "ModeButton" || name.EndsWith("TabButton", System.StringComparison.Ordinal) ||
            name.StartsWith("Category", System.StringComparison.Ordinal) ||
            name.StartsWith("Tab", System.StringComparison.Ordinal) ||
            target is GButton button && button.mode == ButtonMode.Radio) return ClickCue.Tab;
        return ClickCue.Menu;
    }

    // 在捕获阶段只处理一次，避免子控件与父按钮重复播放，或弹窗关闭后丢失点击。
    internal static void OnFairyGuiClick(EventContext context)
    {
        if (context.inputEvent == null || context.inputEvent.button != 0) return;
        for (var node = context.initiator as DisplayObject; node != null; node = node.parent)
        {
            var target = node.gOwner;
            if (target is GRoot) break;
            if (target == null) continue;
            // 单选按钮可由控制器直接驱动，透明热区则只绑定了 onClick。
            if (!(target is GButton) && !target.hasEventListeners("onClick")) continue;
            if (target.enabled && !(target is GButton button && button.sound != null))
                MenuClickFeedback.PlayUiClickSound(AudioManager.Instance, ResolveCue(target));
            return;
        }
    }

    /// <summary>轻回弹缩放 + 点击音效。</summary>
    public static void Play(MonoBehaviour host, Transform target, float pressedScale = 0.9f, float duration = 0.1f,
        ClickCue cue = ClickCue.Menu)
    {
        PlaySound(host, cue);
        Bounce(host, target, pressedScale, duration);
    }

    /// <summary>直接播放操作反馈。普通界面点击统一走 MenuClickFeedback.PlayUiClickSound。</summary>
    public static void PlaySound(MonoBehaviour host, ClickCue cue = ClickCue.Menu)
    {
        if (!host || !AudioManager.Instance) return;
        if (!Clips.TryGetValue(cue, out var clip) || !clip)
        {
            clip = Resources.Load<AudioClip>("FairyGUI/WoodClick/Wood" + cue);
            if (!clip) return;
            Clips[cue] = clip;
        }
        // 只在连续切换、选关、出兵和建造时轻微变调，不占用战斗随机数。
        bool vary = cue == ClickCue.Tab || cue == ClickCue.Stage || cue == ClickCue.Train || cue == ClickCue.Build;
        float now = Time.unscaledTime;
        pitchIndex = vary && cue == lastCue && now - lastTime < .5f ? (pitchIndex + 1) % Pitches.Length : 0;
        lastCue = cue;
        lastTime = now;
        PlayClip(host, clip, Pitches[pitchIndex]);
    }

    // 兼容旧场景序列化的音频键，同时保留显式指定的其他音效。
    public static void PlaySound(MonoBehaviour host, string soundKey)
    {
        if (soundKey == "UI Click") PlaySound(host, ClickCue.Menu);
        else if (host && AudioManager.Instance && ResourceManager.Instance)
            PlayClip(host, ResourceManager.Instance.GetAudio(soundKey), 1f);
    }

    private static void PlayClip(MonoBehaviour host, AudioClip clip, float pitch)
    {
        if (!clip) return;
        var audio = AudioManager.Instance;
        // 跟随镜头，避免移动时按世界坐标衰减或被剔除。
        var camera = audio.MainCamera;
        audio.PlayEffectClip(clip, 32, camera ? camera.transform : host.transform, pitch: pitch);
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
