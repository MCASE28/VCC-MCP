using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VccMcp.World;
using VRC.SDK3.Components;
using VRC.Udon;

namespace VccMcp.Editor
{
    internal static partial class WorldTools
    {
        static GameObject Find(JObject a, string key = "id")
        {
            var go = EditorUtility.InstanceIDToObject((int)a[key]) as GameObject;
            if (!go || go.scene != Scene || EditorUtility.IsPersistent(go) || (go.hideFlags & HideFlags.NotEditable) != 0)
                throw new ArgumentException("Use an editable GameObject ID from world_find in the active scene: " + key);
            return go;
        }

        static Vector3 Vec(JObject a, string key, Vector3 fallback = default)
        {
            if (a[key] == null) return fallback;
            Check(Field("position"), a[key], key);
            var v = a[key];
            return new Vector3((float)v[0], (float)v[1], (float)v[2]);
        }

        static float[] ArrayOf(Vector3 v) => new[] { v.x, v.y, v.z };

        static string Hierarchy(GameObject go)
        {
            string path = go.name;
            for (var t = go.transform.parent; t; t = t.parent) path = t.name + "/" + path;
            return path;
        }

        static object Info(GameObject go)
        {
            var t = go.transform;
            var action = go.GetComponent<WorldAction>();
            return new {
                id = go.GetInstanceID(), path = Hierarchy(go), active = go.activeSelf,
                parent = t.parent ? t.parent.gameObject.GetInstanceID() : 0,
                position = ArrayOf(t.localPosition), rotation = ArrayOf(t.localEulerAngles), scale = ArrayOf(t.localScale),
                prefab = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go),
                components = go.GetComponents<Component>().Select(c => c ? c.GetType().FullName : "Missing script").ToArray(),
                interaction = !action ? null : new { action.action, action.useTrigger, action.restoreOnExit,
                    target = action.target ? action.target.GetInstanceID() : 0 },
                programs = go.GetComponents<UdonBehaviour>().Select(b => b.programSource ? b.programSource.name : "Missing program").ToArray(),
                children = t.childCount
            };
        }

        static object Page<T>(IEnumerable<T> items, JObject a)
        {
            int offset = Math.Max(0, (int?)a["offset"] ?? 0);
            var batch = items.Skip(offset).Take(101).ToArray();
            return new { items = batch.Take(100).ToArray(), nextOffset = batch.Length > 100 ? offset + 100 : (int?)null };
        }

        static bool Matches(string s, JObject a) => s.IndexOf((string)a["query"] ?? "", StringComparison.OrdinalIgnoreCase) >= 0;

        static object Assets(JObject a)
        {
            string[] extensions = (string)a["kind"] switch
            {
                "material" => new[] { ".mat" },
                "audio" => new[] { ".wav", ".mp3", ".ogg", ".aif", ".aiff" },
                "prefab" => new[] { ".prefab" },
                "model" => new[] { ".vrcmesh", ".fbx", ".obj", ".dae", ".blend", ".olhmesh" },
                _ => new[] { ".prefab", ".fbx", ".obj", ".vrcmesh", ".olhmesh", ".dae", ".blend", ".mat", ".wav", ".mp3", ".ogg" }
            };
            return Page(AssetDatabase.GetAllAssetPaths().Where(p => Matches(p, a) &&
                extensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase)).OrderBy(p => p, StringComparer.Ordinal), a);
        }

        static T Asset<T>(string path) where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(path) || path.Contains('\\') || path.Split('/').Any(s => s == ".." || s == ".") ||
                !(path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal)))
                throw new ArgumentException("Use an imported Assets/ or Packages/ path.");
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!asset) throw new ArgumentException("Missing or incompatible asset: " + path);
            return asset;
        }

        static GameObject Place(JObject a)
        {
            GameObject go;
            if (a["assetPath"] != null)
            {
                if (a["shape"] != null) throw new ArgumentException("Choose assetPath or shape.");
                var asset = Asset<GameObject>((string)a["assetPath"]);
                if (asset.GetComponentInChildren<VRCSceneDescriptor>(true) && Objects.Any(o => o.GetComponent<VRCSceneDescriptor>()))
                    throw new ArgumentException("Cannot add a second world descriptor.");
                go = (GameObject)PrefabUtility.InstantiatePrefab(asset, Scene);
            }
            else if ((string)a["shape"] == "empty") go = new GameObject("Group");
            else if (a["shape"] != null) go = GameObject.CreatePrimitive((PrimitiveType)Enum.Parse(typeof(PrimitiveType), (string)a["shape"], true));
            else throw new ArgumentException("Specify assetPath or shape.");
            if (!go) throw new InvalidOperationException("Cannot instantiate this asset.");
            Undo.RegisterCreatedObjectUndo(go, "Place world object");
            return Pose(go, a);
        }

        static GameObject Pose(GameObject go, JObject a)
        {
            var t = go.transform;
            if (a["parent"] != null)
            {
                var parent = (int)a["parent"] == 0 ? null : Find(a, "parent").transform;
                if (parent && parent.IsChildOf(t)) throw new ArgumentException("Parent cycle.");
                if (PrefabUtility.IsPartOfPrefabInstance(go) && !PrefabUtility.IsOutermostPrefabInstanceRoot(go))
                    throw new ArgumentException("Cannot reparent a nested prefab object.");
                var local = (t.localPosition, t.localRotation, t.localScale);
                Undo.SetTransformParent(t, parent, "Parent world object");
                (t.localPosition, t.localRotation, t.localScale) = local;
            }
            Undo.RecordObjects(new UnityEngine.Object[] { go, t }, "Edit world object");
            if (a["name"] != null)
            {
                string name = (string)a["name"];
                if (string.IsNullOrWhiteSpace(name) || name.Contains('/')) throw new ArgumentException("Invalid object name.");
                go.name = name;
            }
            if (a["active"] != null) go.SetActive((bool)a["active"]);
            if (a["position"] != null) t.localPosition = Vec(a, "position");
            if (a["rotation"] != null) t.localEulerAngles = Vec(a, "rotation");
            if (a["scale"] != null)
            {
                var scale = Vec(a, "scale");
                if (scale.x == 0 || scale.y == 0 || scale.z == 0) throw new ArgumentException("Zero scale.");
                t.localScale = scale;
            }
            if (a["material"] != null)
            {
                var renderer = go.GetComponent<Renderer>();
                if (!renderer) throw new ArgumentException("Select an object with a Renderer.");
                Undo.RecordObject(renderer, "Change material");
                renderer.sharedMaterial = Asset<Material>((string)a["material"]);
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            PrefabUtility.RecordPrefabInstancePropertyModifications(go);
            return go;
        }

        static GameObject LightSource(JObject a)
        {
            a["shape"] = "empty";
            if (a["name"] == null) a["name"] = "World Light";
            var go = Place(a);
            var light = Undo.AddComponent<Light>(go);
            light.type = a["spotAngle"] != null ? LightType.Spot : LightType.Point;
            light.lightmapBakeType = (bool?)a["baked"] == true ? LightmapBakeType.Baked : LightmapBakeType.Realtime;
            light.spotAngle = Mathf.Clamp((float?)a["spotAngle"] ?? 45, 1, 179);
            light.range = Mathf.Clamp((float?)a["range"] ?? 5, .1f, 1000);
            light.intensity = Mathf.Clamp((float?)a["intensity"] ?? 1, 0, 100);
            var rgb = Vec(a, "color", Vector3.one);
            light.color = new Color(Mathf.Clamp01(rgb.x), Mathf.Clamp01(rgb.y), Mathf.Clamp01(rgb.z));
            return go;
        }

        static object Validate(VRCSceneDescriptor world)
        {
            var issues = new List<string>();
            if (!world.gameObject.activeInHierarchy) issues.Add("Inactive world descriptor");
            if (world.spawns == null || world.spawns.Length == 0 || world.spawns.Any(x => !x)) issues.Add("Check world spawn transforms");
            int count = 0, stations = 0, programs = 0;
            foreach (var go in Objects)
            {
                count++;
                void Warn(string msg) => issues.Add(Hierarchy(go) + ": " + msg);
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go) > 0) Warn("Missing script");
                var seat = go.GetComponent<VRCStation>();
                if (seat)
                {
                    stations++;
                    if (!seat.stationEnterPlayerLocation || !seat.stationExitPlayerLocation) Warn("Missing seat entry or exit");
                    if (!go.GetComponent<UdonBehaviour>()) Warn("Check how the station is activated");
                }
                foreach (var b in go.GetComponents<UdonBehaviour>())
                {
                    programs++;
                    if (!b.programSource || !b.programSource.SerializedProgramAsset) Warn("Uncompiled or missing Udon program");
                }
                var action = go.GetComponent<WorldAction>();
                if (!action) continue;
                if (!go.GetComponent<Collider>()) Warn("Missing interaction collider");
                if (action.action == "seat" ? !action.seat : !action.target) Warn("Missing action reference");
            }
            return new { objects = count, stations, programs, issueCount = issues.Count, issues = issues.Take(100).ToArray() };
        }

        static object Save(JObject a)
        {
            string path = (string)a["scenePath"] ?? Scene.path;
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal) ||
                !path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) || path.Contains('\\') ||
                path.Split('/').Any(s => s == ".." || s == "." || s == "" || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) ||
                !AssetDatabase.IsValidFolder(Path.GetDirectoryName(path)?.Replace('\\', '/')))
                throw new ArgumentException("Specify an Assets/...unity path in an existing folder.");
            if ((!string.IsNullOrEmpty(Scene.path) && path != Scene.path) || (path != Scene.path && File.Exists(path)))
                throw new ArgumentException("Cannot overwrite another scene or change the active scene path.");
            if (!EditorSceneManager.SaveScene(Scene, path)) throw new IOException("Scene save failed.");
            return new { saved = path };
        }
    }
}
