using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Exercise the real inspector controls in a narrow disposable editor window.
public sealed class WearPanelSmoke : EditorWindow
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly Type Panel = Type.GetType("VccMcp.Editor.OutfitPanel, VccMcp.Avatar.Editor", true);
    object panel;
    int paints;
    Exception failure;

    void OnGUI()
    {
        if (panel == null) return;
        try
        {
            using (new EditorGUILayout.VerticalScope()) Panel.GetMethod("Draw", Flags).Invoke(panel, null);
            if (Event.current.type != EventType.Repaint) return;
            Rect size = GUILayoutUtility.GetLastRect();
            if (size.xMax > position.width + 1 || size.width < 100 || size.height < 100)
                throw new Exception("Invalid panel bounds " + size);
            paints++;
        }
        catch (Exception e) { failure = e; }
    }

    void Paint()
    {
        int before = paints;
        foreach (var e in new[] { EventType.Layout, EventType.Repaint, EventType.MouseMove, EventType.Layout, EventType.Repaint })
            SendEvent(new Event { type = e, mousePosition = new Vector2(25, 30) });
        if (failure != null || paints == before || Panel.GetField("error", Flags).GetValue(panel) != null)
            throw new Exception("Failed to draw the expanded wear panel", failure);
    }

    public static void Run() => StandeeSmoke.RunChecks(() =>
    {
        const string plan = "3davatar_wear_plan";
        var window = CreateInstance<WearPanelSmoke>();
        try
        {
            window.panel = Activator.CreateInstance(Panel, true);
            window.position = new Rect(20, 20, 385, 1600);
            window.ShowUtility();
            var expanded = (HashSet<int>)Panel.GetField("expanded", Flags).GetValue(window.panel);
            expanded.UnionWith(new[] { 1, 2 });
            var empty = StandeeSmoke.Call(plan, new {});
            var first = StandeeSmoke.Call(plan, new {
                prefab = WearSmoke.Avatar,
                slots = new object[] { new { slot = 1, prefab = WearSmoke.Hair },
                    new { slot = 2, prefab = WearSmoke.Set, flatFeet = true, parts = new[] { new { path = "Earrings", mode = "Skip" } } } },
                panelRevision = (int)empty["panelRevision"]
            });
            if (!(bool)first["canApply"]) throw new Exception("Invalid initial panel " + first["conflicts"]);
            window.Paint();
            Panel.GetMethod("Swap", Flags).Invoke(window.panel, new object[] { 0, 1 });
            // Complete the deferred scan now, without leaving a callback behind after this test.
            var inspect = (EditorApplication.CallbackFunction)Delegate.CreateDelegate(typeof(EditorApplication.CallbackFunction),
                window.panel, Panel.GetMethod("Inspect", Flags));
            EditorApplication.delayCall -= inspect;
            inspect();
            StandeeSmoke.Call("3davatar_wear_apply", new { planId = first["planId"] }, true);
            var swapped = StandeeSmoke.Call(plan, new {});
            var item = swapped["input"]["slots"][0];
            if (!(bool)swapped["canApply"] || (int)item["slot"] != 1 || (string)item["prefab"] != WearSmoke.Set ||
                !(bool)item["flatFeet"] || (string)item["parts"][0]["mode"] != "Skip") throw new Exception("Lost choices during swap");
            window.Paint();
            var conflict = StandeeSmoke.Call(plan, new {
                prefab = WearSmoke.Avatar,
                slots = new object[] { new { slot = 1, prefab = WearSmoke.Dress },
                    new { slot = 2, prefab = WearSmoke.Set, parts = new[] { new { path = "Skirt", mode = "Skip" },
                        new { path = "Tops", mode = "Keep" } } } },
                panelRevision = (int)swapped["panelRevision"]
            });
            if ((bool)conflict["canApply"] || !conflict["conflicts"].Any(c => (string)c["kind"] == "indivisible"))
                throw new Exception("Expected conflict in panel");
            window.Paint();
            Debug.Log("[WearPanelSmoke] Expanded controls, swap, stale plan and conflict PASS");
        }
        finally { window.Close(); }
    }, true);
}
