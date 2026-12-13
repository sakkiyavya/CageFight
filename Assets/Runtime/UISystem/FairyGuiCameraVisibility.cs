using FairyGUI;
using UnityEngine;

/// <summary>URP base cameras clear color even when their UI root is empty.</summary>
[DefaultExecutionOrder(12000)]
public sealed class FairyGuiCameraVisibility : MonoBehaviour
{
    private Camera _camera;

    // All FairyGUI screens share one root, including popups created after the camera.
    private void Awake() => GRoot.inst.onClick.AddCapture(UIClickFeedback.OnFairyGuiClick);

    public static void Refresh()
    {
        Camera camera = StageCamera.main;
        if (camera == null) return;
        var visibility = camera.GetComponent<FairyGuiCameraVisibility>();
        if (visibility == null) visibility = camera.gameObject.AddComponent<FairyGuiCameraVisibility>();
        visibility._camera = camera;
        visibility.LateUpdate();
    }

    private void LateUpdate()
    {
        if (_camera == null) _camera = GetComponent<Camera>();
        if (_camera != null) _camera.enabled = GRoot.inst.numChildren > 0;
    }
}
