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
        void OnEnable() => PackageUpdates.Refresh();

        internal static string HeaderTitle
        {
            get
            {
                string version = PackageUpdates.Installed;
                return string.IsNullOrEmpty(version) ? "VCC-MCP" : $"VCC-MCP  v{version}";
            }
        }

        void OnGUI()
        {
            if (McpServer.Tools == null)
            {
                EditorGUILayout.HelpBox("Worlds 또는 Avatars SDK 중 하나만 설치한 프로젝트에서 사용하세요.", MessageType.Warning);
                return;
            }
            headingStyle ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 20, normal = { textColor = Color.white } };
            subtitle ??= new GUIStyle(EditorStyles.label) { normal = { textColor = new Color(.66f, .8f, .85f) } };
            section ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 13 };
            bool running = McpServer.Running;
            var header = GUILayoutUtility.GetRect(0, 70, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(header, new Color(.075f, .115f, .16f));
            GUI.Label(new Rect(16, 9, Mathf.Max(0, header.width - 130), 30), HeaderTitle, headingStyle);
            GUI.Label(new Rect(16, 38, 250, 20), McpServer.Tools.Title + "  /  " + Application.unityVersion, subtitle);
            var light = running ? new Color(.32f, .91f, .73f) : new Color(.74f, .76f, .8f);
            EditorGUI.DrawRect(new Rect(header.width - 101, 30, 8, 8), light);
            GUI.Label(new Rect(header.width - 85, 23, 82, 22), running ? "서버 실행 중" : "서버 정지", subtitle);

            using (new EditorGUILayout.VerticalScope(GUILayout.ExpandHeight(true)))
            {
                EditorGUILayout.Space(10);
                var tools = McpServer.Tools;
                var extra = tools.CreationTabs;
                int selected = Mathf.Clamp(page, 0, tools.Tabs.Length + extra.Length - 1);
                TabRow(tools.Tabs, 0, ref selected);
                if (extra.Length > 0)
                {
                    EditorGUILayout.Space(3);
                    TabRow(extra, tools.Tabs.Length, ref selected);
                }
                if (page != selected) { page = selected; notice = null; scroll = Vector2.zero; }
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
                            if (page == (extra.Length > 0 ? 1 : 0)) Sessions();
                            if (page == 1) Agents();
                            if (page >= tools.Tabs.Length) tools.DrawPanel(page - tools.Tabs.Length);
                            if (!string.IsNullOrEmpty(notice))
                                EditorGUILayout.HelpBox(notice, failed ? MessageType.Error : MessageType.Info);
                            EditorGUILayout.Space(12);
                        }
                        GUILayout.Space(12);
                    }
                }
            }
        }

        static void TabRow(string[] labels, int offset, ref int selected)
        {
            using var row = new EditorGUILayout.HorizontalScope();
            GUILayout.Space(12);
            int index = selected - offset;
            int next = GUILayout.Toolbar(index >= 0 && index < labels.Length ? index : -1, labels, GUILayout.Height(26));
            if (next >= 0) selected = offset + next;
            GUILayout.Space(12);
        }

        void Server()
        {
            var scene = SceneManager.GetActiveScene();
            Heading("현재 프로젝트");
            Line("프로젝트", Path.GetFileName(Directory.GetCurrentDirectory()));
            var tools = McpServer.Tools;
            Line("자동 선택", $"{tools.Title}  ·  {tools.ToolPatterns}");
            Line("설치된 SDK", tools.SdkPackage);
            Line("첫 호출", tools.FirstCall);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("VCC-MCP", PackageUpdates.Installed ?? "확인 중");
                if (GUILayout.Button("목록 다시 읽기", GUILayout.Width(104))) PackageUpdates.Refresh();
            }
            if (PackageUpdates.Available)
                EditorGUILayout.HelpBox($"VCC 목록에 {PackageUpdates.Latest} 버전이 있습니다. Unity를 닫고 VCC → Manage Project에서 업데이트하세요.", MessageType.Info);
            else EditorGUILayout.LabelField("VCC 로컬 목록", PackageUpdates.Latest ?? "VCC에서 목록을 새로고침하세요.");
            Line("씬", string.IsNullOrEmpty(scene.name) ? "저장되지 않은 씬" : scene.name);
            Line("에디터", EditorApplication.isPlayingOrWillChangePlaymode ? "Play Mode · 편집 중지" :
                EditorApplication.isCompiling ? "컴파일 중" : "Edit Mode");
            var job = McpServer.Tools.JobSummary;
            if (job != null)
            {
                Line("최근 작업", job);
                if (!string.IsNullOrEmpty(McpServer.Tools.JobError))
                    EditorGUILayout.HelpBox(McpServer.Tools.JobError, MessageType.Error);
            }
            Heading("로컬 서버");
            Line("연결 방식", "Streamable HTTP  ·  127.0.0.1");
            using (new EditorGUI.DisabledScope(McpServer.Running))
            {
                EditorGUI.BeginChangeCheck();
                int port = EditorGUILayout.DelayedIntField("포트", McpServer.Port);
                if (EditorGUI.EndChangeCheck()) McpServer.Port = port;
            }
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
        }

        void Sessions()
        {
            var sessions = McpServer.Sessions.ToArray();
            Heading($"세션  ·  {sessions.Length}");
            if (sessions.Length == 0)
                EditorGUILayout.HelpBox("에이전트 자동 설정을 적용한 뒤 클라이언트가 접속하면 여기에 표시됩니다.", MessageType.None);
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
            Heading("에이전트 · 프로젝트별 자동 설정");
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
            EditorGUILayout.HelpBox($"설치된 SDK에 따라 {McpServer.Tools.ToolPatterns} 도구가 선택됐습니다. {McpServer.Tools.FirstCall}로 프로젝트와 씬을 확인하세요. 대상이 다르면 해당 프로젝트에서 다시 연결하세요. 포트 또는 키 변경 후에는 자동 설정을 다시 누르세요.", MessageType.None);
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
