using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace VccMcp.Editor
{
    // Rig-specific suggestions live here. A different body can still use explicit renderer paths.
    internal static class OutfitOptions
    {
        // Search on demand, also after moving an imported product out of its default folder.
        internal static string[] Find(string term, bool exact = false) =>
            AssetDatabase.FindAssets("t:Prefab " + term, new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                .Where(p => exact ? string.Equals(Path.GetFileNameWithoutExtension(p), term, StringComparison.OrdinalIgnoreCase)
                    : Path.GetFileNameWithoutExtension(p).StartsWith(term, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.Ordinal).ToArray();

        internal static string[] Examples() => Find("ClassicalDress").Concat(Find("sinanotora22"))
            .Concat(Find("Melty Phantasma_Shinano", true)).ToArray();

        static SkinnedMeshRenderer Body(GameObject root) => root.transform.Find("Body_base")?.GetComponent<SkinnedMeshRenderer>();

        static IEnumerable<string> Keys(SkinnedMeshRenderer body)
        {
            if (!body || !body.sharedMesh) yield break;
            for (int i = 0; i < body.sharedMesh.blendShapeCount; i++)
            {
                string name = body.sharedMesh.GetBlendShapeName(i);
                if (name.StartsWith("Shrink_", StringComparison.Ordinal)) yield return name;
            }
        }

        internal static string[] Shrunk(GameObject root)
        {
            var body = Body(root);
            return Keys(body).Where(k => Mathf.Approximately(body.GetBlendShapeWeight(body.sharedMesh.GetBlendShapeIndex(k)), 100)).ToArray();
        }

        static void SetShape(SkinnedMeshRenderer r, string key, float weight)
        {
            int index = r.sharedMesh.GetBlendShapeIndex(key);
            if (index < 0) return;
            r.SetBlendShapeWeight(index, weight);
            PrefabUtility.RecordPrefabInstancePropertyModifications(r);
        }

        // Front chains 04..08 of the Shinano Classical Dress. Never guess from a generic skirt name.
        static VRCPhysBone[] Front(GameObject garment)
        {
            if (!garment.name.StartsWith("ClassicalDress", StringComparison.Ordinal) ||
                !garment.transform.Find("Dress") || !garment.transform.Find("Ribbon")) return null;
            var chains = garment.GetComponentsInChildren<VRCPhysBone>(true);
            if (chains.Length != 12) return null;
            var front = Enumerable.Range(4, 5).Select(i => chains.FirstOrDefault(p => p.name == $"DressSkirt_{i:00}_1")).ToArray();
            return front.All(p => p) ? front : null;
        }

        internal static void Skirt(JObject plan, GameObject garment, bool? requested)
        {
            var front = Front(garment);
            bool available = (string)plan["profile"] == "Shinano" && front != null && front.All(p =>
                p.limitType == VRCPhysBone.LimitType.Angle && Mathf.Approximately(p.maxAngleX, 40) &&
                Mathf.Approximately(p.pull, .42f) && Mathf.Approximately(p.gravity, .02f));
            plan["skirtAvailable"] = available;
            plan["adjustSkirt"] = requested ?? available;
            if (!(bool)plan["adjustSkirt"]) return;
            if (!available) throw new ArgumentException("착석 보정은 시나노용 Classical Dress의 기본 물리 설정에서만 사용할 수 있습니다.");
            for (int i = 0; i < front.Length; i++)
            {
                var p = front[i];
                int offset = i - 2;
                p.maxAngleX = Math.Abs(offset) == 2 ? 53 : 78;
                p.maxAngleXCurve = AnimationCurve.Linear(0, 1, 1, .4f);
                p.pull = .25f;
                p.stiffness = .03f;
                p.gravity = .75f;
                p.gravityCurve = AnimationCurve.Linear(0, .02f, 1, 1);
                p.gravityFalloff = 0;
                if (Math.Abs(offset) < 2)
                {
                    // Keep the middle three chains from crossing when both knees come forward.
                    p.limitType = VRCPhysBone.LimitType.Hinge;
                    p.limitRotation = new Vector3(0, -14 * offset, 0);
                    p.radius *= .85f;
                }
                PrefabUtility.RecordPrefabInstancePropertyModifications(p);
            }
        }

        internal static bool SkirtAdjusted(GameObject garment)
        {
            var front = Front(garment);
            return front != null && front.All(p => Mathf.Approximately(p.gravity, .75f)) &&
                front.Skip(1).Take(3).All(p => p.limitType == VRCPhysBone.LimitType.Hinge);
        }

        internal static JObject Apply(GameObject copy, GameObject clothing, string[] hide, string[] shrink)
        {
            var body = Body(copy);
            var face = copy.GetComponent<VRCAvatarDescriptor>().VisemeSkinnedMesh;
            var options = new Dictionary<string, SkinnedMeshRenderer>();
            foreach (var r in copy.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r == body || r == face || !r.sharedMesh || !r.enabled || !r.gameObject.activeInHierarchy || r.transform == copy.transform) continue;
                string path = AnimationUtility.CalculateTransformPath(r.transform, copy.transform);
                if (copy.transform.Find(path) != r.transform || options.ContainsKey(path))
                    throw new ArgumentException("메시 경로를 구별할 수 없습니다. 중복 이름과 / 문자를 확인하세요. " + path);
                options.Add(path, r);
            }
            var keys = Keys(body).ToArray();
            bool shinano = keys.Contains("Shrink_Shoulder") && keys.Contains("Shrink_Spine_1") &&
                body.sharedMesh.GetBlendShapeIndex("Corset") >= 0 && copy.transform.Find("Body");
            var defaults = new List<string>();
            var adjustments = new List<string>();
            var warnings = new List<string>();
            var garment = clothing.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh).ToArray();
            bool dd = clothing.name.StartsWith("sinanotora22", StringComparison.OrdinalIgnoreCase) &&
                garment.Any(r => r.sharedMesh.name == "ue");
            bool dress = clothing.name.StartsWith("ClassicalDress", StringComparison.Ordinal) &&
                clothing.transform.Find("Dress") && clothing.transform.Find("Ribbon");
            bool melty = clothing.name.StartsWith("Melty Phantasma", StringComparison.Ordinal) &&
                clothing.transform.Find("Parker") && clothing.transform.Find("Leotard");
            if (shinano)
            {
                defaults.AddRange(new[] { "Cloth_dress", "Cloth_skirt", "Cloth_sweater" }.Where(options.ContainsKey));
                if (clothing.transform.Find("Boots") && options.ContainsKey("Cloth_boots")) defaults.Add("Cloth_boots");
                if (clothing.transform.Find("Socks") && options.ContainsKey("Cloth_tights")) defaults.Add("Cloth_tights");
                if (dress)
                {
                    if (options.ContainsKey("Other_tail")) defaults.Add("Other_tail");
                    adjustments.AddRange(new[] { "Shrink_Shoulder", "Shrink_Upper_arm", "Shrink_Elbow", "Shrink_Low_arm", "Shrink_Chest1" });
                    warnings.Add("긴 치마는 PhysBone이 작동하는 Play Mode에서 보행과 착석을 확인하세요.");
                }
                if (dd) adjustments.AddRange(new[] { "Shrink_Shoulder", "Shrink_Chest1", "Shrink_Chest2" });
                if (melty) adjustments.AddRange(new[] { "Shrink_Elbow", "Shrink_Low_arm" });
                adjustments.RemoveAll(k => !keys.Contains(k));
                foreach (var k in new[] { "Breasts_big", "Breasts_flat", "Hip_big" })
                {
                    int id = body.sharedMesh.GetBlendShapeIndex(k);
                    if (id >= 0 && body.GetBlendShapeWeight(id) > 0 &&
                        !garment.Any(r => r.sharedMesh.GetBlendShapeIndex(k) >= 0))
                        warnings.Add(k + " 체형이 의상에 없습니다. 해당 부위의 관통을 확인하세요.");
                }
            }
            else warnings.Add("기본 의상은 유지됩니다. 겹치는 메시를 직접 선택하세요.");
            hide ??= defaults.ToArray();
            shrink ??= adjustments.ToArray();
            foreach (var path in hide)
            {
                if (!options.TryGetValue(path, out var r)) throw new ArgumentException("숨길 수 없는 메시입니다. " + path);
                r.enabled = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
            }
            bool releaseCorset = shinano && !dd && hide.Contains("Cloth_dress");
            if (releaseCorset)
            {
                SetShape(body, "Corset", 0);
                if (options.TryGetValue("Cloth_tights", out var tights)) SetShape(tights, "Corset", 0);
            }
            foreach (var key in shrink)
            {
                if (!keys.Contains(key)) throw new ArgumentException("사용할 수 없는 보정 키입니다. " + key);
                SetShape(body, key, 100);
            }
            return JObject.FromObject(new { profile = shinano ? "Shinano" : "Humanoid",
                renderers = options.Keys, hidden = hide, shrinkKeys = keys, shrink, releaseCorset, warnings });
        }
    }
}
