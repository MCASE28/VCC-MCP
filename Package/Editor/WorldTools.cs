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
        internal const string Guide =
            "VRChat Worlds only. Check world_status, then world_find and world_inspect. Use instance IDs from the active scene. " +
            "Only on explicit world setup requests use world_setup to add the SDK world prefab. Work in Edit Mode. " +
            "Positions and Euler angles are local to parent, in metres and degrees. Imported prefabs stay linked. " +
            "Use world_interaction for local buttons, trigger zones and seats. No networking is implied. " +
            "For custom UdonSharp, compile a project script and its program asset first, then use world_udon. " +
            "Check world_validate, save only when requested, test in ClientSim and verify multiplayer in VRChat.";

        static readonly Dictionary<string, JObject> Tools = new Dictionary<string, JObject>();
        internal static IEnumerable<JObject> Catalog => Tools.Values;
        static Scene Scene => SceneManager.GetActiveScene();
        static IEnumerable<GameObject> Objects => Scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<Transform>(true)).Select(t => t.gameObject);

        static WorldTools()
        {
            const string pose = " name parent position rotation scale";
            Define("world_status", "Active project, scene, SDK, readiness and descriptor count.");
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
            Define("world_light", "Create a baked or realtime point or spot light, with RGB [0..1].", "color intensity range spotAngle baked" + pose);
            Define("world_batch", "Run up to 25 world_place, world_transform, world_light and world_interaction operations in one Undo group. Each item is {name,arguments}.", "commands!");
            Define("vrc3d_create", "Create a VRC-3d model and place it. modelName is a new ASCII identifier. Parts use zero-based material index and dimensions in metres. Requires Windows x64.", "modelName! parts! materials!" + pose);
        }

        static void Define(string name, string description, string spec = "")
        {
            var required = new JArray();
            var props = new JObject();
            foreach (string item in spec.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string key = item.TrimEnd('!');
                if (item.EndsWith("!")) required.Add(key);
                props[key] = Field(key);
            }
            Tools[name] = new JObject {
                ["name"] = name, ["description"] = description,
                ["inputSchema"] = new JObject {
                    ["type"] = "object", ["properties"] = props, ["required"] = required, ["additionalProperties"] = false
                }
            };
        }

        static JObject Field(string key)
        {
            JObject Type(string type) => new JObject { ["type"] = type };
            JObject Choice(params string[] values) => new JObject { ["type"] = "string", ["enum"] = new JArray(values) };
            switch (key)
            {
                case "id": case "parent": case "target": case "offset": case "materialIndex": return Type("integer");
                case "proximity": case "intensity": case "range": case "spotAngle": case "emission": return Type("number");
                case "active": case "trigger": case "restoreOnExit": case "baked": return Type("boolean");
                case "position": case "rotation": case "scale": case "size": case "exit": case "color": case "rgb":
                    return new JObject { ["type"] = "array", ["items"] = Type(key == "rgb" ? "integer" : "number"), ["minItems"] = 3, ["maxItems"] = 3 };
                case "action": return Choice("toggle", "show", "hide", "teleport", "audio", "seat");
                case "shape": return Choice("empty", "cube", "sphere", "capsule", "cylinder", "plane", "quad");
                case "kind": return Choice("model", "material", "audio", "prefab");
                case "fields": return Type("object");
                case "commands": case "parts": case "materials":
                    var properties = new JObject { ["name"] = Type("string") };
                    var required = new JArray("name");
                    if (key == "commands") properties["arguments"] = Type("object");
                    if (key == "parts")
                    {
                        properties["shape"] = Choice("box", "rounded_box", "sphere", "cylinder");
                        properties["material"] = Type("integer");
                        foreach (var k in new[] { "position", "rotation", "size" }) properties[k] = Field(k);
                        foreach (var k in new[] { "shape", "material", "position", "rotation", "size" }) required.Add(k);
                    }
                    if (key == "materials")
                    {
                        properties["rgb"] = Field("rgb");
                        properties["emission"] = Type("number");
                        required.Add("rgb");
                    }
                    return new JObject {
                        ["type"] = "array", ["minItems"] = 1, ["maxItems"] = key == "commands" ? 25 : 256,
                        ["items"] = new JObject { ["type"] = "object", ["properties"] = properties, ["required"] = required, ["additionalProperties"] = false }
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
                case "integer": Require(value.Type == JTokenType.Integer && (long)value >= int.MinValue && (long)value <= int.MaxValue); break;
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
            bool ready = !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling &&
                         !EditorApplication.isUpdating && PrefabStageUtility.GetCurrentPrefabStage() == null &&
                         Scene.IsValid() && Scene.isLoaded && !EditorSceneManager.IsPreviewScene(Scene);
            var worlds = ready ? Objects.SelectMany(go => go.GetComponents<VRCSceneDescriptor>()).ToArray() : Array.Empty<VRCSceneDescriptor>();
            if (name == "world_status") return new {
                project = Path.GetFileName(Directory.GetCurrentDirectory()), unity = Application.unityVersion,
                sdk = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.vrchat.worlds/package.json")?.version,
                scene = Scene.path, dirty = Scene.isDirty, descriptors = worlds.Length, ready,
                canEdit = ready && worlds.Length == 1, vrc3d = Modeler.Available
            };
            if (!ready) throw new InvalidOperationException("Wait for Edit Mode with a loaded scene. Exit Prefab Mode first.");
            if (name == "world_setup")
            {
                if (worlds.Length != 0) throw new InvalidOperationException("World descriptor already present.");
            }
            else if (worlds.Length != 1) throw new InvalidOperationException("Active scene must contain exactly one VRChat world descriptor.");

            switch (name)
            {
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
                case "vrc3d_create":
                    if (a["parent"] != null && (int)a["parent"] != 0) Find(a, "parent");
                    a["assetPath"] = Modeler.Create(a);
                    return new { assetPath = (string)a["assetPath"], instance = Info(Place(a)) };
                default: throw new ArgumentException(name);
            }
        }
    }
}
