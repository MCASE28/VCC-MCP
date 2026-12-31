using System;
using System.Collections.Generic;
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
        internal static SkinnedMeshRenderer Body(GameObject root) => root.transform.Find("Body_base")?.GetComponent<SkinnedMeshRenderer>();

        // The existing single-renderer preset covers both garments despite its label.
        internal static bool IntegratedSet(GameObject clothing, Mesh mesh) =>
            clothing.name.StartsWith("sinanotora22", StringComparison.OrdinalIgnoreCase) && mesh.name == "ue";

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

        internal static void SetShape(SkinnedMeshRenderer r, string key, float weight)
        {
            int index = r.sharedMesh.GetBlendShapeIndex(key);
            if (index < 0) return;
            r.SetBlendShapeWeight(index, weight);
            PrefabUtility.RecordPrefabInstancePropertyModifications(r);
        }

        // Only tune the known front chains. Other garments retain their authored physics.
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
            bool available = (bool)plan["presetMatched"] && front != null && front.All(p =>
                p.limitType == VRCPhysBone.LimitType.Angle && Mathf.Approximately(p.maxAngleX, 40) &&
                Mathf.Approximately(p.pull, .42f) && Mathf.Approximately(p.gravity, .02f));
            plan["skirtAvailable"] = available;
            plan["adjustSkirt"] = requested ?? available;
            if (!(bool)plan["adjustSkirt"]) return;
            if (!available) throw new ArgumentException("이 조합의 치마 본이나 물리 설정은 착석 보정을 지원하지 않습니다. 보정을 끄고 다시 시도하세요.");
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
            var plan = Inspect(copy, clothing);
            ApplySelection(copy, plan, hide, shrink);
            return plan;
        }

        internal static JObject Inspect(GameObject copy, GameObject clothing, bool includeRigid = false)
        {
            var body = Body(copy);
            var face = copy.GetComponent<VRCAvatarDescriptor>().VisemeSkinnedMesh;
            var options = new HashSet<string>();
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
            {
                if (r == body || r == face || !r.enabled || !r.gameObject.activeInHierarchy || r.transform == copy.transform) continue;
                if (includeRigid ? !WearParts.IsGeometry(r) : r is not SkinnedMeshRenderer skin || !skin.sharedMesh) continue;
                string path = AnimationUtility.CalculateTransformPath(r.transform, copy.transform);
                if (copy.transform.Find(path) != r.transform || !options.Add(path))
                    throw new ArgumentException("메시 경로를 구별할 수 없습니다. 중복 이름과 / 문자를 확인하세요. " + path);
            }
            var keys = Keys(body).ToArray();
            bool matchingBody = keys.Contains("Shrink_Shoulder") && keys.Contains("Shrink_Spine_1") &&
                body.sharedMesh.GetBlendShapeIndex("Corset") >= 0 && copy.transform.Find("Body");
            var defaults = new List<string>();
            var adjustments = new List<string>();
            var warnings = new List<string>();
            var garment = clothing.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh).ToArray();
            bool dd = garment.Any(r => IntegratedSet(clothing, r.sharedMesh));
            bool dress = clothing.name.StartsWith("ClassicalDress", StringComparison.Ordinal) &&
                clothing.transform.Find("Dress") && clothing.transform.Find("Ribbon");
            bool melty = clothing.name.StartsWith("Melty Phantasma", StringComparison.Ordinal) &&
                clothing.transform.Find("Parker") && clothing.transform.Find("Leotard");
            bool presetMatched = matchingBody && (dd || dress || melty);
            if (presetMatched)
            {
                defaults.AddRange(new[] { "Cloth_dress", "Cloth_skirt", "Cloth_sweater" }.Where(options.Contains));
                if (clothing.transform.Find("Boots") && options.Contains("Cloth_boots")) defaults.Add("Cloth_boots");
                if (clothing.transform.Find("Socks") && options.Contains("Cloth_tights")) defaults.Add("Cloth_tights");
                if (dress)
                {
                    if (options.Contains("Other_tail")) defaults.Add("Other_tail");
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
            return JObject.FromObject(new { profile = "Humanoid", presetMatched,
                renderers = options.OrderBy(p => p, StringComparer.Ordinal), hidden = defaults, shrinkKeys = keys,
                shrink = adjustments, releaseCorset = presetMatched && !dd && defaults.Contains("Cloth_dress"), warnings });
        }

        internal static void ApplySelection(GameObject copy, JObject plan, string[] hide, string[] shrink)
        {
            hide ??= plan["hidden"].Values<string>().ToArray();
            shrink ??= plan["shrink"].Values<string>().ToArray();
            var options = plan["renderers"].Values<string>().ToHashSet();
            foreach (var path in hide)
            {
                if (!options.Contains(path)) throw new ArgumentException("숨길 수 없는 메시입니다. " + path);
                var r = copy.transform.Find(path).GetComponent<Renderer>();
                r.enabled = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
            }
            var body = Body(copy);
            bool releaseCorset = (bool)plan["releaseCorset"] && hide.Contains("Cloth_dress");
            if (releaseCorset)
            {
                SetShape(body, "Corset", 0);
                if (options.Contains("Cloth_tights") && copy.transform.Find("Cloth_tights").TryGetComponent<SkinnedMeshRenderer>(out var tights))
                    SetShape(tights, "Corset", 0);
            }
            foreach (var key in shrink)
            {
                if (!plan["shrinkKeys"].Values<string>().Contains(key)) throw new ArgumentException("사용할 수 없는 보정 키입니다. " + key);
                SetShape(body, key, 100);
            }
            plan["hidden"] = new JArray(hide);
            plan["shrink"] = new JArray(shrink);
            plan["releaseCorset"] = releaseCorset;
        }
    }
}
