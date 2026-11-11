using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Local, file-based commands for the already-open Unity 2022 Editor.</summary>
[InitializeOnLoad]
public static class EditorCommandBridge
{
    [Serializable]
    private sealed class Request
    {
        public string id;
        public string command;
        public string path;
    }

    [Serializable]
    private sealed class Response
    {
        public string id;
        public bool success;
        public string message;
        public string editorVersion;
        public string activeScene;
        public bool sceneDirty;
        public bool isPlaying;
        public string[] rootObjects;
    }

    private static readonly string DirectoryPath = Path.GetFullPath(
        Path.Combine(Application.dataPath, "../Temp/CageFightEditorBridge"));
    private static readonly string RequestPath = Path.Combine(DirectoryPath, "request.json");
    private static double _nextPoll;

    static EditorCommandBridge()
    {
        EditorApplication.update += Poll;
    }

    private static void Poll()
    {
        if (EditorApplication.timeSinceStartup < _nextPoll) return;
        _nextPoll = EditorApplication.timeSinceStartup + 0.25;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(RequestPath)) return;

        Request request = null;
        Response response;
        try
        {
            request = JsonUtility.FromJson<Request>(File.ReadAllText(RequestPath));
            if (request == null || !Guid.TryParse(request.id, out _))
                throw new InvalidDataException("Invalid request ID.");
            response = Execute(request);
        }
        catch (Exception ex)
        {
            response = Snapshot(request != null ? request.id : null, false, ex.Message);
            Debug.LogException(ex);
        }

        try
        {
            File.Delete(RequestPath);
            if (request == null || !Guid.TryParse(request.id, out _)) return;
            Directory.CreateDirectory(DirectoryPath);
            string destination = Path.Combine(DirectoryPath, request.id + ".response.json");
            string temporary = destination + ".tmp";
            File.WriteAllText(temporary, JsonUtility.ToJson(response));
            if (File.Exists(destination)) File.Delete(destination);
            File.Move(temporary, destination);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
        }
    }

    private static Response Execute(Request request)
    {
        switch (request.command)
        {
            case "ping":
            case "scene.status":
                return Snapshot(request.id, true, "Editor is ready.");

            case "scene.open":
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    return Snapshot(request.id, false, "Exit Play Mode before opening a scene.");
                if (string.IsNullOrWhiteSpace(request.path))
                    return Snapshot(request.id, false, "Scene path is required.");

                string path = request.path.Replace('\\', '/');
                if (!path.StartsWith("Assets/", StringComparison.Ordinal) ||
                    path.Contains("../") || !path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) ||
                    AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
                    return Snapshot(request.id, false, "Scene asset not found under Assets: " + path);

                Scene current = SceneManager.GetActiveScene();
                if (current.IsValid() && current.isDirty)
                    return Snapshot(request.id, false, "Current scene has unsaved changes: " + current.name);

                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                return Snapshot(request.id, true, "Opened " + path);

            default:
                return Snapshot(request.id, false, "Unsupported command: " + request.command);
        }
    }

    private static Response Snapshot(string id, bool success, string message)
    {
        Scene scene = SceneManager.GetActiveScene();
        GameObject[] roots = scene.IsValid() ? scene.GetRootGameObjects() : new GameObject[0];
        string[] names = new string[roots.Length];
        for (int i = 0; i < roots.Length; i++) names[i] = roots[i].name;
        return new Response
        {
            id = id,
            success = success,
            message = message,
            editorVersion = Application.unityVersion,
            activeScene = scene.IsValid() ? scene.path : string.Empty,
            sceneDirty = scene.IsValid() && scene.isDirty,
            isPlaying = EditorApplication.isPlayingOrWillChangePlaymode,
            rootObjects = names
        };
    }
}
