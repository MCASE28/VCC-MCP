using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace VccMcp.Editor
{
    // Run after WorldSmoke + PlaySmoke in a disposable project with graphics enabled.
    public static class EditorSmoke
    {
        const string Key = "VccTest.EditorSmoke";
        const string Ready = "Library/editor-ready.txt";
        const string Done = "Library/editor-done.txt";
        const string Probe = "Assets/VccSmokeRefreshProbe.txt";
        static bool imported;

        public static void Start()
        {
            if (!Application.isBatchMode) throw new Exception("Disposable batch test only.");
            if (File.Exists(Probe) || File.Exists("Assets/VccSmokeCompilerProbe.cs"))
                throw new Exception("Test fixture paths are already in use.");
            File.Delete(Ready);
            File.Delete(Done);
            EditorSceneManager.OpenScene(File.ReadAllText("Library/verify.txt"));
            var camera = GameObject.Find("Test camera") ?? new GameObject("Test camera", typeof(Camera)) { tag = "MainCamera" };
            camera.transform.position = new Vector3(0, 1, -5);
            var view = EditorWindow.GetWindow<SceneView>();
            view.LookAtDirect(new Vector3(0, 1, 0), Quaternion.identity, 6);
            EditorSceneManager.SaveScene(camera.scene);
            SessionState.SetBool(Key, true);
            SessionState.SetFloat(Key + "deadline", (float)EditorApplication.timeSinceStartup + 480);
            Resume();
        }

        [InitializeOnLoadMethod]
        static void Resume()
        {
            if (!Application.isBatchMode || !SessionState.GetBool(Key, false)) return;
            EditorApplication.delayCall += () =>
            {
                McpServer.StartForSession();
                if (!McpServer.Running) throw new Exception("Test server did not start");
                Debug.LogWarning("VccTest.Marker secret=NEVERRETURN https://example.invalid/test");
                File.WriteAllText(Ready, McpServer.Endpoint);
                EditorApplication.update += Tick;
            };
        }

        static void Tick()
        {
            if (!imported && AssetDatabase.LoadAssetAtPath<TextAsset>(Probe))
            {
                imported = true;
                Debug.Log("VccTest.Imported");
            }
            bool timedOut = EditorApplication.timeSinceStartup > SessionState.GetFloat(Key + "deadline", 0);
            if (!timedOut && !File.Exists(Done)) return;
            EditorApplication.update -= Tick;
            SessionState.SetBool(Key, false);
            File.Delete(Ready);
            McpServer.Disconnect();
            File.Delete(Probe);
            File.Delete("Assets/VccSmokeCompilerProbe.cs");
            Debug.Log("VCC-TEST editor lifecycle " + (timedOut ? "timeout" : "finished"));
            EditorApplication.Exit(timedOut ? 1 : 0);
        }
    }
}
