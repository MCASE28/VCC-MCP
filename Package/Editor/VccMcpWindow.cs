using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VccMcp.Editor
{
    public sealed class VccMcpWindow : EditorWindow
    {
        Vector2 scroll;
        string notice;
        bool failed;
        string model;
        int page;
        GUIStyle headingStyle, subtitle, section;

        [MenuItem("Tools/VCC-MCP/Control Panel")]
        public static void Open()
        {
            var window = GetWindow<VccMcpWindow>();
            window.titleContent = new GUIContent("VCC-MCP");
            window.minSize = new Vector2(410, 420);
            window.Show();
        }

        void OnInspectorUpdate() => Repaint();

        void OnGUI()
        {
            headingStyle ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 20, normal = { textColor = Color.white } };
            subtitle ??= new GUIStyle(EditorStyles.label) { normal = { textColor = new Color(.66f, .8f, .85f) } };
            section ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 13 };
            bool running = McpServer.Running;
            var header = GUILayoutUtility.GetRect(0, 70, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(header, new Color(.075f, .115f, .16f));
            GUI.Label(new Rect(16, 9, 200, 30), "VCC-MCP", headingStyle);
            GUI.Label(new Rect(16, 38, 250, 20), "VRChat Worlds  /  " + Application.unityVersion, subtitle);
            var light = running ? new Color(.32f, .91f, .73f) : new Color(.74f, .76f, .8f);
            EditorGUI.DrawRect(new Rect(header.width - 101, 30, 8, 8), light);
            GUI.Label(new Rect(header.width - 85, 23, 82, 22), running ? "서버 실행 중" : "서버 정지", subtitle);

            using (new EditorGUILayout.VerticalScope(GUILayout.ExpandHeight(true)))
            {
                EditorGUILayout.Space(10);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(12);
                    int selected = GUILayout.Toolbar(page, new[] { "서버 · 세션", "에이전트", "VRC-3d" }, GUILayout.Height(26));
                    if (page != selected) { page = selected; notice = null; scroll = Vector2.zero; }
                    GUILayout.Space(12);
                }
                using (var view = new EditorGUILayout.ScrollViewScope(scroll))
                {
                    scroll = view.scrollPosition;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Space(12);
                        using (new EditorGUILayout.VerticalScope())
                        {
                            EditorGUILayout.Space(10);
                            if (page == 0) Server();
                            else if (page == 1) Agents();
                            else Models();
                            if (!string.IsNullOrEmpty(notice))
                                EditorGUILayout.HelpBox(notice, failed ? MessageType.Error : MessageType.Info);
                            EditorGUILayout.Space(12);
                        }
                        GUILayout.Space(12);
                    }
                }
            }
        }

        void Server()
        {
            var scene = SceneManager.GetActiveScene();
            Heading("현재 프로젝트");
            Line("프로젝트", Path.GetFileName(Directory.GetCurrentDirectory()));
            Line("씬", string.IsNullOrEmpty(scene.name) ? "저장되지 않은 씬" : scene.name);
            Line("에디터", EditorApplication.isPlayingOrWillChangePlaymode ? "Play Mode · 편집 중지" :
                EditorApplication.isCompiling ? "컴파일 중" : "Edit Mode");
            Heading("로컬 서버");
            Line("연결 방식", "Streamable HTTP  ·  127.0.0.1");
            using (new EditorGUI.DisabledScope(McpServer.Running))
            {
                EditorGUI.BeginChangeCheck();
                int port = EditorGUILayout.DelayedIntField("포트", McpServer.Port);
                if (EditorGUI.EndChangeCheck()) McpServer.Port = port;
            }
            bool auto = EditorGUILayout.Toggle("프로젝트 열 때 시작", McpServer.Auto);
            if (auto != McpServer.Auto) McpServer.Auto = auto;
            EditorGUILayout.Space(6);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(McpServer.Running ? "서버 정지" : "서버 시작", GUILayout.Height(29)))
                {
                    if (McpServer.Running) McpServer.Disconnect();
                    else McpServer.Start();
                }
                if (GUILayout.Button("연결 URL 복사", GUILayout.Height(29)))
                    Run(() => EditorGUIUtility.systemCopyBuffer = McpServer.Endpoint, "키가 포함된 연결 URL을 복사했습니다. 외부에 공유하지 마세요.");
                if (GUILayout.Button("키 재발급", GUILayout.Height(29)) &&
                    EditorUtility.DisplayDialog("키 재발급", "진행 중인 세션을 종료합니다. 이후 에이전트 설정을 다시 적용하세요.", "재발급", "취소"))
                    Run(McpServer.Rotate, "새 키를 발급했습니다. 서버를 시작하고 에이전트를 다시 설정하세요.");
            }
            if (!string.IsNullOrEmpty(McpServer.Error)) EditorGUILayout.HelpBox(McpServer.Error, MessageType.Error);
            var sessions = McpServer.Sessions.ToArray();
            Heading($"세션  ·  {sessions.Length}");
            if (sessions.Length == 0)
                EditorGUILayout.HelpBox("서버 시작 후 에이전트 탭에서 설정을 적용하세요. 클라이언트가 접속하면 여기에 표시됩니다.", MessageType.None);
            foreach (var session in sessions)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    Line(session.Name, session.Seen.ToLocalTime().ToString("HH:mm:ss") + "  ·  " + session.Calls + "회");
                    EditorGUILayout.LabelField(session.Last ?? "", EditorStyles.miniLabel);
                }
            }
            EditorGUILayout.LabelField("30분 동안 요청이 없으면 세션이 만료됩니다.", EditorStyles.miniLabel);
        }

        void Agents()
        {
            Heading("프로젝트별 자동 설정");
            EditorGUILayout.HelpBox("현재 프로젝트의 설정 파일에 vcc_mcp를 추가합니다. 기존 파일은 Library/VCC-MCP에 백업합니다. 연결 키가 있으므로 설정 파일은 Git에 올리지 마세요.", MessageType.Info);
            foreach (var agent in AgentConfig.All)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField(agent.Name, EditorStyles.boldLabel, GUILayout.MinWidth(110));
                        if (GUILayout.Button("복사", GUILayout.Width(60)))
                            Run(() => EditorGUIUtility.systemCopyBuffer = agent.Snippet, agent.Name + " 설정을 복사했습니다.");
                        if (GUILayout.Button("자동 설정", GUILayout.Width(86)))
                            Run(agent.Install, agent.Name + " 설정을 적용했습니다. 이 프로젝트를 신뢰한 후 에이전트를 다시 연결하세요.");
                    }
                    EditorGUILayout.LabelField(agent.Path, EditorStyles.miniLabel);
                }
                EditorGUILayout.Space(4);
            }
            EditorGUILayout.HelpBox("포트 또는 키를 바꾸면 자동 설정을 다시 누르세요. 에이전트에서 world_status를 호출해 프로젝트와 씬을 확인하세요.", MessageType.None);
        }

        void Models()
        {
            Heading("VRC-3d 모델 편집기");
            if (!Modeler.Available)
            {
                EditorGUILayout.HelpBox("Windows x64 릴리스 패키지에서 모델 편집기를 사용할 수 있습니다. .vrcmesh 파일은 Unity에 직접 가져올 수 있습니다.", MessageType.Warning);
                return;
            }
            EditorGUILayout.HelpBox("새 모델을 만들거나 기존 문서를 선택하세요. 편집기에서 Ctrl+S로 저장하고 아래에서 Unity 모델을 생성하세요.", MessageType.None);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("새 모델", GUILayout.Height(26)))
                {
                    string path = EditorUtility.SaveFilePanelInProject("VRC-3d", "Prop.vrc3d", "json", "Assets 안에 이름.vrc3d.json 형식으로 저장하세요.");
                    if (!string.IsNullOrEmpty(path)) Run(() => {
                        if (!path.EndsWith(".vrc3d.json") || File.Exists(path)) throw new ArgumentException("새 이름.vrc3d.json 경로가 필요합니다.");
                        model = path;
                        Modeler.Edit(path);
                    }, "편집기에서 저장한 뒤 모델을 생성하세요.");
                }
                if (GUILayout.Button("문서 선택", GUILayout.Height(26)))
                {
                    string path = EditorUtility.OpenFilePanel("VRC-3d", Application.dataPath, "json");
                    if (!string.IsNullOrEmpty(path)) Run(() => {
                        string rel = FileUtil.GetProjectRelativePath(path);
                        if (!rel.StartsWith("Assets/") || !rel.EndsWith(".vrc3d.json")) throw new ArgumentException("Assets 안의 .vrc3d.json 파일을 선택하세요.");
                        model = rel;
                    }, "문서를 선택했습니다.");
                }
            }
            EditorGUILayout.SelectableLabel(model ?? "선택한 문서 없음", EditorStyles.textField, GUILayout.Height(22));
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(model)))
            {
                if (GUILayout.Button("편집기 열기", GUILayout.Height(26))) Run(() => Modeler.Edit(model), "편집기를 열었습니다.");
                if (GUILayout.Button("Unity 모델 생성 · 갱신", GUILayout.Height(26))) Run(() => {
                    string path = Modeler.Export(model);
                    Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    EditorGUIUtility.PingObject(Selection.activeObject);
                }, "모델을 가져왔습니다. Project 창에서 씬으로 드래그하거나 world_place로 배치하세요.");
            }
        }

        void Heading(string text)
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField(text, section, GUILayout.Height(23));
        }

        static void Line(string label, string text) => EditorGUILayout.LabelField(label, text);
        void Run(Action action, string success)
        {
            try { action(); notice = success; failed = false; }
            catch (Exception ex) { failed = true; notice = ex.Message; }
        }
    }
}
