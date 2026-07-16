using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CodexUnityTools
{
    [Serializable] internal sealed class BridgeRequest { public string token; public string command; public string name; public string parent; }
    [Serializable] internal sealed class BridgeResponse { public bool ok; public string error; public string data; }

    [InitializeOnLoad]
    internal static class CodexEditorBridge
    {
        private static readonly ConcurrentQueue<Action> MainThread = new();
        private static HttpListener listener;
        private static Thread worker;
        private static volatile bool running;
        internal static bool IsRunning => running;

        static CodexEditorBridge() { EditorApplication.update += DrainQueue; }

        [MenuItem("Tools/Codex/Start Bridge")]
        internal static void Start()
        {
            if (running) return;
            try
            {
                listener = new HttpListener();
                listener.Prefixes.Add($"http://127.0.0.1:{CodexBridgeSettings.Port}/");
                listener.Start();
                running = true;
                worker = new Thread(Listen) { IsBackground = true, Name = "Codex Unity Bridge" };
                worker.Start();
                Debug.Log($"Codex bridge started on 127.0.0.1:{CodexBridgeSettings.Port}");
            }
            catch (Exception ex) { Debug.LogError($"Could not start Codex bridge: {ex.Message}"); Stop(); }
        }

        [MenuItem("Tools/Codex/Stop Bridge")]
        internal static void Stop()
        {
            running = false;
            try { listener?.Stop(); listener?.Close(); } catch { }
            listener = null;
        }

        private static void Listen()
        {
            while (running)
            {
                try { Handle(listener.GetContext()); }
                catch (HttpListenerException) when (!running) { }
                catch (Exception ex) { Debug.LogWarning($"Codex bridge request failed: {ex.Message}"); }
            }
        }

        private static void Handle(HttpListenerContext context)
        {
            var response = new BridgeResponse();
            try
            {
                if (context.Request.HttpMethod != "POST") throw new InvalidOperationException("Use POST.");
                using var reader = new StreamReader(context.Request.InputStream, context.Request.ContentEncoding);
                var request = JsonUtility.FromJson<BridgeRequest>(reader.ReadToEnd());
                if (request == null || request.token != CodexBridgeSettings.Token) throw new UnauthorizedAccessException("Invalid token.");
                var done = new ManualResetEventSlim(false);
                MainThread.Enqueue(() => { try { response.data = Execute(request); response.ok = true; } catch (Exception e) { response.error = e.Message; } finally { done.Set(); } });
                if (!done.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Unity did not process the request.");
            }
            catch (Exception ex) { response.ok = false; response.error = ex.Message; }
            var bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(response));
            context.Response.ContentType = "application/json";
            context.Response.StatusCode = response.ok ? 200 : 400;
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            context.Response.Close();
        }

        private static void DrainQueue() { while (MainThread.TryDequeue(out var action)) action(); }

        private static string Execute(BridgeRequest request)
        {
            switch (request.command)
            {
                case "status": return $"{{\"project\":\"{Escape(Application.productName)}\",\"scene\":\"{Escape(SceneManager.GetActiveScene().path)}\",\"unity\":\"{Application.unityVersion}\"}}";
                case "create_game_object":
                    var go = new GameObject(string.IsNullOrWhiteSpace(request.name) ? "GameObject" : request.name);
                    if (!string.IsNullOrWhiteSpace(request.parent))
                    {
                        var parent = GameObject.Find(request.parent);
                        if (parent == null) throw new InvalidOperationException("Parent was not found.");
                        go.transform.SetParent(parent.transform, false);
                    }
                    Undo.RegisterCreatedObjectUndo(go, "Codex create GameObject");
                    Selection.activeGameObject = go;
                    EditorSceneManager.MarkSceneDirty(go.scene);
                    return $"{{\"name\":\"{Escape(go.name)}\"}}";
                case "save_scene": EditorSceneManager.SaveOpenScenes(); return "{}";
                default: throw new InvalidOperationException("Unsupported command.");
            }
        }

        private static string Escape(string value) => (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
