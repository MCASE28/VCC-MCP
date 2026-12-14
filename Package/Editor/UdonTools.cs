using System;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using VccMcp.World;
using VRC.SDK3.Components;
using VRC.Udon;

namespace VccMcp.Editor
{
    internal static partial class WorldTools
    {
        static GameObject Interaction(JObject a)
        {
            string action = (string)a["action"];
            bool sit = action == "seat", trigger = (bool?)a["trigger"] == true;
            bool restore = (bool?)a["restoreOnExit"] == true;
            if (sit && (trigger || a["target"] != null)) throw new ArgumentException("Seats are activated by Interact and take no target.");
            if (restore && (!trigger || (action != "show" && action != "hide")))
                throw new ArgumentException("restoreOnExit requires a show/hide trigger.");
            if (!sit && a["target"] == null) throw new ArgumentException("Specify a target object ID.");
            GameObject target = sit ? null : Find(a, "target");
            if (action == "audio" && !target.GetComponent<AudioSource>()) throw new ArgumentException("Target needs an AudioSource.");
            var size = Vec(a, "size", sit ? new Vector3(.5f, .18f, .5f) : trigger ? new Vector3(1, 2, 1) : new Vector3(.25f, .16f, .06f));
            if (size.x <= 0 || size.y <= 0 || size.z <= 0) throw new ArgumentException("Interaction size must be positive.");
            if (a["name"] == null) a["name"] = sit ? "Seat" : (trigger ? "Zone " : "Button ") + action;
            a["shape"] = "empty";
            var go = Place(a);
            if (target && go.transform.IsChildOf(target.transform) && (action == "toggle" || action == "hide" || restore))
                throw new ArgumentException("This target would disable its own interaction.");
            var box = Undo.AddComponent<BoxCollider>(go);
            box.size = size;
            box.isTrigger = true;
            VRCStation station = null;
            if (sit)
            {
                station = Undo.AddComponent<VRCStation>(go);
                station.seated = true;
                station.PlayerMobility = VRCStation.Mobility.Immobilize;
                station.disableStationExit = false;
                station.canUseStationFromStation = false;
                station.stationEnterPlayerLocation = Child(go, "Enter", Vector3.zero);
                station.stationExitPlayerLocation = Child(go, "Exit", Vec(a, "exit", new Vector3(0, -.45f, .7f)));
            }
            else if (!trigger)
            {
                var face = GameObject.CreatePrimitive(PrimitiveType.Cube);
                face.name = "Button Face";
                Undo.RegisterCreatedObjectUndo(face, "Add button face");
                UnityEngine.Object.DestroyImmediate(face.GetComponent<Collider>());
                face.transform.SetParent(go.transform, false);
                face.transform.localScale = size;
            }

            var proxy = (WorldAction)Attach(go, typeof(WorldAction));
            proxy.action = action;
            proxy.useTrigger = trigger;
            proxy.restoreOnExit = restore;
            proxy.target = target;
            proxy.seat = station;
            var backing = Commit(proxy);
            backing.interactText = (string)a["label"] ?? (sit ? "앉기" : "사용");
            backing.proximity = Mathf.Clamp((float?)a["proximity"] ?? 2, .1f, 100);
            backing.DisableInteractive = trigger;
            EditorUtility.SetDirty(backing);
            return go;
        }

        static Transform Child(GameObject go, string name, Vector3 position)
        {
            var child = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(child, "Create station anchor");
            child.transform.SetParent(go.transform, false);
            child.transform.localPosition = position;
            return child.transform;
        }

        static UdonSharpBehaviour Attach(GameObject go, Type type)
        {
            var program = UdonSharpEditorUtility.GetUdonSharpProgramAsset(type);
            if (!program || !program.SerializedProgramAsset || program.SerializedProgramAsset.RetrieveProgram() == null)
                throw new InvalidOperationException("Compile UdonSharp programs and resolve console errors before attaching " + type.Name);
            var proxies = go.GetComponents(type);
            if (proxies.Length > 1) throw new ArgumentException("Multiple matching UdonSharp components.");
            Undo.RegisterFullObjectHierarchyUndo(go, "Configure UdonSharp");
            return proxies.Length == 1 ? (UdonSharpBehaviour)proxies[0] : go.AddUdonSharpComponent(type);
        }

        static UdonBehaviour Commit(UdonSharpBehaviour proxy)
        {
            UdonSharpEditorUtility.CopyProxyToUdon(proxy);
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(proxy);
            if (!backing || !backing.programSource) throw new InvalidOperationException("Udon backing program is missing.");
            PrefabUtility.RecordPrefabInstancePropertyModifications(proxy);
            PrefabUtility.RecordPrefabInstancePropertyModifications(backing);
            EditorUtility.SetDirty(proxy);
            EditorUtility.SetDirty(backing);
            return backing;
        }

        static GameObject Udon(JObject a)
        {
            var go = Find(a);
            var type = TypeCache.GetTypesDerivedFrom<UdonSharpBehaviour>()
                .SingleOrDefault(t => !t.IsAbstract && t.FullName == (string)a["className"]);
            if (type == null || type == typeof(WorldAction)) throw new ArgumentException("Use a compiled project UdonSharp class. For built-in actions use world_interaction.");
            var proxy = Attach(go, type);
            foreach (var p in (a["fields"] as JObject ?? new JObject()).Properties())
            {
                var field = type.GetField(p.Name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (field == null || field.IsInitOnly || field.IsNotSerialized) throw new ArgumentException("Invalid public field: " + p.Name);
                Type t = field.FieldType;
                object value;
                if (t == typeof(Vector3)) value = Vec((JObject)a["fields"], p.Name);
                else if (t == typeof(GameObject) || typeof(Component).IsAssignableFrom(t))
                {
                    Check(Field("id"), p.Value, p.Name);
                    var obj = Find((JObject)a["fields"], p.Name);
                    value = t == typeof(GameObject) ? (UnityEngine.Object)obj : obj.GetComponent(t);
                    if (value == null) throw new ArgumentException("Referenced component missing: " + t.Name);
                }
                else if (t == typeof(bool) || t == typeof(int) || t == typeof(float) || t == typeof(string))
                {
                    Check(Field(t == typeof(bool) ? "active" : t == typeof(int) ? "id" : t == typeof(float) ? "range" : "name"), p.Value, p.Name);
                    value = p.Value.ToObject(t);
                }
                else throw new ArgumentException("Unsupported field type: " + t.Name);
                field.SetValue(proxy, value);
            }
            Commit(proxy);
            return go;
        }
    }
}
