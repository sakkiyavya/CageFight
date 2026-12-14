using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// UI 打开栈 — 全局单例
/// 负责维护当前打开的 UI 栈，检测点击空白处并执行出栈与关闭动画。
/// 入栈与打开动画由 UIOpenButton 负责；出栈与关闭动画由本类负责。
/// </summary>
public class UIStack : MonoBehaviour
{
    public static UIStack Instance { get; private set; }

    private readonly Stack<UISystemBase> _openStack = new Stack<UISystemBase>();    // 按打开顺序保存的界面栈。

    // 用于空白处检测
    private readonly List<RaycastResult> _hits = new List<RaycastResult>();

    // 帧标记：防止同帧 Push 后立即被空白处检测 Pop 掉
    private bool _pushedThisFrame;                                                  // 本帧是否刚压入界面，用于避免同帧误关闭。

    // ─────────────────────────────────────────────────────────

    #region 生命周期与回调
    /// <summary>
    /// 建立 UI 栈单例。面板所在的 Canvas 可能在场景启动之后才创建。
    /// </summary>
    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>
    /// 监听鼠标或触摸按下事件；若点击位置未命中栈顶界面及其子对象，则关闭栈顶界面。
    /// 刚完成入栈的同一帧会跳过检测，避免打开操作立即触发关闭。
    /// </summary>
    private void Update()
    {
        // 消费帧标记，跳过本帧检测
        if (_pushedThisFrame) { _pushedThisFrame = false; return; }
        while (_openStack.Count > 0 && !_openStack.Peek()) _openStack.Pop();
        if (_openStack.Count == 0) return;

        // 检测输入（同时兼容鼠标与触屏）
        bool inputBegan = Input.GetMouseButtonDown(0);                              // 本帧是否开始了点击输入。
        Vector2 inputPos = Input.mousePosition;                                     // 当前输入的屏幕坐标。

#if UNITY_IOS || UNITY_ANDROID
        if (!inputBegan && Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began)
        {
            inputBegan = true;
            inputPos = Input.GetTouch(0).position;
        }
#endif

        if (inputBegan) HandlePress(inputPos);
    }

    private void HandlePress(Vector2 inputPos)
    {
        var top = _openStack.Peek();
        var events = EventSystem.current;
        var raycaster = top.GetComponentInParent<GraphicRaycaster>();
        if (!events || !raycaster || !raycaster.isActiveAndEnabled) return;
        // 同时检查子 Canvas，避免把嵌套面板上的点击当作空白。
        events.RaycastAll(new PointerEventData(events) { position = inputPos }, _hits);
        bool inside = false;
        foreach (var result in _hits)
        {
            if (result.gameObject != null &&
                result.gameObject.transform.IsChildOf(top.transform))
            {
                // 点击在 UI 内部，不关闭
                inside = true;
                break;
            }
        }

        _hits.Clear();
        if (!inside) Pop();
    }
    #endregion

    // ─── 对外接口 ────────────────────────────────────────────

    #region 公开接口
    /// <summary>
    /// 将界面压入打开栈，并标记本帧跳过空白区域关闭检测。
    /// 本方法只维护栈结构，不负责播放打开动画。
    /// </summary>
    /// <param name="ui">刚被打开、需要纳入关闭顺序管理的界面。</param>
    public void Push(UISystemBase ui)
    {
        if (ui == null) return;
        _pushedThisFrame = true;
        _openStack.Push(ui);
    }

    /// <summary>
    /// 从栈中移除最上层界面，并请求其播放关闭动画。
    /// </summary>
    public void Pop()
    {
        if (_openStack.Count == 0) return;
        UISystemBase top = _openStack.Pop();                                        // 需要关闭的最上层界面。
        if (top) top.UIMotionEffect(false);
    }

    /// <summary>
    /// 获取当前最上层的打开界面，但不修改栈内容。
    /// </summary>
    /// <returns>栈顶界面；栈为空时返回 <see langword="null"/>。</returns>
    public UISystemBase Peek() => _openStack.Count > 0 ? _openStack.Peek() : null;

    /// <summary>
    /// 获取当前由栈管理的打开界面数量。
    /// </summary>
    public int Count => _openStack.Count;                                           // 当前打开界面数量。
    #endregion
}
