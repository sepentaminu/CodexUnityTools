using UnityEditor;
using UnityEngine;

namespace CodexUnityTools
{
    internal sealed class CodexBridgeWindow : EditorWindow
    {
        [MenuItem("Tools/Codex/Bridge")]
        private static void Open() => GetWindow<CodexBridgeWindow>("Codex Bridge");

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Codex local editor bridge", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("The bridge listens only on this Mac (127.0.0.1). Keep Unity open while using it.", MessageType.Info);
            CodexBridgeSettings.Port = EditorGUILayout.IntField("Port", CodexBridgeSettings.Port);
            EditorGUILayout.LabelField("Address", $"http://127.0.0.1:{CodexBridgeSettings.Port}/");
            EditorGUILayout.LabelField("Session token", CodexBridgeSettings.Token, EditorStyles.wordWrappedLabel);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Status", CodexEditorBridge.IsRunning ? "Running" : "Stopped");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Start")) CodexEditorBridge.Start();
                if (GUILayout.Button("Stop")) CodexEditorBridge.Stop();
                if (GUILayout.Button("New token")) { CodexBridgeSettings.RegenerateToken(); Repaint(); }
            }
            EditorGUILayout.HelpBox("Treat the token as a local password. Do not expose this port or token to a network.", MessageType.Warning);
        }
    }
}
