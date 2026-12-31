using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace VccMcp.Editor
{
    [InitializeOnLoad]
    internal static class OutfitBinding
    {
        static OutfitBinding()
        {
            OutfitTools.Bind = (avatar, item, setup) => Check(avatar, item, setup, false, null);
            OutfitTools.BindWear = (avatar, item, setup, bone) => Check(avatar, item, setup, true, bone);
        }

        static void CheckShape(SkinnedMeshRenderer mesh, string key)
        {
            if (!mesh || !mesh.sharedMesh || mesh.sharedMesh.GetBlendShapeIndex(key) < 0)
                throw new ArgumentException("의상의 체형 연결을 확인할 수 없습니다. " + key);
        }

        static JObject Check(GameObject avatar, GameObject item, bool setup, bool wear, string attachment)
        {
            var animator = avatar.GetComponent<Animator>();
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            if (!hips || !hips.parent || hips.parent == avatar.transform)
                throw new ArgumentException("아바타의 Armature와 Hips 본을 확인하세요.");
            var merges = item.GetComponentsInChildren<ModularAvatarMergeArmature>(true);
            var proxies = wear ? item.GetComponentsInChildren<ModularAvatarBoneProxy>(true) : Array.Empty<ModularAvatarBoneProxy>();
            var armature = item.transform.Find(hips.parent.name);
            var skins = item.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(r => r.sharedMesh && (!wear || r.enabled && r.gameObject.activeInHierarchy)).ToArray();
            bool needsMerge = merges.Length == 0 && (!wear || (skins.Any(r => r.bones.Length > 0) &&
                armature && armature.Find(hips.name) && !proxies.Any(p => p.isActiveAndEnabled && armature.IsChildOf(p.transform))));
            bool added = needsMerge;
            if (wear && !string.IsNullOrEmpty(attachment) && setup)
            {
                if (merges.Length > 0 || proxies.Length > 0 || needsMerge ||
                    skins.Any(r => r.bones.Length > 0) && !(attachment == "Head" && WearFitting.HeadRig(item)))
                    throw new ArgumentException("기존 MA 또는 스킨 본이 있는 프리팹에 부착 본을 덮어쓸 수 없습니다.");
                if (!Enum.TryParse(attachment, out HumanBodyBones id) || id == HumanBodyBones.LastBone || !animator.GetBoneTransform(id))
                    throw new ArgumentException("아바타에서 부착 본을 찾을 수 없습니다. " + attachment);
                var proxy = item.AddComponent<ModularAvatarBoneProxy>();
                proxy.boneReference = id;
                proxy.attachmentMode = BoneProxyAttachmentMode.AsChildKeepWorldPose;
                PrefabUtility.RecordPrefabInstancePropertyModifications(proxy);
                proxies = new[] { proxy };
                added = true;
            }
            if (needsMerge)
            {
                if (!setup) throw new ArgumentException("저장한 의상에 MA Merge Armature가 없습니다.");
                // Plain fitted outfits must share the original skeleton. Do not guess by nearest bone.
                if (!armature || !armature.Find(hips.name))
                    throw new ArgumentException("대응하는 의상 Armature/Hips가 없습니다. 대상 아바타 전용 프리팹을 확인하세요.");
                var merge = armature.gameObject.AddComponent<ModularAvatarMergeArmature>();
                merge.mergeTarget.Set(hips.parent.gameObject);
                merge.LockMode = ArmatureLockMode.BaseToMerge;
                PrefabUtility.RecordPrefabInstancePropertyModifications(merge);
                merges = new[] { merge };
            }

            var anchors = new HashSet<Transform>();
            foreach (var proxy in proxies.Where(p => p.isActiveAndEnabled))
            {
                var target = proxy.target;
                if (!target || !target.IsChildOf(avatar.transform) || target.IsChildOf(item.transform))
                    throw new ArgumentException("MA Bone Proxy 대상이 잘못되었습니다. " + proxy.name);
                anchors.Add(proxy.transform);
            }
            var pairs = new Dictionary<Transform, Transform>();
            foreach (var merge in merges)
            {
                var target = merge.mergeTargetObject;
                if (!merge.isActiveAndEnabled || !target || !target.transform.IsChildOf(avatar.transform) || target.transform.IsChildOf(item.transform))
                    throw new ArgumentException("MA Merge Armature 대상이 잘못되었습니다. " + merge.name);
                // Older MA releases expose the naming rules but no public mapping enumerator.
                void Match(Transform body, Transform garment)
                {
                    var children = body.Cast<Transform>().ToLookup(t => merge.prefix + t.name + merge.suffix, StringComparer.Ordinal);
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    foreach (Transform part in garment)
                    {
                        if (part.GetComponent<ModularAvatarMergeArmature>() || !children.Contains(part.name)) continue;
                        if (!seen.Add(part.name) || children[part.name].Skip(1).Any())
                            throw new ArgumentException("중복된 본 이름입니다. " + part.name);
                        var bone = children[part.name].First();
                        if (bone.IsChildOf(item.transform)) throw new ArgumentException("의상 내부를 가리키는 본입니다. " + part.name);
                        pairs.Add(part, bone);
                        Match(bone, part);
                    }
                }
                if (wear && target != hips.parent.gameObject) anchors.Add(merge.transform);
                Match(target.transform, merge.transform);
            }
            var itemBones = item.GetComponentsInChildren<Transform>(true).ToLookup(t => t.name);
            var core = new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest,
                HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
                HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
                HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftHand, HumanBodyBones.RightHand };
            var matches = new List<string>();
            bool fullRig = !wear || merges.Any(m => m.mergeTargetObject == hips.parent.gameObject);
            foreach (var id in core)
            {
                var bone = animator.GetBoneTransform(id);
                if (!bone) continue;
                var mapped = pairs.Where(p => p.Value == bone).Select(p => p.Key).ToArray();
                if (mapped.Length == 0)
                {
                    if (fullRig && (id == HumanBodyBones.Hips || itemBones.Contains(bone.name)))
                        throw new ArgumentException("아바타와 의상 본 경로가 맞지 않습니다. " + bone.name);
                    continue;
                }
                if (mapped.Any(t => Vector3.Distance(avatar.transform.InverseTransformPoint(t.position),
                    avatar.transform.InverseTransformPoint(bone.position)) > .035f))
                    throw new ArgumentException("아바타와 의상의 기본 자세 또는 크기를 확인하세요. " + bone.name);
                matches.Add(bone.name);
            }
            if (fullRig && matches.Count < 2) throw new ArgumentException("의상의 주요 본 연결이 부족합니다.");
            // Extra garment chains (ribbons, skirts) can remain as children of a mapped bone.
            bool Connected(Transform t)
            {
                for (; t && t != avatar.transform; t = t.parent)
                    if (pairs.ContainsKey(t) || anchors.Contains(t)) return true;
                return false;
            }
            foreach (var r in skins)
            {
                var bones = r.bones;
                if (bones.Length == 0 ? !wear || !Connected(r.transform) : bones.Any(b => !Connected(b)))
                    throw new ArgumentException(r.name + " 메시에 아바타와 연결되는 본이 없습니다.");
            }
            if (wear)
                foreach (var r in item.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled))
                    if (!Connected(r.transform))
                        throw new ArgumentException(r.name + " 부착 본을 지정하거나 MA Bone Proxy 연결을 확인하세요.");

            int shapes = 0;
            foreach (var sync in item.GetComponentsInChildren<ModularAvatarBlendshapeSync>(true))
                foreach (var b in sync.Bindings)
                {
                    CheckShape(b.ReferenceMesh.Get(sync)?.GetComponent<SkinnedMeshRenderer>(), b.Blendshape);
                    CheckShape(sync.GetComponent<SkinnedMeshRenderer>(), string.IsNullOrEmpty(b.LocalBlendshape) ? b.Blendshape : b.LocalBlendshape);
                    shapes++;
                }
            foreach (var changer in item.GetComponentsInChildren<ModularAvatarShapeChanger>(true))
                foreach (var s in changer.Shapes)
                {
                    CheckShape(s.Object.Get(changer)?.GetComponent<SkinnedMeshRenderer>(), s.ShapeName);
                    shapes++;
                }
            var report = JObject.FromObject(new { added, armatures = merges.Length, bones = pairs.Count, core = matches, shapes });
            if (wear) report["proxies"] = new JArray(proxies.Where(p => p.isActiveAndEnabled)
                .Select(p => AnimationUtility.CalculateTransformPath(p.target, avatar.transform)));
            return report;
        }
    }
}
