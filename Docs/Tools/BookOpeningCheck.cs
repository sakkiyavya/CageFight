// Compile alongside FairyGuiBookArt.cs. Control completion, clock and HUD disposal without a network.
using System;
using System.Collections.Generic;
using System.Reflection;
using FairyGUI;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace UnityEngine
{
    public struct Vector2
    {
        public static Vector2 operator -(Vector2 a, Vector2 b) => a;
        public static Vector2 operator *(Vector2 a, float b) => a;
    }
    public class Texture2D
    {
        public string name;
        public static implicit operator bool(Texture2D item) => item != null;
    }
    public enum RuntimeInitializeLoadType { SubsystemRegistration }
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType _) { }
    }
    public static class Time { public static float unscaledTime; }
    public enum KeyCode { Escape }
    public static class Input
    {
        public static bool Escape;
        public static bool GetKeyDown(KeyCode _) => Escape;
    }
    public static class Debug { public static void LogWarning(string message) { } }
    public struct Color32 { public Color32(byte r, byte g, byte b, byte a) { } }
}

namespace UnityEngine.ResourceManagement.AsyncOperations
{
    public enum AsyncOperationStatus { None, Succeeded, Failed }
    public struct AsyncOperationHandle<T>
    {
        public class Record
        {
            public bool Done, Valid = true;
            public AsyncOperationStatus State;
            public T Value;
        }
        public Record Instance;
        public bool IsValid() => Instance != null && Instance.Valid;
        public bool IsDone => Instance.Done;
        public T Result => Instance.Value;
        public AsyncOperationStatus Status => Instance.State;
        public Exception OperationException => null;
    }
}

namespace UnityEngine.AddressableAssets
{
    public static class Addressables
    {
        public static int Requests, Releases;
        public static object Last;
        public static AsyncOperationHandle<IList<T>> LoadAssetsAsync<T>(string key, Action<T> callback, bool release)
        {
            if (key != "book_theatre") throw new Exception("Wrong label");
            Requests++;
            var record = new AsyncOperationHandle<IList<T>>.Record();
            Last = record;
            return new AsyncOperationHandle<IList<T>> { Instance = record };
        }
        public static void Release<T>(AsyncOperationHandle<T> handle)
        {
            if (!handle.IsValid()) throw new Exception("Double release");
            Releases++;
            handle.Instance.Valid = false;
        }
    }
}

namespace FairyGUI
{
    public class GObject
    {
        public Vector2 xy, size;
        public string name;
        public bool touchable;
        public void SetSize(int width, int height) { }
    }
    public class GLoader : GObject { public NTexture texture; }
    public class GImage : GObject { public NTexture texture; }
    public class GComponent : GObject
    {
        public bool opaque;
        public int sortingOrder;
        public List<Action> onClick = new List<Action>();
        public List<GObject> children = new List<GObject>();
        public GObject GetChildAt(int index) => children[index];
        public void AddChild(GObject child) => children.Add(child);
        public void Dispose() => GRoot.inst.children.Remove(this);
    }
    public class GRoot : GComponent { public static GRoot inst = new GRoot(); }
    public class GGraph : GObject { public void DrawRect(int w, int h, int stroke, Color32 edge, Color32 fill) { } }
    public enum AutoSizeType { Shrink }
    public enum AlignType { Center }
    public enum VertAlignType { Middle }
    public class GTextField : GObject
    {
        public bool singleLine;
        public string text;
        public AutoSizeType autoSize;
        public AlignType align;
        public VertAlignType verticalAlign;
        public struct Format { public string font; public int size; public Color32 color; }
        public Format textFormat;
    }
    public enum DestroyMethod { None }
    public class NTexture
    {
        public DestroyMethod destroyMethod;
        public string name;
        public NTexture(Texture2D t) => name = t.name;
        public void Dispose() { }
    }
}

public static class FairyGuiPackageLoader
{
    public static bool Panels, Stage;
    public static bool EnsureReady(string key) => key == "MenuPanels" ? Panels : Stage;
}

static class BookOpeningCheck
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("FAIL " + message);
        Console.WriteLine("PASS " + message);
    }

    static void Complete(bool success = true, bool valid = true)
    {
        var op = (AsyncOperationHandle<IList<Texture2D>>.Record)Addressables.Last;
        op.State = success ? AsyncOperationStatus.Succeeded : AsyncOperationStatus.Failed;
        op.Done = true;
        op.Value = new List<Texture2D>();
        foreach (var name in new[] { "Tome", "Cover", "Bookmark", "BookmarkSelected", "Floor", "Nameplate" })
            if (valid || name != "Floor") op.Value.Add(new Texture2D { name = name });
    }

    static void Reset() => typeof(FairyGuiBookArt).GetMethod("Reset",
        BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);

    static void Main()
    {
        int hits = 0;
        Action open = () => hits++;
        var menu = new FairyGuiBookArt.Opening();
        var battle = new FairyGuiBookArt.Opening();
        menu.Tick();
        Check(!menu.Active && hits == 0 && Addressables.Requests == 0, "no startup load");
        menu.Begin(open);
        menu.Begin(open);
        menu.Tick();
        Check(menu.Active && Addressables.Requests == 1 && GRoot.inst.children.Count == 1, "one request per open");
        ((GComponent)GRoot.inst.GetChildAt(0)).onClick[0]();
        Complete();
        menu.Tick();
        Check(!menu.Active && hits == 0 && Addressables.Releases == 1 && GRoot.inst.children.Count == 0, "late success ignored after cancel");
        menu.Begin(open);
        Complete(false);
        menu.Tick();
        Check(menu.Active && hits == 0 && Addressables.Releases == 2, "failed load shows feedback");
        Time.unscaledTime += 3;
        menu.Tick();
        Check(!menu.Active, "feedback timeout clears overlay");
        menu.Begin(open);
        Complete(valid: false);
        menu.Tick();
        menu.Cancel();
        Check(hits == 0 && FairyGuiBookArt.Load("Tome") == null && Addressables.Releases == 3, "partial result discarded");
        menu.Begin(open);
        Time.unscaledTime += 31;
        menu.Tick();
        menu.Cancel();
        Check(Addressables.Releases == 4 && hits == 0, "timeout releases pending request");
        menu.Begin(open);
        Complete();
        menu.Tick();
        Check(hits == 1 && !menu.Active && FairyGuiBookArt.Load("Cover").name == "Cover" &&
              FairyGuiBookArt.Load("Tome").name == "Tome", "retry opens once");
        menu.Begin(open);
        Check(hits == 2 && Addressables.Requests == 5 && Addressables.Releases == 4, "warm open reuses handle");
        battle.Begin(open, true);
        Check(hits == 2 && battle.Active && Addressables.Requests == 5, "battle shares textures and waits for panels");
        FairyGuiPackageLoader.Panels = true;
        battle.Tick();
        Check(hits == 2 && battle.Active, "wait for stage resources");
        FairyGuiPackageLoader.Stage = true;
        battle.Tick();
        Check(hits == 3 && !battle.Active, "battle opens once");
        Reset();
        Check(Addressables.Releases == 5 && FairyGuiBookArt.Load("Cover") == null, "reset releases cache");
        battle.Begin(open, true);
        Input.Escape = true;
        battle.Tick();
        Input.Escape = false;
        Complete();
        battle.Tick();
        Check(hits == 3 && Addressables.Releases == 6 && GRoot.inst.children.Count == 0, "escape aborts pending open");
        battle.Begin(open, true);
        battle.Cancel();
        Complete();
        battle.Tick();
        Check(hits == 3 && Addressables.Releases == 7 && GRoot.inst.children.Count == 0, "disposed HUD cannot open a book");
        battle.Begin(open, true);
        Complete();
        battle.Tick();
        Check(hits == 4 && !battle.Active && Addressables.Requests == 8, "battle first access succeeds");
        Reset();
    }
}
