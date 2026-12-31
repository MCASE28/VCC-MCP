using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

[assembly: InternalsVisibleTo("VccMcp.VSeeFace.Editor")]

namespace VccMcp.Editor
{
    // The optional companion registers these delegates. Neither standees nor worlds load UniVRM.
    internal static class VSeeFaceTools
    {
        internal const string Prefix = "3davatar_";
        internal enum Destination { Both, VSeeFace, Warudo }

        internal static string Folder(Destination target) => target switch
        {
            Destination.VSeeFace => "Assets/VSeeFace",
            Destination.Warudo => "Assets/Warudo",
            Destination.Both => "Assets/VRMExports",
            _ => throw new ArgumentOutOfRangeException(nameof(target))
        };

        // Older MCP requests had no target and wrote to Assets/VSeeFace.
        static Destination ParseTarget(JToken value) => value == null ? Destination.VSeeFace :
            ((string)value)?.ToLowerInvariant() switch
            {
                "vseeface" => Destination.VSeeFace,
                "warudo" => Destination.Warudo,
                "both" => Destination.Both,
                _ => throw new ArgumentException("Expected target vseeface, warudo or both.")
            };

        static string Version(string package) => UnityEditor.PackageManager.PackageInfo
            .FindForAssetPath($"Packages/{package}/package.json")?.version;

        internal static object Dependencies() => new
        {
            uniVRM = Version("com.vrmc.univrm"), uniGLTF = Version("com.vrmc.gltf"),
            lilToon = Version("jp.lilxyzw.liltoon"), module = Version("io.github.mcase28.vcc-mcp.vseeface")
        };

        internal const string Guide =
            "For existing 3D VRChat avatars use 3davatar_status to list scene instances and check the converter. " +
            "Run 3davatar_inspect with either prefab or instanceId. Never convert a standee. " +
            "Use 3davatar_export with the same source and the supplied author. Set target to both (shared VRM 0.x), warudo or vseeface. " +
            "Call 3davatar_validate on the returned vrm. Report missing face bindings. Test in the destination application separately.";
        internal static Func<GameObject, object> Analyze;
        internal static Func<GameObject, string, string, string, Destination, JObject> ConvertAvatar;
        internal static bool Installed => Analyze != null && ConvertAvatar != null;

        static readonly object prefab = new { type = "string", description = "Assets/... .prefab path, omit for scene instance" };
        static readonly object instanceId = new { type = "integer", description = "Scene avatar ID from 3davatar_status, omit for prefab" };
        internal static readonly object[] Catalog =
        {
            StandeeTools.Tool(Prefix + "status", "List scene avatars, outfit support and VRM converter availability.",
                new { prefabQuery = new { type = "string", minLength = 1, maxLength = 128,
                    description = "Optional literal text in an Assets/ prefab path. Returns up to 50 paths, without loading or selecting a prefab." } }),
            StandeeTools.Tool(Prefix + "inspect", "Inspect one existing VRChat avatar and face mappings.", new { prefab, instanceId }),
            StandeeTools.Tool(Prefix + "export", "Export a VRM 0.x for VSeeFace, Warudo or both. All targets require the optional VRM module.",
                new { prefab, instanceId, author = new { type = "string" }, title = new { type = "string" },
                    target = new { type = "string", @enum = new[] { "both", "warudo", "vseeface" }, @default = "vseeface" } }, "author"),
            StandeeTools.Tool(Prefix + "validate", "Inspect an exported VRM 0.x container and tracking bindings.",
                new { vrm = new { type = "string" } }, "vrm")
        };

        static JObject FindPrefabs(JToken input)
        {
            if (input.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)input) || ((string)input).Length > 128)
                throw new ArgumentException("prefabQuery에 프리팹 이름이나 폴더명 일부를 1~128자로 지정하세요.");
            string query = ((string)input).Trim().Replace('\\', '/');
            var matches = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) &&
                    p.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderByDescending(p => string.Equals(Path.GetFileNameWithoutExtension(p), query, StringComparison.OrdinalIgnoreCase))
                .ThenBy(p => p, StringComparer.Ordinal).ToArray();
            return JObject.FromObject(new { total = matches.Length, paths = matches.Take(50) });
        }

        internal static object Call(string name, JObject args)
        {
            switch (name)
            {
                case Prefix + "status":
                    var status = JObject.FromObject(StandeeTools.Status());
                    status["target"]["toolPrefix"] = Prefix;
                    status["target"]["statusTool"] = Prefix + "status";
                    status["converterInstalled"] = Installed;
                    status["outfit"] = JObject.FromObject(OutfitTools.Status);
                    if (args["prefabQuery"] != null) status["prefabs"] = FindPrefabs(args["prefabQuery"]);
                    status["requirements"] = "VCC-MCP VRM module, UniVRM 0.131.2 (VRM0), lilToon >=2.3.4";
                    status["dependencies"] = JObject.FromObject(Dependencies());
                    status["destinations"] = new JArray("both", "warudo", "vseeface");
                    status["avatars"] = JArray.FromObject(UnityEngine.Object.FindObjectsOfType<VRCAvatarDescriptor>(true)
                        .Select(d => new { instanceId = d.gameObject.GetInstanceID(), d.name, scene = d.gameObject.scene.name }));
                    return status;
                case Prefix + "inspect": return Inspect(Source(args));
                case Prefix + "export": return Export(Source(args), (string)args["author"], (string)args["title"], ParseTarget(args["target"]));
                case Prefix + "validate": return VrmReport.Read((string)args["vrm"]);
                default: throw McpServer.Tools.UnknownTool();
            }
        }

        internal static GameObject Source(JObject args)
        {
            if ((args["prefab"] == null) == (args["instanceId"] == null))
                throw new ArgumentException("Supply exactly one prefab or instanceId.");
            if (args["prefab"] != null)
            {
                string path = (string)args["prefab"];
                CheckPath(path, "Assets/", ".prefab");
                return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
            var go = EditorUtility.InstanceIDToObject((int)args["instanceId"]) as GameObject;
            if (!go || !go.scene.isLoaded || EditorSceneManager.IsPreviewScene(go.scene))
                throw new ArgumentException("Check the instanceId in 3davatar_status.");
            return go;
        }

        internal static void CheckPath(string path, string prefix, string extension)
        {
            if (path == null || !path.StartsWith(prefix, StringComparison.Ordinal) ||
                !path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) || path.Contains("\\") ||
                path.Contains(":") || path.Split('/').Any(p => p == "" || p == "." || p == ".." || p.EndsWith(" ") || p.EndsWith(".")))
                throw new ArgumentException("Expected " + prefix + "..." + extension);
            string current = "";
            foreach (string part in path.Split('/'))
            {
                current = Path.Combine(current, part);
                if ((Directory.Exists(current) || File.Exists(current)) &&
                    (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new ArgumentException("Linked paths are not supported.");
            }
        }

        internal static GameObject Root(GameObject source)
        {
            if (!source) throw new ArgumentException("아바타 프리팹 또는 씬 오브젝트를 선택하세요.");
            var descriptors = source.GetComponentsInChildren<VRCAvatarDescriptor>(true);
            if (descriptors.Length != 1) throw new ArgumentException("VRCAvatarDescriptor가 하나인 아바타를 선택하세요.");
            return descriptors[0].gameObject;
        }

        internal static bool Humanoid(GameObject root)
        {
            var animator = root.GetComponent<Animator>();
            return animator && animator.avatar && animator.avatar.isValid && animator.avatar.isHuman;
        }

        internal static object Inspect(GameObject source)
        {
            var root = Root(source);
            var meshes = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh).ToArray();
            return new
            {
                root.name, humanoid = Humanoid(root), standee = StandeeTools.IsStandee(root), converterInstalled = Installed,
                meshes = meshes.Select(r => new { r.name, shapes = r.sharedMesh.blendShapeCount,
                    shaders = r.sharedMaterials.Select(m => m && m.shader ? m.shader.name : "Missing").Distinct() }).ToArray(),
                mapping = Installed && Humanoid(root) && !StandeeTools.IsStandee(root) ? Analyze(root) : null
            };
        }

        internal static JObject Export(GameObject source, string author, string title, Destination target)
        {
            var root = Root(source);
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                EditorApplication.isUpdating || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("컴파일, 재생 및 프리팹 편집이 끝난 후 변환하세요.");
            if (!Humanoid(root) || !root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r => r.sharedMesh))
                throw new ArgumentException("유효한 Humanoid 리그와 스킨 메시가 필요합니다.");
            if (string.IsNullOrWhiteSpace(author)) throw new ArgumentException("VRM 저작자 이름을 입력하세요.");
            if (!Installed) throw new InvalidOperationException("3davatar_status에서 필요한 변환 모듈을 확인하세요.");
            if (StandeeTools.IsStandee(root))
                throw new ArgumentException("2D 등신대는 3D 방송용 변환 대상에서 제외됩니다.");
            string folder = Folder(target);
            string output = "Avatar_" + Guid.NewGuid().ToString("N");
            string path = $"{folder}/{output}/{output}.vrm";
            CheckPath(path, folder + "/", ".vrm");
            if (Directory.Exists($"{folder}/{output}")) throw new IOException("Output already exists.");
            var result = ConvertAvatar(root, author.Trim(), string.IsNullOrWhiteSpace(title) ? root.name : title.Trim(), output, target);
            if ((string)result["vrm"] != path) throw new IOException("Unexpected export path.");
            result["destination"] = target.ToString().ToLowerInvariant();
            result["usage"] = target switch
            {
                Destination.VSeeFace => "Load the .vrm in VSeeFace.",
                Destination.Warudo => "Copy the .vrm into the Warudo data folder under Characters.",
                _ => "Load the .vrm in VSeeFace or copy it into Warudo's Characters folder."
            };
            result["validation"] = JObject.FromObject(VrmReport.Read(path));
            return result;
        }
    }
}
