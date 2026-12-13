using FairyGUI;
using UnityEngine;

/// <summary>Shared by the catalogue and spell shop. Each book supplies its own printed paper.</summary>
internal sealed class BookPageTurn
{
    readonly BookLeafMesh loose, shadow;
    internal readonly BookLeafMesh Page;
    int nextRustle;
    AudioClip rustle;
    Transform rustleOrigin;

    internal BookPageTurn(GComponent layer, NTexture tome)
    {
        shadow = new BookLeafMesh(layer, BookLeafMesh.Face.PageShadow, NTexture.Empty);
        loose = new BookLeafMesh(layer, BookLeafMesh.Face.Page, tome);
        Page = new BookLeafMesh(layer, BookLeafMesh.Face.Page, tome);
    }

    internal void Fan(float progress, float opacity)
    {
        loose.Pose(progress, opacity);
        shadow.Pose(progress, opacity);
    }

    static float Ease(float t) => Mathf.SmoothStep(0, 1, t);

    internal float Pose(float t, bool reverse)
    {
        float p = Ease((t - .126f) / .5f);
        float v = reverse ? 1 - p : p;
        float weight = reverse ? Ease((t - .08f) / .04f) * (1 - Ease((t - .592f) / .056f))
            : Ease((t - .116f) / .06f) * (1 - Ease((t - .616f) / .036f));
        float follow = reverse ? Ease((.55f - t) / .45f) : Ease((t - .19f) / .485f);
        float opacity = reverse ? Ease((t - .14f) / .05f) * (1 - Ease((t - .50f) / .06f))
            : Ease((t - .18f) / .045f) * (1 - Ease((t - .56f) / .05f));
        loose.Pose(follow, opacity);
        Page.Pose(v, weight);
        shadow.Pose(v, weight);
        return weight;
    }

    // Edited from Voltiment555's CC0 recordings, https://opengameart.org/content/book-flip-sounds
    // The lift and landing are in the clip, timed to the page's .126–.626 s sweep.
    internal void PlaySound()
    {
        if (SceneFSM.Instance && SceneFSM.Instance.CurrentStateEnum == GameState.Gameplay) return;
        var audio = AudioManager.Instance;
        if (!audio) return;
        nextRustle = nextRustle % 3 + 1;
        var clip = Resources.Load<AudioClip>("FairyGUI/BookTheatre/PageTurn" + nextRustle);
        var origin = audio.MainCamera ? audio.MainCamera.transform : audio.transform;
        if (!clip || !audio.PlayEffectClip(clip, 32, origin, .82f)) return;
        rustle = clip;
        rustleOrigin = origin;
    }

    internal void StopSound()
    {
        // An interrupted turn must not land over the next one or stop other UI sounds.
        if (rustle && AudioManager.Instance)
            AudioManager.Instance.StopEffectsAt(rustleOrigin, rustle);
        rustle = null;
        rustleOrigin = null;
    }
}
