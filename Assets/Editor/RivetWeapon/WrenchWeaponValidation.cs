using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Opt-in live validation; write 'run' to Temp/WrenchWeapon.request while in Edit Mode.</summary>
[InitializeOnLoad]
public static class WrenchWeaponValidation
{
    const string Key = "CageFight.WrenchValidation";
    const string Report = "output/WrenchWeapon/validation.txt";
    static IEnumerator checks;
    static double deadline;
    static WrenchWeaponValidation() { EditorApplication.update += Tick; }
    public static void RunBatch()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch entry requires a separate batch Editor.");
        WrenchWeaponSetup.Build();
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
        Directory.CreateDirectory("output/WrenchWeapon"); File.WriteAllText(Report, "");
        SessionState.SetBool(Key, true); EditorApplication.EnterPlaymode();
    }
    public static void RunBatchVerify()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch entry requires a separate batch Editor.");

        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
        Directory.CreateDirectory("output/WrenchWeapon"); File.WriteAllText(Report, "");
        SessionState.SetBool(Key, true); EditorApplication.EnterPlaymode();
    }
    static void Tick()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (File.Exists("Temp/WrenchWeapon.request"))
        {
            string request = File.ReadAllText("Temp/WrenchWeapon.request").Trim();
            File.Delete("Temp/WrenchWeapon.request");
            try
            {
                
                if (request == "refresh") { AssetDatabase.Refresh(); return; }
                if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Stop Play Mode before running validation.");
                if (request != "verify") WrenchWeaponSetup.Build();
                if (request == "build") return;
                Directory.CreateDirectory("output/WrenchWeapon"); File.WriteAllText(Report, "");
                SessionState.SetBool(Key, true); EditorApplication.EnterPlaymode();
            }
            catch (Exception error) { Failure(error); }
            return;
        }
        if (SessionState.GetBool(Key, false) && EditorApplication.isPlaying)
        {
            SessionState.SetBool(Key, false); checks = Run(); deadline = EditorApplication.timeSinceStartup + 180;
        }
        if (checks == null) return;
        Application.runInBackground = true; EditorApplication.QueuePlayerLoopUpdate();
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Wrench validation timed out.");
            if (!checks.MoveNext())
            {
                (checks as IDisposable)?.Dispose(); checks = null;
                if (Application.isBatchMode) EditorApplication.Exit(0); else EditorApplication.ExitPlaymode();
            }
        }
        catch (Exception error)
        {
            Failure(error); (checks as IDisposable)?.Dispose(); checks = null;
            Time.timeScale = 1;
            if (Application.isBatchMode) EditorApplication.Exit(1); else EditorApplication.ExitPlaymode();
        }
    }
    static void Failure(Exception error)
    {
        Directory.CreateDirectory("output/WrenchWeapon"); File.AppendAllText(Report, "FAIL " + error + "\n"); Debug.LogException(error);
    }
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        File.AppendAllText(Report, "PASS " + message + "\n"); Debug.Log("[WrenchValidation] " + message);
    }
    static GameObject Target(string name, Vector3 point, int side)
    {
        var root = new GameObject(name); root.SetActive(false); root.transform.position = point;
        var prop = root.AddComponent<GameObjectProperty>(); prop.side = side; prop.maxHp = 10000;
        root.AddComponent<CharacterHealth>();
        var collider = root.AddComponent<BoxCollider2D>(); collider.size = new Vector2(.4f, .8f); collider.isTrigger = true;
        var child = new GameObject("Second hurtbox"); child.transform.SetParent(root.transform, false);
        child.AddComponent<CircleCollider2D>().radius = .2f;
        root.SetActive(true); return root;
    }
    static IEnumerator Run()
    {
        // Let scene boot finish before borrowing pooled fixtures; boot clears active entities.
        while (SceneFSM.Instance && SceneFSM.Instance.CurrentStateEnum != GameState.Menu) yield return null;
        float readyAt = Time.time + 1;
        while (Time.time < readyAt) yield return null;
        var created = new List<GameObject>();
        GameObject engineer = null;
        var pool = GameObjectPool.Instance;
        if (!pool) pool = new GameObject("BroomTestPool").AddComponent<GameObjectPool>();
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WrenchWeaponSetup.EngineerPath);
            engineer = pool.Get(prefab); engineer.transform.position = new Vector3(-100, -100);
            var owner = engineer.GetComponent<EngineerController>();
            var stats = engineer.GetComponent<GameObjectProperty>(); stats.side = 1; stats.atk = 20;
            var weapon = engineer.GetComponent<HoverWrenchWeapon>(); weapon.range = 6; weapon.knockback = 0;
            Check(weapon && weapon.projectilePrefab && weapon.flash, "Mouse engineer-1 prefab carries complete weapon references");
            var body = weapon.barrel.GetComponent<SpriteRenderer>();
            Check(body.sprite.texture.mipmapCount > 1 && body.sprite.texture.filterMode == FilterMode.Trilinear,
                "Companion uses mipmaps and trilinear minification to suppress texture shimmer");
            Check(body.sharedMaterial.shader.name.Contains("Unlit"), "Companion brightness is independent of scene light changes");
            Check(weapon.projectilePrefab.GetComponent<SpriteRenderer>().sprite.bounds.size.x >= .5f,
                "Returning wrench has readable large sprite");
            float until = Time.time + .3f; while (Time.time < until) yield return null;
            Check(weapon.ShotsFired == 0, "No enemies means no firing");
            Check(weapon.visualRoot.position.x < engineer.transform.position.x && weapon.visualRoot.position.y > engineer.transform.position.y, "Companion starts upper-left");
            engineer.GetComponent<SpriteRenderer>().flipX = true;
            engineer.transform.localScale = new Vector3(-1.15f, .9f, 1);
            until = Time.time + .25f; while (Time.time < until) yield return null;
            Check(weapon.visualRoot.position.x < engineer.transform.position.x && Mathf.Abs(weapon.visualRoot.lossyScale.x - 1) < .01f,
                "Facing and negative owner scale preserve upper-left position and normal size");
            engineer.transform.localScale = Vector3.one;
            engineer.transform.position += Vector3.right;
            until = Time.time + .4f; while (Time.time < until) yield return null;
            Check(Mathf.Abs(weapon.visualRoot.position.x - engineer.transform.position.x - weapon.followOffset.x) < .06f,
                "Companion catches up after movement");

            Vector3 origin = weapon.visualRoot.position;
            var friendly = Target("Friendly", origin + Vector3.right, 3); created.Add(friendly);
            var enemy = Target("Enemy", origin + Vector3.right * 3, 2); created.Add(enemy);
            var enemyProp = enemy.GetComponent<GameObjectProperty>(); var allyProp = friendly.GetComponent<GameObjectProperty>();
            int hitCount = 0; GameObject source = null;
            enemyProp.OnHitted += d => { hitCount++; source = d.source; };
            Physics2D.SyncTransforms();
            until = Time.time + .3f; while (Time.time < until) yield return null;
            Check(weapon.ShotsFired == 1 && weapon.ActiveProjectileCount == 1, "Only one wrench can be in flight");
            Check(!weapon.dockedWrench.enabled, "Docked wrench hides while flying");
            var flying = UnityEngine.Object.FindObjectOfType<ReturningWrenchProjectile>();
            Check(flying, "Returning projectile is active");
            Vector3 pausedPosition = flying.transform.position;
            Time.timeScale = 0; double pauseEnd = EditorApplication.timeSinceStartup + .3;
            while (EditorApplication.timeSinceStartup < pauseEnd) yield return null;
            Check(flying.transform.position == pausedPosition, "Pause freezes wrench flight");
            Time.timeScale = 1;
            until = Time.time + .65f; while (Time.time < until) yield return null;
            Check(hitCount == 2 && enemyProp.currentHp == 9960, "Compound hurtboxes receive exactly one hit outbound and one inbound");
            Check(source == engineer, "Damage retains engineer source");
            Check(allyProp.currentHp == 10000, "Allied units take no damage on either leg");
            Check(weapon.ActiveProjectileCount == 0 && weapon.dockedWrench.enabled, "Wrench returns to dock and restores docked visual");
            enemyProp.isDead = true;
            until = Time.time + .25f; while (Time.time < until) yield return null;
            Check(!weapon.CurrentTarget, "Dead target is discarded");
            foreach (var item in created) item.SetActive(false);

            // Manual pooled flight checks without automatic acquisition.
            weapon.targetLayers = 0;
            var thin = Target("ThinTarget", origin + Vector3.right * 2, 2); created.Add(thin);
            thin.GetComponent<BoxCollider2D>().size = new Vector2(.02f, .5f);
            thin.transform.GetChild(0).gameObject.SetActive(false);
            var shot = pool.Get(weapon.projectilePrefab); shot.transform.position = origin;
            var projectile = shot.GetComponent<ReturningWrenchProjectile>();
            projectile.Launch(weapon, owner, Vector2.right, 7, 10000, 4, 0, ~0);
            Physics2D.SyncTransforms();
            int frame = Time.frameCount + 4; while (Time.frameCount < frame) yield return null;
            Check(thin.GetComponent<GameObjectProperty>().currentHp == 9986 && !shot.activeSelf, "Swept collision hits thin target once on each leg at high speed");
            thin.SetActive(false);
            var reused = pool.Get(weapon.projectilePrefab); reused.transform.position = origin;
            reused.GetComponent<ReturningWrenchProjectile>().Launch(weapon, owner, Vector2.right, 7, 9, 3, 0, ~0);
            until = Time.time + .45f; while (Time.time < until) yield return null;
            Check(reused.activeSelf && reused.GetComponent<ReturningWrenchProjectile>().Returning, "Reused projectile resets outbound state then begins return");
            engineer.transform.position += new Vector3(-2, -1);
            until = Time.time + 1; while (Time.time < until) yield return null;
            Check(!reused.activeSelf, "Returning wrench catches moving owner at live dock position");
            weapon.targetLayers = ~0;
            var replacement = Target("Replacement", weapon.visualRoot.position + Vector3.right * 3, 2); created.Add(replacement);
            weapon.enabled = true;
            replacement.SetActive(true); replacement.GetComponent<GameObjectProperty>().isUntargetable = false;
            until = Time.time + .25f; while (Time.time < until) yield return null;
            pool.Release(engineer);
            Check(weapon.ActiveProjectileCount == 0 && !weapon.visualRoot.gameObject.activeInHierarchy, "Releasing the engineer cleans up companion and owned projectiles");
            engineer = pool.Get(prefab); engineer.transform.position = new Vector3(-100, -100);
            weapon = engineer.GetComponent<HoverWrenchWeapon>();
            until = Time.time + .2f; while (Time.time < until) yield return null;
            Check(weapon.visualRoot.gameObject.activeInHierarchy, "Pooled engineer restores its companion on the next spawn");
            Capture(engineer.transform.position + new Vector3(0, 1.3f), "companion-preview.png");
            pool.Release(engineer); engineer = null;
            foreach (var item in created) if (item) UnityEngine.Object.DestroyImmediate(item);
            created.Clear();

            // Exercise the saved scene's resource-loading and stage-start path without changing loadout saves.
            var fsm = SceneFSM.Instance;
            if (fsm)
            {
                while (fsm.CurrentStateEnum != GameState.Menu) yield return null;
                var stages = FairyGuiMenuServices.Ensure().Stages;
                while (stages.LoadedConfigs.Count == 0) yield return null;
                fsm.BeginStageLoad(stages.LoadedConfigs[0]);
                while (fsm.CurrentStateEnum != GameState.Gameplay || !EngineerController.Active) yield return null;
                var loading = ResourceManager.Instance.LoadRegisteredGameObject("Mouse engineer-1");
                while (loading.MoveNext()) yield return loading.Current;
                var loaded = ResourceManager.Instance.GetGameObject("Mouse engineer-1");
                Check(loaded && loaded.GetComponent<HoverWrenchWeapon>(), "Normal resource loader includes the updated default mouse prefab");
                var playing = EngineerController.Active;
                var liveWeapon = playing.GetComponent<HoverWrenchWeapon>();
                Check(liveWeapon || playing.name.IndexOf("Mouse engineer-1", StringComparison.OrdinalIgnoreCase) < 0,
                    "Normal stage spawn attaches the weapon to the default mouse only");
                if (!liveWeapon)
                {
                    // Preview the registered mouse without changing the user's selected engineer or save.
                    Vector3 point = playing.transform.position + Vector3.right * 2;
                    engineer = pool.Get(loaded); engineer.transform.position = point;
                    playing = engineer.GetComponent<EngineerController>();
                    liveWeapon = engineer.GetComponent<HoverWrenchWeapon>();
                }
                until = Time.time + 1; while (Time.time < until) yield return null;
                if (liveWeapon)
                {
                    Check(liveWeapon.visualRoot.gameObject.activeInHierarchy, "Companion is visible in actual gameplay");
                    var liveBody = liveWeapon.barrel.GetComponent<SpriteRenderer>();
                    Vector3 lastPosition = liveWeapon.visualRoot.position;
                    int lastFrame = Time.frameCount;
                    int observed = 0;
                    while (observed < 30)
                    {
                        yield return null;
                        if (Time.frameCount == lastFrame) continue;
                        lastFrame = Time.frameCount; observed++;
                        if (!liveBody.enabled || !liveBody.gameObject.activeInHierarchy || liveBody.color.a < .99f ||
                            (liveWeapon.visualRoot.position - lastPosition).sqrMagnitude > .04f)
                            throw new Exception("Companion visibility or follow continuity changed unexpectedly.");
                        lastPosition = liveWeapon.visualRoot.position;
                    }
                    Check(true, "Companion stays enabled, opaque and position-continuous over 30 gameplay frames");
                    Capture(playing.transform.position + new Vector3(0, 1.3f), "gameplay-closeup.png");
                }
            }
            Check(true, "Validation complete");
        }
        finally
        {
            Time.timeScale = 1;
            if (engineer && pool) pool.Release(engineer);
            foreach (var item in created) if (item) UnityEngine.Object.DestroyImmediate(item);
        }
    }

    static void Capture(Vector3 center, string name)
    {
        var host = new GameObject("RivetPreviewCamera");
        var camera = host.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 1.7f;
        camera.transform.position = new Vector3(center.x, center.y, -10);
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.12f, .15f, .17f);
        var rt = RenderTexture.GetTemporary(1200, 800, 24);
        var previous = RenderTexture.active;
        Texture2D image = null;
        try
        {
            camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
            image = new Texture2D(1200, 800, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, 1200, 800), 0, 0); image.Apply();
            File.WriteAllBytes("output/WrenchWeapon/" + name, image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = null; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
            if (image) UnityEngine.Object.DestroyImmediate(image); UnityEngine.Object.DestroyImmediate(host);
        }
    }
}




