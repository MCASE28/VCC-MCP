using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using VRC.Core;
using VRC.SDK3.Avatars.Components;

namespace VccMcp.Editor
{
    internal static class StandeeTools
    {
        internal const string StatusTool = "2davatar_status";
        const string InspectTool = "2davatar_inspect";
        const string BuildTool = "2davatar_build";
        const string ValidateTool = "2davatar_validate";
        internal const string Guide =
            "VRChat Avatars only. Start with " + StatusTool + ". Use Assets/ PNG paths. " +
            "Supply sheet (left front, right back) or both front and back. Inspect with " + InspectTool +
            " before creating a static two-sided PC standee with " + BuildTool + ". New assets only. " +
            "Validate the returned prefab path with " + ValidateTool + ". No scene save, upload or login.";
        static readonly object sheet = new { type = "string", description = "Side by side sheet under Assets/" };
        static readonly object front = new { type = "string", description = "Front PNG under Assets/" };
        static readonly object back = new { type = "string", description = "Back PNG under Assets/" };

        static object Tool(string name, string description, object properties, params string[] required) =>
            new { name, description, inputSchema = new { type = "object", properties, required, additionalProperties = false } };

        internal static readonly object[] Catalog =
        {
            Tool(StatusTool, "Identify project and editor state.", new {}),
            Tool(InspectTool, "Measure visible bounds and compare aspect ratios.", new { sheet, front, back }),
            Tool(BuildTool, "Create a fresh static two-sided avatar prefab. Optional scene placement with Undo.",
                new { sheet, front, back, name = new { type = "string" },
                    height = new { type = "number", minimum = .5, maximum = 3, @default = 1.65 },
                    eye = new { type = "number", minimum = .5, maximum = .99, @default = .89, description = "Eye height / visible height" },
                    place = new { type = "boolean", @default = false } }, "name"),
            Tool(ValidateTool, "Check generated prefab components, geometry and texture. Not an SDK build.",
                new { prefab = new { type = "string" } }, "prefab")
        };

        internal static object Call(string tool, JObject args)
        {
            switch (tool)
            {
                case StatusTool:
                    return new { project = Directory.GetParent(Application.dataPath).Name, unity = Application.unityVersion,
                        scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,
                        sdk = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.vrchat.avatars/package.json")?.version,
                        playing = EditorApplication.isPlaying, compiling = EditorApplication.isCompiling };
                case ValidateTool:
                    return Validate((string)args["prefab"]);
                case BuildTool:
                case InspectTool:
                    using (var input = new Standee((string)args["sheet"], (string)args["front"], (string)args["back"]))
                    {
                        if (tool == InspectTool) return input.Inspect();
                        bool place = args["place"]?.Type == JTokenType.Boolean && (bool)args["place"];
                        string path = input.Build((string)args["name"], (float?)args["height"] ?? 1.65f, (float?)args["eye"] ?? .89f);
                        var validation = Validate(path);
                        if (place) Place(path);
                        return new { prefab = path, placed = place, validation };
                    }
                default: throw new ArgumentException("Unknown tool.");
            }
        }

        internal static void Place(string path)
        {
            var instance = PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            Undo.RegisterCreatedObjectUndo(instance, "Place standee");
            Selection.activeObject = instance;
        }

        internal static object Validate(string path)
        {
            if (path == null || !path.StartsWith("Assets/2D2VRC/Generated/", StringComparison.Ordinal)
                || path.Contains("..") || path.Contains("\\") || !path.EndsWith(".prefab"))
                throw new ArgumentException("Expected generated prefab path.");
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!go) throw new ArgumentException("Missing prefab.");
            var descriptor = go.GetComponent<VRCAvatarDescriptor>();
            var mesh = go.GetComponentInChildren<MeshFilter>()?.sharedMesh;
            var mat = go.GetComponentInChildren<MeshRenderer>()?.sharedMaterial;
            if (!descriptor || !go.GetComponent<Animator>() || !go.GetComponent<PipelineManager>()
                || !mat || !mat.mainTexture || mat.shader.name != "Unlit/Transparent Cutout"
                || !mesh || mesh.vertexCount != 8 || mesh.triangles.Length != 12 || mesh.normals.Length != 8
                || mesh.normals[0].z < .99f || mesh.normals[4].z > -.99f
                || Mathf.Abs(mesh.bounds.min.y) > .001f || descriptor.ViewPosition.y <= 0
                || descriptor.ViewPosition.y >= mesh.bounds.max.y || descriptor.ViewPosition.z <= 0)
                throw new InvalidOperationException("Invalid standee components, material, mesh or viewpoint.");
            return new { height = mesh.bounds.size.y, eyeMeters = descriptor.ViewPosition.y,
                triangles = mesh.triangles.Length / 3, texture = new[] { mat.mainTexture.width, mat.mainTexture.height },
                scope = "Static checks only. Non-humanoid. Test in VRChat on PC." };
        }
    }
}
