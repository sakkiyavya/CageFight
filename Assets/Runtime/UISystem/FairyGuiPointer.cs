using UnityEngine;

internal static class FairyGuiPointer
{
    internal static bool WasCanceled(int id)
    {
        for (int i = 0; i < Input.touchCount; i++)
        {
            var touch = Input.GetTouch(i);
            if (touch.fingerId == id) return touch.phase == TouchPhase.Canceled;
        }
        return false;
    }
}
