using System;
using System.Collections.Generic;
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
    internal static partial class WorldTools
    {
        const string AvatarLighting =
            "Design world lighting for avatars without their own lights or emission compensation. " +
            "Check Player, PlayerLocal and MirrorReflection at spawn, seats, stage and windows, seated and standing, " +
            "front-lit and backlit. Check dark faces and clipping near decorative lights. Compare world color and brightness " +
            "before and after. Report Unity material checks separately from VRChat Build & Test with a real avatar without self-lighting. ";
        internal const string Guide =
            "VRChat Worlds only. Check world_status, then world_find and world_inspect. Use instance IDs from the active scene. " +
            "Only on explicit world setup requests use world_setup to add the SDK world prefab. Work in Edit Mode. " +
            "Positions and Euler angles are local to parent, in metres and degrees. Imported prefabs stay linked. " +
            "Use world_interaction for local buttons, trigger zones and seats. No networking is implied. " +
            "After script changes use world_compile, then world_udon for compiled programs. " +
            "For queued operations honor retryAfterMs (milliseconds) on both the initial job and status responses. " +
            "Poll world_status with waitFor set to the job id until job.status is succeeded or failed. If disconnected during reload, " +
            "back off and retry only world_status with the same id, never resubmit the job. Check world_console on failures. " +
            AvatarLighting +
            "Check world_validate, save only when requested, test with world_play in ClientSim and verify multiplayer in VRChat.";

        static readonly Dictionary<string, JObject> Tools = new Dictionary<string, JObject>();
        internal static IEnumerable<JObject> Catalog => Tools.Values;
        static Scene Scene => SceneManager.GetActiveScene();
        static IEnumerable<GameObject> Objects => Scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<Transform>(true)).Select(t => t.gameObject);

        static WorldTools()
        {
            const string pose = " name parent position rotation scale";
            Define("world_status", "Active world, editor, ClientSim and last job. Optional waitFor job id waits up to 5s per poll. Wait retryAfterMs before retrying the same id during Unity reload.", "waitFor");
            Define("world_refresh", "Import changed project assets in Edit Mode. Returns a job. Use world_compile for a full script check.");
            Define("world_compile", "Queue C# compilation after refresh, then UdonSharp (all, default). udonsharp alone uses already imported scripts. Wait retryAfterMs milliseconds before the FIRST world_status poll.", "scope");
            Define("world_console", "Latest editor and ClientSim logs since package load, chronological. Optional level, query, after sequence, stackTrace, limit (1-100, default 30).", "level query after stackTrace limit");
            Define("world_play", "Start or stop local ClientSim without saving, or check status. Poll world_status for transitions.", "action!");
            Define("world_screenshot", "Return a PNG of the scene or game view. maxSize limits the longer edge (128-2048, default 1280). Reports camera fallback.", "view! maxSize");
            Define("world_setup", "Add the SDK VRCWorld prefab at position in a scene with no descriptor.", "position");
            Define("world_find", "Find world objects by name substring or exact component name, including inactive. Up to 100 per page.", "query component offset");
            Define("world_inspect", "Inspect a world object, transform, prefab and component data.", "id!");
            Define("world_assets", "Search imported models, prefabs, materials and audio under Assets and Packages. Up to 100 per page.", "query kind offset");
            Define("world_place", "Place an imported asset by assetPath, or create a primitive or empty object.", "assetPath shape" + pose);
            Define("world_transform", "Edit local transform, parent (0 = root), name, active state and/or renderer material.", "id! active material" + pose);
            Define("world_interaction", "Add a button, trigger volume or VRCStation with UdonSharp. For seat position is the seating point and exit is a local offset. Other actions require target. restoreOnExit inverts show/hide on trigger exit.", "action! target trigger restoreOnExit size exit label proximity" + pose);
            Define("world_udon", "Attach or update a compiled UdonSharp program by fully qualified className. fields maps public field names to scalars, vectors or scene IDs.", "id! className! fields");
            Define("world_validate", "Check descriptor, stations, Udon programs, interaction references and missing scripts.");
            Define("world_save", "Save the active world. An unsaved scene requires a new Assets/...unity scenePath. Never overwrites another scene.", "scenePath");
            Define("world_light", "Create a baked or realtime point or spot light, with RGB [0..1]. Plan for avatars without self-lighting on Player, PlayerLocal and MirrorReflection.", "color intensity range spotAngle baked" + pose);
            Define("world_batch", "Run up to 25 world_place, world_transform, world_light and world_interaction operations in one Undo group. Each item is {name,arguments}.", "commands!");
        }

        static void Define(string name, string description, string spec = "")
        {
            var required = new JArray();
            var props = new JObject();
            foreach (string item in spec.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string key = item.TrimEnd('!');
                if (item.EndsWith("!")) required.Add(key);
                props[key] = Field(key, name);
            }
            Tools[name] = new JObject {
                ["name"] = name, ["description"] = description,
                ["inputSchema"] = new JObject {
                    ["type"] = "object", ["properties"] = props, ["required"] = required, ["additionalProperties"] = false
                }
            };
        }

        static JObject Field(string key, string tool = null)
        {
            JObject Type(string type) => new JObject { ["type"] = type };
            JObject Choice(params string[] values) => new JObject { ["type"] = "string", ["enum"] = new JArray(values) };
            switch (key)
            {
                case "id": case "parent": case "target": case "offset": return Type("integer");
                case "proximity": case "intensity": case "range": case "spotAngle": return Type("number");
                case "active": case "trigger": case "restoreOnExit": case "baked": return Type("boolean");
                case "position": case "rotation": case "scale": case "size": case "exit": case "color":
                    return new JObject { ["type"] = "array", ["items"] = Type("number"), ["minItems"] = 3, ["maxItems"] = 3 };
                case "action": return tool == "world_play" ? Choice("start", "stop", "status") :
                    Choice("toggle", "show", "hide", "teleport", "audio", "seat");
                case "scope": return Choice("all", "csharp", "udonsharp");
                case "view": return Choice("scene", "game");
                case "level": return Choice("all", "info", "warning", "error");
                case "stackTrace": return Type("boolean");
                case "after": case "limit": case "maxSize":
                    return new JObject { ["type"] = "integer", ["minimum"] = key == "maxSize" ? 128 : key == "limit" ? 1 : 0,
                        ["maximum"] = key == "maxSize" ? 2048 : key == "limit" ? 100 : int.MaxValue };
                case "shape": return Choice("empty", "cube", "sphere", "capsule", "cylinder", "plane", "quad");
                case "kind": return Choice("model", "material", "audio", "prefab");
                case "fields": return Type("object");
                case "commands":
                    return new JObject {
                        ["type"] = "array", ["minItems"] = 1, ["maxItems"] = 25,
                        ["items"] = new JObject {
                            ["type"] = "object", ["additionalProperties"] = false,
                            ["required"] = new JArray("name"),
                            ["properties"] = new JObject { ["name"] = Type("string"), ["arguments"] = Type("object") }
                        }
                    };
                default: return Type("string");
            }
        }

        static void Check(JObject schema, JToken value, string key)
        {
            void Require(bool ok)
            {
                if (!ok) throw new ArgumentException("Missing or invalid parameter: " + key);
            }
            Require(value != null);
            switch ((string)schema["type"])
            {
                case "object":
                    Require(value is JObject);
                    if (!(schema["properties"] is JObject props)) return;
                    foreach (var k in schema["required"]) Require(value[(string)k] != null);
                    foreach (var p in ((JObject)value).Properties())
                    {
                        if (!(props[p.Name] is JObject field)) throw new ArgumentException("Unknown parameter: " + p.Name);
                        Check(field, p.Value, p.Name);
                    }
                    break;
                case "array":
                    Require(value is JArray && value.Count() >= (int)schema["minItems"] && value.Count() <= (int)schema["maxItems"]);
                    foreach (var item in value) Check((JObject)schema["items"], item, key);
                    break;
                case "integer":
                    Require(value.Type == JTokenType.Integer && (long)value >= ((int?)schema["minimum"] ?? int.MinValue)
                        && (long)value <= ((int?)schema["maximum"] ?? int.MaxValue));
                    break;
                case "number": Require((value.Type == JTokenType.Float || value.Type == JTokenType.Integer) && Math.Abs((double)value) <= 1000000); break;
                case "boolean": Require(value.Type == JTokenType.Boolean); break;
                case "string":
                    Require(value.Type == JTokenType.String && ((string)value).Length <= 512);
                    if (schema["enum"] is JArray choices) Require(choices.Values<string>().Contains((string)value));
                    break;
            }
        }

        internal static object Call(string name, JObject args)
        {
            if (name == null || !Tools.TryGetValue(name, out var tool)) throw new ArgumentException("Unknown world tool");
            Check((JObject)tool["inputSchema"], args, name);
            if (name == "world_console") return EditorLogs.Read(args);
            if (name == "world_play" && (string)args["action"] != "start")
                return EditorJobs.Play((string)args["action"]);
            bool loaded = !McpServer.Reloading && !EditorApplication.isCompiling && !EditorApplication.isUpdating &&
                          PrefabStageUtility.GetCurrentPrefabStage() == null && Scene.IsValid() &&
                          Scene.isLoaded && !EditorSceneManager.IsPreviewScene(Scene);
            bool ready = loaded && !EditorJobs.Busy && !EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode;
            var worlds = loaded ? Objects.SelectMany(go => go.GetComponents<VRCSceneDescriptor>()).ToArray() : Array.Empty<VRCSceneDescriptor>();
            if (name == "world_status" && args["waitFor"] != null && (string)args["waitFor"] != EditorJobs.Current?.id)
                throw new ArgumentException("Unknown or superseded job. Call world_status without waitFor.");
            if (name == "world_status") return new {
                project = Path.GetFileName(Directory.GetCurrentDirectory()), unity = Application.unityVersion,
                sdk = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.vrchat.worlds/package.json")?.version,
                scene = Scene.path, dirty = Scene.isDirty, descriptors = worlds.Length, ready,
                canEdit = ready && worlds.Length == 1,
                compiling = EditorApplication.isCompiling, updating = EditorApplication.isUpdating,
                csharpFailed = EditorUtility.scriptCompilationFailed, play = EditorJobs.PlayStatus(), job = EditorJobs.Current,
                // The listener cannot accept new connections between Unity domains.
                retryAfterMs = McpServer.Reloading || (EditorJobs.Busy && EditorJobs.Current.phase == "reload" &&
                    !EditorJobs.Current.reloaded && EditorJobs.Current.compilerErrors == 0 && !EditorUtility.scriptCompilationFailed)
                    ? 12000 : 0
            };
            if (name == "world_screenshot" && loaded && !EditorJobs.Busy && worlds.Length == 1)
                return ViewCapture.Take((string)args["view"], (int?)args["maxSize"] ?? 1280);
            if (!ready) throw new InvalidOperationException("Wait for idle Edit Mode with a loaded scene. Exit Prefab Mode first.");
            if (name == "world_refresh" || name == "world_compile")
            {
                var job = EditorJobs.Start(name, (string)args["scope"]);
                if (name != "world_compile" || job.scope == "udonsharp") return job;
                // A fast compile can unload the listener before the very first poll arrives.
                // Keep this hint on the initial reply only, never on the persisted job.
                var response = JObject.FromObject(job);
                response["retryAfterMs"] = 15000;
                return response;
            }
            if (name == "world_setup")
            {
                if (worlds.Length != 0) throw new InvalidOperationException("World descriptor already present.");
            }
            else if (worlds.Length != 1) throw new InvalidOperationException("Active scene must contain exactly one VRChat world descriptor.");

            switch (name)
            {
                case "world_play": return EditorJobs.Play("start");
                case "world_find":
                    var matches = Objects.Where(go => Matches(go.name, args) && (args["component"] == null ||
                        go.GetComponents<Component>().Any(c => c && c.GetType().Name == (string)args["component"])));
                    return Page(matches.Select(go => new { id = go.GetInstanceID(), path = Hierarchy(go), active = go.activeInHierarchy }), args);
                case "world_inspect": return Info(Find(args));
                case "world_assets": return Assets(args);
                case "world_validate": return Validate(worlds[0]);
                case "world_save": return Save(args);
            }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("VCC-MCP " + name);
            try
            {
                object result = Change(name, args);
                Undo.FlushUndoRecordObjects();
                Undo.CollapseUndoOperations(group);
                EditorSceneManager.MarkSceneDirty(Scene);
                return result;
            }
            catch
            {
                Undo.FlushUndoRecordObjects();
                Undo.RevertAllDownToGroup(group);
                throw;
            }
        }

        static object Change(string name, JObject a)
        {
            switch (name)
            {
                case "world_setup":
                    a["assetPath"] = "Packages/com.vrchat.worlds/Samples/UdonExampleScene/Prefabs/VRCWorld.prefab";
                    if (a["position"] == null) a["position"] = new JArray(0, 0, 0);
                    return Info(Place(a));
                case "world_place": return Info(Place(a));
                case "world_transform": return Info(Pose(Find(a), a));
                case "world_light": return Info(LightSource(a));
                case "world_interaction": return Info(Interaction(a));
                case "world_udon": return Info(Udon(a));
                case "world_batch":
                    var results = new List<object>();
                    foreach (var cmd in a["commands"])
                    {
                        var op = (string)cmd["name"];
                        if (op != "world_place" && op != "world_transform" && op != "world_interaction" && op != "world_light")
                            throw new ArgumentException("Unsupported batch operation");
                        var args = cmd["arguments"] as JObject ?? new JObject();
                        Check((JObject)Tools[op]["inputSchema"], args, op);
                        results.Add(Change(op, args));
                    }
                    return results;
                default: throw new ArgumentException(name);
            }
        }
    }
}
