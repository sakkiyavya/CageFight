using UnityEngine;
using static UnityEngine.Mathf;

public sealed partial class DarkMageVisuals
{
    private DarkMageEncounter encounter;
    private GameObject exitDoor;
    private Material exitInk;
    private bool drawingPassage;
    private static float Ease(float t) => SmoothStep(0, 1, Clamp01(t));
    internal void ClosePassage()
    {
        if (!drawingPassage)
            return;
        drawingPassage = false;
        door.SetActive(false);
        exitDoor.SetActive(false);
        body.SetVector("_Passage", Vector4.zero);
        bodyRenderer.transform.localRotation = Quaternion.identity;
        bodyRenderer.transform.localPosition = Vector3.zero;
        bodyRenderer.transform.localScale = new Vector3(original.flipX ? -1 : 1, original.flipY ? -1 : 1, 1);
    }

    private static void SetPortalSurface(GameObject surface, Material ink, Vector2 anchor, float opening, float closing, float time)
    {
        surface.SetActive(opening * closing > .002f);
        if (!surface.activeSelf)
            return;
        surface.transform.position = anchor + Vector2.up * (1.2f * opening);
        surface.transform.localScale = new Vector3(3.45f * opening * closing, 3.65f * opening, 1);
        ink.SetVector("_Story", new Vector4(time, opening, opening * closing, 1));
    }

    void PaintPortal(GameObject surface, Material ink, Vector2 foot, float t, float inStart, float full, float outStart, float gone)
    {
        float a = Clamp01((t - inStart) / (full - inStart));
        float b = Clamp01((t - outStart) / (gone - outStart));
        float opening = Ease(a), closing = 1 - Ease(b);
        var anchor = foot + Vector2.up * .24f;
        SetPortalSurface(surface, ink, anchor, opening, closing, 8 + t);
        DarkMageConjuring.Portal(ground, air, anchor, a * 1.85f + Max(0, t - full), b > 0 ? .14f + b * 1.1f : -1f);
    }

    private void DrawPassage(DarkMageRetreat retreat)
    {
        if (!exitDoor)
        {
            exitInk = new Material(soulShader);
            exitDoor = Surface("Rift exit", world.transform, exitInk, quad, -100).gameObject;
        }

        drawingPassage = true;
        float t = retreat.Age;
        PaintPortal(door, doorInk, retreat.Entry, t, 0, .47f, .99f, 1.56f);
        PaintPortal(exitDoor, exitInk, retreat.Exit, t, .80f, 1.27f, 1.91f, DarkMageRetreat.Duration);
        float jump = retreat.Jump, emerge = retreat.Emergence, back = retreat.Direction;
        bool atExit = retreat.AtExit;
        float jumpArc = Sin(jump * PI), exitArc = Sin(emerge * PI);
        float rise = atExit ? .69f * (1 - Ease(emerge)) + .64f * exitArc : 1.02f * jumpArc + .69f * Ease(jump);
        float crouch = Sin(PI * Clamp01(t / .26f)) * .14f;
        float landing = Sin(PI * Clamp01((t - 1.89f) / .28f)) * .105f;
        float vanish = atExit ? 1 - Ease((t - 1.19f) / .50f) : Ease((t - .62f) / .40f);
        float liquid = Ease(t / .25f) * (1 - Ease((t - 1.92f) / .54f));
        // The feet define the grid position. The drawn body follows the airborne arc above it.
        var pose = bodyRenderer.transform;
        pose.position = transform.position + Vector3.up * (rise - crouch * .18f - landing * .20f);
        float localBack = back * Sign(transform.lossyScale.x);
        pose.localRotation = Quaternion.Euler(0, 0, -localBack * (18 * jumpArc - 13 * exitArc + 3 * Sin(t * 10) * liquid));
        pose.localScale = new Vector3((original.flipX ? -1 : 1) * (1 + crouch + landing - .22f * vanish), 1 - crouch - landing + .21f * vanish, 1);
        float frame = Repeat(t * 10.5f, 14f);
        int k = FloorToInt(frame);
        body.SetVector("_Keys", new Vector4(k, k + 1, frame - k, flowMap.TryGetValue(k * 100 + k + 1, out var slot) ? slot : -1));
        body.SetVector("_Act", Vector4.zero);
        body.SetVector("_Passage", new Vector4(liquid, vanish, t, localBack));
        bodyRenderer.enabled = original.forceRenderingOff = true;
        // Tapered wet strokes are attached to the silhouette and feed the nearby portal.
        float shedding = liquid * (1 - vanish) * (.3f + .7f * Max(jumpArc, exitArc));
        for (int j = 0; j < 6 && shedding > .015f; j++)
        {
            float id = j, cycle = Repeat(t * 1.36f + j * .169f, 1);
            Vector2 shoulder = (Vector2)pose.position + new Vector2(-back * (.16f + .075f * j), .39f + .11f * j);
            Vector2 tangent = new Vector2(-back * (.30f + .13f * j) * shedding, .12f * Sin(j + 5 * t));
            System.Func<float, Vector2> strand = u => shoulder + tangent * u + Vector2.up * (.10f * u * Sin(u * 5 + id + t * 7));
            air.Ribbon(strand, .026f * shedding, DarkMageInk.tint(j % 3 == 0 ? DarkMageInk.mint : DarkMageInk.deep, .76f * shedding), 14);
            var drop = strand(cycle);
            air.Flake(drop, -back > .0f ? 0 : PI, .033f, .019f, DarkMageInk.tint(DarkMageInk.mint, shedding * Sin(PI * cycle)));
        }
    }
}
