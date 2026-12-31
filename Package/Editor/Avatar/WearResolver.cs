using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace VccMcp.Editor
{
    internal static class WearResolver
    {
        internal static readonly WearRole[] Hair = { WearRole.Bangs, WearRole.SideHair, WearRole.BackHair, WearRole.Ahoge, WearRole.HairBase };
        static readonly WearArea[] Fingers = Enum.GetValues(typeof(WearArea)).Cast<WearArea>()
            .Where(a => (int)a >= (int)WearArea.LeftThumb).ToArray();

        // Expand a set into the places it occupies. A coat and a shirt have different layers.
        internal static IEnumerable<string> Zones(WearRole role, WearArea area = WearArea.Both)
        {
            if (role == WearRole.Unknown || role == WearRole.Accessory || role == WearRole.HairAccessory) yield break;
            if (role == WearRole.Hair || role == WearRole.Dress)
            {
                foreach (var part in role == WearRole.Hair ? Hair : new[] { WearRole.Top, WearRole.Bottom })
                    foreach (var z in Zones(part)) yield return z;
            }
            else if (!WearParts.HasArea(role)) yield return role.ToString();
            else if (role == WearRole.Nails || role == WearRole.NailArt || role == WearRole.Ring)
            {
                foreach (var finger in Fingers)
                    if (area == WearArea.Unknown || area == WearArea.Both || finger.ToString().StartsWith(area.ToString(), StringComparison.Ordinal))
                        yield return role + "/" + finger;
            }
            else
            {
                if (area != WearArea.Right) yield return role + "/Left";
                if (area != WearArea.Left) yield return role + "/Right";
            }
        }

        static bool CanHide(WearPart part, HashSet<string> overlap)
        {
            if (part.Role != WearRole.Hair) return false;
            var keys = new List<string>();
            foreach (var role in Hair)
            {
                if (!Zones(role).Any(overlap.Contains)) continue;
                if (!Zones(role).All(overlap.Contains) || !part.HideKeys.TryGetValue(role, out string key) || key == null)
                    return false;
                keys.Add(key);
            }
            part.HideShapes.AddRange(keys);
            return keys.Count > 0;
        }

        // A renderer called "Hair" can be the remainder of a split hairstyle. A separate
        // enabled bangs renderer owns that zone even when it is now skipped or superseded.
        internal static HashSet<string> Occupied(WearPart part)
        {
            var zones = Zones(part.Role, part.Area).ToHashSet();
            if (part.Role == WearRole.Hair)
                foreach (var sibling in part.Slot.Parts.Where(p => p.Enabled && Hair.Contains(p.Role)))
                    zones.ExceptWith(Zones(sibling.Role, sibling.Area));
            return zones;
        }

        internal static void Resolve(WearSlot[] slots, JArray conflicts)
        {
            var winners = new List<(WearPart part, HashSet<string> zones)>();
            // Rebuild from the original enabled state, including previously superseded parts.
            foreach (var p in slots.SelectMany(s => s.Parts).OrderByDescending(p => p.Mode == WearMode.Keep)
                         .ThenByDescending(p => p.Slot.Number))
            {
                p.HideShapes.Clear();
                p.Active = p.Enabled && p.Mode != WearMode.Skip;
                p.Reason = !p.Enabled ? "원래 꺼짐" : !p.Active ? "직접 제외" : p.Overlap ? "중복 허용" :
                    p.Mode == WearMode.Keep ? "고정" : "착용";
                if (!p.Active) continue;
                if (p.Role == WearRole.Unknown && p.Mode == WearMode.Auto && !p.Overlap)
                {
                    p.Reason = "부위 확인 필요";
                    conflicts.Add(new JObject { ["kind"] = "unknown", ["slot"] = p.Slot.Number, ["path"] = p.Path,
                        ["message"] = $"{p.Label}의 부위를 선택하거나 고정·제외를 지정하세요." });
                    continue;
                }
                if (p.Overlap) continue;
                var zones = Occupied(p);
                if (zones.Count == 0) continue;
                var rivals = winners.Where(w => w.part.Slot != p.Slot && w.zones.Overlaps(zones)).ToArray();
                if (rivals.Length > 0)
                {
                    var overlap = rivals.SelectMany(w => w.zones).Intersect(zones).ToHashSet();
                    var numbers = rivals.Select(w => w.part.Slot.Number).Distinct().OrderBy(n => n).ToArray();
                    string other = string.Join(", ", numbers) + "번";
                    bool uncertain = WearParts.HasArea(p.Role) && (p.Area == WearArea.Unknown ||
                        rivals.Any(w => w.part.Role == p.Role && w.part.Area == WearArea.Unknown));
                    string kind = p.Mode == WearMode.Keep ? "locked" : uncertain ? "area" : null;
                    if (kind == null && overlap.SetEquals(zones))
                    {
                        p.Active = false;
                        p.Reason = other + "에서 교체";
                        continue;
                    }
                    if (kind == null && CanHide(p, overlap))
                    {
                        zones.ExceptWith(overlap);
                        p.Reason = "기존 키 적용 · " + string.Join(", ", p.HideShapes);
                    }
                    else
                    {
                        kind ??= "indivisible";
                        p.Reason = kind == "locked" ? "고정 항목 충돌" : kind == "area" ? "손·손가락 범위 확인 필요" : "일체형 · 부분 교체 불가";
                        conflicts.Add(new JObject { ["kind"] = kind, ["slot"] = p.Slot.Number, ["path"] = p.Path,
                            ["others"] = JArray.FromObject(rivals.Select(w => new { slot = w.part.Slot.Number, path = w.part.Path })),
                            ["withSlots"] = new JArray(numbers), ["message"] = $"{p.Label} ↔ {other} · {p.Reason}. " +
                            (kind == "area" ? "범위를 선택하거나 중복을 허용하세요." : "유지할 파츠를 고정하거나 다른 파츠를 제외 또는 중복 허용하세요.") });
                    }
                }
                winners.Add((p, zones));
            }
            // If the whole hairstyle was replaced, pearls and ribbons on its private hair rig
            // must not keep the old rig alive. Independent accessories and explicit choices stay.
            foreach (var slot in slots)
            {
                if (!slot.Used || !slot.Parts.Any(p => p.Enabled && p.Role == WearRole.Hair) ||
                    slot.Active.Any(p => p.Role == WearRole.Hair || Hair.Contains(p.Role)) || !WearFitting.HeadRig(slot.Prefab)) continue;
                var roots = slot.Parts.Where(p => p.Enabled && p.Role == WearRole.Hair)
                    .Select(p => (p.Find(slot.Prefab) as SkinnedMeshRenderer)?.rootBone).Where(t => t).ToHashSet();
                foreach (var p in slot.Active.Where(p => p.Mode == WearMode.Auto && !p.Overlap && !p.Override.HasValue &&
                    (p.Role == WearRole.Accessory || p.Role == WearRole.HairAccessory) &&
                    p.Find(slot.Prefab) is SkinnedMeshRenderer s && roots.Contains(s.rootBone)))
                {
                    p.Active = false;
                    p.Reason = "교체된 헤어에 연결된 장식";
                }
            }
        }
    }
}
