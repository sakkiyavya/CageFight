using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Explicit, repeatable asset setup; never runs on import or changes other engineers.</summary>
public static class RivetWeaponSetup
{
    public const string Folder = "Assets/RemoteResource/EngineerWeapons";
    public const string EngineerPath = "Assets/RemoteResource/Prefabricated body/Engineer/Bababoyi.prefab";
    public const string ProjectilePath = Folder + "/RivetProjectile.prefab";
    // The source sprite includes transparent margins. This width matches the
    // visible barrel-to-body ratio in the menu's trimmed rivet artwork.
    const float BarrelSpriteWidth = 1.028f;

    public static void Build()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Sprite body = Import("Body", .828f);
        Sprite barrel = Import("Barrel", BarrelSpriteWidth);
        Sprite rivet = Import("Rivet", .572f);
        Sprite flash = Import("Flash", .345f);
        var unlit = AssetDatabase.LoadAssetAtPath<Material>(
            "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat");
        if (!unlit) throw new InvalidOperationException("URP Sprite-Unlit material is missing.");
        GameObject projectile = new GameObject("RivetProjectile");
        GameObject projectileAsset;
        try
        {
            var projectileRenderer = projectile.AddComponent<SpriteRenderer>();
            projectileRenderer.sprite = rivet; projectileRenderer.sharedMaterial = unlit;
            projectile.AddComponent<RivetProjectile>();
            projectileAsset = PrefabUtility.SaveAsPrefabAsset(projectile, ProjectilePath);
        }
        finally { UnityEngine.Object.DestroyImmediate(projectile); }
        GameObject engineer = PrefabUtility.LoadPrefabContents(EngineerPath);
        try
        {
            var weapon = engineer.GetComponent<HoverRivetWeapon>();
            if (!weapon) weapon = engineer.AddComponent<HoverRivetWeapon>();
            var previous = engineer.transform.Find("HoverRivetVisual");
            if (previous) UnityEngine.Object.DestroyImmediate(previous.gameObject);
            Transform root = Child("HoverRivetVisual", engineer.transform, new Vector3(-.95f, 2.5f));
            var bodyRenderer = Child("Body", root, Vector3.zero).gameObject.AddComponent<SpriteRenderer>();
            bodyRenderer.sprite = body;
            Transform pivot = Child("BarrelPivot", root, Vector3.zero);
            Transform tube = Child("Barrel", pivot, Vector3.zero);
            tube.gameObject.AddComponent<SpriteRenderer>().sprite = barrel;
            Transform muzzle = Child("Muzzle", tube, Vector3.zero);
            var fire = Child("MuzzleFlash", muzzle, Vector3.zero).gameObject.AddComponent<SpriteRenderer>();
            fire.sprite = flash; fire.enabled = false;
            var ownerSprite = engineer.GetComponent<SpriteRenderer>();
            int order = 5;
            foreach (var renderer in root.GetComponentsInChildren<SpriteRenderer>())
            {
                renderer.sharedMaterial = unlit;
                renderer.sortingLayerID = ownerSprite.sortingLayerID;
                renderer.sortingOrder = ownerSprite.sortingOrder + order++;
            }
            weapon.visualRoot = root; weapon.barrelPivot = pivot; weapon.barrel = tube;
            weapon.muzzle = muzzle; weapon.flash = fire; weapon.projectilePrefab = projectileAsset;
            weapon.followOffset = new Vector2(-.95f, 2.5f);
            ResizeAttachment(weapon);
            PrefabUtility.SaveAsPrefabAsset(engineer, EngineerPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(engineer); }
        AssetDatabase.SaveAssets();
        Debug.Log("[RivetWeapon] Setup complete: four transparent sprites, pooled projectile, mouse engineer attachment.");
    }

    // Apply visual sizing without rebuilding hierarchy or resetting tuned combat parameters.
    public static void ResizeVisuals()
    {
        Import("Body", .828f); Import("Barrel", BarrelSpriteWidth);
        Import("Rivet", .572f); Import("Flash", .345f);
        var engineer = PrefabUtility.LoadPrefabContents(EngineerPath);
        try
        {
            ResizeAttachment(engineer.GetComponent<HoverRivetWeapon>());
            PrefabUtility.SaveAsPrefabAsset(engineer, EngineerPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(engineer); }
        AssetDatabase.SaveAssets();
        Debug.Log("[RivetWeapon] Visual resize saved.");
    }

    static void ResizeAttachment(HoverRivetWeapon weapon)
    {
        if (!weapon || !weapon.barrelPivot || !weapon.barrel || !weapon.muzzle || !weapon.flash)
            throw new InvalidOperationException("The rivet attachment is incomplete.");
        weapon.barrelPivot.localPosition = new Vector3(.18f, .014f);
        weapon.barrel.localPosition = new Vector3(.299f, 0);
        weapon.muzzle.localPosition = new Vector3(.395f, 0);
        weapon.flash.transform.localPosition = new Vector3(.138f, 0);
    }

    static Transform Child(string name, Transform parent, Vector3 position)
    {
        Transform child = new GameObject(name).transform;
        child.SetParent(parent, false); child.localPosition = position; return child;
    }

    static Sprite Import(string name, float width)
    {
        string path = Folder + "/Rivet" + name + ".png";
        if (!File.Exists(path)) throw new FileNotFoundException(path);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!importer) throw new InvalidOperationException("Missing TextureImporter: " + path);
        importer.GetSourceTextureWidthAndHeight(out int w, out _);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = w / width;
        importer.alphaIsTransparency = true;
        // The detailed artwork is strongly minified in the real HUD-sized view.
        // Mips and trilinear filtering prevent the metal highlights from shimmering while hovering.
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Trilinear;
        importer.maxTextureSize = 512;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (!sprite) throw new InvalidOperationException("Sprite import failed: " + path);
        return sprite;
    }
}
