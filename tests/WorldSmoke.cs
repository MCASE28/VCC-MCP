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
        public static void Start()
        {
            try
            {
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
                var obj = GameObject.Find("TestBench");
                if (!obj.GetComponent<MeshFilter>().sharedMesh || obj.GetComponent<Renderer>().sharedMaterials.Length != 2)
                    throw new Exception("Missing VRC-3d mesh or materials");
                Debug.Log("VCC-TEST PASS saved scene, UdonSharp, station, model");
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
