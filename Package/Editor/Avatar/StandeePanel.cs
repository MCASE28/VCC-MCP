using System;
using UnityEditor;
using UnityEngine;
using Pin = VccMcp.Editor.StandeeLayout.Pin;

namespace VccMcp.Editor
{
    internal sealed class StandeePanel
    {
        static readonly string[] Modes = { "Half", "Full", "2D" };
        static readonly string[] Help = {
            "집기와 앉기만 움직입니다. 어깨부터 손까지 써서 물건을 집고, 걷기·뛰기·점프 중에는 선 자세를 유지합니다.",
            "실제 움직임을 모두 구현합니다.",
            "선택한 원화로 관절 없는 평면 아바타를 만듭니다."
        };
        StandeeMode mode = StandeeMode.Half;
        bool pair;
        Texture2D front, back, sheet;
        string avatarName = "Standee", message;
        float height = 1.65f, eye = .89f, thicknessMM = 14, sway = .65f;
        float handAngle = StandeeTools.DefaultHandAngle, footAngle = StandeeTools.DefaultFootAngle;
        float toeLengthRatio = StandeeTools.DefaultToeLengthRatio;
        int handBack, drag = -1;
        StandeeLayout pins;
        Rect crop;
        float aspect;
        Texture2D Art => pair ? front : sheet;
        bool Ready => Art && (!pair || back);
        static Texture2D Field(string label, Texture2D value) =>
            (Texture2D)EditorGUILayout.ObjectField(label, value, typeof(Texture2D), false);
        Standee Input() => new Standee(pair ? null : AssetDatabase.GetAssetPath(sheet),
            pair ? AssetDatabase.GetAssetPath(front) : null, pair ? AssetDatabase.GetAssetPath(back) : null);

        static float PlateAngle(string label, float degrees)
        {
            degrees = EditorGUILayout.Slider(label + " 각도 (정면 0°)", degrees, 0, 90);
            float radians = degrees * Mathf.Deg2Rad;
            EditorGUILayout.LabelField($"{label} 그림의 예상 폭   정면 {Mathf.Abs(Mathf.Cos(radians)):P0}  ·  측면 {Mathf.Sin(radians):P0}",
                EditorStyles.miniLabel);
            return degrees;
        }

        internal void Draw()
        {
            EditorGUILayout.LabelField("PC용 2D 양면 등신대", EditorStyles.boldLabel);
            var next = (StandeeMode)GUILayout.Toolbar((int)mode, Modes);
            if (mode != next) { mode = next; message = null; drag = -1; }
            bool flat = mode == StandeeMode.Flat;
            EditorGUILayout.HelpBox(Help[(int)mode], MessageType.Info);
            if (!flat && GUILayout.Button("등신대 자세 테스트")) StandeePoseWindow.Open();
            EditorGUILayout.LabelField(flat ? "배경이 투명한 전신 PNG를 선택하세요." :
                "양팔을 내리고 손과 몸통이 떨어진 투명 전신 PNG를 사용하세요.", EditorStyles.wordWrappedMiniLabel);
            EditorGUI.BeginChangeCheck();
            pair = GUILayout.Toolbar(pair ? 1 : 0, new[] { "시트 한 장", "앞뒤 두 장" }) == 1;
            if (pair) { front = Field("앞", front); back = Field("뒤", back); }
            else sheet = Field("시트 (왼쪽 앞 · 오른쪽 뒤)", sheet);
            if (EditorGUI.EndChangeCheck()) { pins = null; message = null; drag = -1; }
            avatarName = EditorGUILayout.TextField("이름", avatarName);
            height = EditorGUILayout.Slider("키 (m)", height, .5f, 3);
            eye = EditorGUILayout.Slider("눈높이 비율", eye, .5f, .99f);
            EditorGUILayout.LabelField($"시점 높이 {height * eye:F3} m  /  앞쪽 4 cm");
            if (!flat)
            {
                thicknessMM = EditorGUILayout.Slider("판 두께 (mm)", thicknessMM, 3, 40);
                if (mode == StandeeMode.Full) sway = EditorGUILayout.Slider("대기 흔들림", sway, 0, 1);
                handAngle = PlateAngle("손등", handAngle);
                handBack = EditorGUILayout.Popup("손등에 쓸 원화", handBack, new[] { "앞면", "뒷면" });
                footAngle = PlateAngle("발등", footAngle);
                toeLengthRatio = EditorGUILayout.Slider("발끝 돌출 (키의 %)", toeLengthRatio * 100, 0,
                    StandeeTools.MaxToeLengthRatio * 100) / 100;
                EditorGUILayout.LabelField($"앞코를 약 {height * toeLengthRatio * 100:F1} cm 앞으로 뻗습니다. 0이면 회전만 적용합니다.",
                    EditorStyles.miniLabel);
                using (new EditorGUI.DisabledScope(!Ready))
                    if (GUILayout.Button(pins == null ? "관절 위치 확인" : "자동 위치로 되돌리기"))
                    {
                        try
                        {
                            using var input = Input();
                            pins = input.Layout();
                            crop = input.CropUV;
                            aspect = input.Aspect;
                            drag = -1;
                            message = null;
                        }
                        catch (Exception ex) { message = ex.Message; }
                    }
                if (pins != null && Ready) DrawJoints();
            }
            using (new EditorGUI.DisabledScope(!Ready || string.IsNullOrWhiteSpace(avatarName)))
                if (GUILayout.Button("새 프리팹 생성 후 씬에 배치", GUILayout.Height(26)))
                {
                    try
                    {
                        using var input = Input();
                        string path = input.Build(avatarName, height, eye, mode, pins,
                            thicknessMM / 1000, sway, handBack == 1, handAngle, footAngle, toeLengthRatio);
                        StandeeTools.Validate(path);
                        StandeeTools.Place(path);
                        message = path;
                    }
                    catch (Exception ex) { message = ex.Message; }
                }
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.None);
        }

        void DrawJoints()
        {
            EditorGUILayout.LabelField("관절을 끌어 맞추세요. 발목은 신발 입구 중앙에 둡니다.", EditorStyles.miniLabel);
            var area = GUILayoutUtility.GetRect(100, 390, GUILayout.ExpandWidth(true));
            float h = Mathf.Min(area.height - 20, (area.width - 20) / aspect);
            var rect = new Rect(area.center.x - h * aspect * .5f, area.center.y - h * .5f, h * aspect, h);
            EditorGUI.DrawRect(area, new Color(.14f, .16f, .19f));
            GUI.DrawTextureWithTexCoords(rect, Art, crop);
            int control = GUIUtility.GetControlID(FocusType.Passive);
            var e = Event.current;
            Vector2 Point(int s, Pin p)
            {
                var uv = pins.Get(s, p);
                return new Vector2(rect.x + rect.width * uv.x, rect.yMax - rect.height * uv.y);
            }
            int hover = -1;
            float best = 100;
            Handles.BeginGUI();
            var saved = Handles.color;
            for (int i = 0; i < 2 * StandeeLayout.PinCount; ++i)
            {
                int s = StandeeLayout.Sides[i / StandeeLayout.PinCount];
                Pin pin = (Pin)(i % StandeeLayout.PinCount);
                var pos = Point(s, pin);
                float dist = (pos - e.mousePosition).sqrMagnitude;
                if (dist < best) { best = dist; hover = i; }
                var color = s < 0 ? new Color(1, .75f, .22f) : new Color(.17f, .92f, .95f);
                Handles.color = color;
                if (pin != Pin.Tip && pin != Pin.Ankle)
                    Handles.DrawAAPolyLine(2, pos, Point(s, pin + 1));
                if (pin == Pin.Hip && s < 0) Handles.DrawAAPolyLine(2, pos, Point(1, pin));
                Handles.color = Color.black;
                Handles.DrawSolidDisc(pos, Vector3.forward, 5.5f);
                Handles.color = color;
                Handles.DrawSolidDisc(pos, Vector3.forward, 4f);
            }
            Handles.color = saved;
            Handles.EndGUI();
            if (e.type == EventType.MouseDown && e.button == 0 && hover >= 0)
            {
                GUIUtility.hotControl = control;
                drag = hover;
                e.Use();
            }
            if (GUIUtility.hotControl == control && drag >= 0)
            {
                if (e.type == EventType.MouseDrag)
                {
                    int s = StandeeLayout.Sides[drag / StandeeLayout.PinCount];
                    var v = Rect.PointToNormalized(rect, e.mousePosition);
                    pins.Set(s, (Pin)(drag % StandeeLayout.PinCount), new Vector2(
                        s < 0 ? Mathf.Max(.505f, v.x) : Mathf.Min(.495f, v.x), 1 - v.y));
                    e.Use();
                }
                if (e.type == EventType.MouseUp) { GUIUtility.hotControl = 0; drag = -1; e.Use(); }
            }
            int index = drag >= 0 ? drag : hover;
            EditorGUILayout.LabelField(index < 0 ? "하늘색 · 캐릭터 오른쪽     노란색 · 캐릭터 왼쪽" :
                (index < StandeeLayout.PinCount ? "왼쪽 " : "오른쪽 ") + StandeeLayout.Labels[index % StandeeLayout.PinCount], EditorStyles.miniLabel);
        }
    }
}
