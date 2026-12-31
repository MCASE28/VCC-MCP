using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace VccMcp.Editor
{
    internal static class WearInput
    {
        internal static readonly string[] Bones = Enum.GetNames(typeof(HumanBodyBones)).Except(new[] { "LastBone" }).ToArray();

        internal static void RequireFields(JObject data, params string[] names)
        {
            if (data == null || data.Properties().Any(p => !names.Contains(p.Name) || p.Value.Type == JTokenType.Null))
                throw new ArgumentException("지원하지 않는 착용 옵션 또는 빈 값이 있습니다. tools/list의 입력 형식을 확인하세요.");
        }

        static T EnumValue<T>(JToken value) where T : struct
        {
            if (value.Type != JTokenType.String || !Enum.GetNames(typeof(T)).Contains((string)value))
                throw new ArgumentException("착용 옵션을 확인하세요. " + typeof(T).Name);
            return (T)Enum.Parse(typeof(T), (string)value);
        }

        internal static GameObject Prefab(JToken value)
        {
            if (value?.Type != JTokenType.String) throw new ArgumentException("프리팹의 Assets/ 경로를 지정하세요.");
            string path = (string)value;
            VSeeFaceTools.CheckPath(path, "Assets/", ".prefab");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab) throw new ArgumentException("프로젝트에서 프리팹을 찾을 수 없습니다. " + path);
            return prefab;
        }

        internal static WearDraft Parse(JObject args)
        {
            RequireFields(args, "prefab", "instanceId", "slots", "hide", "shrink", "panelRevision");
            if (args["slots"] is not JArray slots || slots.Count == 0 || slots.Count > WearPlan.MaxSlots ||
                (args["prefab"] != null) == (args["instanceId"] != null) ||
                args["instanceId"] != null && args["instanceId"].Type != JTokenType.Integer)
                throw new ArgumentException("아바타 prefab 또는 instanceId 하나와 착용 slots를 지정하세요.");
            var draft = new WearDraft {
                Avatar = args["prefab"] != null ? Prefab(args["prefab"]) : VSeeFaceTools.Source(args),
                Hide = OutfitTools.List(args["hide"], "hide"), Shrink = OutfitTools.List(args["shrink"], "shrink")
            };
            foreach (var token in slots)
            {
                RequireFields(token as JObject, "slot", "prefab", "allowOverlap", "parts", "bone", "adjustSkirt", "flatFeet");
                if (token["slot"]?.Type != JTokenType.Integer || (int)token["slot"] < 1 || (int)token["slot"] > WearPlan.MaxSlots ||
                    draft.Slots.Any(s => s.Number == (int)token["slot"]) ||
                    token["allowOverlap"] != null && token["allowOverlap"].Type != JTokenType.Boolean ||
                    token["adjustSkirt"] != null && token["adjustSkirt"].Type != JTokenType.Boolean ||
                    token["flatFeet"] != null && token["flatFeet"].Type != JTokenType.Boolean ||
                    token["bone"] != null && (token["bone"].Type != JTokenType.String || !Bones.Contains((string)token["bone"])))
                    throw new ArgumentException("중복 없는 슬롯 번호, 부착 본 이름 및 true/false 값을 확인하세요.");
                var slot = new WearSlot {
                    Number = (int)token["slot"], Prefab = Prefab(token["prefab"]), Bone = (string)token["bone"],
                    AllowOverlap = (bool?)token["allowOverlap"] ?? false, AdjustSkirt = (bool?)token["adjustSkirt"],
                    FlatFeet = (bool?)token["flatFeet"] ?? false
                };
                if (token["parts"] != null)
                {
                    WearParts.Scan(slot);
                    if (token["parts"] is not JArray parts || parts.Count > slot.Parts.Count ||
                        parts.Any(p => p is not JObject) || parts.Select(p => (string)p["path"]).Distinct().Count() != parts.Count)
                        throw new ArgumentException("중복 없는 파츠 경로를 지정하세요.");
                    foreach (var edit in parts)
                    {
                        RequireFields((JObject)edit, "path", "role", "mode", "area");
                        var part = slot.Parts.SingleOrDefault(p => p.Path == (string)edit["path"]);
                        if (part == null || !part.Enabled || edit["path"].Type != JTokenType.String)
                            throw new ArgumentException("현재 활성 파츠 경로를 확인하세요. " + edit["path"]);
                        if (edit["role"] != null) part.Override = EnumValue<WearRole>(edit["role"]);
                        if (edit["mode"] != null) part.Mode = EnumValue<WearMode>(edit["mode"]);
                        if (edit["area"] != null)
                        {
                            part.AreaOverride = EnumValue<WearArea>(edit["area"]);
                            if (!WearParts.ValidArea(part.Role, part.Area)) throw new ArgumentException("이 부위에는 해당 범위를 지정할 수 없습니다.");
                        }
                    }
                }
                draft.Slots.Add(slot);
            }
            draft.Slots.Sort((a, b) => a.Number.CompareTo(b.Number));
            return draft;
        }

        // The normalized input includes manual decisions, never transient recommendations.
        internal static JObject Write(WearDraft draft)
        {
            var data = new JObject();
            if (draft.Avatar)
            {
                if (EditorUtility.IsPersistent(draft.Avatar)) data["prefab"] = AssetDatabase.GetAssetPath(draft.Avatar);
                else data["instanceId"] = draft.Avatar.GetInstanceID();
            }
            if (draft.Hide != null) data["hide"] = new JArray(draft.Hide);
            if (draft.Shrink != null) data["shrink"] = new JArray(draft.Shrink);
            var slots = new JArray();
            foreach (var slot in draft.Filled)
            {
                var s = new JObject { ["slot"] = slot.Number, ["prefab"] = AssetDatabase.GetAssetPath(slot.Prefab),
                    ["allowOverlap"] = slot.AllowOverlap };
                if (slot.AdjustSkirt.HasValue) s["adjustSkirt"] = slot.AdjustSkirt.Value;
                if (slot.FlatFeet) s["flatFeet"] = true;
                if (slot.Bone != null) s["bone"] = slot.Bone;
                var parts = new JArray();
                foreach (var p in slot.Parts.Where(p => p.Enabled))
                {
                    var edit = new JObject { ["path"] = p.Path };
                    if (p.Mode != WearMode.Auto) edit["mode"] = p.Mode.ToString();
                    if (p.Override.HasValue) edit["role"] = p.Role.ToString();
                    if (p.AreaOverride.HasValue) edit["area"] = p.Area.ToString();
                    if (edit.Count > 1) parts.Add(edit);
                }
                if (parts.Any()) s["parts"] = parts;
                slots.Add(s);
            }
            data["slots"] = slots;
            return data;
        }
    }
}
