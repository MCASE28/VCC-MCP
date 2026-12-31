using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

namespace VccMcp.Editor
{
    public static class PlaySmoke
    {
        const string Key = "VccTest.PlaySmoke";
        static double since;
        static int step;

        public static void Start()
        {
#if !ENABLE_INPUT_SYSTEM
            throw new InvalidOperationException("Enable the Input System in the test project before running ClientSim.");
#else
            EditorSceneManager.OpenScene(File.ReadAllText("Library/verify.txt"));
            var ground = GameObject.Find("Ground") ?? GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(16, .1f, 16);
            ground.transform.position = new Vector3(0, -.05f, 0);
            GameObject.Find("Zone show").transform.position = new Vector3(4, .9f, 0);
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            SessionState.SetBool(Key, true);
            Resume();
            EditorApplication.EnterPlaymode();
#endif
        }

        [InitializeOnLoadMethod]
        static void Resume()
        {
            if (!Application.isBatchMode || !SessionState.GetBool(Key, false)) return;
            since = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            try
            {
                double t = EditorApplication.timeSinceStartup - since;
                if (t > 65) throw new TimeoutException("ClientSim " + step);
                if (!EditorApplication.isPlaying || t < (step == 0 ? 6 : 1.5) || !Utilities.IsValid(Networking.LocalPlayer)) return;
                var player = Networking.LocalPlayer;
                if (step == 0)
                {
                    var button = GameObject.Find("Button toggle").GetComponent<UdonBehaviour>();
                    var lamp = GameObject.Find("Lamp");
                    if (!lamp || !button.IsInteractive) throw new Exception("Lamp or button missing");
                    button.Interact();
                    if (lamp.activeSelf) throw new Exception("Toggle did not switch off");
                    button.Interact();
                    if (!lamp.activeSelf) throw new Exception("Toggle did not switch on");
                    Debug.Log("VCC-TEST ClientSim button PASS");
                    var zone = GameObject.Find("Zone show").GetComponent<UdonBehaviour>();
                    if (zone.IsInteractive) throw new Exception("Zone is clickable");
                    lamp.SetActive(false);
                    player.TeleportTo(new Vector3(4, .05f, 0), Quaternion.identity);
                    step++;
                    since = EditorApplication.timeSinceStartup;
                }
                else if (step == 1)
                {
                    Debug.Log("VCC-TEST zone pos " + player.GetPosition() + " t=" + Time.time + " lamp=" + (GameObject.Find("Lamp") != null));
                    if (!GameObject.Find("Lamp")) throw new Exception("No trigger enter");
                    player.TeleportTo(Vector3.zero, Quaternion.identity);
                    step++;
                    since = EditorApplication.timeSinceStartup;
                }
                else if (step == 2)
                {
                    if (GameObject.Find("Lamp")) throw new Exception("No trigger exit");
                    Debug.Log("VCC-TEST ClientSim trigger PASS");
                    var seat = GameObject.Find("Seat").GetComponent<UdonBehaviour>();
                    seat.Interact();
                    step++;
                    since = EditorApplication.timeSinceStartup;
                }
                else if (step == 3)
                {
                    var p = player.GetPosition();
                    Debug.Log("VCC-TEST seat position " + p);
                    if (Mathf.Abs(p.x - 2f) > .2f || Mathf.Abs(p.z - 1f) > .2f) throw new Exception("Seat entry failed");
                    Debug.Log("VCC-TEST ClientSim station PASS");
                    // Leave before teardown, while the ClientSim player API is still alive.
                    GameObject.Find("Seat").GetComponent<VRC.SDK3.Components.VRCStation>().ExitStation(player);
                    step++;
                    since = EditorApplication.timeSinceStartup;
                }
                else if (step == 4)
                {
                    player.TeleportTo(Vector3.zero, Quaternion.identity);
                    step++;
                    since = EditorApplication.timeSinceStartup;
                }
                else
                {
                    var p = player.GetPosition();
                    if (Mathf.Abs(p.x) > .2f || Mathf.Abs(p.z) > .2f) throw new Exception("Seat exit failed");
                    Debug.Log("VCC-TEST ClientSim station exit PASS");
                    Done(0);
                }
            }
            catch (Exception e) { Debug.LogError("VCC-TEST " + e); Done(1); }
        }

        static void Done(int result)
        {
            SessionState.EraseBool(Key);
            EditorApplication.update -= Tick;
            EditorApplication.Exit(result);
        }
    }
}
