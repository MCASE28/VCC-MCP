using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace VccMcp.Editor
{
    internal sealed class OutfitPanel
    {
        static readonly string[] Roles =
        {
            "미분류", "헤어 전체", "앞머리", "옆머리", "뒷머리", "바보털", "헤어 베이스", "헤어 장식",
            "상의", "겉옷", "하의", "원피스·일체형", "신발", "양말·스타킹", "장갑", "네일", "네일 장식",
            "모자", "안경", "귀걸이", "목걸이", "팔찌", "반지", "기타 장신구"
        };
        static readonly string[] Areas =
        {
            "범위 미확인", "양쪽", "왼쪽", "오른쪽", "왼손 엄지", "왼손 검지", "왼손 중지", "왼손 약지", "왼손 소지",
            "오른손 엄지", "오른손 검지", "오른손 중지", "오른손 약지", "오른손 소지"
        };
        static readonly string[] Modes = { "자동", "고정", "제외", "중복 허용" };
        readonly HashSet<int> expanded = new HashSet<int>();
        bool showKeys, showBase, queued;
        string error;
        int observed = -1;
        static WearDraft Draft => WearTools.Panel;
        static WearReview Review => WearTools.PanelReview;

        internal void Draw()
        {
            EditorGUILayout.LabelField("3D 뚜따 · 착용 프리팹", EditorStyles.boldLabel);
            if (OutfitTools.BindWear == null)
            {
                EditorGUILayout.HelpBox("VCC에서 Modular Avatar 1.12 이상과 NDMF를 설치하세요. VRM 변환 모듈은 필요하지 않습니다.", MessageType.Warning);
                return;
            }
            if (observed != WearTools.PanelRevision)
            {
                error = null;
                observed = WearTools.PanelRevision;
                if (Review != null) ExpandIssues();
            }
            EditorGUILayout.LabelField("같은 부위는 번호가 큰 슬롯이 우선합니다. 함께 입힐 슬롯은 중복 허용을 켜세요.", EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                EditorGUI.BeginChangeCheck();
                var avatar = (GameObject)EditorGUILayout.ObjectField("아바타", Draft.Avatar, typeof(GameObject), true);
                if (EditorGUI.EndChangeCheck())
                {
                    Draft.Avatar = avatar;
                    Draft.Hide = Draft.Shrink = null;
                    Changed();
                }
                for (int i = 0; i < Draft.Slots.Count; i++)
                    if (Slot(i)) break;
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(Draft.Slots.Count >= WearPlan.MaxSlots))
                        if (GUILayout.Button("+ 착용 프리팹 추가", GUILayout.Height(23)))
                        {
                            int n = Draft.Slots.Last().Number + 1;
                            if (n > WearPlan.MaxSlots) n = Enumerable.Range(1, WearPlan.MaxSlots).First(k => Draft.Slots.All(s => s.Number != k));
                            Draft.Slots.Add(new WearSlot { Number = n });
                            Draft.Slots.Sort((a, b) => a.Number.CompareTo(b.Number));
                            Changed();
                        }
                    if (GUILayout.Button("다시 검사", GUILayout.Height(23), GUILayout.Width(94))) Changed();
                }
                if (queued) EditorGUILayout.LabelField("착용 부위와 연결 검사 중…", EditorStyles.miniLabel);
                else if (Review != null) Summary(Review.Report);
                else if (!avatar) EditorGUILayout.HelpBox("씬의 아바타 또는 프로젝트의 아바타 프리팹을 지정하세요.", MessageType.Info);
                if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);
                Saved(avatar, WearTools.Result);
            }
        }

        // Coalesce changes from the same IMGUI event. Never create preview scenes on every repaint.
        void Changed()
        {
            WearTools.Changed();
            observed = WearTools.PanelRevision;
            error = null;
            if (queued) return;
            queued = true;
            EditorApplication.delayCall += Inspect;
        }

        void Inspect()
        {
            queued = false;
            if (observed != WearTools.PanelRevision || !Draft.Filled.Any()) return;
            try
            {
                if (Draft.Avatar)
                {
                    WearTools.PanelReview = new WearReview(Draft);
                    ExpandIssues();
                }
                else
                {
                    foreach (var s in Draft.Filled) WearParts.Scan(s);
                    WearResolver.Resolve(Draft.Filled.ToArray(), new JArray());
                }
            }
            catch (Exception e) { error = e.Message; }
        }

        void ExpandIssues()
        {
            foreach (var issue in Review.Report["conflicts"])
                if ((int?)issue["slot"] == 0) showBase = true;
                else if (issue["slot"] != null) expanded.Add((int)issue["slot"]);
        }

        bool Slot(int index)
        {
            var slots = Draft.Slots;
            var slot = slots[index];
            int number = slot.Number;
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"착용 프리팹 {number}", EditorStyles.boldLabel, GUILayout.Width(102));
                EditorGUI.BeginChangeCheck();
                var next = (GameObject)EditorGUILayout.ObjectField(slot.Prefab, typeof(GameObject), false, GUILayout.MinWidth(50));
                if (EditorGUI.EndChangeCheck())
                {
                    slots[index] = new WearSlot { Number = number, Prefab = next };
                    Changed();
                    return true;
                }
                using (new EditorGUI.DisabledScope(index == 0))
                    if (GUILayout.Button(new GUIContent("↑", "앞 슬롯과 교환"), GUILayout.Width(23))) return Swap(index, index - 1);
                using (new EditorGUI.DisabledScope(index + 1 == slots.Count))
                    if (GUILayout.Button(new GUIContent("↓", "뒤 슬롯과 교환"), GUILayout.Width(23))) return Swap(index, index + 1);
                if (GUILayout.Button(new GUIContent("×", "이 슬롯 제거"), GUILayout.Width(23)))
                {
                    slots.RemoveAt(index);
                    if (slots.Count == 0) slots.Add(new WearSlot { Number = 1 });
                    expanded.Remove(number);
                    Changed();
                    return true;
                }
            }
            if (!slot.Prefab) return false;
            using (new EditorGUILayout.HorizontalScope())
            {
                string[] roles = slot.Parts.Where(p => p.Enabled).Select(p => Roles[(int)p.Role]).Distinct().ToArray();
                string label = string.Join(" · ", roles.Take(2)) + (roles.Length > 2 ? $" 외 {roles.Length - 2}종" : "");
                string count = !slot.Used && slot.Parts.Count > 0 ? "모두 제외됨" :
                    $"{slot.Active.Count()}/{slot.Parts.Count(p => p.Enabled)}";
                bool open = EditorGUILayout.Foldout(expanded.Contains(number), $"{label}  {count}", true);
                if (open) expanded.Add(number); else expanded.Remove(number);
                EditorGUI.BeginChangeCheck();
                slot.AllowOverlap = EditorGUILayout.ToggleLeft("중복 허용", slot.AllowOverlap, GUILayout.Width(88));
                if (EditorGUI.EndChangeCheck()) Changed();
            }
            if (!expanded.Contains(number)) return false;
            if (slot.Binding != null)
            {
                string ma = (bool)slot.Binding["added"] ? "MA 자동 연결" : "기존 MA 유지";
                EditorGUILayout.LabelField($"{ma} · 본 {slot.Binding["bones"]}개 · 부착 {slot.Binding["proxies"].Count()}개 · 체형 연결 {slot.Binding["shapes"]}개", EditorStyles.miniLabel);
            }
            if (slot.DisabledPhysics.Length > 0)
                EditorGUILayout.LabelField($"제외한 파츠 전용 PhysBone {slot.DisabledPhysics.Length}개 끔", EditorStyles.miniLabel);
            if (slot.FlatFeet || ((bool?)Review?.Report["footPose"]["available"] == true && slot.Active.Any(p => p.Role == WearRole.Shoes)))
            {
                EditorGUI.BeginChangeCheck();
                slot.FlatFeet = EditorGUILayout.ToggleLeft("평평한 신발 · 힐 자세와 발 수축 해제", slot.FlatFeet);
                if (EditorGUI.EndChangeCheck()) Changed();
            }
            if (slot.Prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).All(r => r.bones.Length == 0))
            {
                string suggested = WearFitting.SuggestedBone(slot);
                var choices = new[] { suggested == null ? "기존 연결 사용" : "자동 · " + suggested }.Concat(WearInput.Bones).ToArray();
                EditorGUI.BeginChangeCheck();
                int picked = EditorGUILayout.Popup("부착 본", Array.IndexOf(WearInput.Bones, slot.Bone) + 1, choices);
                if (EditorGUI.EndChangeCheck()) { slot.Bone = picked == 0 ? null : WearInput.Bones[picked - 1]; Changed(); }
            }
            if (slot.SkirtAvailable || slot.AdjustSkirt.HasValue)
            {
                EditorGUI.BeginChangeCheck();
                bool value = EditorGUILayout.ToggleLeft("착석 시 치마 앞쪽 보정", slot.AdjustSkirt ?? slot.SkirtAdjusted);
                if (EditorGUI.EndChangeCheck()) { slot.AdjustSkirt = value; Changed(); }
            }
            foreach (var p in slot.Parts)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent(p.Path, p.Path), GUILayout.MinWidth(40));
                    GUILayout.Label(p.Reason, EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
                }
                if (!p.Enabled) continue;
                EditorGUI.BeginChangeCheck();
                using (new EditorGUILayout.HorizontalScope())
                {
                    int role = EditorGUILayout.Popup(p.Override.HasValue ? (int)p.Role + 1 : 0,
                        new[] { "자동 · " + Roles[(int)p.Detected] }.Concat(Roles).ToArray(), GUILayout.MinWidth(96));
                    if (role != (p.Override.HasValue ? (int)p.Role + 1 : 0))
                    {
                        p.Override = role == 0 ? null : (WearRole?)(role - 1);
                        p.AreaOverride = null;
                    }
                    if (WearParts.HasArea(p.Role))
                    {
                        var areas = Areas.Where((a, i) => WearParts.ValidArea(p.Role, (WearArea)i)).ToArray();
                        int area = EditorGUILayout.Popup(p.AreaOverride.HasValue ? (int)p.Area + 1 : 0,
                            new[] { "자동 · " + Areas[(int)p.DetectedArea] }.Concat(areas).ToArray(), GUILayout.MinWidth(88));
                        p.AreaOverride = area == 0 ? null : (WearArea?)(area - 1);
                    }
                    p.Mode = (WearMode)EditorGUILayout.Popup((int)p.Mode, Modes, GUILayout.Width(82));
                }
                if (EditorGUI.EndChangeCheck()) Changed();
            }
            return false;
        }

        bool Swap(int a, int b)
        {
            var slots = Draft.Slots;
            (slots[a].Number, slots[b].Number) = (slots[b].Number, slots[a].Number);
            (slots[a], slots[b]) = (slots[b], slots[a]);
            Changed();
            return true;
        }

        void Summary(JObject report)
        {
            EditorGUILayout.Space(4);
            foreach (var issue in report["conflicts"])
            {
                EditorGUILayout.HelpBox((string)issue["message"], MessageType.Warning);
                if ((string)issue["kind"] == "indivisible" && ResolveIntegrated(issue)) return;
            }
            foreach (var warning in report["warnings"].Values<string>())
                EditorGUILayout.HelpBox(warning, MessageType.Warning);
            var count = Draft.Filled.Count(s => s.Used);
            EditorGUILayout.LabelField($"착용 {count}개 슬롯 · {Draft.Filled.Sum(s => s.Active.Count())}개 파츠", EditorStyles.boldLabel);
            Choices(report, ref showBase, false);
            if (report["shrinkKeys"].Any()) Choices(report, ref showKeys, true);
            if ((bool)report["releaseCorset"])
                EditorGUILayout.LabelField("기본 드레스와 연결된 코르셋 보정을 해제합니다.", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space(5);
            EditorGUILayout.LabelField("원본과 씬은 유지합니다. 업로드 ID를 비운 사본 하나를 만듭니다.", EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUI.DisabledScope(!(bool)report["canApply"] || Review == null))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("착장 미리보기", GUILayout.Height(29))) Preview();
                if (GUILayout.Button("착장 사본 만들기", GUILayout.Height(29))) Save();
            }
        }

        bool ResolveIntegrated(JToken issue)
        {
            WearPart Find(JToken key) => Draft.Slots.Single(s => s.Number == (int)key["slot"])
                .Parts.Single(p => p.Path == (string)key["path"]);
            var whole = Find(issue);
            using var row = new EditorGUILayout.HorizontalScope();
            using (new EditorGUI.DisabledScope(issue["others"].Select(Find).Any(p => p.Mode == WearMode.Keep)))
            {
                if (GUILayout.Button($"{whole.Slot.Number}번 파츠 고정"))
                {
                    whole.Mode = WearMode.Keep;
                    Changed();
                    return true;
                }
            }
            if (GUILayout.Button("함께 착용")) whole.Mode = WearMode.Overlap;
            else if (GUILayout.Button($"{whole.Slot.Number}번 파츠 제외")) whole.Mode = WearMode.Skip;
            else return false;
            Changed();
            return true;
        }

        void Choices(JObject report, ref bool open, bool shrink)
        {
            var selection = new HashSet<string>(report[shrink ? "shrink" : "hidden"].Values<string>());
            var paths = report[shrink ? "shrinkKeys" : "renderers"].Values<string>().ToArray();
            bool manual = (shrink ? Draft.Shrink : Draft.Hide) != null;
            using (new EditorGUILayout.HorizontalScope())
            {
                string label = shrink ? "관통 보정" : "숨길 기존 메시";
                open = EditorGUILayout.Foldout(open, $"{label} ({selection.Count}개 · {(manual ? "수동" : "자동")})", true);
                if (manual && GUILayout.Button("추천 복원", GUILayout.Width(83)))
                {
                    if (shrink) Draft.Shrink = null; else Draft.Hide = null;
                    Changed();
                }
            }
            if (!open) return;
            bool edit = !shrink && !manual && report["conflicts"].Any(c => (string)c["kind"] == "base") &&
                GUILayout.Button("현재 체크대로 유지");
            foreach (var path in paths)
            {
                bool previous = selection.Contains(path);
                if (EditorGUILayout.ToggleLeft(path, previous) == previous) continue;
                if (previous) selection.Remove(path); else selection.Add(path);
                edit = true;
            }
            if (!edit) return;
            if (shrink) Draft.Shrink = paths.Where(selection.Contains).ToArray();
            else Draft.Hide = paths.Where(selection.Contains).ToArray();
            Changed();
        }

        void Preview()
        {
            error = null;
            try { Review.Execute(false, copy => OutfitPreviewWindow.Open(copy, $"착용 프리팹 {Draft.Filled.Count(s => s.Used)}개")); }
            catch (Exception e) { error = e.Message; }
        }

        void Save()
        {
            error = null;
            try
            {
                var output = WearTools.SavePanel();
                WearTools.Result = AssetDatabase.LoadAssetAtPath<GameObject>((string)output["prefab"]);
                EditorGUIUtility.PingObject(WearTools.Result);
            }
            catch (Exception e) { error = e.Message; }
        }

        void Saved(GameObject avatar, GameObject result)
        {
            if (result)
            {
                EditorGUILayout.HelpBox("저장 및 연결 검사 완료 · 의상 관통과 기존 FX 메뉴 동작은 Play Mode에서 확인하세요.", MessageType.Info);
                EditorGUILayout.ObjectField("착장 사본", result, typeof(GameObject), false);
                using var row = new EditorGUILayout.HorizontalScope();
                if (GUILayout.Button("프로젝트에서 찾기")) EditorGUIUtility.PingObject(result);
                if (GUILayout.Button("씬에 배치"))
                {
                    try
                    {
                        OutfitTools.CheckEditor();
                        var placed = (GameObject)PrefabUtility.InstantiatePrefab(result);
                        Undo.RegisterCreatedObjectUndo(placed, "착장 사본 배치");
                        if (avatar && !EditorUtility.IsPersistent(avatar))
                        {
                            placed.transform.position = avatar.transform.position + Vector3.right * 1.5f;
                            PrefabUtility.RecordPrefabInstancePropertyModifications(placed.transform);
                        }
                        Selection.activeGameObject = placed;
                    }
                    catch (Exception e) { error = e.Message; }
                }
            }
        }

    }
}
