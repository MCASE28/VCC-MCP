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
        internal const float DefaultHandAngle = 45f;
        internal const string RiggedMesh = "StandeeBoard";
        internal static bool IsStandee(GameObject root) =>
            root.transform.Find(RiggedMesh)?.GetComponent<SkinnedMeshRenderer>()?.sharedMesh?.name == RiggedMesh;

        internal const string Prefix = "2davatar_";
        const string StatusTool = Prefix + "status";
        const string InspectTool = Prefix + "inspect";
        const string BuildTool = Prefix + "build";
        const string ValidateTool = Prefix + "validate";
        internal const string Guide =
            "Use Assets/ PNG paths. " +
            "Supply sheet (left front, right back) or both front and back. Inspect with " + InspectTool +
            " and check the estimated joints on the trimmed front view before calling " + BuildTool + ". " +
            "By default create a thin articulated PC standee, optional joint overrides, single-piece hands angled outward (handAngle defaults to 45 degrees, 0 front to 90 side). " +
            "Use rigged=false only for the original flat board. New assets only. " +
            "Validate the returned prefab path with " + ValidateTool + ". No scene save, upload or login.";
        static readonly object sheet = new { type = "string", description = "Side by side sheet under Assets/" };
        static readonly object front = new { type = "string", description = "Front PNG under Assets/" };
        static readonly object back = new { type = "string", description = "Back PNG under Assets/" };

        internal static object Tool(string name, string description, object properties, params string[] required) =>
            new { name, description, inputSchema = new { type = "object", properties, required, additionalProperties = false } };

        internal static readonly object[] Catalog =
        {
            Tool(StatusTool, "Identify project and editor state.", new {}),
            Tool(InspectTool, "Measure artwork and estimate joint pins on the trimmed front view.", new { sheet, front, back }),
            Tool(BuildTool, "Create a two-sided PC avatar. Default rig has arms, legs, and single-piece hands. Optional scene placement with Undo.",
                new { sheet, front, back, name = new { type = "string" },
                    height = new { type = "number", minimum = .5, maximum = 3, @default = 1.65 },
                    eye = new { type = "number", minimum = .5, maximum = .99, @default = .89, description = "Eye height / visible height" },
                    rigged = new { type = "boolean", @default = true, description = "Humanoid plate. False keeps legacy static mode." },
                    thickness = new { type = "number", minimum = .003, maximum = .04, @default = .014, description = "Plate thickness in metres" },
                    sway = new { type = "number", minimum = 0, maximum = 1, @default = .65, description = "Small idle movement, 0 disables" },
                    handAngle = new { type = "number", minimum = 0, maximum = 90, @default = DefaultHandAngle,
                        description = "Outward degrees of each hand plate, 0 faces front and 90 faces sideways" },
                    handBack = new { type = "string", @enum = new[] { "front", "back" }, @default = "front",
                        description = "Which artwork to show on the outward side of both hands" },
                    joints = new { type = "object", description = "Optional overrides of inspect.joints: e.g. rightWrist=[0.1,0.52]. Avatar right is image left." },
                    place = new { type = "boolean", @default = false } }, "name"),
            Tool(ValidateTool, "Check generated prefab components, geometry and texture. Not an SDK build.",
                new { prefab = new { type = "string" } }, "prefab")
        };

        internal static object Call(string tool, JObject args)
        {
            switch (tool)
            {
                case StatusTool:
                    return Status();
                case ValidateTool:
                    return Validate((string)args["prefab"]);
                case BuildTool:
                case InspectTool:
                    using (var input = new Standee((string)args["sheet"], (string)args["front"], (string)args["back"]))
                    {
                        if (tool == InspectTool) return input.Inspect();
                        bool place = args["place"]?.Type == JTokenType.Boolean && (bool)args["place"];
                        if (args["rigged"] != null && args["rigged"].Type != JTokenType.Boolean ||
                            args["joints"] != null && args["joints"] is not JObject)
                            throw new ArgumentException("Expected boolean rigged and/or a joints object.");
                        string handBack = (string)args["handBack"] ?? "front";
                        if (handBack != "front" && handBack != "back") throw new ArgumentException("Expected handBack front or back.");
                        var layout = ((bool?)args["rigged"] ?? true) ? input.Layout() : null;
                        layout?.Apply(args["joints"] as JObject);
                        string path = input.Build((string)args["name"], (float?)args["height"] ?? 1.65f, (float?)args["eye"] ?? .89f,
                            layout, (float?)args["thickness"] ?? .014f, (float?)args["sway"] ?? .65f, handBack == "back", (float?)args["handAngle"] ?? DefaultHandAngle);
                        var validation = Validate(path);
                        if (place) Place(path);
                        return new { prefab = path, placed = place, joints = layout?.Describe(), validation };
                    }
                default: throw McpServer.Tools.UnknownTool();
            }
        }

        internal static object Status() => new { project = Directory.GetParent(Application.dataPath).Name, unity = Application.unityVersion,
            scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,
            sdk = McpServer.Tools.SdkVersion, target = McpServer.Tools.Target, package = PackageUpdates.Status,
            playing = EditorApplication.isPlaying, compiling = EditorApplication.isCompiling };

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
            if (IsStandee(go)) return ValidateRig(go, descriptor);
            var mesh = go.GetComponentInChildren<MeshFilter>()?.sharedMesh;
            var mat = go.GetComponentInChildren<MeshRenderer>()?.sharedMaterial;
            if (!descriptor || !go.GetComponent<Animator>() || !go.GetComponent<PipelineManager>()
                || !mat || !mat.mainTexture || mat.shader.name != "Unlit/Transparent Cutout"
                || !mesh || mesh.bounds.size.z != 0f || mesh.vertexCount != 8 || mesh.triangles.Length != 12 || mesh.normals.Length != 8
                || mesh.normals[0].z < .99f || mesh.normals[4].z > -.99f
                || Mathf.Abs(mesh.bounds.min.y) > .001f || descriptor.ViewPosition.y <= 0
                || descriptor.ViewPosition.y >= mesh.bounds.max.y || descriptor.ViewPosition.z <= 0)
                throw new InvalidOperationException("Invalid standee components, material, mesh or viewpoint.");
            return new { height = mesh.bounds.size.y, eyeMeters = descriptor.ViewPosition.y,
                triangles = mesh.triangles.Length / 3, texture = new[] { mat.mainTexture.width, mat.mainTexture.height },
                rigged = false, scope = "Static checks only. Non-humanoid. Test in VRChat on PC." };
        }

        static object ValidateRig(GameObject go, VRCAvatarDescriptor descriptor)
        {
            var renderer = go.GetComponentInChildren<SkinnedMeshRenderer>();
            var mesh = renderer.sharedMesh;
            var animator = go.GetComponent<Animator>();
            var bones = renderer.bones;
            if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.avatar.isHuman ||
                !descriptor || !go.GetComponent<PipelineManager>() || descriptor.ViewPosition.y <= 0 ||
                descriptor.ViewPosition.y >= mesh.bounds.max.y || descriptor.ViewPosition.z <= 0 ||
                mesh.subMeshCount != 2 || renderer.sharedMaterials.Length != 2 ||
                !renderer.sharedMaterials[0] || !renderer.sharedMaterials[0].mainTexture || !renderer.sharedMaterials[1] ||
                mesh.bindposes.Length != bones.Length || bones.Length != 19 || renderer.rootBone != go.transform.Find("Hips"))
                throw new InvalidOperationException("Invalid standee rig, materials or viewpoint.");
            int id(string bone)
            {
                int index = Array.FindIndex(bones, t => t && t.name == bone);
                if (index < 0) throw new InvalidOperationException("Missing bone " + bone);
                return index;
            }
            var weights = mesh.boneWeights;
            var positions = mesh.vertices;
            if (weights.Length != positions.Length || positions.Length < 4 || positions.Length % 4 != 0)
                throw new InvalidOperationException("Invalid skinning.");
            float depth = Vector3.Distance(positions[0], positions[2]);
            if (!(depth >= .00299f && depth <= .04001f) || mesh.GetIndexCount(1) == 0)
                throw new InvalidOperationException("Missing side wall.");
            float? angle = null;
            float handDepth = Mathf.Min(depth, .0031f * mesh.bounds.size.y);
            foreach (int s in StandeeLayout.Sides)
            {
                string side = StandeeRig.Side(s);
                foreach (string part in new[] { "UpperArm", "LowerArm", "Hand", "UpperLeg", "LowerLeg", "Foot" })
                {
                    int joint = id(side + part);
                    if (!Array.Exists(weights, w => w.boneIndex0 == joint && w.weight0 > .5f))
                        throw new InvalidOperationException("Unweighted joint " + side + part);
                }
                int hand = id(side + "Hand");
                for (int i = 0; i < positions.Length; i += 4)
                {
                    if (weights[i].boneIndex0 != hand) continue;
                    var across = positions[i] - positions[i+2];
                    if (Mathf.Abs(across.magnitude - handDepth) > .0001f || across.x * across.z * s < -1e-7f)
                        throw new InvalidOperationException("Hand plate is twisted inward or has inconsistent thickness.");
                    float measured = Mathf.Atan2(Mathf.Abs(across.x), Mathf.Abs(across.z)) * Mathf.Rad2Deg;
                    if (angle.HasValue && Mathf.Abs(angle.Value - measured) > .02f)
                        throw new InvalidOperationException("Inconsistent hand plate angles.");
                    angle = measured;
                }
            }
            var texture = renderer.sharedMaterials[0].mainTexture;
            return new { rigged = true, humanoid = true, bones = bones.Length, handDegrees = Math.Round(angle.Value, 2), fingerBones = 0,
                thickness = depth, handThickness = handDepth, height = mesh.bounds.size.y, eyeMeters = descriptor.ViewPosition.y,
                hipMeters = renderer.rootBone.localPosition.y, triangles = mesh.triangles.Length / 3,
                texture = new[] { texture.width, texture.height }, idle = descriptor.customizeAnimationLayers,
                scope = "Prefab checks. Test reach, seating and standing up in VRChat on PC." };
        }
    }
}
