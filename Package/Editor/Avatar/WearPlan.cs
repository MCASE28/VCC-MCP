using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.Core;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace VccMcp.Editor
{
    internal static class WearPlan
    {
        internal const int MaxSlots = 32;

        internal static JObject Describe(WearSlot slot, string name = null) => JObject.FromObject(new
        {
            slot = slot.Number, prefab = AssetDatabase.GetAssetPath(slot.Prefab), name, active = slot.Used,
            allowOverlap = slot.AllowOverlap, flatFeet = slot.FlatFeet, bone = slot.Bone, suggestedBone = WearFitting.SuggestedBone(slot),
            parts = slot.Parts.Select(p => p.Describe()), binding = slot.Binding, disabledPhysics = slot.DisabledPhysics,
            skirtAvailable = slot.SkirtAvailable, adjustSkirt = slot.SkirtAdjusted
        });

        // Recheck input assets, scene state and the resolved plan before previewing or committing.
        internal static string Revision(WearDraft draft)
        {
            string Asset(GameObject go) => AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(go)).ToString();
            var avatar = draft.Avatar;
            if (!avatar) throw new ArgumentException("착용할 아바타를 선택하세요.");
            string source = EditorUtility.IsPersistent(avatar) ? Asset(avatar) :
                avatar.scene.handle + "/" + avatar.GetInstanceID() + "/" + string.Join(",",
                    avatar.GetComponentsInChildren<Component>(true).Where(c => c)
                        .Select(c => c.GetInstanceID() + "." + EditorUtility.GetDirtyCount(c.GetInstanceID())));
            return source + ":" + string.Join(",", draft.Filled.Select(s => Asset(s.Prefab)));
        }

        internal static JObject Run(WearDraft draft, bool save = false, Action<GameObject> preview = null, JObject reviewed = null)
        {
            OutfitTools.CheckEditor();
            var slots = draft.Filled.ToArray();
            if (slots.Length == 0 || slots.Any(s => s.Number < 1 || s.Number > MaxSlots) ||
                slots.Select(s => s.Number).Distinct().Count() != slots.Length)
                throw new ArgumentException($"1~{MaxSlots} 사이의 서로 다른 착용 슬롯 번호를 지정하세요.");
            foreach (var slot in slots)
            {
                WearParts.Scan(slot);
                slot.Binding = null;
                slot.SkirtAvailable = slot.SkirtAdjusted = false;
                slot.DisabledPhysics = Array.Empty<string>();
            }
            var conflicts = new JArray();
            WearResolver.Resolve(slots, conflicts);
            var used = slots.Where(s => s.Used).ToArray();
            if (used.Length == 0) conflicts.Add(new JObject { ["kind"] = "empty", ["message"] = "착용할 파츠가 없습니다." });
            return OutfitTools.WithCopy(draft.Avatar, copy =>
            {
                var plan = WearFitting.BaseOptions(copy, draft, used.Length == 0 ? slots : used, conflicts);
                var items = new JArray();
                foreach (var s in slots)
                {
                    string name = null;
                    if (s.Used)
                    {
                        try { name = WearFitting.Attach(copy, s, plan); }
                        catch (ArgumentException e)
                        {
                            conflicts.Add(new JObject { ["kind"] = "binding", ["slot"] = s.Number,
                                ["message"] = $"{s.Number}번 · {e.Message}" });
                        }
                    }
                    items.Add(Describe(s, name));
                }
                plan["slots"] = items;
                plan["conflicts"] = conflicts;
                plan["canApply"] = !conflicts.Any();
                if (!save && preview == null) return plan;
                if (conflicts.Any()) throw new ArgumentException((string)conflicts[0]["message"]);
                if (reviewed == null || !JToken.DeepEquals(plan, reviewed))
                    throw new InvalidOperationException("착용 결과가 바뀌었습니다. 다시 검사하세요.");
                preview?.Invoke(copy);
                if (!save) return plan;

                var receipt = new JObject
                {
                    ["slots"] = new JArray(items.Where(s => (bool)s["active"]).Select(s => new JObject
                    {
                        ["slot"] = s["slot"], ["name"] = s["name"], ["prefab"] = s["prefab"],
                        ["active"] = new JArray(s["parts"].Where(p => (bool)p["active"]).Select(p => p["path"])),
                        ["shapes"] = new JArray(s["parts"].Where(p => p["hideShapes"].Any())
                            .Select(p => new JObject { ["path"] = p["path"], ["keys"] = p["hideShapes"] })),
                        ["disabledPhysics"] = s["disabledPhysics"], ["skirt"] = s["adjustSkirt"],
                        ["proxies"] = s["binding"]["proxies"], ["bones"] = s["binding"]["bones"]
                    })),
                    ["hidden"] = plan["hidden"], ["shrink"] = plan["shrink"], ["flatFeet"] = plan["footPose"]["applied"]
                };
                var output = OutfitTools.Save(copy, copy.name + "_" + (used.Length == 1 ? used[0].Prefab.name : "Wear"),
                    plan, path => Validate(path, receipt));
                output["receipt"] = receipt;
                return output;
            });
        }

        internal static JObject Validate(string path, JObject receipt)
        {
            OutfitTools.CheckEditor();
            VSeeFaceTools.CheckPath(path, OutfitTools.Folder + "/", ".prefab");
            if (receipt?["slots"] is not JArray slots || !slots.Any() || slots.Count > MaxSlots ||
                slots.Select(s => (string)s["name"]).Distinct().Count() != slots.Count)
                throw new ArgumentException("저장 결과의 receipt를 지정하세요.");
            var asset = OutfitTools.Avatar(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var avatar = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
                if (avatar.GetComponentsInChildren<PipelineManager>(true).Any(p => !string.IsNullOrEmpty(p.blueprintId)))
                    throw new IOException("착장 사본에 업로드 ID가 있습니다.");
                var hidden = OutfitTools.List(receipt["hidden"], "hidden") ?? throw new ArgumentException("hidden");
                var shrink = OutfitTools.List(receipt["shrink"], "shrink") ?? throw new ArgumentException("shrink");
                if (hidden.Any(p => avatar.transform.Find(p)?.GetComponent<Renderer>()?.enabled != false) ||
                    shrink.Except(OutfitOptions.Shrunk(avatar)).Any()) throw new IOException("기존 메시 또는 체형 설정이 일치하지 않습니다.");
                if ((bool?)receipt["flatFeet"] == true && !WearFitting.FlatFeetMatch(avatar))
                    throw new IOException("저장된 발 자세를 확인하세요.");
                var results = new JArray();
                foreach (var item in slots)
                {
                    string source = (string)item["prefab"], name = (string)item["name"];
                    VSeeFaceTools.CheckPath(source, "Assets/", ".prefab");
                    var clothing = AssetDatabase.LoadAssetAtPath<GameObject>(source);
                    OutfitTools.CheckClothing(clothing, true);
                    var child = avatar.transform.Find(name);
                    if (!child || child.parent != avatar.transform || !child.gameObject.activeInHierarchy ||
                        PrefabUtility.GetCorrespondingObjectFromSourceAtPath(child.gameObject, source) != clothing)
                        throw new IOException("착용 프리팹 연결을 확인하세요. " + name);
                    var current = child.GetComponentsInChildren<Renderer>().Where(r => WearParts.IsGeometry(r) && r.enabled && !r.forceRenderingOff)
                        .Select(r => r.transform == child ? "." : AnimationUtility.CalculateTransformPath(r.transform, child)).ToHashSet();
                    if (current.Count == 0 || !current.SetEquals(OutfitTools.List(item["active"], "active")))
                        throw new IOException("저장된 착용 파츠가 다릅니다. " + name);
                    foreach (var shape in item["shapes"])
                    {
                        string keyPath = (string)shape["path"];
                        var skin = (keyPath == "." ? child : child.Find(keyPath))?.GetComponent<SkinnedMeshRenderer>();
                        foreach (string key in shape["keys"].Values<string>())
                        {
                            int index = skin && skin.sharedMesh ? skin.sharedMesh.GetBlendShapeIndex(key) : -1;
                            if (index < 0 || !Mathf.Approximately(skin.GetBlendShapeWeight(index), 100))
                                throw new IOException("저장된 쉐이프키가 다릅니다. " + key);
                        }
                    }
                    foreach (string bone in item["disabledPhysics"].Values<string>())
                        if ((bone == "." ? child : child.Find(bone))?.GetComponents<VRCPhysBone>().Any(p => !p.enabled) != true)
                            throw new IOException("저장된 물리 설정이 다릅니다. " + bone);
                    if ((bool)item["skirt"] && !OutfitOptions.SkirtAdjusted(child.gameObject))
                        throw new IOException("착석 보정이 일치하지 않습니다. " + name);
                    var binding = OutfitTools.BindWear(avatar, child.gameObject, false, null);
                    if (!JToken.DeepEquals(item["proxies"], binding["proxies"]) || (int)item["bones"] != (int)binding["bones"])
                        throw new IOException("저장된 부착 본 또는 MA 연결이 다릅니다. " + name);
                    results.Add(new JObject { ["slot"] = item["slot"], ["name"] = name, ["meshes"] = current.Count,
                        ["binding"] = binding });
                }
                return new JObject { ["slots"] = results, ["hidden"] = new JArray(hidden), ["shrink"] = new JArray(shrink) };
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}
