using UnityEngine;

/// <summary>Keep chapter artwork tied to the selected stage, including when testing from the chapter-two scene.</summary>
public sealed class ChapterBattleEnvironment : MonoBehaviour
{
    public SpriteRenderer road;
    public SpriteRenderer backdrop;
    public Sprite mineRoad;
    public Sprite mineBackdrop;
    public Sprite chapterTwoRoad;
    public Sprite chapterTwoBackdrop;

    void Awake() => Apply(1);

    public void Apply(int chapter)
    {
        bool second = chapter == 2;
        Replace(road, second ? chapterTwoRoad : mineRoad);
        Replace(backdrop, second ? chapterTwoBackdrop : mineBackdrop);
    }

    static void Replace(SpriteRenderer renderer, Sprite sprite)
    {
        if (!renderer || !sprite || renderer.sprite == sprite) return;
        Bounds bounds = renderer.bounds;
        renderer.sprite = sprite;
        Vector3 size = renderer.bounds.size;
        Vector3 scale = renderer.transform.localScale;
        renderer.transform.localScale = new Vector3(scale.x * bounds.size.x / size.x,
            scale.y * bounds.size.y / size.y, scale.z);
        renderer.transform.position += bounds.center - renderer.bounds.center;
    }
}
