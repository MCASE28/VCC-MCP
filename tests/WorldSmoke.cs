using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VccMcp.World;
using VRC.SDK3.Components;
using VRC.Udon;

namespace VccMcp.Editor
{
    // Installed in a disposable copy of the package only.
    public static class WorldSmoke
    {
        static double timeout;

        public static void CheckSessionStartup()
        {
            if (!Application.isBatchMode || McpServer.Running)
                throw new Exception("The batch test must start without a listener");
            string endpoint = McpServer.Endpoint;
            McpServer.StartForSession();
            if (!McpServer.Running) throw new Exception("Session did not start: " + McpServer.Error);
            McpServer.Disconnect();
            McpServer.StartForSession();
            if (McpServer.Running) throw new Exception("Manual stop ignored during session");
            if (endpoint != McpServer.Endpoint) throw new Exception("Startup changed the endpoint");
            Debug.Log("VCC-TEST session startup and manual stop PASS");
        }

        public static void Start()
        {
            // Let the Worlds SDK create its initial template before opening the empty test scene.
            EditorApplication.delayCall += Begin;
        }

        static void Begin()
        {
            try
            {
                CheckSessionStartup();
                EditorApplication.LockReloadAssemblies();
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                UdonSharpProgramAsset.CompileAllCsPrograms(true);
                timeout = EditorApplication.timeSinceStartup + 180;
                EditorApplication.update += Wait;
            }
            catch (Exception e) { Fail(e); }
        }

        static void Wait()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > timeout) throw new TimeoutException("Udon compile timeout");
                var asset = UdonSharpEditorUtility.GetUdonSharpProgramAsset(typeof(WorldAction));
                if (!asset || !asset.SerializedProgramAsset || asset.SerializedProgramAsset.RetrieveProgram() == null) return;
                EditorApplication.update -= Wait;
                Debug.Log("VCC-TEST UdonSharp ready");
                foreach (var agent in AgentConfig.All)
                {
                    string original = agent.Name == "Codex" ? "[mcp_servers.other]\nurl = \"http://localhost/\"\n" : "{\"other\": true}";
                    string merged = agent.Merge(original);
                    if (!merged.Contains("other") || !merged.Contains("vcc_mcp") || merged != agent.Merge(merged))
                        throw new Exception("Cannot merge " + agent.Name);
                    agent.Install();
                    agent.Install();
                    if (!File.ReadAllText(agent.Path).Contains(McpServer.Endpoint)) throw new Exception(agent.Path);
                }
                Debug.Log("VCC-TEST agent config PASS");
                McpServer.Start();
                if (!McpServer.Running) throw new Exception(McpServer.Error);
                File.WriteAllText("Library/endpoint.txt", McpServer.Endpoint);
                timeout = EditorApplication.timeSinceStartup + 300;
                EditorApplication.update += Finish;
            }
            catch (Exception e) { Fail(e); }
        }

        static void Finish()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > timeout) throw new TimeoutException("MCP client timeout");
                if (!File.Exists("Library/verify.txt")) return;
                EditorApplication.update -= Finish;
                McpServer.Disconnect();
                var scene = EditorSceneManager.OpenScene(File.ReadAllText("Library/verify.txt"));
                var all = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<WorldAction>(true)).ToArray();
                if (all.Length != 3) throw new Exception("Missing actions");
                foreach (var action in all)
                {
                    var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(action);
                    if (!udon || !udon.programSource || !udon.programSource.SerializedProgramAsset.RetrieveProgram().EntryPoints.GetExportedSymbols().Contains("_interact"))
                        throw new Exception("Missing Interact");
                    if (action.action == "seat")
                    {
                        var seat = action.GetComponent<VRCStation>();
                        if (!seat || !seat.seated || !seat.stationExitPlayerLocation || !seat.stationEnterPlayerLocation || !action.seat)
                            throw new Exception("Incomplete station");
                    }
                    else if (!action.target || action.target.name != "Lamp") throw new Exception("Missing target");
                }
                var mirror = GameObject.Find("TestMirror");
                if (!mirror || !PrefabUtility.IsPartOfPrefabInstance(mirror))
                    throw new Exception("Missing SDK mirror prefab");
                Debug.Log("VCC-TEST PASS saved scene, UdonSharp, station, SDK prefab");
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Fail(e); }
        }
        static void Fail(Exception e)
        {
            Debug.LogError("VCC-TEST " + e);
            EditorApplication.Exit(1);
        }
    }
}
