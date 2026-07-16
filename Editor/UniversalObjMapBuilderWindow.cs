using System;
using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace CodexUnityTools
{
    internal enum UniversalMapTool
    {
        Inspect,
        Wall,
        FloorRectangle,
        CircularAtrium,
        Column,
        Stairs,
        DoorOpening
    }

    internal enum ModelUpAxis
    {
        Auto,
        Y,
        Z,
        X
    }

    /// <summary>
    /// Model-independent architectural tracing tools. Imported models are references only;
    /// generated geometry is clean, editable Unity geometry suitable for NavMesh baking.
    /// </summary>
    internal sealed class UniversalObjMapBuilderWindow : EditorWindow
    {
        private const string RootName = "Universal_OBJ_Map";
        private const string MaterialFolder = "Assets/CodexGenerated/UniversalOBJMaterials";

        private GameObject referenceModel;
        private UniversalMapTool activeTool = UniversalMapTool.Inspect;
        private float floorY;
        private float gridSize = .25f;
        private float wallHeight = 3f;
        private float wallThickness = .22f;
        private float floorThickness = .16f;
        private float doorWidth = 1.4f;
        private float doorHeight = 2.2f;
        private float columnDiameter = .6f;
        private float stairWidth = 2f;
        private float stepHeight = .17f;
        private float atriumInnerRadius = 4.8f;
        private float atriumOuterRadius = 14f;
        private int atriumSegments = 48;
        private bool snapToGrid = true;
        private bool showReference = true;
        private bool hideReferenceAfterAutoBuild = true;
        private float reconstructionCellSize = .5f;
        private float wallMergeGap = .18f;
        private float minimumWallLength = .5f;
        private ModelUpAxis modelUpAxis = ModelUpAxis.Auto;
        private ModelUpAxis detectedUpAxis = ModelUpAxis.Y;
        private Quaternion reconstructionRotation = Quaternion.identity;
        private Vector3 reconstructionOrigin;
        private bool showAdvanced;
        private Vector3? firstPoint;
        private Bounds referenceBounds;
        private bool hasReferenceBounds;
        private Vector2 scroll;

        [MenuItem("Tools/Codex/Universal OBJ Map Builder")]
        private static void Open() => GetWindow<UniversalObjMapBuilderWindow>("Universal OBJ Map");

        [MenuItem("Tools/Codex/Fix and Rebuild Universal NavMesh")]
        private static void FixAndRebuildUniversalNavMesh()
        {
            var root = GameObject.Find(RootName);
            if (root == null)
            {
                EditorUtility.DisplayDialog("Map not found", "Universal_OBJ_Map does not exist in the current scene.", "OK");
                return;
            }
            NormalizeRootTransform(root);
            ConfigureAndBuildNavMesh(root);
            Selection.activeGameObject = root;
            MarkDirty(root);
        }

        [MenuItem("Tools/Codex/Quick Rebuild Universal Map _F8")]
        private static void QuickRebuildUniversalMap()
        {
            var generatedRoot = GameObject.Find(RootName);
            var selected = Selection.activeGameObject;
            var selectedRoot = selected != null ? selected.transform.root.gameObject : null;
            var selectedIsReference = selectedRoot != null && selectedRoot != generatedRoot &&
                                      selectedRoot.GetComponentInChildren<MeshFilter>(true) != null;

            var source = selectedIsReference
                ? selectedRoot
                : FindObjectsByType<MeshFilter>(FindObjectsInactive.Include)
                    .Where(filter => filter.sharedMesh != null &&
                                     filter.transform.root.gameObject != generatedRoot)
                    .GroupBy(filter => filter.transform.root.gameObject)
                    .OrderByDescending(group => group.Sum(filter => (long)filter.sharedMesh.vertexCount))
                    .Select(group => group.Key)
                    .FirstOrDefault();

            if (source == null)
            {
                EditorUtility.DisplayDialog("Reference model not found", "Put an imported OBJ/FBX instance in the scene and try again.", "OK");
                return;
            }

            var window = GetWindow<UniversalObjMapBuilderWindow>("Universal OBJ Map");
            window.referenceModel = source;
            window.modelUpAxis = ModelUpAxis.Auto;
            window.AnalyzeReference();
            window.AutoBuildFromReference();
            EditorSceneManager.SaveOpenScenes();
            Debug.Log($"Codex Universal OBJ Map: quick rebuild used '{source.name}' as the reference model.");
        }

        private void OnEnable()
        {
            minSize = new Vector2(420f, 620f);
            SceneView.duringSceneGui += OnSceneGUI;
        }
        private void OnDisable() => SceneView.duringSceneGui -= OnSceneGUI;

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            DrawHeader();
            DrawReferenceSection();
            DrawToolSection();
            DrawSettingsSection();
            DrawNavigationSection();
            EditorGUILayout.EndScrollView();
        }

        private void DrawHeader()
        {
            EditorGUILayout.LabelField("Universal OBJ Map Builder", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Works with any imported OBJ/FBX as a visual reference. Trace clean floors, walls, openings, columns and stairs in Scene view, then bake a NavMesh.",
                MessageType.Info);
        }

        private void DrawReferenceSection()
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("1. Reference model", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            referenceModel = (GameObject)EditorGUILayout.ObjectField("Scene model", referenceModel, typeof(GameObject), true);
            if (EditorGUI.EndChangeCheck()) AnalyzeReference();

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Use selected object"))
                {
                    var selected = Selection.activeGameObject;
                    if (selected != null && selected.name != RootName)
                    {
                        referenceModel = selected;
                        AnalyzeReference();
                    }
                }
                using (new EditorGUI.DisabledScope(referenceModel == null))
                {
                    if (GUILayout.Button("Analyze bounds")) AnalyzeReference();
                    if (GUILayout.Button("Use model floor Y"))
                    {
                        AnalyzeReference();
                        if (hasReferenceBounds) floorY = referenceBounds.min.y;
                    }
                }
                if (GUILayout.Button("Frame model") && referenceModel != null)
                {
                    Selection.activeGameObject = referenceModel;
                    SceneView.lastActiveSceneView?.FrameSelected();
                }
            }

            if (hasReferenceBounds)
            {
                EditorGUILayout.LabelField("World size (metres)", FormatVector(referenceBounds.size));
                EditorGUILayout.LabelField("World centre", FormatVector(referenceBounds.center));
                EditorGUILayout.LabelField("Detected up axis", detectedUpAxis.ToString());
            }

            EditorGUI.BeginChangeCheck();
            modelUpAxis = (ModelUpAxis)EditorGUILayout.EnumPopup("Model up axis", modelUpAxis);
            if (EditorGUI.EndChangeCheck()) AnalyzeReference();

            EditorGUI.BeginChangeCheck();
            showReference = EditorGUILayout.Toggle("Show reference model", showReference);
            if (EditorGUI.EndChangeCheck()) SetReferenceVisibility(showReference);

            hideReferenceAfterAutoBuild = EditorGUILayout.Toggle("Hide reference after auto build", hideReferenceAfterAutoBuild);
            var old = GUI.backgroundColor;
            GUI.backgroundColor = new Color(.25f, .78f, .68f);
            using (new EditorGUI.DisabledScope(referenceModel == null))
            {
                if (GUILayout.Button("AUTO REBUILD WITH PRIMITIVES", GUILayout.Height(34f))) AutoBuildFromReference();
            }
            GUI.backgroundColor = old;
        }

        private void DrawToolSection()
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("2. Draw in Scene view", EditorStyles.boldLabel);
            activeTool = (UniversalMapTool)GUILayout.SelectionGrid(
                (int)activeTool,
                new[] { "Inspect", "Wall", "Floor", "Atrium", "Column", "Stairs", "Door" },
                4);
            EditorGUILayout.HelpBox(ToolHelp(activeTool), MessageType.None);

            if (firstPoint.HasValue)
            {
                EditorGUILayout.LabelField("First point", FormatVector(firstPoint.Value));
                if (GUILayout.Button("Cancel current drawing")) CancelDrawing();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Select generated root")) Selection.activeGameObject = GetOrCreateRoot();
                if (GUILayout.Button("Save scene")) EditorSceneManager.SaveOpenScenes();
            }
        }

        private void DrawSettingsSection()
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("3. Dimensions", EditorStyles.boldLabel);
            floorY = EditorGUILayout.FloatField("Floor Y", floorY);
            snapToGrid = EditorGUILayout.Toggle("Snap to grid", snapToGrid);
            using (new EditorGUI.DisabledScope(!snapToGrid)) gridSize = Mathf.Max(.01f, EditorGUILayout.FloatField("Grid size", gridSize));

            wallHeight = Mathf.Max(.2f, EditorGUILayout.FloatField("Wall height", wallHeight));
            wallThickness = Mathf.Max(.03f, EditorGUILayout.FloatField("Wall thickness", wallThickness));
            floorThickness = Mathf.Max(.03f, EditorGUILayout.FloatField("Floor thickness", floorThickness));

            showAdvanced = EditorGUILayout.Foldout(showAdvanced, "Doors, columns, stairs and atrium", true);
            if (!showAdvanced) return;
            EditorGUI.indentLevel++;
            doorWidth = Mathf.Max(.5f, EditorGUILayout.FloatField("Door width", doorWidth));
            doorHeight = Mathf.Clamp(EditorGUILayout.FloatField("Door height", doorHeight), .5f, wallHeight);
            columnDiameter = Mathf.Max(.1f, EditorGUILayout.FloatField("Column diameter", columnDiameter));
            stairWidth = Mathf.Max(.4f, EditorGUILayout.FloatField("Stair width", stairWidth));
            stepHeight = Mathf.Clamp(EditorGUILayout.FloatField("Step height", stepHeight), .05f, .4f);
            atriumInnerRadius = Mathf.Max(.5f, EditorGUILayout.FloatField("Atrium inner radius", atriumInnerRadius));
            atriumOuterRadius = Mathf.Max(atriumInnerRadius + .5f, EditorGUILayout.FloatField("Atrium outer radius", atriumOuterRadius));
            atriumSegments = Mathf.Clamp(EditorGUILayout.IntField("Atrium smoothness", atriumSegments), 12, 128);
            EditorGUILayout.Space(3);
            EditorGUILayout.LabelField("Automatic reconstruction", EditorStyles.boldLabel);
            reconstructionCellSize = Mathf.Clamp(EditorGUILayout.FloatField("Floor detail size", reconstructionCellSize), .15f, 2f);
            wallMergeGap = Mathf.Clamp(EditorGUILayout.FloatField("Wall merge gap", wallMergeGap), .02f, .45f);
            minimumWallLength = Mathf.Clamp(EditorGUILayout.FloatField("Minimum wall length", minimumWallLength), .1f, 3f);
            EditorGUI.indentLevel--;
        }

        private void DrawNavigationSection()
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("4. Navigation", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("NavMesh uses only geometry under Universal_OBJ_Map, so the reference OBJ cannot accidentally fill an atrium or doorway.", MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Build / Rebuild NavMesh")) BuildNavMesh();
                if (GUILayout.Button("Clear NavMesh")) ClearNavMesh();
            }

            EditorGUILayout.Space(8);
            var old = GUI.backgroundColor;
            GUI.backgroundColor = new Color(1f, .72f, .65f);
            if (GUILayout.Button("Delete generated map")) DeleteGeneratedMap();
            GUI.backgroundColor = old;
        }

        private void OnSceneGUI(SceneView sceneView)
        {
            if (activeTool == UniversalMapTool.Inspect) return;
            var evt = Event.current;
            var ray = HandleUtility.GUIPointToWorldRay(evt.mousePosition);
            var ground = new Plane(Vector3.up, new Vector3(0, floorY, 0));
            if (!ground.Raycast(ray, out var distance)) return;
            var point = Snap(ray.GetPoint(distance));

            DrawScenePreview(point);
            HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));

            if (evt.type != EventType.MouseDown || evt.button != 0 || evt.alt) return;
            switch (activeTool)
            {
                case UniversalMapTool.Column:
                    CreateColumn(point);
                    break;
                case UniversalMapTool.CircularAtrium:
                    CreateAtrium(point);
                    break;
                case UniversalMapTool.DoorOpening:
                    InsertDoor(ray);
                    break;
                case UniversalMapTool.Wall:
                case UniversalMapTool.FloorRectangle:
                case UniversalMapTool.Stairs:
                    if (!firstPoint.HasValue) firstPoint = point;
                    else
                    {
                        CompleteTwoPointTool(firstPoint.Value, point);
                        firstPoint = null;
                    }
                    break;
            }
            evt.Use();
            Repaint();
        }

        private void DrawScenePreview(Vector3 point)
        {
            Handles.color = new Color(.05f, .75f, .68f, 1f);
            Handles.DrawWireDisc(point, Vector3.up, .22f);
            if (!firstPoint.HasValue) return;
            Handles.DrawDottedLine(firstPoint.Value, point, 4f);
            if (activeTool == UniversalMapTool.FloorRectangle)
            {
                var a = firstPoint.Value;
                var corners = new[] { a, new Vector3(point.x, floorY, a.z), point, new Vector3(a.x, floorY, point.z) };
                Handles.DrawAAPolyLine(3f, corners.Concat(new[] { corners[0] }).ToArray());
            }
        }

        private void CompleteTwoPointTool(Vector3 start, Vector3 end)
        {
            if (Vector3.Distance(start, end) < .05f) return;
            switch (activeTool)
            {
                case UniversalMapTool.Wall: CreateWall(start, end); break;
                case UniversalMapTool.FloorRectangle: CreateFloor(start, end); break;
                case UniversalMapTool.Stairs: CreateStairs(start, end); break;
            }
        }

        private void CreateWall(Vector3 start, Vector3 end, float? heightOverride = null, float? thicknessOverride = null)
        {
            var height = heightOverride ?? wallHeight;
            var thickness = thicknessOverride ?? wallThickness;
            var delta = end - start;
            delta.y = 0;
            var length = delta.magnitude;
            if (length < .05f) return;
            var wall = CreateBox("Wall", GetGroup("Walls"), (start + end) * .5f + Vector3.up * (height * .5f), new Vector3(thickness, height, length), GetMaterial("Wall", new Color(.82f, .82f, .80f)));
            wall.transform.rotation = Quaternion.Euler(0, Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg, 0);
        }

        private void CreateFloor(Vector3 first, Vector3 second)
        {
            var min = Vector3.Min(first, second);
            var max = Vector3.Max(first, second);
            var size = new Vector3(Mathf.Max(.05f, max.x - min.x), floorThickness, Mathf.Max(.05f, max.z - min.z));
            CreateBox("Floor", GetGroup("Floors"), new Vector3((min.x + max.x) * .5f, floorY - floorThickness * .5f, (min.z + max.z) * .5f), size, GetMaterial("Floor", new Color(.66f, .64f, .58f)));
        }

        private void CreateColumn(Vector3 point)
        {
            var column = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            column.name = "Column";
            column.transform.SetParent(GetGroup("Columns"));
            column.transform.position = point + Vector3.up * wallHeight * .5f;
            column.transform.localScale = new Vector3(columnDiameter, wallHeight * .5f, columnDiameter);
            column.GetComponent<Renderer>().sharedMaterial = GetMaterial("Column", new Color(.58f, .60f, .62f));
            Undo.RegisterCreatedObjectUndo(column, "Create column");
            MarkDirty(column);
        }

        private void CreateStairs(Vector3 start, Vector3 end)
        {
            var delta = end - start;
            delta.y = 0;
            var run = delta.magnitude;
            if (run < .3f) return;
            var direction = delta.normalized;
            var steps = Mathf.Max(2, Mathf.RoundToInt(wallHeight / stepHeight));
            var depth = run / steps;
            var rotation = Quaternion.Euler(0, Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, 0);
            var parent = GetGroup("Stairs");
            for (var i = 0; i < steps; i++)
            {
                var height = (i + 1) * stepHeight;
                var centre = start + direction * (depth * (i + .5f)) + Vector3.up * (height * .5f);
                var step = CreateBox($"Stair {i + 1}", parent, centre, new Vector3(stairWidth, height, depth + .01f), GetMaterial("Stair", new Color(.36f, .38f, .40f)));
                step.transform.rotation = rotation;
            }
        }

        private void CreateAtrium(Vector3 centre)
        {
            var segments = atriumSegments;
            var vertices = new Vector3[segments * 2];
            var triangles = new int[segments * 6];
            var uv = new Vector2[vertices.Length];
            for (var i = 0; i < segments; i++)
            {
                var angle = i * Mathf.PI * 2f / segments;
                var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                vertices[i * 2] = direction * atriumOuterRadius;
                vertices[i * 2 + 1] = direction * atriumInnerRadius;
                uv[i * 2] = new Vector2(.5f + direction.x * .5f, .5f + direction.z * .5f);
                uv[i * 2 + 1] = new Vector2(.5f + direction.x * .25f, .5f + direction.z * .25f);
                var next = (i + 1) % segments;
                var t = i * 6;
                triangles[t] = i * 2; triangles[t + 1] = next * 2; triangles[t + 2] = i * 2 + 1;
                triangles[t + 3] = i * 2 + 1; triangles[t + 4] = next * 2; triangles[t + 5] = next * 2 + 1;
            }
            var mesh = new Mesh { name = "Circular atrium ring" };
            mesh.vertices = vertices; mesh.triangles = triangles; mesh.uv = uv;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject("Circular Atrium Floor");
            go.transform.SetParent(GetGroup("Floors"));
            go.transform.position = new Vector3(centre.x, floorY, centre.z);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = GetMaterial("Floor", new Color(.66f, .64f, .58f));
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            Undo.RegisterCreatedObjectUndo(go, "Create circular atrium");
            MarkDirty(go);
        }

        private void InsertDoor(Ray ray)
        {
            var hits = Physics.RaycastAll(ray, 10000f).OrderBy(hit => hit.distance);
            var hit = hits.FirstOrDefault(item => item.collider != null && item.collider.gameObject.name.StartsWith("Wall", StringComparison.Ordinal));
            if (hit.collider == null)
            {
                ShowNotification(new GUIContent("Click a generated wall collider"));
                return;
            }

            var wall = hit.collider.gameObject;
            var length = wall.transform.localScale.z;
            if (length <= doorWidth + .4f)
            {
                ShowNotification(new GUIContent("Wall is too short for this door width"));
                return;
            }

            var centre = wall.transform.position - Vector3.up * (wall.transform.localScale.y * .5f);
            var forward = wall.transform.forward;
            var start = centre - forward * (length * .5f);
            var end = centre + forward * (length * .5f);
            var along = Mathf.Clamp(Vector3.Dot(hit.point - start, forward), doorWidth * .5f + .2f, length - doorWidth * .5f - .2f);
            var leftEnd = start + forward * (along - doorWidth * .5f);
            var rightStart = start + forward * (along + doorWidth * .5f);
            var originalHeight = wall.transform.localScale.y;
            var originalThickness = wall.transform.localScale.x;
            var parent = wall.transform.parent;

            Undo.DestroyObjectImmediate(wall);
            CreateWall(start, leftEnd, originalHeight, originalThickness);
            CreateWall(rightStart, end, originalHeight, originalThickness);

            var headerHeight = Mathf.Max(.05f, originalHeight - doorHeight);
            var headerCentre = start + forward * along + Vector3.up * (doorHeight + headerHeight * .5f);
            var header = CreateBox("Door Header", parent, headerCentre, new Vector3(originalThickness, headerHeight, doorWidth), GetMaterial("Wall", new Color(.82f, .82f, .80f)));
            header.transform.rotation = wall != null ? wall.transform.rotation : Quaternion.Euler(0, Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, 0);
        }

        private void BuildNavMesh()
        {
            var root = GetOrCreateRoot();
            NormalizeRootTransform(root);
            ConfigureAndBuildNavMesh(root);
            Selection.activeGameObject = root;
            MarkDirty(root);
            ShowNotification(new GUIContent("NavMesh built"));
        }

        private static void ConfigureAndBuildNavMesh(GameObject root)
        {
            var surface = root.GetComponent<NavMeshSurface>() ?? Undo.AddComponent<NavMeshSurface>(root);
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = ~0;

            // Validate this surface alone. Otherwise CalculateTriangulation can report vertices
            // belonging to an unrelated NavMeshSurface elsewhere in the loaded scene.
            var otherSurfaces = FindObjectsByType<NavMeshSurface>()
                .Where(other => other != surface && other.enabled)
                .ToArray();
            foreach (var other in otherSurfaces) other.enabled = false;
            try
            {
                surface.RemoveData();
                surface.BuildNavMesh();
                var triangulation = NavMesh.CalculateTriangulation();
                if (triangulation.vertices == null || triangulation.vertices.Length == 0)
                    Debug.LogError("Codex Universal OBJ Map: this map produced zero NavMesh vertices. Check the model up axis and floor colliders.");
                else
                    Debug.Log($"Codex Universal OBJ Map: this surface alone has {triangulation.vertices.Length} vertices and {triangulation.indices.Length / 3} triangles.");
            }
            finally
            {
                foreach (var other in otherSurfaces) other.enabled = true;
            }
        }

        private void AutoBuildFromReference()
        {
            if (referenceModel == null)
            {
                EditorUtility.DisplayDialog("Reference model required", "Select the instantiated OBJ/FBX root in Hierarchy, then click Use selected object.", "OK");
                return;
            }

            var root = GetOrCreateRoot();
            if (referenceModel == root || referenceModel.transform.IsChildOf(root.transform))
            {
                EditorUtility.DisplayDialog("Invalid reference", "Universal_OBJ_Map cannot be used as its own reference. Select the imported model root.", "OK");
                return;
            }

            Undo.RecordObject(root.transform, "Reset generated map root");
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.transform.localScale = Vector3.one;

            foreach (var oldName in new[] { "Auto Proxy", "Auto Primitives" })
            {
                var oldGroup = root.transform.Find(oldName);
                if (oldGroup != null) Undo.DestroyObjectImmediate(oldGroup.gameObject);
            }
            var autoParent = new GameObject("Auto Primitives");
            autoParent.transform.SetParent(root.transform, false);
            Undo.RegisterCreatedObjectUndo(autoParent, "Create automatic primitive map");
            var floorParent = CreateChildGroup(autoParent.transform, "Floors");
            var wallParent = CreateChildGroup(autoParent.transform, "Walls");
            var columnParent = CreateChildGroup(autoParent.transform, "Columns");

            var filters = referenceModel.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => filter.sharedMesh != null)
                .ToArray();
            if (filters.Length == 0)
            {
                Undo.DestroyObjectImmediate(autoParent);
                EditorUtility.DisplayDialog("No meshes found", "The selected object has no MeshFilter children. Instantiate the imported OBJ/FBX in the Scene and select its root.", "OK");
                return;
            }

            PrepareReconstructionSpace(filters);
            var cylinderFilters = DetectAndBuildColumns(filters, columnParent);
            var floorLayers = new Dictionary<int, HashSet<Vector2Int>>();
            var wallSamples = new Dictionary<WallPlaneKey, List<WallSpan>>();
            AnalyzeTriangles(filters, cylinderFilters, floorLayers, wallSamples);
            var floorCount = BuildFloorPrimitives(floorLayers, floorParent);
            var wallCount = BuildWallPrimitives(wallSamples, wallParent);

            if (hideReferenceAfterAutoBuild)
            {
                showReference = false;
                SetReferenceVisibility(false);
            }
            BuildNavMesh();
            Selection.activeGameObject = root;
            SceneView.lastActiveSceneView?.FrameSelected();
            var primitiveCount = floorCount + wallCount + cylinderFilters.Count;
            ShowNotification(new GUIContent($"Built {primitiveCount} primitives + NavMesh"));
            Debug.Log($"Codex Universal OBJ Map: reconstructed {floorCount} floor blocks, {wallCount} wall blocks and {cylinderFilters.Count} cylinders, then baked NavMesh.");
        }

        private HashSet<MeshFilter> DetectAndBuildColumns(IEnumerable<MeshFilter> filters, Transform parent)
        {
            var detected = new HashSet<MeshFilter>();
            foreach (var filter in filters)
            {
                var renderer = filter.GetComponent<Renderer>();
                if (renderer == null) continue;
                var bounds = GetAlignedBounds(renderer.bounds);
                var horizontalMin = Mathf.Max(.001f, Mathf.Min(bounds.size.x, bounds.size.z));
                var horizontalMax = Mathf.Max(bounds.size.x, bounds.size.z);
                var roundEnough = horizontalMax / horizontalMin < 1.3f;
                var tallEnough = bounds.size.y > horizontalMax * 1.25f;
                if (!roundEnough || !tallEnough || horizontalMax > 3f || horizontalMax < .12f) continue;

                var column = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                column.name = "Auto Column - " + filter.gameObject.name;
                column.transform.SetParent(parent);
                column.transform.position = bounds.center;
                column.transform.localScale = new Vector3(bounds.size.x, bounds.size.y * .5f, bounds.size.z);
                column.GetComponent<Renderer>().sharedMaterial = GetMaterial("Column", new Color(.58f, .60f, .62f));
                Undo.RegisterCreatedObjectUndo(column, "Create automatic column");
                detected.Add(filter);
            }
            return detected;
        }

        private void AnalyzeTriangles(
            IEnumerable<MeshFilter> filters,
            HashSet<MeshFilter> ignored,
            Dictionary<int, HashSet<Vector2Int>> floorLayers,
            Dictionary<WallPlaneKey, List<WallSpan>> wallSamples)
        {
            var layerStep = Mathf.Max(.2f, floorThickness * 2f);
            const float horizontalThreshold = .82f;
            const float verticalThreshold = .3f;
            const float angleStep = 5f * Mathf.Deg2Rad;
            // Opposite faces of the same physical wall should collapse into one centre plane.
            var offsetStep = Mathf.Max(.12f, wallThickness * 2f);

            foreach (var filter in filters)
            {
                if (ignored.Contains(filter)) continue;
                var mesh = filter.sharedMesh;
                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                for (var i = 0; i + 2 < triangles.Length; i += 3)
                {
                    var a = ToReconstructionSpace(filter.transform.TransformPoint(vertices[triangles[i]]));
                    var b = ToReconstructionSpace(filter.transform.TransformPoint(vertices[triangles[i + 1]]));
                    var c = ToReconstructionSpace(filter.transform.TransformPoint(vertices[triangles[i + 2]]));
                    var normal = Vector3.Cross(b - a, c - a).normalized;
                    if (!IsFinite(normal) || normal.sqrMagnitude < .5f) continue;

                    if (Mathf.Abs(normal.y) >= horizontalThreshold)
                    {
                        RasterizeFloorTriangle(a, b, c, layerStep, floorLayers);
                        continue;
                    }
                    if (Mathf.Abs(normal.y) > verticalThreshold) continue;

                    var horizontalNormal = new Vector2(normal.x, normal.z).normalized;
                    if (horizontalNormal.x < 0f || (Mathf.Approximately(horizontalNormal.x, 0f) && horizontalNormal.y < 0f)) horizontalNormal = -horizontalNormal;
                    var angle = Mathf.Atan2(horizontalNormal.y, horizontalNormal.x);
                    if (angle < 0f) angle += Mathf.PI;
                    var angleBucket = Mathf.RoundToInt(angle / angleStep);
                    var snappedAngle = angleBucket * angleStep;
                    var planeNormal = new Vector2(Mathf.Cos(snappedAngle), Mathf.Sin(snappedAngle));
                    var offset = Vector2.Dot(planeNormal, new Vector2(a.x, a.z));
                    var key = new WallPlaneKey(angleBucket, Mathf.RoundToInt(offset / offsetStep));
                    var tangent = new Vector2(-planeNormal.y, planeNormal.x);
                    var ta = Vector2.Dot(tangent, new Vector2(a.x, a.z));
                    var tb = Vector2.Dot(tangent, new Vector2(b.x, b.z));
                    var tc = Vector2.Dot(tangent, new Vector2(c.x, c.z));
                    var span = new WallSpan(
                        Mathf.Min(ta, Mathf.Min(tb, tc)),
                        Mathf.Max(ta, Mathf.Max(tb, tc)),
                        Mathf.Min(a.y, Mathf.Min(b.y, c.y)),
                        Mathf.Max(a.y, Mathf.Max(b.y, c.y)));
                    if (!wallSamples.TryGetValue(key, out var list)) wallSamples[key] = list = new List<WallSpan>();
                    list.Add(span);
                }
            }
        }

        private void RasterizeFloorTriangle(
            Vector3 a,
            Vector3 b,
            Vector3 c,
            float layerStep,
            Dictionary<int, HashSet<Vector2Int>> floorLayers)
        {
            var layer = Mathf.RoundToInt(((a.y + b.y + c.y) / 3f) / layerStep);
            if (!floorLayers.TryGetValue(layer, out var cells)) floorLayers[layer] = cells = new HashSet<Vector2Int>();
            var minX = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / reconstructionCellSize);
            var maxX = Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / reconstructionCellSize);
            var minZ = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / reconstructionCellSize);
            var maxZ = Mathf.CeilToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / reconstructionCellSize);
            if ((long)(maxX - minX + 1) * (maxZ - minZ + 1) > 200000) return;
            var pa = new Vector2(a.x, a.z);
            var pb = new Vector2(b.x, b.z);
            var pc = new Vector2(c.x, c.z);
            for (var x = minX; x <= maxX; x++)
            for (var z = minZ; z <= maxZ; z++)
            {
                var sample = new Vector2((x + .5f) * reconstructionCellSize, (z + .5f) * reconstructionCellSize);
                if (PointInTriangle(sample, pa, pb, pc)) cells.Add(new Vector2Int(x, z));
            }
        }

        private int BuildFloorPrimitives(Dictionary<int, HashSet<Vector2Int>> layers, Transform parent)
        {
            var count = 0;
            var layerStep = Mathf.Max(.2f, floorThickness * 2f);
            var material = GetMaterial("Floor", new Color(.66f, .64f, .58f));
            foreach (var pair in layers)
            {
                var cells = pair.Value;
                while (cells.Count > 0)
                {
                    var seed = cells.First();
                    var minX = seed.x;
                    var maxX = seed.x;
                    while (cells.Contains(new Vector2Int(minX - 1, seed.y))) minX--;
                    while (cells.Contains(new Vector2Int(maxX + 1, seed.y))) maxX++;
                    var minZ = seed.y;
                    var maxZ = seed.y;
                    while (RowExists(cells, minX, maxX, minZ - 1)) minZ--;
                    while (RowExists(cells, minX, maxX, maxZ + 1)) maxZ++;
                    for (var x = minX; x <= maxX; x++)
                    for (var z = minZ; z <= maxZ; z++) cells.Remove(new Vector2Int(x, z));

                    var width = (maxX - minX + 1) * reconstructionCellSize;
                    var depth = (maxZ - minZ + 1) * reconstructionCellSize;
                    var y = pair.Key * layerStep;
                    var centre = new Vector3((minX + maxX + 1) * reconstructionCellSize * .5f, y - floorThickness * .5f, (minZ + maxZ + 1) * reconstructionCellSize * .5f);
                    CreateBox("Auto Floor", parent, centre, new Vector3(width, floorThickness, depth), material);
                    count++;
                }
            }
            return count;
        }

        private int BuildWallPrimitives(Dictionary<WallPlaneKey, List<WallSpan>> samples, Transform parent)
        {
            var count = 0;
            const float angleStep = 5f * Mathf.Deg2Rad;
            var offsetStep = Mathf.Max(.12f, wallThickness * 2f);
            var material = GetMaterial("Wall", new Color(.82f, .82f, .80f));
            foreach (var pair in samples)
            {
                var angle = pair.Key.AngleBucket * angleStep;
                var normal = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var tangent = new Vector2(-normal.y, normal.x);
                var offset = pair.Key.OffsetBucket * offsetStep;
                var spans = MergeWallSpans(pair.Value);
                foreach (var span in spans)
                {
                    var length = span.MaxT - span.MinT;
                    var height = span.MaxY - span.MinY;
                    if (length < minimumWallLength || height < .25f) continue;
                    var t = (span.MinT + span.MaxT) * .5f;
                    var xz = normal * offset + tangent * t;
                    var wall = CreateBox("Auto Wall", parent, new Vector3(xz.x, (span.MinY + span.MaxY) * .5f, xz.y), new Vector3(wallThickness, height, length), material);
                    wall.transform.rotation = Quaternion.Euler(0, Mathf.Atan2(tangent.x, tangent.y) * Mathf.Rad2Deg, 0);
                    count++;
                }
            }
            return count;
        }

        private List<WallSpan> MergeWallSpans(List<WallSpan> input)
        {
            var sorted = input.OrderBy(span => span.MinT).ToList();
            var merged = new List<WallSpan>();
            foreach (var span in sorted)
            {
                var mergedIndex = -1;
                for (var i = merged.Count - 1; i >= 0; i--)
                {
                    var current = merged[i];
                    var horizontalTouches = span.MinT <= current.MaxT + wallMergeGap;
                    var verticalTouches = span.MinY <= current.MaxY + .15f && span.MaxY >= current.MinY - .15f;
                    if (horizontalTouches && verticalTouches) { mergedIndex = i; break; }
                    if (current.MaxT < span.MinT - wallMergeGap) break;
                }
                if (mergedIndex < 0) merged.Add(span);
                else merged[mergedIndex] = WallSpan.Union(merged[mergedIndex], span);
            }
            return merged;
        }

        private static bool RowExists(HashSet<Vector2Int> cells, int minX, int maxX, int z)
        {
            for (var x = minX; x <= maxX; x++) if (!cells.Contains(new Vector2Int(x, z))) return false;
            return true;
        }

        private static bool PointInTriangle(Vector2 point, Vector2 a, Vector2 b, Vector2 c)
        {
            var d1 = Sign(point, a, b);
            var d2 = Sign(point, b, c);
            var d3 = Sign(point, c, a);
            var hasNegative = d1 < 0 || d2 < 0 || d3 < 0;
            var hasPositive = d1 > 0 || d2 > 0 || d3 > 0;
            return !(hasNegative && hasPositive);
        }

        private static float Sign(Vector2 p1, Vector2 p2, Vector2 p3) =>
            (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);

        private static bool IsFinite(Vector3 value) =>
            !float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z) &&
            !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z);

        private static Transform CreateChildGroup(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);
            return go.transform;
        }

        private readonly struct WallPlaneKey : IEquatable<WallPlaneKey>
        {
            internal readonly int AngleBucket;
            internal readonly int OffsetBucket;
            internal WallPlaneKey(int angleBucket, int offsetBucket) { AngleBucket = angleBucket; OffsetBucket = offsetBucket; }
            public bool Equals(WallPlaneKey other) => AngleBucket == other.AngleBucket && OffsetBucket == other.OffsetBucket;
            public override bool Equals(object obj) => obj is WallPlaneKey other && Equals(other);
            public override int GetHashCode() => (AngleBucket * 397) ^ OffsetBucket;
        }

        private readonly struct WallSpan
        {
            internal readonly float MinT;
            internal readonly float MaxT;
            internal readonly float MinY;
            internal readonly float MaxY;
            internal WallSpan(float minT, float maxT, float minY, float maxY) { MinT = minT; MaxT = maxT; MinY = minY; MaxY = maxY; }
            internal static WallSpan Union(WallSpan a, WallSpan b) => new WallSpan(
                Mathf.Min(a.MinT, b.MinT), Mathf.Max(a.MaxT, b.MaxT), Mathf.Min(a.MinY, b.MinY), Mathf.Max(a.MaxY, b.MaxY));
        }

        private void ClearNavMesh()
        {
            var root = GameObject.Find(RootName);
            var surface = root != null ? root.GetComponent<NavMeshSurface>() : null;
            if (surface == null) return;
            surface.RemoveData();
            MarkDirty(root);
        }

        private void DeleteGeneratedMap()
        {
            var root = GameObject.Find(RootName);
            if (root == null) return;
            if (!EditorUtility.DisplayDialog("Delete generated map?", "This deletes Universal_OBJ_Map from the current scene. You can undo the action.", "Delete", "Cancel")) return;
            Undo.DestroyObjectImmediate(root);
            firstPoint = null;
        }

        private GameObject GetOrCreateRoot()
        {
            var root = GameObject.Find(RootName);
            if (root != null)
            {
                NormalizeRootTransform(root);
                return root;
            }
            root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Create universal map root");
            NormalizeRootTransform(root);
            MarkDirty(root);
            return root;
        }

        private static void NormalizeRootTransform(GameObject root)
        {
            if (root == null) return;
            Undo.RecordObject(root.transform, "Normalize universal map root");
            root.transform.hideFlags &= ~HideFlags.NotEditable;
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.transform.localScale = Vector3.one;
            // Generated children remain editable; locking only the root prevents accidental whole-map movement.
            root.transform.hideFlags |= HideFlags.NotEditable;
        }

        private Transform GetGroup(string groupName)
        {
            var root = GetOrCreateRoot().transform;
            var existing = root.Find(groupName);
            if (existing != null) return existing;
            var group = new GameObject(groupName);
            group.transform.SetParent(root);
            Undo.RegisterCreatedObjectUndo(group, "Create map group");
            return group.transform;
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent);
            go.transform.position = position;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);
            MarkDirty(go);
            return go;
        }

        private static Material GetMaterial(string name, Color color)
        {
            EnsureAssetFolder("Assets/CodexGenerated");
            EnsureAssetFolder(MaterialFolder);
            var path = $"{MaterialFolder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var shader = GraphicsSettings.currentRenderPipeline != null
                ? Shader.Find("Universal Render Pipeline/Lit")
                : Shader.Find("Standard");
            shader ??= Shader.Find("Sprites/Default");
            var material = new Material(shader) { name = name, color = color };
            AssetDatabase.CreateAsset(material, path);
            AssetDatabase.SaveAssets();
            return material;
        }

        private static void EnsureAssetFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = path.Substring(0, path.LastIndexOf('/'));
            var folder = path.Substring(path.LastIndexOf('/') + 1);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureAssetFolder(parent);
            AssetDatabase.CreateFolder(parent, folder);
        }

        private void PrepareReconstructionSpace(IEnumerable<MeshFilter> filters)
        {
            detectedUpAxis = modelUpAxis == ModelUpAxis.Auto ? DetectUpAxis(filters) : modelUpAxis;
            reconstructionOrigin = referenceModel != null ? referenceModel.transform.position : Vector3.zero;
            reconstructionRotation = detectedUpAxis switch
            {
                ModelUpAxis.Z => Quaternion.Euler(-90f, 0f, 0f),
                ModelUpAxis.X => Quaternion.Euler(0f, 0f, 90f),
                _ => Quaternion.identity
            };
            Debug.Log($"Codex Universal OBJ Map: using {detectedUpAxis}-up source conversion.");
        }

        private static ModelUpAxis DetectUpAxis(IEnumerable<MeshFilter> filters)
        {
            var projectedArea = Vector3.zero;
            foreach (var filter in filters)
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                for (var i = 0; i + 2 < triangles.Length; i += 3)
                {
                    var a = filter.transform.TransformPoint(vertices[triangles[i]]);
                    var b = filter.transform.TransformPoint(vertices[triangles[i + 1]]);
                    var c = filter.transform.TransformPoint(vertices[triangles[i + 2]]);
                    var twiceAreaNormal = Vector3.Cross(b - a, c - a);
                    if (!IsFinite(twiceAreaNormal)) continue;
                    projectedArea += new Vector3(
                        Mathf.Abs(twiceAreaNormal.x),
                        Mathf.Abs(twiceAreaNormal.y),
                        Mathf.Abs(twiceAreaNormal.z));
                }
            }

            if (projectedArea.z >= projectedArea.y && projectedArea.z >= projectedArea.x) return ModelUpAxis.Z;
            if (projectedArea.x >= projectedArea.y) return ModelUpAxis.X;
            return ModelUpAxis.Y;
        }

        private Vector3 ToReconstructionSpace(Vector3 worldPoint) =>
            reconstructionOrigin + reconstructionRotation * (worldPoint - reconstructionOrigin);

        private Bounds GetAlignedBounds(Bounds source)
        {
            var min = source.min;
            var max = source.max;
            var result = new Bounds(ToReconstructionSpace(min), Vector3.zero);
            for (var x = 0; x < 2; x++)
            for (var y = 0; y < 2; y++)
            for (var z = 0; z < 2; z++)
            {
                var corner = new Vector3(x == 0 ? min.x : max.x, y == 0 ? min.y : max.y, z == 0 ? min.z : max.z);
                result.Encapsulate(ToReconstructionSpace(corner));
            }
            return result;
        }

        private void AnalyzeReference()
        {
            hasReferenceBounds = false;
            if (referenceModel == null) return;
            var renderers = referenceModel.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;
            referenceBounds = renderers[0].bounds;
            foreach (var renderer in renderers.Skip(1)) referenceBounds.Encapsulate(renderer.bounds);
            var filters = referenceModel.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => filter.sharedMesh != null)
                .ToArray();
            if (filters.Length > 0) PrepareReconstructionSpace(filters);
            hasReferenceBounds = true;
            Repaint();
        }

        private void SetReferenceVisibility(bool visible)
        {
            if (referenceModel == null) return;
            foreach (var renderer in referenceModel.GetComponentsInChildren<Renderer>(true)) renderer.enabled = visible;
            MarkDirty(referenceModel);
        }

        private Vector3 Snap(Vector3 point)
        {
            point.y = floorY;
            if (!snapToGrid) return point;
            point.x = Mathf.Round(point.x / gridSize) * gridSize;
            point.z = Mathf.Round(point.z / gridSize) * gridSize;
            return point;
        }

        private void CancelDrawing()
        {
            firstPoint = null;
            SceneView.RepaintAll();
        }

        private static string ToolHelp(UniversalMapTool tool) => tool switch
        {
            UniversalMapTool.Wall => "Click a start point, then an end point. Continue drawing one wall at a time.",
            UniversalMapTool.FloorRectangle => "Click two opposite corners to create a walkable rectangular floor slab.",
            UniversalMapTool.CircularAtrium => "Click the centre. A walkable ring is created with a truly empty circular opening.",
            UniversalMapTool.Column => "Click once to place a cylindrical column.",
            UniversalMapTool.Stairs => "Click the bottom and top direction points to generate a complete stair run.",
            UniversalMapTool.DoorOpening => "Click a generated wall. It is split into two walls plus a header, leaving a real navigable opening.",
            _ => "Orbit and inspect the reference. Choose a drawing tool when ready."
        };

        private static string FormatVector(Vector3 value) => $"{value.x:0.##}, {value.y:0.##}, {value.z:0.##}";

        private static void MarkDirty(GameObject go)
        {
            if (go != null && go.scene.IsValid()) EditorSceneManager.MarkSceneDirty(go.scene);
        }
    }
}
