using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace VccMcp.Editor
{
    // A unit of selection is an existing Renderer. The mesh asset is never edited.
    internal enum WearRole
    {
        Unknown, Hair, Bangs, SideHair, BackHair, Ahoge, HairBase, HairAccessory, Top, Outerwear, Bottom, Dress,
        Shoes, Socks, Gloves, Nails, NailArt, Headwear, Glasses, Earrings, Necklace, Bracelet, Ring, Accessory
    }

    internal enum WearMode { Auto, Keep, Skip, Overlap }
    internal enum WearArea
    {
        Unknown, Both, Left, Right,
        LeftThumb, LeftIndex, LeftMiddle, LeftRing, LeftLittle,
        RightThumb, RightIndex, RightMiddle, RightRing, RightLittle
    }

    internal sealed class WearSlot
    {
        internal int Number;
        internal GameObject Prefab;
        internal bool AllowOverlap;
        internal bool FlatFeet;
        internal string Bone;
        internal bool? AdjustSkirt;
        internal readonly List<WearPart> Parts = new List<WearPart>();
        internal IEnumerable<WearPart> Active => Parts.Where(p => p.Active);
        internal JObject Binding;
        internal bool SkirtAvailable, SkirtAdjusted;
        internal string[] DisabledPhysics = Array.Empty<string>();
        internal bool Used => Active.Any();
    }

    internal sealed class WearPart
    {
        internal WearSlot Slot;
        internal string Path;
        internal WearRole Detected;
        internal WearArea DetectedArea;
        internal WearRole? Override;
        internal WearArea? AreaOverride;
        internal WearRole Role => Override ?? Detected;
        internal WearArea Area => AreaOverride ?? DetectedArea;
        internal WearMode Mode;
        internal bool Enabled, Active;
        internal bool Overlap => Mode == WearMode.Overlap || Slot.AllowOverlap;
        internal string Reason;
        internal readonly Dictionary<WearRole, string> HideKeys = new Dictionary<WearRole, string>();
        internal readonly List<string> HideShapes = new List<string>();
        internal string Label => $"{Slot.Number}번 {Path}";
        internal Renderer Find(GameObject root) => (Path == "." ? root.transform : root.transform.Find(Path))?.GetComponent<Renderer>();

        internal JObject Describe() => JObject.FromObject(new {
            path = Path, detected = Detected.ToString(), detectedArea = DetectedArea.ToString(),
            role = Role.ToString(), area = Area.ToString(), mode = Mode.ToString(), enabled = Enabled,
            active = Active, reason = Reason, hideShapes = HideShapes
        });
    }

    internal static class WearParts
    {
        static readonly Regex Words = new Regex(@"(?<=[a-z])(?=[A-Z])|[^\p{L}]+", RegexOptions.CultureInvariant);
        static readonly (WearRole role, string[] names)[] Names = new (WearRole role, string names)[]
        {
            (WearRole.NailArt, "nailart naildecor nailcharm nailparts nailjewel 네일아트 네일장식 손톱장식 ネイルパーツ ネイル飾"),
            (WearRole.Nails, "nail nails fingernail fingernails 손톱 네일 ネイル 爪"),
            (WearRole.HairAccessory, "hairpin hairclip hairaccessory hairaccessories hairacc hairband scrunchie 헤어핀 머리핀 머리장식 헤어장식 ヘアピン 髪飾り カチューシャ"),
            (WearRole.Ahoge, "ahoge cowlick 바보털 아호게 アホ毛 あほ毛"),
            (WearRole.Bangs, "bang bangs fringe frontbangs hairbang hairbangs fronthair hairfront maegami 앞머리 前髪"),
            (WearRole.SideHair, "sidehair hairside sidelocks sidelock momiage 옆머리 구레나룻 横髪 サイドヘア もみあげ"),
            (WearRole.BackHair, "backhair hairback rearhair hairrear ushirogami ponytail twintail 뒷머리 뒤머리 後ろ髪 後髪 ポニーテール"),
            (WearRole.Glasses, "glasses sunglasses eyewear megane 안경 선글라스 眼鏡 メガネ"),
            (WearRole.Earrings, "earring earrings pierce piercing 귀걸이 피어싱 イヤリング ピアス"),
            (WearRole.Necklace, "necklace choker chorker neckchain 목걸이 초커 ネックレス チョーカー"),
            (WearRole.Bracelet, "bracelet wristband 팔찌 ブレスレット"),
            (WearRole.Ring, "ring rings 반지 指輪"),
            (WearRole.Headwear, "hat cap beret headwear crown 모자 왕관 帽子 ハット キャップ"),
            (WearRole.Accessory, "accessory accessories acc charm ornament ribbon bow flower bag belt tie brooch pearl tail ears 장식 장신구 악세사리 액세서리 리본 가방 耳 リボン 飾り アクセサリー"),
            (WearRole.HairBase, "hairbase scalp 두피"),
            (WearRole.Hair, "hair hairs wig hairstyle fullhair hairall 머리카락 헤어 가발 髪 髪の毛 ヘア"),
            (WearRole.Gloves, "glove gloves mitten mittens 手袋 장갑"),
            (WearRole.Socks, "sock socks tights stocking stockings kneesocks 양말 스타킹 靴下 タイツ ストッキング"),
            (WearRole.Shoes, "shoe shoes boot boots sneaker sneakers heel heels highheels sandals footwear loafers pumps 신발 부츠 구두 운동화 靴 スニーカー ブーツ 革靴"),
            (WearRole.Outerwear, "jacket coat outer outerwear cardigan blazer sukajan sukajyan parka parker hoodie jacketouter 자켓 재킷 점퍼 겉옷 외투 가디건 ジャケット アウター パーカー スカジャン"),
            (WearRole.Dress, "dress onepiece leotard bodysuit jumpsuit 원피스 드레스 レオタード ワンピース ドレス"),
            (WearRole.Bottom, "bottom bottoms skirt pants pant trousers shorts jeans leggings zubon shita 치마 스커트 바지 하의 スカート ズボン パンツ ボトムス"),
            (WearRole.Top, "top tops shirt shirts tshirt knit sweater blouse tshirts camisole inner upper ue 셔츠 티셔츠 상의 스웨터 ニット シャツ トップス セーター")
        }.Select(pair => (pair.role, pair.names.Split(' '))).ToArray();

        static string[] Tokens(string value) => Words.Split(value ?? "").Where(t => t.Length > 0).Select(t => t.ToLowerInvariant()).ToArray();

        internal static WearRole Identify(string name)
        {
            var tokens = Tokens(name);
            string joined = string.Concat(tokens);
            bool Matches(string alias) => alias[0] > 127 ? joined.Contains(alias) : tokens.Contains(alias) ||
                (alias.Length >= 6 && joined.Contains(alias));
            foreach (var entry in Names)
            {
                if (!entry.names.Any(Matches)) continue;
                if (entry.role == WearRole.Bottom && Names.First(e => e.role == WearRole.Top).names.Any(Matches))
                    return WearRole.Dress;
                return entry.role;
            }
            return WearRole.Unknown;
        }

        // "Front" by itself is ambiguous. Use it only within a named hairstyle.
        static WearRole HairSection(Renderer r, GameObject prefab)
        {
            var t = Tokens(r.name);
            if (!t.Any(k => k == "front" || k == "side" || k == "back" || k == "rear" || k == "base"))
                return WearRole.Unknown;
            for (var parent = r.transform.parent; parent; parent = parent.parent)
            {
                if (Identify(parent.name) == WearRole.Hair) return Identify("Hair_" + r.name);
                if (parent == prefab.transform) break;
            }
            return WearRole.Unknown;
        }

        internal static bool HasArea(WearRole role) => role == WearRole.Nails || role == WearRole.NailArt ||
            role == WearRole.Ring || role == WearRole.Shoes || role == WearRole.Gloves ||
            role == WearRole.Socks || role == WearRole.Earrings || role == WearRole.Bracelet || role == WearRole.SideHair;

        internal static bool ValidArea(WearRole role, WearArea area) => HasArea(role) &&
            ((int)area <= (int)WearArea.Right || role == WearRole.Nails || role == WearRole.NailArt || role == WearRole.Ring);

        // Many garments list the entire skeleton on every renderer. Presence in bones[] alone
        // is not evidence that a chain or a finger actually influences that renderer.
        internal static Transform[] UsedBones(SkinnedMeshRenderer skin)
        {
            if (!skin.sharedMesh || !skin.sharedMesh.isReadable) return null;
            var bones = skin.bones;
            var used = new HashSet<Transform>();
            var weights = skin.sharedMesh.GetAllBoneWeights();
            foreach (var weight in weights)
                if (weight.weight > 0 && weight.boneIndex < bones.Length) used.Add(bones[weight.boneIndex]);
            return used.Count == 0 ? null : used.ToArray();
        }

        internal static WearArea Area(string name, Renderer r, WearRole role)
        {
            if (!HasArea(role)) return WearArea.Unknown;
            var tokens = Tokens(name);
            bool Has(params string[] words) => words.Any(tokens.Contains);
            bool left = Has("l", "left", "왼쪽", "왼손") || name.Contains("左");
            bool right = Has("r", "right", "오른쪽", "오른손") || name.Contains("右");
            if (Has("both", "all", "양손", "전체") || name.Contains("両手")) return WearArea.Both;
            bool nails = role == WearRole.Nails || role == WearRole.NailArt || role == WearRole.Ring;
            if (nails && r is SkinnedMeshRenderer skin && !left && !right)
            {
                var fingers = (UsedBones(skin) ?? Array.Empty<Transform>()).Where(b => b).Select(b => Tokens(b.name)).Where(t =>
                    t.Intersect(new[] { "thumb", "index", "middle", "ring", "little", "pinky" }).Any()).ToArray();
                left = fingers.Any(t => t.Contains("l") || t.Contains("left"));
                right = fingers.Any(t => t.Contains("r") || t.Contains("right"));
                var digits = fingers.SelectMany(t => t).Intersect(new[] { "thumb", "index", "middle", "ring", "little", "pinky" }).ToArray();
                if (digits.Length == 1 && left != right) tokens = tokens.Concat(digits).ToArray();
            }
            if (left && right) return WearArea.Both;
            if (!left && !right) return nails ? WearArea.Unknown : WearArea.Both;
            if (!nails) return left ? WearArea.Left : WearArea.Right;
            string finger = Has("thumb", "엄지", "親指") ? "Thumb" : Has("index", "검지", "人差し指") ? "Index" :
                Has("middle", "중지", "中指") ? "Middle" : Has("ringfinger", "약지", "薬指") || role != WearRole.Ring && Has("ring") ? "Ring" :
                Has("little", "pinky", "새끼", "小指") ? "Little" : "";
            return (WearArea)Enum.Parse(typeof(WearArea), (left ? "Left" : "Right") + finger);
        }

        internal static bool IsGeometry(Renderer r) => r is SkinnedMeshRenderer s ? s.sharedMesh :
            r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh;

        internal static void Scan(WearSlot slot)
        {
            var root = slot.Prefab;
            OutfitTools.CheckClothing(root, true);
            var previous = slot.Parts.ToDictionary(p => p.Path);
            var result = new List<WearPart>();
            var meshes = root.GetComponentsInChildren<Renderer>(true).Where(IsGeometry).ToArray();
            foreach (var r in meshes)
            {
                string path = r.transform == root.transform ? "." : AnimationUtility.CalculateTransformPath(r.transform, root.transform);
                if (r.GetComponents<Renderer>().Length != 1 || path != "." && root.transform.Find(path) != r.transform ||
                    result.Any(p => p.Path == path) || path == "." && r.transform != root.transform)
                    throw new ArgumentException($"착용 프리팹 {slot.Number}의 메시 경로를 구별할 수 없습니다. {path}");
                bool enabled = r.enabled && !r.forceRenderingOff;
                for (var t = r.transform; t != root.transform; t = t.parent) enabled &= t.gameObject.activeSelf;
                var mesh = r is SkinnedMeshRenderer skin ? skin.sharedMesh : r.GetComponent<MeshFilter>().sharedMesh;
                var role = Identify(r.name);
                if (role == WearRole.Unknown) role = HairSection(r, root);
                if (role == WearRole.Unknown) role = Identify(mesh.name);
                if (role == WearRole.Unknown && r.transform.parent && r.transform.parent != root.transform)
                    role = Identify(r.transform.parent.name);
                if (role == WearRole.Unknown && meshes.Length == 1) role = Identify(root.name);
                if (role == WearRole.Unknown && meshes.Length > 1 && r is SkinnedMeshRenderer hair && hair.rootBone &&
                    Identify(hair.rootBone.name) == WearRole.Hair && Identify(root.name) == WearRole.Hair)
                    role = Identify("Hair_" + r.name);
                if (meshes.Length == 1 && OutfitOptions.IntegratedSet(root, mesh)) role = WearRole.Dress;
                var part = new WearPart { Slot = slot, Path = path, Enabled = enabled, Detected = role };
                if (previous.TryGetValue(path, out var old))
                {
                    part.Mode = old.Mode;
                    part.Override = old.Override;
                    part.AreaOverride = old.AreaOverride;
                }
                part.DetectedArea = Area(r.name, r, part.Role);
                // Only explicit, independent hide/off keys can substitute for a missing renderer toggle.
                if (r is SkinnedMeshRenderer)
                    for (int i = 0; i < mesh.blendShapeCount; i++)
                    {
                        string key = mesh.GetBlendShapeName(i);
                        var t = Tokens(key);
                        if (t.Length < 2 || key.Any(char.IsDigit)) continue;
                        string[] actions = { "off", "hide", "숨김", "非表示" };
                        string target = actions.Contains(t[0]) ? string.Concat(t.Skip(1)) :
                            actions.Contains(t.Last()) ? string.Concat(t.Take(t.Length - 1)) : null;
                        if (string.IsNullOrEmpty(target)) continue;
                        var hides = Names.FirstOrDefault(entry => WearResolver.Hair.Contains(entry.role) &&
                            entry.names.Contains(target)).role;
                        if (hides == WearRole.Unknown) continue;
                        if (mesh.GetBlendShapeFrameCount(i) != 1 || !Mathf.Approximately(mesh.GetBlendShapeFrameWeight(i, 0), 100)) continue;
                        part.HideKeys[hides] = part.HideKeys.ContainsKey(hides) ? null : key;
                    }
                result.Add(part);
            }
            if (!result.Any(p => p.Enabled)) throw new ArgumentException($"착용 프리팹 {slot.Number}에 켜져 있는 메시가 없습니다.");
            slot.Parts.Clear();
            slot.Parts.AddRange(result);
        }
    }
}
