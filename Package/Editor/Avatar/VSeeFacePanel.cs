using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace VccMcp.Editor
{
    internal sealed class VSeeFacePanel
    {
        GameObject source;
        VSeeFaceTools.Destination target;
        static readonly string[] Choices = { "VSeeFace + Warudo", "VSeeFace", "Warudo" };
        readonly JObject packages = JObject.FromObject(VSeeFaceTools.Dependencies());
        string title = "", author = "", message, path;
        string details;
        MessageType severity;

        internal void Draw()
        {
            EditorGUILayout.LabelField("3D 아바타 · VRM 0.x 내보내기", EditorStyles.boldLabel);
            string Package(string key) => (string)packages[key] ?? "미설치";
            EditorGUILayout.LabelField($"UniVRM {Package("uniVRM")}   ·   lilToon {Package("lilToon")}   ·   모듈 {Package("module")}", EditorStyles.miniLabel);
            if (!VSeeFaceTools.Installed)
                EditorGUILayout.HelpBox("기본 검사는 가능합니다. 변환하려면 UniVRM 0.131.2 (VRM 0.x), lilToon 2.3.4 이상, VCC-MCP VRM 모듈이 필요합니다.", MessageType.Warning);
            EditorGUI.BeginChangeCheck();
            target = (VSeeFaceTools.Destination)EditorGUILayout.Popup("사용 앱", (int)target, Choices);
            source = (GameObject)EditorGUILayout.ObjectField("아바타", source, typeof(GameObject), true);
            title = EditorGUILayout.TextField("제목 (선택)", title);
            author = EditorGUILayout.TextField("VRM 저작자", author);
            if (EditorGUI.EndChangeCheck()) message = path = null;
            EditorGUILayout.HelpBox($"현재 착장을 {VSeeFaceTools.Folder(target)}에 새로 저장합니다. " +
                (target == VSeeFaceTools.Destination.VSeeFace ? "표정에 쓰이는 모양만 남깁니다." : "추가 블렌드셰이프도 보존합니다.") +
                "\n모델의 변환·방송 사용 조건을 확인하세요.", MessageType.Info);
            using (new EditorGUI.DisabledScope(!source))
            {
                if (GUILayout.Button("리그 및 표정 검사")) Run(false);
                using (new EditorGUI.DisabledScope(!VSeeFaceTools.Installed || string.IsNullOrWhiteSpace(author)))
                    if (GUILayout.Button("VRM 0.x 변환")) Run(true);
            }
            if (!string.IsNullOrEmpty(path) && GUILayout.Button("변환 파일 위치 열기")) EditorUtility.RevealInFinder(path);
            if (!string.IsNullOrEmpty(message))
            {
                EditorGUILayout.HelpBox(message, severity);
                if (details != null && GUILayout.Button("상세 결과 복사"))
                    EditorGUIUtility.systemCopyBuffer = details;
            }
        }

        void Run(bool export)
        {
            path = details = null;
            severity = MessageType.Info;
            try
            {
                if (export)
                {
                    var result = VSeeFaceTools.Export(source, author, title, target);
                    path = (string)result["vrm"];
                    details = result.ToString();
                    var report = result["validation"];
                    var missing = report["missingBindings"].Values<string>().ToArray();
                    message = $"VRM 저장 완료 · {report["title"]}\n메시 {report["meshes"]}개 · SpringBone 그룹 {report["springGroups"]}개";
                    if (target != VSeeFaceTools.Destination.VSeeFace)
                        message += "\nWarudo에서 Characters 폴더를 열고 .vrm 파일을 복사하세요.";
                    if (missing.Length > 0)
                    {
                        severity = MessageType.Warning;
                        message += "\n연결되지 않은 표정 · " + string.Join(", ", missing);
                    }
                    if (result["warnings"].Any()) message += "\n" + string.Join("\n", result["warnings"].Values<string>());
                    return;
                }

                var info = JObject.FromObject(VSeeFaceTools.Inspect(source));
                details = info.ToString();
                if ((bool)info["standee"])
                {
                    severity = MessageType.Warning;
                    message = "2D 등신대는 VRM으로 내보내지 않습니다. 기존 3D 아바타를 선택하세요.";
                    return;
                }
                if (!(bool)info["humanoid"] || !info["meshes"].Any())
                {
                    severity = MessageType.Warning;
                    message = "유효한 Humanoid 리그와 스킨 메시가 모두 필요합니다.";
                    return;
                }
                message = $"Humanoid 확인 · 스킨 메시 {info["meshes"].Count()}개";
                if (info["mapping"] is JObject map)
                {
                    string vowels = string.Join(", ", ((JObject)map["vowels"]).Properties().Select(p => p.Name));
                    message += "\n모음 · " + (vowels.Length > 0 ? vowels : "미연결") +
                        "\n눈 깜빡임 · " + ((string)map["BlinkShape"] ?? "미연결") +
                        $"\nPhysBone {map["PhysBoneCount"]}개 · 콜라이더 {map["ColliderCount"]}개";
                    if (map["Warnings"].Any()) message += "\n" + string.Join("\n", map["Warnings"].Values<string>());
                }
            }
            catch (Exception e) { message = e.Message; severity = MessageType.Error; }
        }
    }
}
