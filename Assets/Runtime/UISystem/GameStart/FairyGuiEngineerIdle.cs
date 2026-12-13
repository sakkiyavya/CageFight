using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

/// <summary>Fixed-scale, pivot-aligned menu animation. Never fits individual frames.</summary>
internal sealed class FairyGuiEngineerIdle : IDisposable
{
    string engineerId;
    Sprite reference;
    GImage image;
    float startedAt, pixelsToUi;
    Vector2 referenceCenterAndFloor;
    readonly Dictionary<Sprite, NTexture> fullFrames = new Dictionary<Sprite, NTexture>();

    GComponent weapon;
    GComponent emptyWeaponEntry;
    GImage weaponBody, weaponPart;
    readonly GImage[] stormShells = new GImage[UniversalEngineerWeaponSettings.StormOrb.ShellCount];
    const float StormCoreDiameter = 68f;
    const float StormHitPaddingX = 8f;
    const float StormHitPaddingY = 24f;
    const float SwordMenuScale = 1.2f;
    const float SwordHitPadding = 25f;
    GComponent swordLight;
    GGraph swordGleam;
    readonly GGraph[] swordSparks = new GGraph[9];
    int weaponIndex = int.MinValue;
    float weaponStartedAt;
    readonly Dictionary<string, NTexture> weaponTextures = new Dictionary<string, NTexture>();

    readonly Dictionary<Texture2D, NTexture> configurableIcons = new Dictionary<Texture2D, NTexture>();

    public void UpdateWeapon(GComponent button, int index, bool visible, Action open, GObject anchor = null)
    {
        if (!visible)
        {
            if (weapon != null) weapon.visible = false;
            return;
        }
        if (button?.parent == null) return;
        if (weapon == null)
        {
            weapon = new GComponent { name = "EngineerWeaponIdle", opaque = true };
            weapon.SetSize(112, 76);
            if (anchor != null) weapon.SetScale(1.5f, 1.5f);
            weapon.onClick.Add(() => open());
            weaponBody = new GImage { touchable = false };
            weaponPart = new GImage { touchable = false };
            weapon.AddChild(weaponBody);
            weapon.AddChild(weaponPart);
            button.parent.AddChildAt(weapon, button.parent.GetChildIndex(button) + 1);
        }
        // Older packages use a dimmed bell as the entry for engineers without a physical starter.
        bool legacyEntry = index < 0 && anchor == null;
        if (legacyEntry) index = EngineerWeaponEquipment.EchoBellIndex;
        weapon.alpha = legacyEntry ? .55f : 1f;
        if (weaponIndex != index)
        {
            weaponIndex = index;
            weaponStartedAt = Time.unscaledTime;
            bool isSword = index == EngineerWeaponEquipment.JadeSwordIndex;
            bool isStorm = index == EngineerWeaponEquipment.StormOrbIndex;
            weapon.SetSize(isStorm ? 112f + StormHitPaddingX * 2f : 112f,
                isStorm ? 76f + StormHitPaddingY * 2f : isSword ? 76f + SwordHitPadding * 2f : 76f);
            weaponBody.visible = index >= 0;
            weaponPart.visible = EngineerWeaponEquipment.IsStarter(index) || index == EngineerWeaponEquipment.RivetIndex;
            if (emptyWeaponEntry != null) emptyWeaponEntry.visible = index < 0;
            foreach (var shell in stormShells) if (shell != null) shell.visible = index == EngineerWeaponEquipment.StormOrbIndex;
            if (swordLight != null) swordLight.visible = index == EngineerWeaponEquipment.JadeSwordIndex;
            switch (index)
            {
                case -1:
                    if (emptyWeaponEntry == null)
                    {
                        emptyWeaponEntry = UIPackage.CreateObjectFromURL("ui://cgmenu01homeWeapons")?.asCom;
                        if (emptyWeaponEntry != null)
                        {
                            emptyWeaponEntry.touchable = false;
                            emptyWeaponEntry.SetPivot(0f, 0f);
                            float scale = weapon.width / emptyWeaponEntry.width;
                            emptyWeaponEntry.SetScale(scale, scale);
                            emptyWeaponEntry.y = (weapon.height - emptyWeaponEntry.height * scale) * .5f;
                            weapon.AddChild(emptyWeaponEntry);
                        }
                    }
                    break;
                case EngineerWeaponEquipment.StarterCannonIndex:
                    SetWeaponPart(weaponBody, WeaponIcon(index), 8f, 7f, 62f, 61f, 0f);
                    SetWeaponPart(weaponPart, StarterCannonBarrelIcon(), 47f, 25f, 50f, 25.5f, 0f);
                    break;
                case 1:
                    SetWeaponPart(weaponBody, "RivetBody", 0, 7, 63, 64, 0);
                    SetWeaponPart(weaponPart, "RivetBarrel", 43, 23, 68, 33, 0);
                    break;
                case EngineerWeaponEquipment.JadeSwordIndex:
                    var blade = WeaponIcon(index);
                    float height = 92.4f * SwordMenuScale;
                    float width = blade != null && blade.height > 0 ? height * blade.width / blade.height : 0f;
                    SetWeaponPart(weaponBody, blade, (112f - width) * .5f,
                        38.5f + SwordHitPadding - height * .5f, width, height, -22f);
                    break;
                case EngineerWeaponEquipment.StormOrbIndex:
                    SetWeaponPart(weaponBody, WeaponIcon(index), (weapon.width - StormCoreDiameter) * .5f,
                        (weapon.height - StormCoreDiameter) * .5f, StormCoreDiameter, StormCoreDiameter, 0f);
                    break;
                case EngineerWeaponEquipment.ShardFanIndex:
                    SetWeaponPart(weaponBody, WeaponIcon(index), 8, 12, 94, 58, 0);
                    break;
                case EngineerWeaponEquipment.SlagBlunderbussIndex:
                case EngineerWeaponEquipment.PneumaticFistIndex:
                case EngineerWeaponEquipment.CollapseWinchIndex:
                case EngineerWeaponEquipment.MagicBackpackIndex:
                case EngineerWeaponEquipment.FurnaceMaskIndex:
                case EngineerWeaponEquipment.WindFanIndex:
                case EngineerWeaponEquipment.SteamRotaryCannonIndex:
                case EngineerWeaponEquipment.MagicClockworkIndex:
                case EngineerWeaponEquipment.ThunderKettleIndex:
                    var artwork = UniversalEngineerWeaponSettings.Current.BodyTexture(index);
                    const float weaponWidth = 98f;
                    float weaponHeight = artwork ? weaponWidth * artwork.height / artwork.width : 72f;
                    float fit = index >= EngineerWeaponEquipment.MagicBackpackIndex ? Mathf.Min(1f, 76f / weaponHeight) : 1f;
                    if (index == EngineerWeaponEquipment.FurnaceMaskIndex)
                    {
                        fit *= 1.30f;
                        weapon.SetSize(Mathf.Max(112f, weaponWidth * fit), Mathf.Max(76f, weaponHeight * fit));
                    }
                    SetWeaponPart(weaponBody, WeaponIcon(index), (weapon.width - weaponWidth * fit) * .5f,
                        (weapon.height - weaponHeight * fit) * .5f, weaponWidth * fit, weaponHeight * fit, 0f);
                    break;
                case EngineerWeaponEquipment.FireflyIndex:
                    SetWeaponPart(weaponBody, WeaponIcon(index), 33, 0, 46, 78, 0);
                    break;
                case EngineerWeaponEquipment.EchoBellIndex:
                    SetWeaponPart(weaponBody, WeaponIcon(index), 23, 0, 60, 78, 0);
                    break;
                case EngineerWeaponEquipment.WrenchIndex:
                    SetWeaponPart(weaponBody, "MagnetBody", 13, 9, 82, 58, 0);
                    SetWeaponPart(weaponPart, "ReturningWrench", 58, 30, 55, 16, 90);
                    break;
                case EngineerWeaponEquipment.BroomIndex:
                    SetWeaponPart(weaponBody, "BroomBody", 0, 5, 105, 45, 0);
                    SetWeaponPart(weaponPart, "BroomChimes", 34, 34, 48, 42, 0);
                    weaponPart.SetPivot(.5f, .1f);
                    break;
            }
        }
        weapon.visible = index < 0 ? emptyWeaponEntry != null : weaponBody.texture != null;
        if (!weapon.visible) return;
        float t = Time.unscaledTime - weaponStartedAt;
        Vector2 center = anchor != null ? anchor.xy : new Vector2(button.x + button.width + 74f, button.y + 60f);
        if (anchor != null && button.rootContainer.hitArea is RectHitTest actorHit)
            center.x = Mathf.Max(center.x, button.x + actorHit.rect.xMax + weapon.actualWidth * .5f + 10f);
        float bob = index < 0 ? 0f : Mathf.Sin(t * 4.8f) * 4f * weapon.scaleY;
        weapon.SetXY(center.x - weapon.actualWidth * .5f, center.y - weapon.actualHeight * .5f + bob);
        if (EngineerWeaponEquipment.IsUniversal(index) && index != EngineerWeaponEquipment.RivetIndex)
            weaponBody.rotation = (index == EngineerWeaponEquipment.JadeSwordIndex ? -22f : 0f) + Mathf.Sin(t * 4.2f) * 5f;
        if (index == EngineerWeaponEquipment.JadeSwordIndex) UpdateSwordLight(t);
        if (index == EngineerWeaponEquipment.StormOrbIndex) UpdateStormShells(t);
        if (index == EngineerWeaponEquipment.BroomIndex) weaponPart.rotation = Mathf.Sin(t * 3f) * 7f;
    }

    void UpdateSwordLight(float elapsed)
    {
        if (swordLight == null)
        {
            swordLight = new GComponent { name = "JadeSwordIdleLight", touchable = false };
            swordLight.SetSize(100f, 110f);
            swordLight.SetPivot(.5f, .5f, true);
            swordLight.SetScale(SwordMenuScale, SwordMenuScale);
            weapon.AddChild(swordLight);
            swordGleam = SwordSpark(4f, 23f, new Color(.86f, 1f, .89f));
            for (int i = 0; i < swordSparks.Length; i++)
            {
                bool gold = i % 3 == 0;
                float size = gold ? 3f : 4.6f;
                swordSparks[i] = SwordSpark(size, size * 1.35f,
                    gold ? new Color(1f, .77f, .34f) : new Color(.27f, 1f, .8f));
            }
        }

        swordLight.SetXY(weaponBody.x + weaponBody.width * .5f, weaponBody.y + weaponBody.height * .5f);
        swordLight.rotation = weaponBody.rotation;
        float pulse = Mathf.Repeat(elapsed, 2.4f) / .86f;
        swordGleam.visible = pulse < 1f;
        if (swordGleam.visible)
        {
            swordGleam.SetXY(48.8f, Mathf.Lerp(69f, 15f, pulse));
            swordGleam.alpha = Mathf.Sin(pulse * Mathf.PI) * .87f;
        }

        for (int i = 0; i < swordSparks.Length; i++)
        {
            float life = Mathf.Repeat(elapsed * (.48f + .055f * (i % 3)) + i / (float)swordSparks.Length, 1f);
            float angle = i * 1.7f + life * Mathf.PI * 1.35f;
            var spark = swordSparks[i];
            spark.SetXY(50f + Mathf.Cos(angle) * (10f + 19f * life), 94f - life * 82f);
            spark.rotation = angle * Mathf.Rad2Deg;
            spark.SetScale(1f + life * .5f, 1f - life * .38f);
            spark.alpha = Mathf.Sin(life * Mathf.PI) * (Mathf.Sin(angle) > 0 ? .86f : .47f);
        }
    }

    GGraph SwordSpark(float width, float height, Color color)
    {
        var spark = new GGraph { touchable = false };
        spark.DrawPolygon(width, height, new[]
        {
            new Vector2(width * .5f, 0f), new Vector2(width, height * .45f),
            new Vector2(width * .5f, height), new Vector2(0f, height * .55f)
        }, color);
        spark.SetPivot(.5f, .5f, true);
        swordLight.AddChild(spark);
        return spark;
    }

    void UpdateStormShells(float elapsed)
    {
        // All three pieces orbit the actual body center in the same UI coordinates.
        float centerX = weaponBody.x + weaponBody.width * .5f;
        float centerY = weaponBody.y + weaponBody.height * .5f;
        float radius = weaponBody.width * UniversalEngineerWeaponSettings.StormOrb.ShellOrbitRatio;
        for (int i = 0; i < stormShells.Length; i++)
        {
            var shell = stormShells[i];
            if (shell == null)
            {
                var art = UniversalEngineerWeaponSettings.Current.stormOrb.shellTexture;
                if (!art) return;
                shell = stormShells[i] = new GImage { touchable = false };
                float width = weaponBody.width * UniversalEngineerWeaponSettings.StormOrb.ShellWidthRatio;
                SetWeaponPart(shell, ConfigurableIcon(art), 0f, 0f, width, width * art.height / art.width, 0f);
                weapon.AddChild(shell);
            }
            UniversalEngineerWeaponSettings.StormOrb.ShellPose(elapsed, i, out Vector2 radial, out float angle);
            shell.SetXY(centerX + radial.x * radius - shell.width * .5f,
                centerY - radial.y * radius - shell.height * .5f);
            shell.rotation = -angle;
        }
    }

    public Vector2 SetWorkbenchArt(GLoader loader, int index)
    {
        var art = UniversalEngineerWeaponSettings.Current.PreviewTexture(index);
        var body = art ? ConfigurableIcon(art) : WeaponIcon(index);
        string assemblyName = loader.name + "Assembly";
        loader.parent.GetChild(assemblyName)?.Dispose();
        loader.visible = true;
        if (loader.texture != body) loader.texture = body;
        if (body == null && index > EngineerWeaponEquipment.StarterCannonIndex)
            loader.url = "ui://cgshop01engweapon" + index;
        body = loader.texture;
        if (body == null) return Vector2.zero;

        NTexture attachment;
        switch (index)
        {
            case EngineerWeaponEquipment.StarterCannonIndex: attachment = StarterCannonBarrelIcon(); break;
            case 1: attachment = WeaponTexture("RivetBarrel"); break;
            case EngineerWeaponEquipment.BroomIndex: attachment = WeaponTexture("BroomChimes"); break;
            case EngineerWeaponEquipment.WrenchIndex: attachment = WeaponTexture("ReturningWrench"); break;
            case EngineerWeaponEquipment.StormOrbIndex:
                var shell = UniversalEngineerWeaponSettings.Current.stormOrb.shellTexture;
                attachment = shell ? ConfigurableIcon(shell) : null;
                break;
            default: attachment = null; break;
        }

        var size = new Vector2(body.width, body.height);
        if (attachment != null)
        {
            var assembly = new GComponent { name = assemblyName, touchable = false };
            loader.parent.AddChildAt(assembly, loader.parent.GetChildIndex(loader) + 1);
            loader.visible = false;
            // Centres and widths use one body-width as a unit, in the docked pose.
            Rect bounds = default;
            void Layer(string name, NTexture texture, float x, float y, float width, float angle = 0f)
            {
                var image = new GImage { name = name, texture = texture, touchable = false };
                image.SetSize(width, width * texture.height / texture.width);
                image.SetPivot(.5f, .5f, true);
                image.SetXY(x, y);
                image.rotation = angle;
                assembly.AddChild(image);
                var rect = image.displayObject.GetBounds(assembly.displayObject);
                bounds = FairyGUI.Utils.ToolSet.Union(ref bounds, ref rect);
            }

            Layer("Body", body, 0f, 0f, 100f);
            switch (index)
            {
                case EngineerWeaponEquipment.StarterCannonIndex: Layer("CannonBarrel", attachment, 53f, 1f, 80f); break;
                case 1: Layer("RivetBarrel", attachment, 72f, 0f, 108f); break;
                case EngineerWeaponEquipment.BroomIndex: Layer("BroomChimes", attachment, 5f, 26f, 46f); break;
                case EngineerWeaponEquipment.WrenchIndex: Layer("ReturningWrench", attachment, 38f, 0f, 67f, 90f); break;
                case EngineerWeaponEquipment.StormOrbIndex:
                    for (int i = 0; i < UniversalEngineerWeaponSettings.StormOrb.ShellCount; i++)
                    {
                        UniversalEngineerWeaponSettings.StormOrb.ShellPose(0f, i, out var radial, out float angle);
                        float radius = 100f * UniversalEngineerWeaponSettings.StormOrb.ShellOrbitRatio;
                        Layer("StormOrbShell" + i, attachment, radial.x * radius, -radial.y * radius,
                            100f * UniversalEngineerWeaponSettings.StormOrb.ShellWidthRatio, -angle);
                    }
                    break;
            }
            size = bounds.size;
            foreach (var layer in assembly.GetChildren()) layer.xy -= bounds.position;
            assembly.size = size;
            float fit = Mathf.Min(loader.width / size.x, loader.height / size.y);
            assembly.SetScale(fit, fit);
            assembly.xy = loader.xy + (loader.size - size * fit) * .5f;
        }
        return size * Mathf.Min(loader.width / size.x, loader.height / size.y);
    }

    public NTexture WeaponIcon(int index)
    {
        if (index == EngineerWeaponEquipment.StarterCannonIndex)
        {
            var body = UniversalEngineerWeaponSettings.Current.BodyTexture(index);
            return body ? ConfigurableIcon(body) : null;
        }
        if (index == EngineerWeaponEquipment.WrenchIndex) return WeaponTexture("MagnetBody");
        if (index == EngineerWeaponEquipment.BroomIndex) return WeaponTexture("BroomBody");
        if (!EngineerWeaponEquipment.IsUniversal(index)) return null;
        var art = UniversalEngineerWeaponSettings.Current.BodyTexture(index);
        if (!art && index >= EngineerWeaponEquipment.SlagBlunderbussIndex) return null;
        if (!art) return WeaponTexture(index == EngineerWeaponEquipment.EchoBellIndex ? "EchoBell" :
            index == EngineerWeaponEquipment.FireflyIndex ? "FireflyLanternClosed" :
            index == EngineerWeaponEquipment.JadeSwordIndex ? "JadeSword" :
            index == EngineerWeaponEquipment.StormOrbIndex ? "StormOrbCore" : "ShardFanClosed");
        return ConfigurableIcon(art);
    }

    NTexture StarterCannonBarrelIcon()
    {
        var art = UniversalEngineerWeaponSettings.Current.starterCannon?.barrelTexture;
        return art ? ConfigurableIcon(art) : null;
    }

    NTexture ConfigurableIcon(Texture2D art)
    {
        if (!configurableIcons.TryGetValue(art, out var texture))
        {
            texture = new NTexture(art) { destroyMethod = DestroyMethod.None };
            configurableIcons.Add(art, texture);
        }
        return texture;
    }

    NTexture WeaponTexture(string key)
    {
        if (key == null) return null;
        if (!weaponTextures.TryGetValue(key, out var texture))
        {
            var art = Resources.Load<Texture2D>("FairyGUI/EngineerWeapons/" + key);
            texture = art == null ? null : new NTexture(art) { destroyMethod = DestroyMethod.None };
            weaponTextures.Add(key, texture);
        }
        return texture;
    }

    void SetWeaponPart(GImage part, string key, float x, float y, float w, float h, float angle) =>
        SetWeaponPart(part, WeaponTexture(key), x, y, w, h, angle);

    static void SetWeaponPart(GImage part, NTexture art, float x, float y, float w, float h, float angle)
    {
        part.texture = art;
        part.SetPivot(.5f, .5f);
        // FairyGUI offsets the position when resizing around a pivot.
        part.SetSize(w, h);
        part.SetXY(x, y);
        part.rotation = angle;
    }

    public void Update(GComponent button, EngineerDefinition engineer, Func<Sprite, NTexture> texture,
        bool fitHitArea = false)
    {
        if (button == null || button.numChildren == 0 || ResourceManager.Instance == null) return;
        if (engineerId != engineer.Id)
        {
            engineerId = engineer.Id;
            reference = null;
            if (image != null) image.texture = null;
            if (fitHitArea && button.GetChild("IdlePreview") is GObject placeholder)
                placeholder.visible = engineer.Id == "mouse_engineer_1";
        }
        string[] keys = engineer.IdlePortraitFrameKeys;
        Sprite first = null;
        foreach (string key in keys)
        {
            first = ResourceManager.Instance.GetSprite(key);
            if (first != null) break;
        }
        if (first == null) first = ResourceManager.Instance.GetSprite(engineer.IconKey);
        if (first == null) return;

        GObject slot = button.GetChildAt(0);
        if (image == null)
        {
            image = new GImage { name = "EngineerIdlePortrait", touchable = false };
            button.AddChild(image);
        }
        if (reference != first)
        {
            reference = first;
            startedAt = Time.unscaledTime;
            Rect bounds = VisibleBounds(first);
            pixelsToUi = slot.height / Mathf.Max(1, bounds.height);
            // One reference point for the whole clip, in Sprite pivot coordinates.
            referenceCenterAndFloor = new Vector2(bounds.center.x - first.pivot.x,
                bounds.yMin - first.pivot.y);
            if (fitHitArea)
            {
                float width = Mathf.Max(slot.width, bounds.width * pixelsToUi);
                button.rootContainer.hitArea = new RectHitTest {
                    rect = new Rect(slot.x + (slot.width - width) * .5f, slot.y, width, slot.height)
                };
            }
        }

        Sprite frame = first;
        if (keys.Length > 0)
        {
            int index = (int)((Time.unscaledTime - startedAt) * Mathf.Max(1, engineer.IdlePortraitFrameRate)) % keys.Length;
            // Keep the last frame if an asynchronous resource is not ready yet.
            Sprite resolved = ResourceManager.Instance.GetSprite(keys[index]);
            if (resolved == null && image.texture != null) return;
            if (resolved != null) frame = resolved;
        }
        Rect region = frame.packed ? frame.textureRect : frame.rect;
        Vector2 trim = frame.packed ? frame.textureRectOffset : Vector2.zero;
        Vector2 pivot = frame.pivot;
        image.texture = frame.packed ? texture(frame) : FullFrame(frame);
        image.SetSize(region.width * pixelsToUi, region.height * pixelsToUi);
        image.SetXY(slot.x + slot.width * .5f +
            (trim.x - pivot.x - referenceCenterAndFloor.x) * pixelsToUi,
            slot.y + slot.height -
            (trim.y + region.height - pivot.y - referenceCenterAndFloor.y) * pixelsToUi);
        slot.visible = false;
        // The authored clips are for FairyGUI preview. Unity supplies the selected
        // engineer's live frames, so it must hide the editor preview composition.
        var preview = button.GetChild("IdlePreview");
        if (preview != null) preview.visible = false;
        var previous = button.GetChild("LivePortrait");
        if (previous != null) previous.visible = false;
    }

    NTexture FullFrame(Sprite sprite)
    {
        if (!fullFrames.TryGetValue(sprite, out var value))
        {
            // textureRect is the tight mesh's UV bounds, which can vary per frame.
            // These unpacked sprite sheets retain the complete cell in Sprite.rect.
            Rect cell = sprite.rect;
            cell.y = sprite.texture.height - cell.yMax;
            value = new NTexture(sprite.texture, cell) { destroyMethod = DestroyMethod.None };
            fullFrames.Add(sprite, value);
        }
        return value;
    }

    public void Dispose()
    {
        foreach (var frame in fullFrames.Values) frame.Dispose();
        fullFrames.Clear();
        foreach (var art in weaponTextures.Values) art?.Dispose();
        weaponTextures.Clear();
        foreach (var art in configurableIcons.Values) art.Dispose();
        configurableIcons.Clear();
    }

    // Only the reference frame is read, once per character change. Imported textures
    // need not be readable, and no source texture or import setting is modified.
    Rect VisibleBounds(Sprite sprite)
    {
        Rect region = sprite.packed ? sprite.textureRect : sprite.rect;
        Vector2 trim = sprite.packed ? sprite.textureRectOffset : Vector2.zero;
        RenderTexture temporary = null;
        Texture2D readback = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            int width = Mathf.Max(1, Mathf.RoundToInt(region.width));
            int height = Mathf.Max(1, Mathf.RoundToInt(region.height));
            temporary = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(sprite.texture, temporary,
                new Vector2(region.width / sprite.texture.width, region.height / sprite.texture.height),
                new Vector2(region.x / sprite.texture.width, region.y / sprite.texture.height));
            RenderTexture.active = temporary;
            readback = new Texture2D(width, height, TextureFormat.RGBA32, false);
            readback.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            Color32[] pixels = readback.GetPixels32();
            int left = width, right = -1, bottom = height, top = -1;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    if (pixels[y * width + x].a > 16)
                    {
                        left = Mathf.Min(left, x); right = Mathf.Max(right, x);
                        bottom = Mathf.Min(bottom, y); top = Mathf.Max(top, y);
                    }
            if (right >= left && top >= bottom)
            {
                return new Rect(trim.x + left, trim.y + bottom, right - left + 1, top - bottom + 1);
            }
        }
        catch (Exception error)
        {
            Debug.LogWarning("[EngineerIdle] Reference bounds unavailable: " + error.Message);
        }
        finally
        {
            RenderTexture.active = previous;
            if (temporary != null) RenderTexture.ReleaseTemporary(temporary);
            if (readback != null) UnityEngine.Object.Destroy(readback);
        }
        return new Rect(trim, region.size);
    }
}
