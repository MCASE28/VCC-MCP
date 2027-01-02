using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Copy into Assets/Editor in a disposable Avatar project and run with -executeMethod StandeeSmoke.Run.
public static class StandeeSmoke
{
    const string Input = "Assets/Inputs/Navi.png";
    const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Static;
    static readonly Type Server = Type.GetType("VccMcp.Editor.McpServer, VccMcp.Shared.Editor", true);
    static string url, session;
    static int id;
    static void Require(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
    }

    internal static JObject Request(string method, object parameters = null)
    {
        var json = JObject.FromObject(new { jsonrpc = "2.0", method, @params = parameters ?? new {} });
        if (!method.StartsWith("notifications/")) json["id"] = ++id;
        var task = Task.Run(() =>
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Proxy = null;
            request.Method = "POST";
            request.ContentType = "application/json";
            request.Timeout = 30000;
            if (session != null) request.Headers.Add("Mcp-Session-Id", session);
            var data = Encoding.UTF8.GetBytes(json.ToString());
            request.ContentLength = data.Length;
            using (var stream = request.GetRequestStream()) stream.Write(data, 0, data.Length);
            using var response = (HttpWebResponse)request.GetResponse();
            session = response.Headers["Mcp-Session-Id"] ?? session;
            if (response.StatusCode == HttpStatusCode.Accepted) return null;
            using var reader = new StreamReader(response.GetResponseStream());
            return JObject.Parse(reader.ReadToEnd());
        });
        var pump = Server.GetMethod("Pump", Flags);
        while (!task.IsCompleted) { pump.Invoke(null, null); Thread.Sleep(5); }
        if (task.IsFaulted) throw new Exception("HTTP failed: " + task.Exception.GetBaseException().GetType().Name);
        return task.Result;
    }

    internal static JObject Call(string name, object arguments, bool expectError = false)
    {
        var response = Request("tools/call", new { name, arguments });
        var result = response["result"];
        string text = (string)result["content"][0]["text"];
        Require(((bool?)result["isError"] ?? false) == expectError, name + " failed: " + text);
        Debug.Log("[StandeeSmoke] " + name + " " + text);
        return expectError ? null : JObject.Parse(text);
    }

    internal static void OtherClient(Action action)
    {
        string original = session;
        try
        {
            session = null;
            Request("initialize", new { protocolVersion = "2025-06-18", clientInfo = new { name = "second-test", version = "1" }, capabilities = new {} });
            Request("notifications/initialized");
            Require(session != null && original != session, "Expected independent session");
            action();
        }
        finally { session = original; }
    }

    public static void Run() => RunChecks(null);

    internal static void RunChecks(Action conversionTest, bool onlyExtension = false)
    {
        Require(Application.isBatchMode, "Disposable batch project only");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var profile = Server.GetProperty("Tools", Flags).GetValue(null);
        string[] Tabs(string key) => (string[])profile.GetType().GetProperty(key,
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(profile);
        Require(Tabs("Tabs").SequenceEqual(new[] { "서버", "세션" }) &&
            Tabs("CreationTabs").SequenceEqual(new[] { "2D 등신대 제작", "3D 뚜따", "3D 컨버팅" }), "Avatar control panel tabs");
        Server.GetMethod("Start", Flags).Invoke(null, null);
        try
        {
            Require((bool)Server.GetProperty("Running", Flags).GetValue(null), "MCP bind failed");
            url = (string)Server.GetProperty("Endpoint", Flags).GetValue(null);
            var init = Request("initialize", new { protocolVersion = "2025-06-18", clientInfo = new { name = "standee-test", version = "1" }, capabilities = new {} });
            Require((string)init["result"]["serverInfo"]["name"] == "VCC-MCP", "Wrong server");
            Request("notifications/initialized");
            const string uri = "vcc-mcp://avatar/guide";
            Require((string)Request("resources/list")["result"]["resources"][0]["uri"] == uri, "Wrong guide");
            string guide = (string)Request("resources/read", new { uri })["result"]["contents"][0]["text"];
            Require(guide == (string)init["result"]["instructions"], "Guide differs from instructions");
            Require(guide.Contains("com.vrchat.avatars") && guide.Contains("2davatar_*") &&
                guide.Contains("stop before editing") && !guide.Contains("world_"), "Wrong SDK instructions");
            Require(guide.Contains("seams.connected") && guide.Contains("T-pose") && guide.Contains("stretch") &&
                guide.Contains("footAngle") && guide.Contains("footDegrees") &&
                guide.Contains("toeLengthRatio") && guide.Contains("footDepthMeters"),
                "Missing standee joint inspection instructions");
            var expected = new[] { "2davatar_status", "2davatar_inspect", "2davatar_build", "2davatar_validate",
                "3davatar_status", "3davatar_inspect", "3davatar_export", "3davatar_validate",
                "3davatar_outfit_inspect", "3davatar_outfit_apply", "3davatar_outfit_validate",
                "3davatar_wear_analyze", "3davatar_wear_plan", "3davatar_wear_preview", "3davatar_wear_apply", "3davatar_wear_validate" };
            Require(guide.Contains("Never cut meshes") && guide.Contains("license") && guide.Contains("panelRevision")
                && guide.Contains("allowOverlap") && guide.Contains("stop before saving"), "Missing wear instructions");
            var tools = Request("tools/list")["result"]["tools"];
            Require(guide.Contains("prefabQuery") && tools.Single(t => (string)t["name"] == "3davatar_status")
                ["inputSchema"]["properties"]["prefabQuery"] != null, "Missing optional prefab search");
            foreach (var term in new[] { "Shinano", "시나노", "Classical Dress", "Melty Phantasma" })
                Require((guide + tools).IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0, "Sample-specific instructions");
            var names = tools.Select(t => (string)t["name"]).ToArray();
            var build = tools.Single(t => (string)t["name"] == "2davatar_build")["inputSchema"]["properties"];
            Require(build["mode"]["enum"].Values<string>().SequenceEqual(new[] { "Half", "Full", "2D" }), "Mode selector");
            var foot = build["footAngle"];
            Require((string)foot["type"] == "number" && (float)foot["minimum"] == 0 && (float)foot["maximum"] == 90 &&
                (float)foot["default"] == 35 && (float)build["handAngle"]["default"] == 45, "Plate angle schema");
            var toe = build["toeLengthRatio"];
            Require((string)toe["type"] == "number" && (float)toe["minimum"] == 0 && (float)toe["maximum"] == .14f &&
                (float)toe["default"] == .085f, "Toe extension schema");
            Require(names.Length == expected.Length && expected.All(n => names.Contains(n) && guide.Contains(n)),
                "Unexpected avatar tool names or incomplete guide");
            var wrong = Request("tools/call", new { name = "world_status", arguments = new {} })["result"];
            Require((bool)wrong["isError"] && ((string)wrong["content"][0]["text"]).Contains("2davatar_status"),
                "Wrong SDK should redirect to the available status tool");
            Call("avatar_status", new {}, true);
            var conversion = Call("3davatar_status", new {});
            Require((string)conversion["target"]["statusTool"] == "3davatar_status" && conversion["converterInstalled"] != null, "Missing converter diagnostics");
            Call("3davatar_validate", new { vrm = "Assets/VSeeFace/../missing.vrm" }, true);
            Require(conversion["outfit"]?["available"] != null, "Missing outfit diagnostics");
            var wear = conversion["outfit"]["wear"];
            Require((bool)wear["available"] == (bool)conversion["outfit"]["available"] && (int)wear["maxSlots"] == 32 &&
                !(bool)wear["meshEditing"], "Missing wear diagnostics");
            if (!(bool)wear["available"]) Call("3davatar_wear_plan", new {}, true);
            Require(conversion["prefabs"] == null && conversion["outfit"]["shinano"] == null &&
                conversion["outfit"]["examples"] == null, "Status should not search for test assets");
            foreach (var query in new object[] { 1, "  ", new string('x', 129) })
                Call("3davatar_status", new { prefabQuery = query }, true);
            var empty = Call("3davatar_status", new { prefabQuery = "VccMcpAbsentPrefab-test t:Prefab" })["prefabs"];
            Require((int)empty["total"] == 0 && !empty["paths"].Any(), "Expected literal prefab search");
            Call("3davatar_outfit_validate", new { prefab = "Assets/VCC-MCP/Outfits/../bad.prefab", outfit = "bad" }, true);
            if (onlyExtension) { conversionTest(); return; }
            var window = Type.GetType("VccMcp.Editor.StandeePanel, VccMcp.Avatar.Editor", true);
            Require(((string[])window.GetField("Modes", Flags).GetValue(null)).SequenceEqual(new[] {"Half","Full","2D"}) &&
                window.GetField("mode", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(Activator.CreateInstance(window)).ToString() == "Half",
                "Panel order or default");
            Require(window.GetMethod("ImportSample", Flags) == null, "The control panel must not import a sample.");
            var status = Call("2davatar_status", new {});
            var updates = Server.Assembly.GetType("VccMcp.Editor.PackageUpdates", true);
            Require((string)status["package"]["installed"] == (string)init["result"]["serverInfo"]["version"], "Version mismatch");
            var panelTitle = Server.Assembly.GetType("VccMcp.Editor.VccMcpWindow", true).GetProperty("HeaderTitle", Flags);
            Require((string)panelTitle.GetValue(null) == "VCC-MCP  v" + status["package"]["installed"], "Installed version in panel header");
            Debug.Log("[StandeeSmoke] Header " + panelTitle.GetValue(null));
            var versions = new JObject();
            foreach (var version in new[] { "0.4.9", "0.4.10", "0.5.0-beta.1", "1.0.0" })
                versions[version] = JObject.FromObject(new { version, unity = version == "1.0.0" ? "6000.0" : "2022.3" });
            var repo = new JObject { ["id"] = "io.github.mcase28.vcc-mcp.repo", ["packages"] =
                new JObject { ["io.github.mcase28.vcc-mcp"] = new JObject { ["versions"] = versions } } };
            string Latest(JObject data) => (string)updates.GetMethod("LatestStable", Flags).Invoke(null, new object[] { data.ToString() });
            Require(Latest(new JObject { ["repo"] = repo }) == "0.4.10", "Stable version selection");
            repo["id"] = "other";
            Require(Latest(repo) == null, "Other repositories must be ignored");
            updates.GetMethod("Refresh", Flags).Invoke(null, null);
            Call("2davatar_status", new {});
            Require(JToken.DeepEquals(status["target"], JObject.FromObject(new {
                projectType = "avatar", sdkPackage = "com.vrchat.avatars",
                toolPrefix = "2davatar_", statusTool = "2davatar_status"
            })), "Incorrect avatar target");
            var inspection = Call("2davatar_inspect", new { sheet = Input });
            Require(inspection["joints"]?["leftWrist"] != null, "Missing wrist suggestion");
            Call("2davatar_inspect", new { front = Input }, true);
            Call("2davatar_inspect", new { sheet = "Assets/../sheet.png" }, true);
            Call("2davatar_inspect", new { sheet = Input, back = Input }, true);
            Call("2davatar_build", new { sheet = Input, name = "Bad", height = 0 }, true);
            RigSmoke.Check(Input, inspection);
            var result = Call("2davatar_build", new { sheet = Input, mode = "2D", name = "Navi", height = 1.65, eye = .89, place = true });
            string path = (string)result["prefab"];
            var selection = Selection.activeObject;
            var match = Call("3davatar_status", new { prefabQuery = path.ToUpperInvariant().Replace('/', '\\') })["prefabs"];
            Require((int)match["total"] == 1 && (string)match["paths"].Single() == path &&
                Selection.activeObject == selection, "Prefab search should find a path without changing selection");
            var check = Call("2davatar_validate", new { prefab = path });
            Require(!(bool)Call("3davatar_inspect", new { prefab = path })["humanoid"], "Flat standee must not convert");
            Call("3davatar_export", new { prefab = path, author = "Test" }, true);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var mesh = prefab.GetComponentInChildren<MeshFilter>().sharedMesh;
            Require((string)check["mode"] == "2D" && !prefab.GetComponent<Animator>().avatar && !prefab.transform.Find("Hips")
                && (int)check["triangles"] == 4 && mesh.vertices.All(v => v.z == 0f)
                && !prefab.GetComponentInChildren<SkinnedMeshRenderer>(), "Expected a flat two-sided standee");
            Require(Mathf.Abs((float)check["eyeMeters"] - 1.4685f) < .001f, "View height");
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            Require(scene.rootCount == 1, "Placement");
            string scenePath = Path.GetDirectoryName(path).Replace('\\','/') + "/Navi.unity";
            Require(EditorSceneManager.SaveScene(scene, scenePath), "Save demo scene");
            EditorSceneManager.OpenScene(scenePath);
            Render();
            TestPair(path);
            if (conversionTest == null)
            {
                AssetDatabase.ExportPackage(Path.GetDirectoryName(path).Replace('\\','/'),
                    "Navi.unitypackage", ExportPackageOptions.Recurse);
                Require(File.Exists("Navi.unitypackage"), "Export failed");
            }
            else conversionTest();
            Debug.Log("[StandeeSmoke] PASS " + scenePath);
        }
        finally
        {
            Server.GetMethod("Disconnect", Flags).Invoke(null, null);
            Selection.activeObject = null;
            Undo.ClearAll();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorUtility.UnloadUnusedAssetsImmediate();
        }
    }

    static void TestPair(string first)
    {
        var src = new Texture2D(2,2);
        src.LoadImage(File.ReadAllBytes(Input));
        string SavePart(int start, int width, string name)
        {
            var part = new Texture2D(width, src.height, TextureFormat.RGBA32, false);
            part.SetPixels(src.GetPixels(start,0,width,src.height));
            string file = AssetDatabase.GenerateUniqueAssetPath("Assets/Inputs/" + name + ".png");
            File.WriteAllBytes(file, part.EncodeToPNG());
            AssetDatabase.ImportAsset(file);
            Object.DestroyImmediate(part);
            return file;
        }
        int split = src.width / 2;
        var front = SavePart(0, split, "front");
        var back = SavePart(split, src.width - split, "back");
        Object.DestroyImmediate(src);
        var other = Call("2davatar_build", new { name = "Navi", rigged = false, front, back });
        string second = (string)other["prefab"];
        Require(first != second && File.Exists(first), "Output collision");
        RigSmoke.CheckOptions(front, back);
        byte[] Atlas(string prefab) => File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(prefab), "Views.png"));
        Require(Convert.ToBase64String(Atlas(first)) == Convert.ToBase64String(Atlas(second)), "Pair atlas mismatch");
        Require(UnityEngine.SceneManagement.SceneManager.GetActiveScene().rootCount == 1, "Unexpected placement");
        AssetDatabase.DeleteAsset(Path.GetDirectoryName(second).Replace('\\','/'));
    }

    static void Render()
    {
        var camera = new GameObject("Preview").AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.78f,.84f,.90f);
        camera.orthographic = true;
        camera.orthographicSize = .92f;
        var target = RenderTexture.GetTemporary(512, 1024, 24);
        camera.targetTexture = target;
        var result = new Texture2D(1536,1024,TextureFormat.RGB24,false);
        int i = 0;
        foreach (float angle in new[] { 0f, 55f, 180f })
        {
            var center = new Vector3(0,.825f,0);
            camera.transform.position = center + Quaternion.Euler(0,angle,0) * Vector3.forward * 3;
            camera.transform.LookAt(center);
            camera.Render();
            RenderTexture.active = target;
            result.ReadPixels(new Rect(0,0,512,1024),512*i++,0);
        }
        File.WriteAllBytes("preview.png",result.EncodeToPNG());
        RenderTexture.active = null;
        camera.targetTexture = null;
        RenderTexture.ReleaseTemporary(target);
        Object.DestroyImmediate(camera.gameObject);
        Object.DestroyImmediate(result);
    }
}
