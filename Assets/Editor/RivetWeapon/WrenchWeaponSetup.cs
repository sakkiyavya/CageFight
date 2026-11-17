using System;
using UnityEditor;
using UnityEngine;

public static class WrenchWeaponSetup
{
    public const string EngineerPath = "Assets/RemoteResource/Prefabricated body/Engineer/Mouse engineer-1.prefab";
    public const string Folder = "Assets/RemoteResource/EngineerWeapons";
    public const string ProjectilePath = Folder + "/ReturningWrench.prefab";
    public static void Build()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Sprite body = Import("MagnetBody", 1.05f), blade = Import("ReturningWrench", .85f);
        var mat = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat");
        if (!mat) throw new Exception("Missing sprite unlit material");
        var projectile = new GameObject("ReturningWrench");
        GameObject asset;
        try
        {
            var sprite = projectile.AddComponent<SpriteRenderer>(); sprite.sprite = blade; sprite.sharedMaterial = mat;
            projectile.AddComponent<ReturningWrenchProjectile>();
            asset = PrefabUtility.SaveAsPrefabAsset(projectile, ProjectilePath);
        }
        finally { UnityEngine.Object.DestroyImmediate(projectile); }
        var engineer = PrefabUtility.LoadPrefabContents(EngineerPath);
        try
        {
            var weapon = engineer.GetComponent<HoverWrenchWeapon>(); if (!weapon) weapon = engineer.AddComponent<HoverWrenchWeapon>();
            var old = engineer.transform.Find("HoverWrenchVisual"); if (old) UnityEngine.Object.DestroyImmediate(old.gameObject);
            Transform root = Child("HoverWrenchVisual", engineer.transform, new Vector3(-.95f, 2.5f));
            Transform pivot = Child("Aim", root, Vector3.zero);
            Transform broom = Child("MagnetBody", pivot, Vector3.zero);
            AddSprite(broom, body, mat, 6);
            Transform hanging = Child("DockedWrench", pivot, new Vector3(.4f, 0));
            hanging.localRotation = Quaternion.Euler(0, 0, 90); var docked = AddSprite(hanging, blade, mat, 7);
            Transform muzzle = Child("WrenchDock", pivot, new Vector3(.42f, 0));
            Transform charge = Child("ChargeGlow", hanging, Vector3.zero);
            charge.localScale = Vector3.one * 1.08f;
            var glow = AddSprite(charge, blade, mat, 8); glow.enabled = false;
            weapon.visualRoot = root; weapon.barrelPivot = pivot; weapon.barrel = broom;
            weapon.dockedWrench = docked; weapon.muzzle = muzzle; weapon.flash = glow; weapon.projectilePrefab = asset;
            weapon.followOffset = new Vector2(-.95f, 2.5f);
            PrefabUtility.SaveAsPrefabAsset(engineer, EngineerPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(engineer); }
        AssetDatabase.SaveAssets(); Debug.Log("[WrenchWeapon] Mouse engineer magnetic companion and returning wrench saved.");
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


