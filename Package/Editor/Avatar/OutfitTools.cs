using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.Core;
using VRC.SDK3.Avatars.Components;
using Object = UnityEngine.Object;

[assembly: InternalsVisibleTo("VccMcp.Outfit.Editor")]

namespace VccMcp.Editor
{
    internal static class OutfitTools
    {
        internal const string Prefix = "3davatar_outfit_";
        internal const string Folder = "Assets/VCC-MCP/Outfits";
        internal const string Guide =
            "For legacy single outfits check outfit.available in 3davatar_status. Optionally pass prefabQuery to find imported prefabs by name or folder. Search results do not imply compatibility. " +
            "Use 3davatar_outfit_inspect with a prefab or instanceId and an outfit prefab made for that rig. " +
            "Review hidden renderers, shrink keys and adjustSkirt. Set adjustSkirt=false to retain the original physics. " +
            "3davatar_outfit_apply creates a separate prefab with Modular Avatar, without placing it or retaining the upload ID. " +
            "Call 3davatar_outfit_validate with the returned prefab and original outfit. Check clipping in motion and existing FX toggles separately.";
        // Registered only by the optional MA assembly. The converter and 2D tools stay independent.
        internal static Func<GameObject, GameObject, bool, JObject> Bind;
        internal static Func<GameObject, GameObject, bool, string, JObject> BindWear;
        internal static object Status => new { available = Bind != null, requirements = "Modular Avatar >=1.12.0 with NDMF",
            wear = new { available = BindWear != null, maxSlots = WearPlan.MaxSlots, panelRevision = WearTools.PanelRevision,
                filledSlots = WearTools.Panel.Filled.Count(), meshEditing = false },
            modularAvatar = UnityEditor.PackageManager.PackageInfo
            .FindForAssetPath("Packages/nadena.dev.modular-avatar/package.json")?.version, output = Folder };

        static readonly object outfit = new { type = "string", description = "Corresponding outfit .prefab under Assets/" };
        static readonly object options = new
        {
            prefab = new { type = "string", description = "Avatar prefab under Assets/, omit for scene instance" },
            instanceId = new { type = "integer", description = "Scene avatar from 3davatar_status, omit for prefab" },
            outfit,
            hide = new { type = "array", items = new { type = "string" }, uniqueItems = true,
                description = "Existing skinned renderer paths to disable. Omit for recommendations when available, [] keeps all." },
            shrink = new { type = "array", items = new { type = "string" }, uniqueItems = true,
                description = "Keys from shrinkKeys to set to 100. Omit for suggested keys, [] skips." },
            adjustSkirt = new { type = "boolean",
                description = "Tune front skirt PhysBones only when inspect reports skirtAvailable. False retains the original physics." }
        };
        internal static readonly object[] Catalog =
        {
            StandeeTools.Tool(Prefix + "inspect", "Check outfit binding on a temporary copy. Lists clothing and body options.", options, "outfit"),
            StandeeTools.Tool(Prefix + "apply", "Save a newly dressed copy under Assets/VCC-MCP/Outfits. No scene placement.", options, "outfit"),
            StandeeTools.Tool(Prefix + "validate", "Reopen a generated avatar and check the nested outfit and its armature.",
                new { prefab = new { type = "string" }, outfit }, "prefab", "outfit")
        };

        internal static string[] List(JToken token, string key)
        {
            if (token == null) return null;
            if (token is not JArray values || values.Any(v => v.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)v))
                || values.Values<string>().Distinct().Count() != values.Count)
                throw new ArgumentException(key + " 항목을 중복 없는 문자열 배열로 지정하세요.");
            return values.Values<string>().ToArray();
        }

        internal static object Call(string name, JObject args)
        {
            if (name != Prefix + "apply" && name != Prefix + "inspect" && name != Prefix + "validate")
                throw McpServer.Tools.UnknownTool();
            string path = (string)args["outfit"];
            VSeeFaceTools.CheckPath(path, "Assets/", ".prefab");
            var clothing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (name == Prefix + "validate") return Validate((string)args["prefab"], clothing);
            if (args["adjustSkirt"] != null && args["adjustSkirt"].Type != JTokenType.Boolean)
                throw new ArgumentException("adjustSkirt 값은 true 또는 false로 지정하세요.");
            return Fit(VSeeFaceTools.Source(args), clothing, name == Prefix + "apply",
                List(args["hide"], "hide"), List(args["shrink"], "shrink"), (bool?)args["adjustSkirt"]);
        }

        internal static void CheckEditor()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                EditorApplication.isUpdating || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("재생, 컴파일, 프리팹 편집을 마친 뒤 실행하세요.");
            if (Bind == null) throw new InvalidOperationException("VCC에서 Modular Avatar 1.12 이상과 NDMF를 설치하세요.");
        }

        internal static void CheckClothing(GameObject clothing, bool allowRigid = false)
        {
            if (!clothing || clothing.transform.parent || !PrefabUtility.IsPartOfPrefabAsset(clothing))
                throw new ArgumentException("프로젝트에서 착용 프리팹의 루트를 선택하세요.");
            VSeeFaceTools.CheckPath(AssetDatabase.GetAssetPath(clothing), "Assets/", ".prefab");
            if (clothing.name.Contains("/") || clothing.GetComponentInChildren<VRCAvatarDescriptor>(true) ||
                clothing.GetComponentInChildren<PipelineManager>(true))
                throw new ArgumentException("아바타 본체는 착용 슬롯에 넣을 수 없습니다.");
            if (clothing.GetComponentsInChildren<Transform>(true).Any(t =>
                GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) > 0))
                throw new ArgumentException("의상에 누락된 스크립트가 있습니다. 제작자가 지정한 패키지를 설치하세요.");
            // MA outfits may contain an empty renderer with no bones as a material holder.
            if (clothing.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r => !r.sharedMesh && r.bones.Length != 0))
                throw new ArgumentException("의상에 누락된 스킨 메시가 있습니다.");
            var meshes = Meshes(clothing);
            if (!allowRigid && !meshes.Any(r => r.enabled && r.bones.Length > 0))
                throw new ArgumentException("본에 연결된 스킨 메시가 있는 의상이 필요합니다.");
            if (allowRigid)
                foreach (var r in clothing.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!r.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh)
                        throw new ArgumentException(r.name + " 메시가 없습니다.");
                    CheckMaterials(r, filter.sharedMesh);
                }
            foreach (var r in meshes)
            {
                CheckMaterials(r, r.sharedMesh);
                if (r.bones.Any(b => !b || !b.IsChildOf(clothing.transform)))
                    throw new ArgumentException(r.name + " 착용 본이 없거나 프리팹 외부에 있습니다.");
            }

            void CheckMaterials(Renderer r, Mesh mesh)
            {
                if (r.sharedMaterials.Length < mesh.subMeshCount ||
                    r.sharedMaterials.Any(m => !m || !m.shader || m.shader.name == "Hidden/InternalErrorShader"))
                    throw new ArgumentException(r.name + " 재질 또는 셰이더가 없습니다. 의상 재질과 lilToon을 확인하세요.");
            }
        }

        static SkinnedMeshRenderer[] Meshes(GameObject obj) =>
            obj.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh).ToArray();

        internal static GameObject Avatar(GameObject source)
        {
            var avatar = VSeeFaceTools.Root(source);
            if (!VSeeFaceTools.Humanoid(avatar) || StandeeTools.IsStandee(avatar) || Meshes(avatar).Length == 0)
                throw new ArgumentException("Humanoid 리그와 스킨 메시를 가진 3D 아바타를 선택하세요.");
            if (EditorUtility.IsPersistent(avatar))
            {
                VSeeFaceTools.CheckPath(AssetDatabase.GetAssetPath(avatar), "Assets/", ".prefab");
                if (avatar.transform.parent) throw new ArgumentException("아바타 루트가 최상위인 프리팹을 사용하세요.");
            }
            else if (!avatar.scene.isLoaded || EditorSceneManager.IsPreviewScene(avatar.scene))
                throw new ArgumentException("현재 씬의 아바타를 선택하세요.");
            return avatar;
        }

        internal static JObject Fit(GameObject source, GameObject clothing, bool save,
            string[] hide = null, string[] shrink = null, bool? adjustSkirt = null, Action<GameObject> preview = null)
        {
            CheckClothing(clothing);
            return WithCopy(source, copy =>
            {
                if (copy.transform.Find(clothing.name))
                    throw new ArgumentException("같은 이름의 의상이 이미 있습니다. 다른 프리팹을 선택하세요.");
                var plan = OutfitOptions.Apply(copy, clothing, hide, shrink);
                var item = (GameObject)PrefabUtility.InstantiatePrefab(clothing, copy.scene);
                item.transform.SetParent(copy.transform, false);
                item.SetActive(true);
                PrefabUtility.RecordPrefabInstancePropertyModifications(item);
                if (!Meshes(item).Any(r => r.enabled && r.gameObject.activeInHierarchy))
                    throw new ArgumentException("활성화된 의상 메시가 없습니다.");
                plan["outfit"] = AssetDatabase.GetAssetPath(clothing);
                plan["binding"] = Bind(copy, item, true);
                OutfitOptions.Skirt(plan, item, adjustSkirt);
                if (!save)
                {
                    preview?.Invoke(copy);
                    return plan;
                }

                return Save(copy, copy.name + "_" + clothing.name, plan, path =>
                {
                    var check = Validate(path, clothing);
                    if (!plan["hidden"].Values<string>().All(s => check["disabled"].Values<string>().Contains(s)) ||
                        !plan["shrink"].Values<string>().All(s => check["shrunk"].Values<string>().Contains(s)) ||
                        ((bool)plan["adjustSkirt"] && !(bool)check["skirtAdjusted"]))
                        throw new IOException("저장된 의상 또는 체형 설정이 일치하지 않습니다.");
                    return check;
                });
            });
        }

        // Both fitting flows edit a temporary avatar. Never move the source into a preview scene.
        internal static T WithCopy<T>(GameObject source, Func<GameObject, T> operation)
        {
            CheckEditor();
            var original = Avatar(source);
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                GameObject copy;
                if (EditorUtility.IsPersistent(original))
                    copy = (GameObject)PrefabUtility.InstantiatePrefab(original, scene);
                else
                {
                    // Instantiate directly under a preview parent to keep the active scene clean.
                    var holder = EditorUtility.CreateGameObjectWithHideFlags("Outfit preview", HideFlags.HideAndDontSave);
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(holder, scene);
                    copy = Object.Instantiate(original, holder.transform, false);
                    copy.transform.SetParent(null, false);
                }
                copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                copy.SetActive(true);
                copy.name = original.name;
                foreach (var pipeline in copy.GetComponentsInChildren<PipelineManager>(true))
                {
                    pipeline.blueprintId = "";
                    PrefabUtility.RecordPrefabInstancePropertyModifications(pipeline);
                }
                return operation(copy);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        internal static JObject Save(GameObject copy, string label, JObject plan, Func<string, JObject> validate)
        {
            string safe = new string(label.Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-').Take(60).ToArray());
            string path = $"{Folder}/{safe}_{Guid.NewGuid():N}.prefab";
            VSeeFaceTools.CheckPath(path, Folder + "/", ".prefab");
            if (File.Exists(path)) throw new IOException("이미 존재하는 출력 경로입니다.");
            if (!AssetDatabase.IsValidFolder("Assets/VCC-MCP")) AssetDatabase.CreateFolder("Assets", "VCC-MCP");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/VCC-MCP", "Outfits");
            try
            {
                if (!PrefabUtility.SaveAsPrefabAsset(copy, path)) throw new IOException("착장 프리팹 저장에 실패했습니다.");
                plan["validation"] = validate(path);
                plan["prefab"] = path;
                return plan;
            }
            catch
            {
                AssetDatabase.DeleteAsset(path);
                throw;
            }
        }

        internal static JObject Validate(string path, GameObject clothing)
        {
            CheckEditor();
            VSeeFaceTools.CheckPath(path, Folder + "/", ".prefab");
            CheckClothing(clothing);
            var asset = Avatar(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var copy = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
                var child = copy.transform.Find(clothing.name);
                if (!child) throw new ArgumentException("저장한 아바타에 해당 의상이 없습니다. " + clothing.name);
                // The immediate source is the outer avatar prefab. Check the nested asset itself.
                if (PrefabUtility.GetCorrespondingObjectFromSourceAtPath(child.gameObject, AssetDatabase.GetAssetPath(clothing)) != clothing)
                    throw new ArgumentException("지정한 의상 프리팹 연결이 끊어졌습니다. " + clothing.name);
                if (!Meshes(child.gameObject).Any(r => r.enabled && r.gameObject.activeInHierarchy))
                    throw new ArgumentException("활성화된 의상 메시가 없습니다.");
                if (copy.GetComponentsInChildren<PipelineManager>(true).Any(p => !string.IsNullOrEmpty(p.blueprintId)))
                    throw new ArgumentException("착장 사본에 업로드 ID가 연결되어 있습니다.");
                var binding = Bind(copy, child.gameObject, false);
                return JObject.FromObject(new { binding,
                    disabled = Meshes(copy).Where(r => !r.enabled).Select(r => AnimationUtility.CalculateTransformPath(r.transform, copy.transform)),
                    shrunk = OutfitOptions.Shrunk(copy), skirtAdjusted = OutfitOptions.SkirtAdjusted(child.gameObject),
                    meshes = Meshes(child.gameObject).Length });
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}
