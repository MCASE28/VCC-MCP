using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace VccMcp.Editor
{
    internal sealed class OutfitPanel
    {
        GameObject avatar, clothing, result;
        JObject report;
        string error;
        bool showKeys, showOther, adjustSkirt;
        readonly HashSet<string> hidden = new HashSet<string>();
        readonly HashSet<string> shrink = new HashSet<string>();

        internal void Draw()
        {
            EditorGUILayout.LabelField("3D 뚜따 · 의상 교체", EditorStyles.boldLabel);
            if (OutfitTools.Bind == null)
            {
                EditorGUILayout.HelpBox("VCC에서 Modular Avatar 1.12 이상과 NDMF를 설치하세요. VRM 변환 모듈은 필요하지 않습니다.", MessageType.Warning);
                return;
            }
            EditorGUILayout.LabelField("아바타에 맞춰 제작된 의상 프리팹을 선택하세요.", EditorStyles.wordWrappedLabel);
            if (GUILayout.Button("프로젝트에서 시나노 의상 찾기", EditorStyles.popup)) ShowExamples();
            EditorGUI.BeginChangeCheck();
            avatar = (GameObject)EditorGUILayout.ObjectField("아바타", avatar, typeof(GameObject), true);
            clothing = (GameObject)EditorGUILayout.ObjectField("의상 프리팹", clothing, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck()) ResetReport();
            using (new EditorGUI.DisabledScope(!avatar || !clothing || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button(report == null ? "의상 호환성 검사" : "다시 검사 · 추천 설정으로 초기화", GUILayout.Height(24)))
                    Run(false);
                if (report != null)
                {
                    var binding = report["binding"];
                    string mode = (bool)binding["added"] ? "MA 자동 연결" : "기존 MA 유지";
                    EditorGUILayout.HelpBox($"{report["profile"]}  ·  {mode}  ·  본 {binding["bones"]}개  ·  체형 연결 {binding["shapes"]}개", MessageType.Info);
                    foreach (string warning in report["warnings"].Values<string>())
                        EditorGUILayout.HelpBox(warning, MessageType.Warning);
                    if ((bool)report["skirtAvailable"])
                    {
                        EditorGUI.BeginChangeCheck();
                        adjustSkirt = EditorGUILayout.ToggleLeft("착석 시 치마 앞쪽 보정 · 끄면 원본 PhysBone 유지", adjustSkirt);
                        if (EditorGUI.EndChangeCheck()) { result = null; error = null; }
                    }

                    EditorGUILayout.LabelField("숨길 기존 메시", EditorStyles.boldLabel);
                    var paths = report["renderers"].Values<string>().ToArray();
                    var clothes = paths.Where(p => p.StartsWith("Cloth_", StringComparison.Ordinal) ||
                        report["hidden"].Values<string>().Contains(p)).ToArray();
                    if (clothes.Length == 0) Choices(paths, hidden);
                    else
                    {
                        Choices(clothes, hidden);
                        showOther = EditorGUILayout.Foldout(showOther, "기타 메시", true);
                        if (showOther) Choices(paths.Except(clothes), hidden);
                    }
                    if (report["shrinkKeys"].Any())
                    {
                        showKeys = EditorGUILayout.Foldout(showKeys, $"관통 보정 · Body_base ({shrink.Count}개 선택)", true);
                        if (showKeys) Choices(report["shrinkKeys"].Values<string>(), shrink);
                        if ((bool)report["releaseCorset"] && hidden.Contains("Cloth_dress"))
                            EditorGUILayout.LabelField("기본 드레스를 숨기면 코르셋 보정도 해제합니다.", EditorStyles.miniLabel);
                    }
                    EditorGUILayout.Space(5);
                    EditorGUILayout.LabelField("업로드 ID를 비운 새 프리팹을 만듭니다. 원본과 현재 씬은 유지됩니다.", EditorStyles.wordWrappedMiniLabel);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("착장 미리보기", GUILayout.Height(29))) Preview();
                        if (GUILayout.Button("착장 사본 만들기", GUILayout.Height(29))) Run(true);
                    }
                }
            }
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);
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

        void ResetReport() { report = null; result = null; error = null; }

        void ShowExamples()
        {
            var paths = OutfitOptions.Examples();
            if (paths.Length == 0)
            {
                error = "프로젝트에 Classical Dress, DD, Melty Phantasma 의상이 없습니다. 의상 패키지를 가져오거나 아래에서 직접 지정하세요.";
                return;
            }
            var menu = new GenericMenu { allowDuplicateNames = true };
            foreach (string path in paths)
            {
                string label = Path.GetFileNameWithoutExtension(path);
                string group = label.StartsWith("ClassicalDress") ? "Classical Dress/" :
                    label.StartsWith("sinanotora22") ? "DD/" : "";
                if (paths.Count(p => Path.GetFileNameWithoutExtension(p) == label) > 1) label = path;
                menu.AddItem(new GUIContent(group + label), clothing && AssetDatabase.GetAssetPath(clothing) == path, () =>
                {
                    ResetReport();
                    clothing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (avatar) return;
                    var found = OutfitOptions.Find("Shinano", true);
                    if (found.Length == 1) avatar = AssetDatabase.LoadAssetAtPath<GameObject>(found[0]);
                });
            }
            menu.ShowAsContext();
        }

        void Choices(IEnumerable<string> paths, HashSet<string> selection)
        {
            foreach (string path in paths)
            {
                bool previous = selection.Contains(path);
                if (EditorGUILayout.ToggleLeft(path, previous) == previous) continue;
                if (previous) selection.Remove(path);
                else selection.Add(path);
                result = null;
                error = null;
            }
        }

        void Preview()
        {
            error = null;
            try
            {
                OutfitTools.Fit(avatar, clothing, false, hidden.ToArray(), shrink.ToArray(), adjustSkirt,
                    copy => OutfitPreviewWindow.Open(copy, clothing.name));
            }
            catch (Exception e) { error = e.Message; }
        }

        void Run(bool save)
        {
            result = null;
            error = null;
            try
            {
                if (save)
                {
                    var output = OutfitTools.Fit(avatar, clothing, true, hidden.ToArray(), shrink.ToArray(), adjustSkirt);
                    result = AssetDatabase.LoadAssetAtPath<GameObject>((string)output["prefab"]);
                    EditorGUIUtility.PingObject(result);
                    return;
                }
                report = OutfitTools.Fit(avatar, clothing, false);
                adjustSkirt = (bool)report["adjustSkirt"];
                hidden.Clear();
                hidden.UnionWith(report["hidden"].Values<string>());
                shrink.Clear();
                shrink.UnionWith(report["shrink"].Values<string>());
            }
            catch (Exception e) { error = e.Message; if (!save) report = null; }
        }
    }
}
