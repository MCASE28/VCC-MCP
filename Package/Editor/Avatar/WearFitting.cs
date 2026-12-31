using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace VccMcp.Editor
{
    internal sealed class WearDraft
    {
        internal GameObject Avatar;
        internal readonly List<WearSlot> Slots = new List<WearSlot>();
        internal string[] Hide, Shrink;
        internal IEnumerable<WearSlot> Filled => Slots.Where(s => s.Prefab).OrderBy(s => s.Number);
    }

    internal static class WearFitting
    {
        // Use presets only for intact items. Generic replacements follow the parts that actually won.
        internal static JObject BaseOptions(GameObject copy, WearDraft draft, WearSlot[] used, JArray conflicts)
        {
            var reports = used.Select(s => OutfitOptions.Inspect(copy, s.Prefab, true)).ToArray();
            // Omitting a ribbon should not discard the settings for a still-intact dress.
            var preset = reports.Where((r, i) => (bool)r["presetMatched"] &&
                used[i].Parts.All(p => !p.Enabled || p.Detected == WearRole.Accessory ||
                    p.Active && !p.Overlap && p.Role == p.Detected)).ToArray();
            var options = (JObject)reports[0].DeepClone();
            var hidden = preset.SelectMany(p => p["hidden"].Values<string>()).ToHashSet();
            var replacing = used.SelectMany(s => s.Active).Where(p => !p.Overlap).ToArray();
            var zones = replacing.SelectMany(WearResolver.Occupied).ToHashSet();
            var warnings = new JArray(preset.SelectMany(p => p["warnings"].Values<string>()).Distinct());
            foreach (string path in options["renderers"].Values<string>())
            {
                if (hidden.Contains(path)) continue;
                var baseTransform = copy.transform.Find(path);
                var role = WearParts.Identify(baseTransform.name);
                if (role == WearRole.Unknown || role == WearRole.Accessory || role == WearRole.HairAccessory) continue;
                var area = WearParts.Area(baseTransform.name, baseTransform.GetComponent<Renderer>(), role);
                var occupied = WearResolver.Zones(role, area).ToArray();
                if (occupied.Length == 0 || !occupied.Any(zones.Contains)) continue;
                bool uncertain = WearParts.HasArea(role) && (area == WearArea.Unknown ||
                    replacing.Any(p => p.Role == role && p.Area == WearArea.Unknown));
                if (occupied.All(zones.Contains) && !uncertain) hidden.Add(path);
                else if (draft.Hide == null)
                    conflicts.Add(new JObject { ["kind"] = "base", ["slot"] = 0, ["path"] = path,
                        ["message"] = $"기존 {path}의 교체 범위를 확인하세요. 기존 메시 목록에서 유지 또는 전체 숨김을 선택하세요." });
            }
            options["presetMatched"] = preset.Length > 0;
            options["hidden"] = new JArray(hidden.OrderBy(p => p, StringComparer.Ordinal));
            options["shrink"] = new JArray(preset.SelectMany(p => p["shrink"].Values<string>()).Distinct());
            options["releaseCorset"] = preset.Any(p => (bool)p["releaseCorset"]);
            options["warnings"] = warnings;
            OutfitOptions.ApplySelection(copy, options, draft.Hide, draft.Shrink);
            var shoes = used.Where(s => s.Active.Any(p => p.Role == WearRole.Shoes)).ToArray();
            var body = OutfitOptions.Body(copy);
            var pose = FootKeys(body);
            bool available = shoes.Length > 0 && pose.Keys.Any(k => k != "Shrink_Foot");
            bool flat = shoes.Any(s => s.FlatFeet);
            bool applied = flat && available && !options["shrink"].Values<string>().Contains("Shrink_Foot");
            if (flat && !applied)
                conflicts.Add(new JObject { ["kind"] = "feet", ["slot"] = shoes.First(s => s.FlatFeet).Number,
                    ["message"] = !available ? "이 아바타에는 지원하는 힐 자세 키가 없습니다." : "평발 보정과 Shrink_Foot를 동시에 적용할 수 없습니다." });
            else if (flat)
                foreach (var key in pose.Keys) OutfitOptions.SetShape(body, key, 0);
            else if (available && pose.Any(k => k.Key != "Shrink_Foot" && Mathf.Abs(k.Value) > .01f))
                warnings.Add(string.Join(", ", pose.Where(k => Mathf.Abs(k.Value) > .01f).Select(k => $"{k.Key} {k.Value:0.#}")) +
                    " 적용 중입니다. 운동화 아래로 발이 보이면 신발 슬롯에서 힐 자세 해제를 확인하세요.");
            options["footPose"] = JObject.FromObject(new { available, original = pose, applied });
            return options;
        }

        // Explicit, reversible shape settings. Never rotate or translate the avatar's feet.
        static Dictionary<string, float> FootKeys(SkinnedMeshRenderer body)
        {
            var values = new Dictionary<string, float>();
            if (body && body.sharedMesh)
                foreach (var key in new[] { "Toe_heels", "Toe_highheels", "Shrink_Foot" })
                {
                    int i = body.sharedMesh.GetBlendShapeIndex(key);
                    if (i >= 0) values.Add(key, body.GetBlendShapeWeight(i));
                }
            return values;
        }

        internal static bool FlatFeetMatch(GameObject avatar)
        {
            var keys = FootKeys(OutfitOptions.Body(avatar));
            return keys.Keys.Any(k => k != "Shrink_Foot") && keys.Values.All(v => Mathf.Approximately(v, 0));
        }

        internal static bool HeadRig(GameObject item)
        {
            var skins = item.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(s => s.sharedMesh && s.bones.Length > 0).ToArray();
            return skins.Length > 0 && skins.All(s => s.rootBone && s.rootBone.IsChildOf(item.transform) &&
                WearParts.Identify(s.rootBone.name) == WearRole.Hair &&
                s.bones.All(b => b && (b == s.rootBone || b.IsChildOf(s.rootBone) || s.rootBone.IsChildOf(b))));
        }

        internal static string SuggestedBone(WearSlot slot)
        {
            if (!slot.Used || slot.Prefab.GetComponentsInChildren<MonoBehaviour>(true).Any(c => c &&
                    (c.GetType().Name == "ModularAvatarBoneProxy" || c.GetType().Name == "ModularAvatarMergeArmature"))) return null;
            if (slot.Prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(s => s.bones.Length > 0))
                return HeadRig(slot.Prefab) ? "Head" : null;
            var roles = slot.Active.Select(p => p.Role).Distinct().ToArray();
            if (roles.All(r => WearResolver.Hair.Contains(r) || r == WearRole.Hair || r == WearRole.HairAccessory ||
                r == WearRole.Headwear || r == WearRole.Earrings || r == WearRole.Glasses)) return "Head";
            if (roles.All(r => r == WearRole.Necklace)) return "Neck";
            return null;
        }

        static IEnumerable<Transform> Roots(Renderer r, bool hidden) =>
            r is SkinnedMeshRenderer s && s.bones.Length > 0 ? WearParts.UsedBones(s) ??
                (hidden ? Array.Empty<Transform>() : s.bones) : new[] { r.transform };

        // Disable an item-local PhysBone only when its entire chain belongs to hidden geometry.
        // Never turn off a transform, a collider or a chain used by the remaining parts.
        static string[] SilenceUnused(GameObject avatar, GameObject item, WearSlot slot)
        {
            var hidden = slot.Parts.Where(p => p.Enabled && !p.Active).SelectMany(p => Roots(p.Find(item), true)).ToArray();
            if (hidden.Length == 0) return Array.Empty<string>();
            var active = slot.Active.SelectMany(p => Roots(p.Find(item), false)).ToArray();
            var rig = avatar.GetComponent<Animator>();
            var humanoid = Enumerable.Range(0, (int)HumanBodyBones.LastBone).Select(i => rig.GetBoneTransform((HumanBodyBones)i))
                .Where(t => t).Select(t => t.name).ToHashSet();
            var muted = new List<string>();
            foreach (var bone in item.GetComponentsInChildren<VRCPhysBone>())
            {
                var root = bone.rootTransform ? bone.rootTransform : bone.transform;
                if (!bone.enabled || root == item.transform || !root.IsChildOf(item.transform) || humanoid.Contains(root.name) ||
                    !hidden.Any(t => t && t.IsChildOf(root)) || active.Any(t => t && t.IsChildOf(root))) continue;
                string path = bone.transform == item.transform ? "." : AnimationUtility.CalculateTransformPath(bone.transform, item.transform);
                if (path != "." && item.transform.Find(path) != bone.transform) continue;
                bone.enabled = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(bone);
                muted.Add(path);
            }
            return muted.ToArray();
        }

        internal static string Attach(GameObject copy, WearSlot slot, JObject report)
        {
            var item = (GameObject)PrefabUtility.InstantiatePrefab(slot.Prefab, copy.scene);
            string name = GameObjectUtility.GetUniqueNameForSibling(copy.transform, slot.Prefab.name);
            item.transform.SetParent(copy.transform, false);
            item.name = name;
            item.SetActive(true);
            PrefabUtility.RecordPrefabInstancePropertyModifications(item);
            foreach (var part in slot.Parts.Where(p => p.Enabled))
            {
                var renderer = part.Find(item);
                if (!renderer) throw new ArgumentException("메시 경로를 다시 확인하세요. " + part.Path);
                if (!part.Active) renderer.enabled = false;
                else if (renderer is SkinnedMeshRenderer skin)
                    foreach (var key in part.HideShapes)
                        skin.SetBlendShapeWeight(skin.sharedMesh.GetBlendShapeIndex(key), 100);
                if (!part.Active || part.HideShapes.Count > 0) PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            slot.Binding = OutfitTools.BindWear(copy, item, true, slot.Bone ?? SuggestedBone(slot));
            slot.DisabledPhysics = SilenceUnused(copy, item, slot);
            var skirt = new JObject { ["presetMatched"] = (bool)report["presetMatched"] && slot.Active.Any(p =>
                p.Role == WearRole.Bottom || p.Role == WearRole.Dress) };
            OutfitOptions.Skirt(skirt, item, slot.AdjustSkirt);
            slot.SkirtAvailable = (bool)skirt["skirtAvailable"];
            slot.SkirtAdjusted = (bool)skirt["adjustSkirt"];
            if (name != slot.Prefab.name)
                ((JArray)report["warnings"]).Add($"{slot.Number}번은 같은 이름이 있어 {name}으로 배치했습니다. 기존 FX 경로를 확인하세요.");
            return name;
        }
    }
}
