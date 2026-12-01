using FairyGUI;
using UnityEngine;

/// <summary>跟随指定工程师的生命条和眩晕提示，由战斗 HUD 持有。</summary>
internal sealed class EngineerHealthBar : GComponent
{
    // 坐标使用原画的 480 × 128 像素。填充绘在镂空边框后面。
    private const int TrackX = 114, TrackY = 45, TrackWidth = 342, TrackHeight = 42;
    private readonly GGraph fill;
    private readonly GTextField label;
    private readonly EngineerStunIndicator stunIndicator;
    private Collider2D body;
    private SpriteRenderer bodySprite;
    private EngineerController owner;
    private int lastHp = -1, lastMaxHp = -1;

    internal EngineerHealthBar(NTexture frame, NTexture stunStar)
    {
        name = "EngineerHealthBar";
        touchable = false;
        visible = false;
        SetSize(480, 128);
        SetPivot(.5f, 1f, true);
        AddTrack(new Color32(59, 12, 26, 255));
        fill = AddTrack(new Color32(179, 41, 34, 255));
        var rim = new GImage { texture = frame, touchable = false };
        rim.SetSize(width, height);
        AddChild(rim);
        label = new GTextField
        {
            name = "HealthValue", touchable = false, singleLine = true,
            autoSize = AutoSizeType.Shrink, verticalAlign = VertAlignType.Middle,
            textFormat = new TextFormat
            {
                font = "CageFightMenuFont", size = 46, bold = true, color = new Color32(255, 237, 192, 255),
                align = AlignType.Center, outline = .12f, outlineColor = Color.black
            }
        };
        label.SetXY(TrackX, TrackY - 12);
        label.SetSize(TrackWidth, TrackHeight + 24);
        AddChild(label);
        if (stunStar != null)
        {
            stunIndicator = new EngineerStunIndicator(stunStar);
            AddChild(stunIndicator);
        }
    }

    private GGraph AddTrack(Color color)
    {
        var track = new GGraph { touchable = false };
        track.DrawRect(TrackWidth, TrackHeight, 0, Color.clear, color);
        track.SetXY(TrackX, TrackY);
        AddChild(track);
        return track;
    }

    internal void Refresh(EngineerController engineer, Camera camera)
    {
        if (owner != engineer)
        {
            owner = engineer;
            body = owner ? owner.GetComponent<Collider2D>() : null;
            bodySprite = owner ? owner.GetComponent<SpriteRenderer>() : null;
            stunIndicator?.Reset();
        }
        if (!owner || !owner.isActiveAndEnabled || !body || !camera) { visible = false; return; }

        float stunGap = stunIndicator?.Refresh(owner.IsStunned, Time.time) ?? 0f;
        Bounds bounds = body.bounds;
        float top = bodySprite ? Mathf.Max(bounds.max.y, bodySprite.bounds.max.y) : bounds.max.y;
        Vector3 point = camera.WorldToScreenPoint(new Vector3(bounds.center.x, top + .08f, bounds.center.z));
        visible = point.z > 0 && camera.pixelRect.Contains(point);
        if (!visible) return;
        Vector2 anchor = parent.GlobalToLocal(new Vector2(point.x, Screen.height - point.y));
        // 角色的屏幕尺寸随视口高度变化。窄屏也给生命数字至少约 9 个像素。
        float scale = Mathf.Max(parent.height / (824f * 3f), .2f * parent.height / Mathf.Max(1, Screen.height));
        if (stunIndicator != null)
            stunIndicator.SetXY(width * .5f, height + Mathf.Lerp(14f, 66f, stunGap));
        SetScale(scale, scale);
        SetXY(anchor.x, anchor.y - 122f * stunGap * scale);
        if (lastHp == owner.CurrentHp && lastMaxHp == owner.MaxHp) return;
        lastHp = owner.CurrentHp;
        lastMaxHp = owner.MaxHp;
        fill.width = TrackWidth * Mathf.Clamp01((float)lastHp / Mathf.Max(1, lastMaxHp));
        label.text = $"{lastHp} / {lastMaxHp}";
    }
}
