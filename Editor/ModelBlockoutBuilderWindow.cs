using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CodexUnityTools
{
    internal enum BlockoutPrimitive { Cube, Cylinder, Plane }

    /// <summary>Creates editable primitive proxies for the visible mesh parts of an imported model.</summary>
    internal sealed class ModelBlockoutBuilderWindow : EditorWindow
    {
        private const string GeneratedRootName = "__Blockout_Map";
        private GameObject model;
        private bool hideSource = true;
        private bool skipTinyParts = true;
        private float minimumPartSize = 0.12f;
        private Vector2 scroll;
        private List<MeshFilter> parts = new();

        [MenuItem("Tools/Codex/Legacy/Model Mesh Proxy Builder")]
        private static void Open() => GetWindow<ModelBlockoutBuilderWindow>("Model Blockout");

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Model → Editable Blockout", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Assign the imported model root (for example Hamila2). The tool creates primitive proxies instead of changing the OBJ asset.", MessageType.Info);
            EditorGUI.BeginChangeCheck();
            model = (GameObject)EditorGUILayout.ObjectField("Model root", model, typeof(GameObject), true);
            if (EditorGUI.EndChangeCheck()) ScanParts();
            hideSource = EditorGUILayout.Toggle("Hide source after build", hideSource);
            skipTinyParts = EditorGUILayout.Toggle("Skip tiny details", skipTinyParts);
            if (skipTinyParts) minimumPartSize = EditorGUILayout.Slider("Minimum part size", minimumPartSize, 0.01f, 2f);

            using (new EditorGUI.DisabledScope(model == null))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Scan model")) ScanParts();
                    if (GUILayout.Button("Build complete map")) BuildAll();
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"Detected parts: {parts.Count}", EditorStyles.boldLabel);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var part in parts)
            {
                if (part == null) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.ObjectField(part.gameObject.name, part, typeof(MeshFilter), true);
                    if (GUILayout.Button("Cube", GUILayout.Width(52))) BuildPart(part, BlockoutPrimitive.Cube);
                    if (GUILayout.Button("Cylinder", GUILayout.Width(64))) BuildPart(part, BlockoutPrimitive.Cylinder);
                    if (GUILayout.Button("Plane", GUILayout.Width(54))) BuildPart(part, BlockoutPrimitive.Plane);
                }
            }
            EditorGUILayout.EndScrollView();

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Show source")) SetSourceVisibility(true);
                if (GUILayout.Button("Hide source")) SetSourceVisibility(false);
                if (GUILayout.Button("Remove generated map")) RemoveGenerated();
            }
        }

        private void OnSelectionChange()
        {
            if (model == null && Selection.activeGameObject != null) model = Selection.activeGameObject;
            Repaint();
        }

        private void ScanParts()
        {
            parts.Clear();
            if (model == null) return;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                parts.Add(filter);
            }
            parts.Sort((a, b) => string.Compare(a.gameObject.name, b.gameObject.name, StringComparison.Ordinal));
        }

        private void BuildAll()
        {
            if (parts.Count == 0) ScanParts();
            if (parts.Count == 0)
            {
                EditorUtility.DisplayDialog("No mesh parts", "No child MeshFilter was found. Expand the imported OBJ in the Hierarchy and assign its instantiated root.", "OK");
                return;
            }

            RemoveGenerated();
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Build model blockout");
            var root = new GameObject(GeneratedRootName);
            Undo.RegisterCreatedObjectUndo(root, "Create blockout root");

            var built = 0;
            foreach (var part in parts)
            {
                if (part == null || !part.gameObject.activeInHierarchy) continue;
                var size = GetWorldSize(part);
                if (skipTinyParts && Mathf.Max(size.x, size.y, size.z) < minimumPartSize) continue;
                BuildPart(part, GuessPrimitive(size), root.transform);
                built++;
            }
            if (hideSource) SetSourceVisibility(false);
            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(root.scene);
            Debug.Log($"Codex Blockout: created {built} editable primitives from {parts.Count} model parts.");
        }

        private void BuildPart(MeshFilter part, BlockoutPrimitive primitive) => BuildPart(part, primitive, GetOrCreateRoot().transform);

        private void BuildPart(MeshFilter part, BlockoutPrimitive primitive, Transform parent)
        {
            if (part == null || part.sharedMesh == null) return;
            var localBounds = part.sharedMesh.bounds;
            var piece = GameObject.CreatePrimitive(ToUnityPrimitive(primitive));
            piece.name = $"{part.gameObject.name}_{primitive}";
            Undo.RegisterCreatedObjectUndo(piece, "Create blockout piece");
            piece.transform.SetParent(parent, true);
            piece.transform.position = part.transform.TransformPoint(localBounds.center);
            piece.transform.rotation = part.transform.rotation;
            var size = GetWorldSize(part);
            piece.transform.localScale = PrimitiveScale(primitive, size);
            var marker = Undo.AddComponent<BlockoutSourceMarker>(piece);
            marker.SourcePart = part.gameObject;
            marker.Primitive = primitive.ToString();
            EditorSceneManager.MarkSceneDirty(piece.scene);
        }

        private GameObject GetOrCreateRoot()
        {
            var existing = GameObject.Find(GeneratedRootName);
            if (existing != null) return existing;
            var root = new GameObject(GeneratedRootName);
            Undo.RegisterCreatedObjectUndo(root, "Create blockout root");
            return root;
        }

        private void RemoveGenerated()
        {
            var existing = GameObject.Find(GeneratedRootName);
            if (existing != null) Undo.DestroyObjectImmediate(existing);
        }

        private void SetSourceVisibility(bool visible)
        {
            if (model == null) return;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true)) renderer.enabled = visible;
            EditorSceneManager.MarkSceneDirty(model.scene);
        }

        private static BlockoutPrimitive GuessPrimitive(Vector3 size)
        {
            var horizontalRatio = Mathf.Max(size.x, size.z) / Mathf.Max(0.001f, Mathf.Min(size.x, size.z));
            if (horizontalRatio < 1.25f && size.y > Mathf.Max(size.x, size.z) * 1.2f) return BlockoutPrimitive.Cylinder;
            if (size.y < Mathf.Min(size.x, size.z) * 0.12f) return BlockoutPrimitive.Plane;
            return BlockoutPrimitive.Cube;
        }

        private static PrimitiveType ToUnityPrimitive(BlockoutPrimitive primitive) => primitive switch
        {
            BlockoutPrimitive.Cylinder => PrimitiveType.Cylinder,
            BlockoutPrimitive.Plane => PrimitiveType.Plane,
            _ => PrimitiveType.Cube
        };

        private static Vector3 PrimitiveScale(BlockoutPrimitive primitive, Vector3 size) => primitive switch
        {
            // Unity's built-in cylinder is 1 unit wide and 2 units high.
            BlockoutPrimitive.Cylinder => new Vector3(size.x, size.y * 0.5f, size.z),
            // Unity's plane is 10x10 units and lies on XZ.
            BlockoutPrimitive.Plane => new Vector3(size.x * 0.1f, 1f, size.z * 0.1f),
            _ => size
        };

        private static Vector3 GetWorldSize(MeshFilter filter)
        {
            var size = filter.sharedMesh.bounds.size;
            var scale = filter.transform.lossyScale;
            return new Vector3(Mathf.Abs(size.x * scale.x), Mathf.Abs(size.y * scale.y), Mathf.Abs(size.z * scale.z));
        }
    }

    [DisallowMultipleComponent]
    public sealed class BlockoutSourceMarker : MonoBehaviour
    {
        [HideInInspector] public GameObject SourcePart;
        [HideInInspector] public string Primitive;
    }
}
