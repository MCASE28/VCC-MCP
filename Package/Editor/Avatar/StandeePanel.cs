using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace VccMcp.Editor
{
    internal sealed class StandeePanel
    {
        bool pair;
        Texture2D front, back, sheet;
        string avatarName = "Navi", message;
        float height = 1.65f, eye = .89f;

        static Texture2D Field(string label, Texture2D value) =>
            (Texture2D)EditorGUILayout.ObjectField(label, value, typeof(Texture2D), false);

        static Texture2D ImportSample()
        {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(StandeePanel).Assembly);
            string src = Path.Combine(package.resolvedPath, "Samples~/Navi/sheet.png");
            string path = AssetDatabase.GenerateUniqueAssetPath("Assets/Navi-sheet.png");
            File.Copy(src, path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        internal void Draw()
        {
            EditorGUILayout.LabelField("PC용 2D 등신대 만들기", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Assets 안의 배경이 투명한 전신 PNG를 사용하세요. 시트는 왼쪽이 앞면, 오른쪽이 뒷면입니다.", MessageType.Info);
            pair = GUILayout.Toolbar(pair ? 1 : 0, new[] {"시트 한 장", "앞뒤 두 장"}) == 1;
            if (pair) { front = Field("앞", front); back = Field("뒤", back); }
            else
            {
                sheet = Field("시트", sheet);
                if (GUILayout.Button("Navi 예제 시트 가져오기"))
                {
                    try { sheet = ImportSample(); message = null; }
                    catch (Exception ex) { message = ex.Message; }
                }
            }
            avatarName = EditorGUILayout.TextField("이름", avatarName);
            height = EditorGUILayout.Slider("키 (m)", height, .5f, 3);
            eye = EditorGUILayout.Slider("눈높이 비율", eye, .5f, .99f);
            EditorGUILayout.LabelField($"시점 높이 {height * eye:F3} m  /  앞쪽 4 cm");
            if (GUILayout.Button("새 프리팹 생성 후 씬에 배치"))
            {
                try
                {
                    using var input = new Standee(pair ? null : AssetDatabase.GetAssetPath(sheet),
                        pair ? AssetDatabase.GetAssetPath(front) : null, pair ? AssetDatabase.GetAssetPath(back) : null);
                    string path = input.Build(avatarName, height, eye);
                    StandeeTools.Validate(path);
                    StandeeTools.Place(path);
                    message = path;
                }
                catch (Exception ex) { message = ex.Message; }
            }
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.None);
        }
    }
}
