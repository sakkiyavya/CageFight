using System;
using UnityEditor;
using UnityEngine;

public static class BroomWeaponSetup
{
    public const string EngineerPath = "Assets/RemoteResource/Prefabricated body/Engineer/Broom cat.prefab";
    public const string Folder = "Assets/RemoteResource/EngineerWeapons";
    public const string ProjectilePath = Folder + "/WindBlade.prefab";
    public static void Build()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Sprite body = Import("BroomBody", 1.05f), chimes = Import("BroomChimes", .48f), blade = Import("WindBlade", 1.15f);
        var mat = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat");
        if (!mat) throw new Exception("Missing sprite unlit material");
        var projectile = new GameObject("WindBlade");
        GameObject asset;
        try
        {
            var sprite = projectile.AddComponent<SpriteRenderer>(); sprite.sprite = blade; sprite.sharedMaterial = mat;
            projectile.AddComponent<WindBladeProjectile>();
            asset = PrefabUtility.SaveAsPrefabAsset(projectile, ProjectilePath);
        }
        finally { UnityEngine.Object.DestroyImmediate(projectile); }
        var engineer = PrefabUtility.LoadPrefabContents(EngineerPath);
        try
        {
            var weapon = engineer.GetComponent<HoverBroomWeapon>(); if (!weapon) weapon = engineer.AddComponent<HoverBroomWeapon>();
            var old = engineer.transform.Find("HoverBroomVisual"); if (old) UnityEngine.Object.DestroyImmediate(old.gameObject);
            Transform root = Child("HoverBroomVisual", engineer.transform, new Vector3(-1.05f, 2.55f));
            Transform pivot = Child("Aim", root, Vector3.zero);
            Transform broom = Child("Broom", pivot, Vector3.zero);
            AddSprite(broom, body, mat, 6);
            Transform hanging = Child("ChimesPivot", root, new Vector3(.05f, -.1f));
            AddSprite(Child("Chimes", hanging, new Vector3(0, -.17f)), chimes, mat, 7);
            Transform muzzle = Child("WindOrigin", pivot, new Vector3(.42f, 0));
            Transform charge = Child("ChargeWind", muzzle, new Vector3(.18f, 0));
            charge.localScale = Vector3.one * .45f;
            var glow = AddSprite(charge, blade, mat, 8); glow.enabled = false;
            weapon.visualRoot = root; weapon.barrelPivot = pivot; weapon.barrel = broom;
            weapon.chimes = hanging; weapon.muzzle = muzzle; weapon.flash = glow; weapon.projectilePrefab = asset;
            weapon.followOffset = new Vector2(-1.05f, 2.55f);
            PrefabUtility.SaveAsPrefabAsset(engineer, EngineerPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(engineer); }
        AssetDatabase.SaveAssets(); Debug.Log("[BroomWeapon] Broom cat companion and wind blade saved.");
    }
    static SpriteRenderer AddSprite(Transform node, Sprite sprite, Material material, int order)
    {
        var renderer = node.gameObject.AddComponent<SpriteRenderer>(); renderer.sprite = sprite;
        renderer.sharedMaterial = material; renderer.sortingOrder = order; return renderer;
    }
    static Transform Child(string name, Transform parent, Vector3 offset)
    {
        var node = new GameObject(name).transform; node.SetParent(parent, false); node.localPosition = offset; return node;
    }
    static Sprite Import(string name, float width)
    {
        string path = Folder + "/" + name + ".png";
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!importer) throw new Exception("Missing image " + path);
        importer.GetSourceTextureWidthAndHeight(out int w, out _);
        importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = w / width; importer.alphaIsTransparency = true;
        importer.mipmapEnabled = true; importer.filterMode = FilterMode.Trilinear;
        importer.wrapMode = TextureWrapMode.Clamp; importer.maxTextureSize = 512;
        importer.textureCompression = TextureImporterCompression.Uncompressed; importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}
