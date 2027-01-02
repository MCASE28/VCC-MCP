using System;
using System.Collections.Generic;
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
        internal const float DefaultFootAngle = 35f;
        internal const float DefaultToeLengthRatio = .085f;
        internal const float MaxToeLengthRatio = .14f;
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
            "Adjust footAngle separately for both shoes (default 35 degrees, 0 front to 90 side). Centre the ankle pins at the shoe openings. " +
            "Use toeLengthRatio (default 0.085 of height) for forward projection below the ankle. Zero keeps only foot rotation. " +
            "Choose mode Full (default), Half (pickup and sitting, no stride or jump pose), or 2D (flat, no bones). Legacy rigged=false selects 2D. New assets only. " +
            "Validate the returned prefab path with " + ValidateTool + ". Check seams.connected, handDegrees and footDegrees on articulated rigs. " +
            "Check footDepthMeters, the ankle joins and sole heights at full stride, from the side and at both 45-degree views. " +
            "Keep shoulders, cuffs and joined hems connected even if the artwork needs to stretch locally. Keep intentional limb gaps. " +
            "Test T-pose, walk, run, pickup with both hands, and sit/stand in the isolated standee preview. " +
            "Also raise each clavicle separately through 0-90 degrees. Inspect intermediate poses from the front, rear and side. If a joint opens, adjust the pins and rebuild separately. " +
            "A mesh check cannot prove alpha coverage or in-client IK. No scene save, upload or login.";
        static readonly object sheet = new { type = "string", description = "Side by side sheet under Assets/" };
        static readonly object front = new { type = "string", description = "Front PNG under Assets/" };
        static readonly object back = new { type = "string", description = "Back PNG under Assets/" };

        internal static object Tool(string name, string description, object properties, params string[] required) =>
            new { name, description, inputSchema = new { type = "object", properties, required, additionalProperties = false } };

        internal static readonly object[] Catalog =
        {
            Tool(StatusTool, "Identify project and editor state.", new {}),
            Tool(InspectTool, "Measure artwork and estimate joint pins on the trimmed front view.", new { sheet, front, back }),
            Tool(BuildTool, "Create a two-sided PC avatar. Default rig has arms, legs and independently adjustable hand and foot plate angles. Optional scene placement with Undo.",
                new { sheet, front, back, name = new { type = "string" },
                    height = new { type = "number", minimum = .5, maximum = 3, @default = 1.65 },
                    eye = new { type = "number", minimum = .5, maximum = .99, @default = .89, description = "Eye height / visible height" },
                    mode = new { type = "string", @enum = new[] { "Half", "Full", "2D" },
                        description = "Full (default) uses normal locomotion. Half keeps pickup and sitting without walking, running or jump poses. 2D is a flat board without joints." },
                    rigged = new { type = "boolean", description = "Legacy option. Omit with mode. True selects Full, false selects 2D." },
                    thickness = new { type = "number", minimum = .003, maximum = .04, @default = .014, description = "Plate thickness in metres" },
                    sway = new { type = "number", minimum = 0, maximum = 1, @default = .65, description = "Full only. Small idle movement, 0 disables" },
                    handAngle = new { type = "number", minimum = 0, maximum = 90, @default = DefaultHandAngle,
                        description = "Outward degrees of each hand plate, 0 faces front and 90 faces sideways" },
                    footAngle = new { type = "number", minimum = 0, maximum = 90, @default = DefaultFootAngle,
                        description = "Turn the shoe artwork outward around each ankle. 0 faces front, 90 faces sideways." },
                    toeLengthRatio = new { type = "number", minimum = 0, maximum = MaxToeLengthRatio, @default = DefaultToeLengthRatio,
                        description = "Added forward toe reach divided by avatar height. Set both this and footAngle to 0 for the original flat feet." },
                    handBack = new { type = "string", @enum = new[] { "front", "back" }, @default = "front",
                        description = "Which artwork to show on the outward side of both hands" },
                    joints = new { type = "object", description = "Optional overrides of inspect.joints: e.g. rightWrist=[0.1,0.52]. Avatar right is image left." },
                    place = new { type = "boolean", @default = false } }, "name"),
            Tool(ValidateTool, "Check prefab components, geometry, textures and matching shoulder/cuff seams and continuous side walls. Inspect raised arms and moving poses separately.",
                new { prefab = new { type = "string" } }, "prefab")
        };

        static StandeeMode ReadMode(JObject args)
        {
            bool? rigged = (bool?)args["rigged"];
            if (args["mode"] == null) return rigged == false ? StandeeMode.Flat : StandeeMode.Full;
            var mode = ((string)args["mode"])?.ToLowerInvariant() switch
            {
                "full" => StandeeMode.Full,
                "half" => StandeeMode.Half,
                "2d" => StandeeMode.Flat,
                _ => throw new ArgumentException("Expected mode Full, Half or 2D.")
            };
            if (rigged.HasValue && rigged.Value != (mode != StandeeMode.Flat))
                throw new ArgumentException("Conflicting mode and rigged. Specify mode alone.");
            return mode;
        }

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
                        if (args["toeLengthRatio"] is JToken toe && toe.Type != JTokenType.Integer && toe.Type != JTokenType.Float)
                            throw new ArgumentException("Expected numeric toeLengthRatio.");
                        var mode = ReadMode(args);
                        var layout = mode == StandeeMode.Flat ? null : input.Layout();
                        layout?.Apply(args["joints"] as JObject);
                        string path = input.Build((string)args["name"], (float?)args["height"] ?? 1.65f, (float?)args["eye"] ?? .89f,
                            mode, layout, (float?)args["thickness"] ?? .014f, (float?)args["sway"] ?? .65f, handBack == "back",
                            (float?)args["handAngle"] ?? DefaultHandAngle, (float?)args["footAngle"] ?? DefaultFootAngle,
                            (float?)args["toeLengthRatio"] ?? DefaultToeLengthRatio);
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
                mode = "2D", rigged = false, bones = 0, scope = "Static checks only. Non-humanoid. Test in VRChat on PC." };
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
            float? handAngle = null, footAngle = null;
            float handDepth = Mathf.Min(depth, .0031f * mesh.bounds.size.y);
            float leftDepth = 0, rightDepth = 0;
            foreach (int s in StandeeLayout.Sides)
            {
                string side = StandeeRig.Side(s);
                foreach (string part in new[] { "UpperArm", "LowerArm", "Hand", "UpperLeg", "LowerLeg", "Foot" })
                {
                    int joint = id(side + part);
                    if (!Array.Exists(weights, w => w.boneIndex0 == joint && w.weight0 > .5f))
                        throw new InvalidOperationException("Unweighted joint " + side + part);
                }
                int hand = id(side + "Hand"), foot = id(side + "Foot");
                float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
                for (int i = 0; i < positions.Length; i += 4)
                {
                    int joint = weights[i].boneIndex0;
                    if (joint == hand) CheckPlate(i, s, handDepth, "hand", ref handAngle);
                    if (joint != foot) continue;
                    CheckPlate(i, s, depth, "foot", ref footAngle);
                    minZ = Mathf.Min(minZ, Mathf.Min(positions[i+2].z, positions[i+3].z));
                    maxZ = Mathf.Max(maxZ, Mathf.Max(positions[i].z, positions[i+1].z));
                }
                if (s < 0) leftDepth = maxZ - minZ;
                else rightDepth = maxZ - minZ;
            }
            void CheckPlate(int index, int side, float expectedDepth, string part, ref float? angle)
            {
                var across = positions[index] - positions[index + 2];
                if (part == "foot")
                {
                    // Toe and heel move along Z. The horizontal edge of the
                    // artwork still measures the original yaw on every row.
                    var edge = positions[index + 1] - positions[index];
                    var normal = new Vector3(-edge.z, 0, edge.x).normalized * expectedDepth;
                    var extra = across - normal;
                    var other = positions[index + 1] - positions[index + 3];
                    if (Mathf.Abs(extra.x) > .0001f || Mathf.Abs(extra.y) > .0001f ||
                        extra.z < -.0001f || Vector3.Distance(other, across) > .0001f)
                        throw new InvalidOperationException("Invalid toe or heel projection.");
                    across = normal;
                }
                if (Mathf.Abs(across.magnitude - expectedDepth) > .0001f ||
                    across.x * side < -.000001f || across.z < -.000001f || Mathf.Abs(across.y) > .000001f)
                    throw new InvalidOperationException($"Invalid {part} plate direction or thickness.");
                float measured = Mathf.Atan2(Mathf.Abs(across.x), Mathf.Abs(across.z)) * Mathf.Rad2Deg;
                if (angle.HasValue && Mathf.Abs(angle.Value - measured) > .02f)
                    throw new InvalidOperationException($"Inconsistent {part} plate angles.");
                angle = measured;
            }
            var texture = renderer.sharedMaterials[0].mainTexture;
            var seams = CheckSeams(mesh, positions, weights, id("LeftHand"), id("RightHand"));
            bool half = animator.avatar.name == StandeeHalf.AvatarName;
            var layers = descriptor.baseAnimationLayers;
            bool idle = descriptor.customizeAnimationLayers && Array.Exists(layers, layer =>
                layer.type == VRCAvatarDescriptor.AnimLayerType.Additive && !layer.isDefault &&
                    layer.animatorController && layer.animatorController.animationClips.Length > 0);
            if (half && (!descriptor.customizeAnimationLayers || descriptor.autoFootsteps || idle ||
                !Array.Exists(layers, layer => layer.type == VRCAvatarDescriptor.AnimLayerType.Base && !layer.isDefault &&
                    layer.animatorController && layer.animatorController.animationClips.Length == 2)))
                throw new InvalidOperationException("Half requires a standing and sitting controller without auto-footsteps.");
            return new { mode = half ? "Half" : "Full", rigged = true, humanoid = true, bones = bones.Length, seams,
                handDegrees = Math.Round(handAngle.Value, 2), footDegrees = Math.Round(footAngle.Value, 2), fingerBones = 0,
                footDepthMeters = new { left = leftDepth, right = rightDepth },
                thickness = depth, handThickness = handDepth, height = mesh.bounds.size.y, eyeMeters = descriptor.ViewPosition.y,
                hipMeters = renderer.rootBone.localPosition.y, triangles = mesh.triangles.Length / 3,
                texture = new[] { texture.width, texture.height }, idle,
                scope = "Prefab checks only. Review T-pose, walk, run, pickup and sit. Verify VRChat IK on PC." };
        }

        // A missing rim triangle is hard to see until a plate turns edge-on.
        // Check both side walls for each pair of rows joined by a printed face.
        static bool HasSideWalls(Mesh mesh)
        {
            if (mesh.vertexCount % 8 != 0 || mesh.subMeshCount != 2) return false;
            var triangles = new int[mesh.vertexCount / 4];
            var rim = mesh.GetTriangles(1);
            for (int i = 0; i < rim.Length; i += 3)
            {
                int row = rim[i] / 8;
                if (row == rim[i + 1] / 8 && row == rim[i + 2] / 8) continue; // end cap
                row = Math.Min(row, Math.Min(rim[i + 1], rim[i + 2]) / 8);
                ++triangles[2 * row + rim[i] % 2];
            }
            var faces = mesh.GetTriangles(0);
            for (int i = 0; i < faces.Length; i += 3)
            {
                int row = Math.Min(faces[i], Math.Min(faces[i + 1], faces[i + 2])) / 8;
                if (triangles[2 * row] != 2 || triangles[2 * row + 1] != 2) return false;
            }
            return faces.Length > 0;
        }

        // Each board row contains four printed corners and four rim duplicates.
        // Two pieces that touch at rest can still separate under IK. Compare
        // their skin weights as well as their positions, on both printed faces.
        static object CheckSeams(Mesh mesh, Vector3[] points, BoneWeight[] weights, int leftHand, int rightHand)
        {
            bool Match(int i, int j) =>
                points[i].Equals(points[j]) && weights[i].Equals(weights[j]);
            var torso = new Dictionary<float, int>();
            int row = 0;
            for (; row + 7 < points.Length && (row == 0 || points[row].y >= points[row - 8].y); row += 8)
                torso[points[row].y] = row;
            int left = 0, right = 0, l = 0, r = 0;
            bool lc = false, rc = false;
            for (; row + 7 < points.Length; row += 8)
            {
                int hand = weights[row].boneIndex0;
                if ((hand == leftHand || hand == rightHand) && row + 8 < points.Length &&
                    weights[row + 8].boneIndex0 != hand && Match(row, row - 8) &&
                    Match(row + 1, row - 7) && Match(row + 2, row - 6) && Match(row + 3, row - 5))
                {
                    if (hand == leftHand) lc = true;
                    else rc = true;
                }
                bool found = torso.TryGetValue(points[row].y, out var body);
                l = found && Match(row + 1, body) && Match(row + 3, body + 2) ? l + 1 : 0;
                r = found && Match(row, body + 1) && Match(row + 2, body + 3) ? r + 1 : 0;
                left = Math.Max(left, l);
                right = Math.Max(right, r);
            }
            bool sideWalls = HasSideWalls(mesh);
            bool connected = left >= 2 && right >= 2 && lc && rc && sideWalls;
            return new { connected, sideWalls, leftShoulderRows = left, rightShoulderRows = right, leftCuff = lc, rightCuff = rc,
                note = connected ? "Matching skin seams. Inspect artwork in motion."
                    : "Unverified seam or older board. Check pins and build a separate comparison prefab." };
        }
    }
}
