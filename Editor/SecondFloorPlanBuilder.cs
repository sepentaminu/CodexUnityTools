using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace CodexUnityTools
{
    /// <summary>Builds an editable, metre-based architectural blockout from the supplied second-floor plan.</summary>
    internal static class SecondFloorPlanBuilder
    {
        private const string RootName = "SecondFloor_Blockout";
        private const float WallHeight = 3f;
        private const float WallThickness = 0.22f;

        [MenuItem("Tools/Codex/Build Second Floor Blockout")]
        private static void Build()
        {
            var old = GameObject.Find(RootName);
            if (old != null) Undo.DestroyObjectImmediate(old);

            Undo.SetCurrentGroupName("Build second floor blockout");
            var root = Create("SecondFloor_Blockout", Vector3.zero, Vector3.one, null);
            var floors = Create("Floors", Vector3.zero, Vector3.one, root.transform);
            var walls = Create("Walls", Vector3.zero, Vector3.one, root.transform);
            var landmarks = Create("Landmarks", Vector3.zero, Vector3.one, root.transform);

            // The plan is centred on its large atrium. Units are metres; Z points north.
            // Floor slabs deliberately leave the atrium open so it reads as a real central void.
            Floor(floors.transform, "North corridor", 0, 20, 64, 14);
            Floor(floors.transform, "West retail wing", -26, 4, 18, 42);
            Floor(floors.transform, "East retail wing", 25, 2, 20, 42);
            Floor(floors.transform, "South hall", 0, -20, 68, 20);
            Floor(floors.transform, "West service", -27, -13, 16, 16);
            Floor(floors.transform, "East auditorium approach", 25, -14, 20, 16);
            CreateAtriumRing(floors.transform, new Vector3(0, 0, -3), 14f, 4.8f);

            // Outer building silhouette.
            Wall(walls.transform, -34, -30, -34, 30); Wall(walls.transform, 34, -30, 34, 18);
            Wall(walls.transform, 34, 18, 28, 30); Wall(walls.transform, 28, 30, -34, 30);
            Wall(walls.transform, -34, 30, -34, -30); Wall(walls.transform, 34, -30, -34, -30);

            // Atrium opening and the circulation ring around it.
            Wall(walls.transform, -12, -4, -12, 16); Wall(walls.transform, -12, 16, -6, 21);
            Wall(walls.transform, -6, 21, 6, 21); Wall(walls.transform, 6, 21, 12, 16);
            Wall(walls.transform, 12, 16, 12, -4); Wall(walls.transform, 12, -4, 0, -16);
            Wall(walls.transform, 0, -16, -12, -4);

            // North row: rooms 201–204 and the entrance stair core.
            Room(walls.transform, -33, 23, -15, 30, "201");
            Room(walls.transform, -15, 23, -4, 30, "202");
            Room(walls.transform, -4, 23, 4, 30, "203");
            Room(walls.transform, 4, 23, 14, 30, "204");
            Wall(walls.transform, -15, 23, -15, 30); Wall(walls.transform, -4, 23, -4, 30);
            Wall(walls.transform, 4, 23, 4, 30); Wall(walls.transform, 14, 23, 14, 30);

            // West retail / cultural rooms.
            Room(walls.transform, -33, 9, -22, 23, "210");
            Room(walls.transform, -22, 17, -12, 23, "211");
            Room(walls.transform, -12, 17, -3, 23, "212");
            Room(walls.transform, -22, 7, -12, 17, "223");
            Room(walls.transform, -22, -2, -12, 7, "222");
            Room(walls.transform, -22, -12, -12, -2, "221");
            Room(walls.transform, -22, -21, -12, -12, "220");

            // East rooms 214–219 and the two large retail halls.
            Room(walls.transform, 12, 15, 23, 23, "214");
            Room(walls.transform, 12, 7, 23, 15, "215");
            Room(walls.transform, 12, 1, 23, 7, "217");
            Room(walls.transform, 12, -7, 23, 1, "218");
            Room(walls.transform, 12, -15, 23, -7, "219");
            Room(walls.transform, 23, 1, 33, 22, "East retail hall");
            Room(walls.transform, 23, -15, 33, 1, "Auditorium approach");

            // South-west service rooms and south-east auditorium envelope.
            Room(walls.transform, -33, -29, -20, -13, "Service rooms");
            Room(walls.transform, -20, -29, -5, -13, "Classrooms");
            Room(walls.transform, -5, -29, 10, -13, "South retail");
            Room(walls.transform, 10, -29, 33, -13, "Auditorium");

            // Landmark primitives: escalators, lifts, and the central seating island.
            Box(landmarks.transform, "Escalator North", new Vector3(-3, 0.35f, 12), new Vector3(2.2f, .7f, 9), new Color(.25f, .28f, .32f));
            Box(landmarks.transform, "Escalator South", new Vector3(5, 0.35f, -6), new Vector3(2.2f, .7f, 8), new Color(.25f, .28f, .32f));
            Box(landmarks.transform, "Lift core West", new Vector3(-10, 1.5f, 2), new Vector3(3, 3, 4), new Color(.45f, .45f, .48f));
            Box(landmarks.transform, "Lift core East", new Vector3(10, 1.5f, 2), new Vector3(3, 3, 4), new Color(.45f, .45f, .48f));
            StairRun(landmarks.transform, "North escalator steps", new Vector3(-3, 0, 12), 2.2f, 8f, 12, false);
            StairRun(landmarks.transform, "South escalator steps", new Vector3(5, 0, -6), 2.2f, 7f, 11, true);
            Column(landmarks.transform, -27, 14); Column(landmarks.transform, -27, 4);
            Column(landmarks.transform, 27, 14); Column(landmarks.transform, 27, 4);
            ConfigureNavigation(root);

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(root.scene);
            Debug.Log("Codex: second-floor blockout created. All dimensions are in metres and every element is editable.");
        }

        private static void Room(Transform parent, float minX, float minZ, float maxX, float maxZ, string label)
        {
            WallWithDoor(parent, minX, minZ, maxX, minZ); Wall(parent, maxX, minZ, maxX, maxZ);
            Wall(parent, maxX, maxZ, minX, maxZ); Wall(parent, minX, maxZ, minX, minZ);
            var centre = new Vector3((minX + maxX) * .5f, .02f, (minZ + maxZ) * .5f);
            var size = new Vector3(maxX - minX - WallThickness, .04f, maxZ - minZ - WallThickness);
            Box(parent, label + " floor", centre, size, new Color(.65f, .62f, .55f));
        }

        private static void Floor(Transform parent, string name, float x, float z, float width, float depth) =>
            Box(parent, name, new Vector3(x, -.08f, z), new Vector3(width, .16f, depth), new Color(.72f, .70f, .64f));

        private static void CreateAtriumRing(Transform parent, Vector3 centre, float outerRadius, float innerRadius)
        {
            const int segments = 48;
            var vertices = new Vector3[segments * 2];
            var triangles = new int[segments * 6];
            var uv = new Vector2[vertices.Length];
            for (var i = 0; i < segments; i++)
            {
                var angle = i * Mathf.PI * 2f / segments;
                var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                vertices[i * 2] = direction * outerRadius;
                vertices[i * 2 + 1] = direction * innerRadius;
                uv[i * 2] = new Vector2(.5f + direction.x * .5f, .5f + direction.z * .5f);
                uv[i * 2 + 1] = new Vector2(.5f + direction.x * innerRadius / outerRadius * .5f, .5f + direction.z * innerRadius / outerRadius * .5f);
                var next = (i + 1) % segments;
                var t = i * 6;
                triangles[t] = i * 2; triangles[t + 1] = next * 2; triangles[t + 2] = i * 2 + 1;
                triangles[t + 3] = i * 2 + 1; triangles[t + 4] = next * 2; triangles[t + 5] = next * 2 + 1;
            }
            var mesh = new Mesh { name = "Atrium walkable ring" };
            mesh.vertices = vertices; mesh.triangles = triangles; mesh.uv = uv; mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject("Walkable atrium ring");
            go.transform.SetParent(parent); go.transform.position = centre;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = MaterialFor(new Color(.72f, .70f, .64f));
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            Undo.RegisterCreatedObjectUndo(go, "Create walkable atrium ring");
        }

        private static void Wall(Transform parent, float fromX, float fromZ, float toX, float toZ)
        {
            var start = new Vector3(fromX, WallHeight * .5f, fromZ);
            var end = new Vector3(toX, WallHeight * .5f, toZ);
            var delta = end - start;
            var length = new Vector2(delta.x, delta.z).magnitude;
            var wall = Box(parent, "Wall", (start + end) * .5f, new Vector3(WallThickness, WallHeight, length), new Color(.82f, .82f, .80f));
            wall.transform.rotation = Quaternion.Euler(0, Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg, 0);
        }

        private static void WallWithDoor(Transform parent, float fromX, float fromZ, float toX, float toZ)
        {
            const float doorWidth = 1.4f;
            var delta = new Vector2(toX - fromX, toZ - fromZ);
            var length = delta.magnitude;
            if (length <= doorWidth + .5f) { Wall(parent, fromX, fromZ, toX, toZ); return; }
            var dir = delta / length;
            var half = (length - doorWidth) * .5f;
            var leftEnd = new Vector2(fromX, fromZ) + dir * half;
            var rightStart = new Vector2(toX, toZ) - dir * half;
            Wall(parent, fromX, fromZ, leftEnd.x, leftEnd.y);
            Wall(parent, rightStart.x, rightStart.y, toX, toZ);
            var centre = (leftEnd + rightStart) * .5f;
            var frameColor = new Color(.30f, .18f, .10f);
            Box(parent, "Door frame", new Vector3(centre.x, WallHeight - .12f, centre.y), new Vector3(doorWidth + WallThickness, .24f, WallThickness), frameColor);
        }

        private static void StairRun(Transform parent, string name, Vector3 origin, float width, float run, int steps, bool descends)
        {
            var stepDepth = run / steps;
            for (var i = 0; i < steps; i++)
            {
                var height = (i + 1) * .15f;
                if (descends) height = (steps - i) * .15f;
                Box(parent, name + " " + (i + 1), origin + new Vector3(0, height * .5f, -run * .5f + stepDepth * (i + .5f)), new Vector3(width, height, stepDepth), new Color(.32f, .34f, .36f));
            }
        }

        private static void Column(Transform parent, float x, float z)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Column"; go.transform.SetParent(parent); go.transform.position = new Vector3(x, WallHeight * .5f, z);
            go.transform.localScale = new Vector3(.6f, WallHeight * .5f, .6f);
            go.GetComponent<Renderer>().sharedMaterial = MaterialFor(new Color(.62f, .62f, .60f));
            Undo.RegisterCreatedObjectUndo(go, "Create column");
        }

        private static void ConfigureNavigation(GameObject root)
        {
            var surface = Undo.AddComponent<NavMeshSurface>(root);
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = ~0;
            surface.BuildNavMesh();
        }

        private static GameObject Box(Transform parent, string name, Vector3 position, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name; go.transform.SetParent(parent); go.transform.position = position; go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = MaterialFor(color);
            Undo.RegisterCreatedObjectUndo(go, "Create blockout element");
            return go;
        }

        private static void Cylinder(Transform parent, string name, Vector3 position, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name; go.transform.SetParent(parent); go.transform.position = position;
            go.transform.localScale = new Vector3(size.x, size.y * .5f, size.z);
            go.GetComponent<Renderer>().sharedMaterial = MaterialFor(color);
            Undo.RegisterCreatedObjectUndo(go, "Create blockout landmark");
        }

        private static GameObject Create(string name, Vector3 position, Vector3 scale, Transform parent)
        {
            var go = new GameObject(name); go.transform.SetParent(parent); go.transform.position = position; go.transform.localScale = scale;
            Undo.RegisterCreatedObjectUndo(go, "Create blockout group"); return go;
        }

        private static Material MaterialFor(Color color)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            material.color = color;
            return material;
        }
    }
}
