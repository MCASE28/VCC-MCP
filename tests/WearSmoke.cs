using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using nadena.dev.ndmf;
using nadena.dev.ndmf.platform;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.Core;
using Object = UnityEngine.Object;

// Run in an isolated test project. No third-party model, mesh or texture is included in the package.
public static class WearSmoke
{
    internal const string Avatar = "Assets/Shinano/Prefab/Shinano.prefab";
    internal const string Hair = "Assets/(hamanosis)/Watagashi_hair/Prefab/Watagashi_hair_A_Shinano_MA.prefab";
    const string HairB = "Assets/(hamanosis)/Watagashi_hair/Prefab/Watagashi_hair_B_Shinano.prefab";
    internal const string Set = "Assets/横須賀スカジャン/Women's/For_Shinano/Shinano Type2.prefab";
    internal const string Dress = "Assets/Idosiki/ClassicalDress/Prefabs/White_Shirt/ClassicalDress_White_Navy.prefab";
    const string OnePiece = "Assets/DD_shinano/sinanotora22.prefab";
    static readonly Dictionary<string, string> Paths = new Dictionary<string, string>();
    static void Require(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
    }

    static JObject Call(string verb, object args, bool error = false) => StandeeSmoke.Call("3davatar_wear_" + verb, args, error);
    static JObject Plan(params JObject[] slots) => Call("plan", new { prefab = Avatar, hide = Array.Empty<string>(), slots });
    static JToken Slot(JObject plan, int index) => plan["slots"].Single(s => (int)s["slot"] == index);
    static bool Active(JObject plan, int index, string part) =>
        (bool)Slot(plan, index)["parts"].Single(p => (string)p["path"] == part)["active"];
    static bool Issue(JObject plan, string kind) => !(bool)plan["canApply"] && plan["conflicts"].Any(c => (string)c["kind"] == kind);
    static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);
    static JObject Item(int slot, string key, string bone = null, bool stack = false, params object[] edits)
    {
        var item = new JObject { ["slot"] = slot, ["prefab"] = Paths.TryGetValue(key, out string path) ? path : key,
            ["allowOverlap"] = stack };
        if (bone != null) item["bone"] = bone;
        if (edits.Length > 0) item["parts"] = JArray.FromObject(edits);
        return item;
    }

    static void Fixture(string key, params string[] names)
    {
        var go = new GameObject(key);
        foreach (string name in names)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.name = name;
            part.transform.SetParent(go.transform, false);
            part.transform.localScale = Vector3.one * .01f;
        }
        string path = AssetDatabase.GenerateUniqueAssetPath("Assets/" + key + ".prefab");
        Require(PrefabUtility.SaveAsPrefabAsset(go, path), "Fixture save");
        Object.DestroyImmediate(go);
        Paths.Add(key, path);
    }

    // Independent synthetic triangle with authored visibility controls. Never edit an imported model.
    static void ShapeFixture(string key, params string[] shapes)
    {
        var mesh = new Mesh { name = "Full Hair", vertices = new[] { Vector3.zero, Vector3.up, Vector3.right },
            triangles = new[] { 0, 1, 2 } };
        foreach (string shape in shapes)
            mesh.AddBlendShapeFrame(shape, 100, new[] { Vector3.zero, Vector3.down, Vector3.left }, null, null);
        AssetDatabase.CreateAsset(mesh, AssetDatabase.GenerateUniqueAssetPath("Assets/Full Hair " + key + ".asset"));
        var go = new GameObject(key);
        try
        {
            var renderer = go.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Material.mat");
            renderer.sharedMesh = mesh;
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/" + key + ".prefab");
            Require(PrefabUtility.SaveAsPrefabAsset(go, path), "Shape fixture save");
            Paths.Add(key, path);
        }
        finally { Object.DestroyImmediate(go); }
    }

    static void Fixtures()
    {
        Fixture("Multi", "Tops", "Skirt", "Sneakers");
        Fixture("HairSet", "앞머리", "Hair_side", "後ろ髪", "アホ毛");
        Fixture("Split Hair", "Hair", "Front", "Ahoge", "Side_L", "Side_R");
        Fixture("Full", "Full Hair");
        Fixture("NewHair", "헤어");
        Fixture("Front", "前髪");
        Fixture("Tuft", "바보털");
        Fixture("Shoe", "신발");
        Fixture("Bottom", "하의");
        Fixture("NailA", "Nails_Both");
        Fixture("NailB", "양손 네일");
        Fixture("Art", "NailArt");
        Fixture("NailQ", "Nails");
        Fixture("NailL", "Left Index Nail");
        Fixture("NailR", "Right Index Nail");
        Fixture("Top", "상의");
        Fixture("Coat", "Jacket");
        Fixture("Decor", "Earrings", "Neck Chain");
        Fixture("Unknown", "Object_001");
        Fixture("OnePart", "Top+Skirt");
        ShapeFixture("WithKey", "Hide_Bangs", "Ahoge_Off");
        ShapeFixture("CombinedKey", "Hide_Bangs_Ahoge");
        ShapeFixture("AmbiguousKeys", "Hide_Bangs", "Bangs_Off");
        ShapeFixture("NumberedKey", "Hide_Bangs_01");
    }

    static void Resolution()
    {
        var a = Item(1, "HairSet");
        var b = Item(2, "Front");
        var c = Item(3, "Tuft");
        var separate = Plan(a, b, c);
        Require((bool)separate["canApply"] && !Active(separate, 1, "앞머리") && Active(separate, 1, "Hair_side") &&
            Active(separate, 1, "後ろ髪") && !Active(separate, 1, "アホ毛") &&
            Active(separate, 2, "前髪") && Active(separate, 3, "바보털"), "Hair parts");
        var reversed = Plan(c, b, a);
        Require(JToken.DeepEquals(separate["slots"], reversed["slots"]), "Array order changed priority");
        var mainAndParts = Plan(Item(1, "Split Hair"), b, c);
        Require((bool)mainAndParts["canApply"] && Active(mainAndParts, 1, "Hair") && !Active(mainAndParts, 1, "Front") &&
            !Active(mainAndParts, 1, "Ahoge") && Active(mainAndParts, 1, "Side_L") && Active(mainAndParts, 1, "Side_R"),
            "Separately authored bangs and tuft are not part of the main renderer " + mainAndParts["conflicts"]);
        var layered = Plan(a, b, Item(3, "Tuft", null, true));
        Require(Active(layered, 1, "アホ毛") && !Active(layered, 1, "앞머리") && Active(layered, 3, "바보털"), "Per-slot overlap");
        var locked = Plan(Item(1, "HairSet", null, false, new { path = "앞머리", mode = "Keep" }), b);
        Require(Active(locked, 1, "앞머리") && !Active(locked, 2, "前髪"), "Lock");
        var twice = Plan(Item(1, "HairSet", null, false, new { path = "앞머리", mode = "Keep" }),
            Item(2, "Front", null, false, new { path = "前髪", mode = "Keep" }));
        Require(Issue(twice, "locked"), "Two locks must not override each other");
        var blocked = Plan(Item(1, "Full"), b, c);
        Require(Issue(blocked, "indivisible") && blocked["planId"].Type == JTokenType.Null &&
            blocked["conflicts"][0]["others"].Count() == 2, "Integrated hair must block");
        Call("apply", new { planId = (string)locked["planId"] }, true);
        var stack = Plan(Item(1, "Full"), Item(2, "Front", null, true), Item(3, "Tuft", null, true));
        Require((bool)stack["canApply"] && stack["slots"].All(s => (bool)s["active"]), "Integrated overlap");
        var preserve = Plan(Item(1, "Full", null, false, new { path = "Full Hair", mode = "Keep" }), b, c);
        Require((bool)preserve["canApply"] && !(bool)Slot(preserve, 2)["active"] && !(bool)Slot(preserve, 3)["active"],
            "Preserve the whole item without manually disabling the other slots");
        var partial = Plan(Item(1, "WithKey"), b, c);
        Require((bool)partial["canApply"] && Slot(partial, 1)["parts"][0]["hideShapes"].Count() == 2,
            "Only explicit existing hide keys may be used " + partial["conflicts"]);
        var withKeys = Call("apply", new { planId = partial["planId"] });
        var source = Load(Paths["WithKey"]).GetComponent<SkinnedMeshRenderer>();
        var copy = Load((string)withKeys["prefab"]).transform.Find((string)Slot(withKeys, 1)["name"]).GetComponent<SkinnedMeshRenderer>();
        Require(copy.sharedMesh == source.sharedMesh && Enumerable.Range(0, 2).All(i =>
            source.GetBlendShapeWeight(i) == 0 && copy.GetBlendShapeWeight(i) == 100), "Only change instance weights");
        foreach (string key in new[] { "CombinedKey", "AmbiguousKeys", "NumberedKey" })
            Require(Issue(Plan(Item(1, key), b), "indivisible"), "Unsafe hide key " + key);
        foreach (string key in new[] { "OnePart", OnePiece })
            Require(Issue(Plan(Item(1, key, key == "OnePart" ? "Hips" : null), Item(2, "Bottom", "Hips")),
                "indivisible"), "Integrated top and bottom " + key);
        var pair = Plan(Item(1, "NailL", "LeftHand"), Item(2, "NailR", "RightHand"), Item(3, "Art", "LeftHand"));
        Require((bool)pair["canApply"] && pair["slots"].All(s => (bool)s["active"]), "Independent finger and nail art");
        Require(Issue(Plan(Item(1, "NailQ", "LeftHand"), Item(2, "NailB", "RightHand")), "area"), "Ambiguous nail");
        var hands = Plan(Item(1, "NailQ", "LeftHand", false, new { path = "Nails", area = "Left" }),
            Item(2, "NailB", "RightHand", false, new { path = "양손 네일", area = "Right" }));
        Require((bool)hands["canApply"] && hands["slots"].All(s => (bool)s["active"]), "Nail overrides");
        var layers = Plan(Item(1, "Coat", "Chest"), Item(2, "Top", "Chest"));
        Require(layers["slots"].All(s => (bool)s["active"]), "Coat and shirt");
        var unknown = Item(1, "Unknown");
        Require(Issue(Plan(unknown), "unknown"), "Unknown object");
        var fixedUp = Plan(Item(1, "Unknown", "Head", false, new { path = "Object_001", role = "HairAccessory" }));
        Require((bool)fixedUp["canApply"], "Classify ambiguous object");
        Require(Issue(Plan(Item(1, "Top")), "binding"), "No rigid attachment");
        Require(Issue(Plan(Item(1, "Full", null, false, new { path = "Full Hair", mode = "Skip" })), "empty"), "Empty outfit");
        Debug.Log("[WearSmoke] Hair, nails, overlapping layers, manual choices and blockers PASS");
    }

    static void EightSlots()
    {
        var slots = new[]
        {
            Item(1, "Full"), Item(2, "Multi", "Hips"), Item(3, "Shoe", "LeftFoot"), Item(4, "Bottom", "Hips"),
            Item(5, "NewHair"), Item(6, "NailA", "LeftHand"), Item(7, "NailB", "RightHand"), Item(8, "Top", "Chest")
        };
        var plan = Plan(slots);
        Require((bool)plan["canApply"], "Eight slots " + plan["conflicts"]);
        var winners = plan["slots"].Where(s => (bool)s["active"]).Select(s => (int)s["slot"]);
        Require(winners.SequenceEqual(new[] { 3, 4, 5, 7, 8 }), "Wrong winners");
        StandeeSmoke.OtherClient(() =>
        {
            Call("apply", new { planId = plan["planId"] }, true);
            Require((bool)Plan(Item(1, "Front"))["canApply"], "Other client setup");
        });
        var replaced = Call("apply", new { planId = plan["planId"] });
        Require(replaced["validation"]["slots"].Count() == 5, "Empty slots saved");
        Call("apply", new { planId = plan["planId"] }, true);
        var fallback = Plan(slots.Where(s => (int)s["slot"] != 4).ToArray());
        Require((bool)fallback["canApply"] && Active(fallback, 2, "Skirt") && !Active(fallback, 2, "Sneakers") &&
            !Active(fallback, 2, "Tops"), "Restore only the uncovered part");
        var again = Call("apply", new { planId = fallback["planId"] });
        Require(again["validation"]["slots"].Any(s => (int)s["slot"] == 2 && (int)s["meshes"] == 1), "Partial set validation");
        var wrong = (JObject)again["receipt"].DeepClone();
        wrong["slots"][0]["active"] = new JArray("Sneakers");
        Call("validate", new { prefab = again["prefab"], receipt = wrong }, true);
        var wrongBone = (JObject)again["receipt"].DeepClone();
        wrongBone["slots"][0]["proxies"] = new JArray("Armature/SomeOtherBone");
        Call("validate", new { prefab = again["prefab"], receipt = wrongBone }, true);
        var accessory = Plan(Item(1, "Decor", "Head"));
        Require((bool)accessory["canApply"] && Slot(accessory, 1)["binding"]["proxies"].Count() == 1, "Accessory only");
        Call("apply", new { planId = accessory["planId"] });
        Debug.Log("[WearSmoke] Eight slots, fallback, standalone attachment and verification PASS");
    }

    static void Invalid()
    {
        var slot = Item(1, "Front");
        Call("analyze", new { prefab = Avatar }, true);
        Call("analyze", new { prefab = "Assets/../wrong.prefab" }, true);
        Call("plan", new { prefab = Avatar, slots = new[] { slot, slot } }, true);
        Call("plan", new { prefab = Avatar, slots = new[] { Item(0,"Full") } }, true);
        Call("plan", new { prefab = Avatar, slots = new[] { Item(33,"Full") } }, true);
        Call("plan", new { prefab = Avatar, slots = new[] { Item(1,"Top","Finger100") } }, true);
        Call("plan", new { prefab = Avatar, slots = new[] { new { slot = 1, prefab = Paths["Front"], allowOverlap = "true" } } }, true);
        Call("plan", new { prefab = Avatar, slots = new[] { Item(1,"Front",null,false,new { path = "missing", mode = "Skip" }) } }, true);
        Call("plan", new { prefab = Avatar, slots = new[] { slot }, cutMesh = true }, true);
        Call("plan", new { instanceId = 0, prefab = Avatar, slots = new[] { slot } }, true);
        Call("plan", new { prefab = Avatar, slots = new[] { slot }, hide = new[] { "Body_base" } }, true);
        Call("plan", new { prefab = Avatar, slots = new[] { slot }, shrink = new[] { "Toe_heels" } }, true);
        Call("preview", new { planId = "missing" }, true);
        Debug.Log("[WearSmoke] Invalid inputs PASS");
    }

    static void Real(GameObject source)
    {
        var swapped = Plan(Item(1, Hair), Item(5, HairB));
        Require((bool)swapped["canApply"] && !(bool)Slot(swapped, 1)["active"] && Active(swapped, 5, "type B") &&
            !Active(swapped, 5, "type A") && Slot(swapped, 5)["binding"]["proxies"].Any(),
            "Replaced hair must not leave its ornaments or auto-enable variants " + swapped["conflicts"]);
        var manual = Plan(Item(1, Hair, null, false, new { path = "pearl", mode = "Keep" }), Item(5, HairB));
        Require(Active(manual, 1, "pearl") && !Active(manual, 1, "acc"), "Explicitly kept ornament");
        var info = Call("analyze", new { prefab = Set });
        Require(info["parts"].Any(p => (string)p["path"] == "Sneakers" && (string)p["role"] == "Shoes") &&
            info["parts"].Any(p => (string)p["path"] == "Boots(Heel_Feet)" && !(bool)p["enabled"]) &&
            info["parts"].Any(p => (string)p["path"] == "Sukajyan" && (string)p["role"] == "Outerwear"), "Mixed garment detection");
        var empty = Call("plan", new {});
        int revision = (int)empty["panelRevision"];
        var slots = new[] { Item(1, Hair), Item(2, Set, null, false, new { path = "Earrings", mode = "Skip" }) };
        var plan = Call("plan", new { instanceId = source.GetInstanceID(), slots, panelRevision = revision });
        Require((bool)plan["canApply"] && !Active(plan, 2, "Earrings") && Slot(plan, 1)["binding"]["proxies"].Any() &&
            plan["hidden"].Values<string>().Contains("Hair_bang") && plan["hidden"].Values<string>().Contains("Cloth_boots") &&
            plan["warnings"].Any(m => ((string)m).Contains("Toe_heels")), "Real plan " + plan["conflicts"]);
        var panel = Call("plan", new {});
        Require(JToken.DeepEquals(plan["input"], panel["input"]) && JToken.DeepEquals(plan["slots"], panel["slots"]), "Panel readback");
        StandeeSmoke.OtherClient(() => Require(JToken.DeepEquals(Call("plan", new {})["input"], panel["input"]),
            "Other client read should not change the panel"));
        Call("plan", new { prefab = Avatar, slots, panelRevision = revision }, true);
        Call("apply", new { planId = plan["planId"] }, true);
        var id = (string)panel["planId"];
        void Render(string view, string path)
        {
            var preview = StandeeSmoke.Request("tools/call", new { name = "3davatar_wear_preview", arguments = new { planId = id, view } })["result"];
            Require((string)preview["content"][1]?["mimeType"] == "image/png", "Preview failed " + preview["content"][0]["text"]);
            var png = Convert.FromBase64String((string)preview["content"][1]["data"]);
            Require(png.Length > 10000, "Empty render");
            File.WriteAllBytes(path, png);
        }
        Render("front", "wear-original.png");
        slots[1]["flatFeet"] = true;
        var contradictory = Call("plan", new { instanceId = source.GetInstanceID(), slots, shrink = new[] { "Shrink_Foot" } });
        Require(Issue(contradictory, "feet") && !(bool)contradictory["footPose"]["applied"], "Conflicting foot options");
        var corrected = Call("plan", new { instanceId = source.GetInstanceID(), slots });
        Require((bool)corrected["footPose"]["applied"] && (bool)corrected["canApply"] &&
            Slot(corrected, 2)["disabledPhysics"].Count() == 2, "Foot correction or earring physics");
        id = (string)corrected["planId"];
        Render("front", "wear-front.png");
        Render("side", "wear-side.png");
        Render("back", "wear-back.png");
        var output = Call("apply", new { planId = id });
        var check = Call("validate", new { prefab = output["prefab"], receipt = output["receipt"] });
        Require(JToken.DeepEquals(check, output["validation"]), "Reload result");
        File.WriteAllText("wear-test.json", new JObject { ["prefab"] = output["prefab"], ["receipt"] = output["receipt"] }.ToString());
        var saved = Load((string)output["prefab"]);
        float Heel(GameObject go)
        {
            var skin = go.transform.Find("Body_base").GetComponent<SkinnedMeshRenderer>();
            return skin.GetBlendShapeWeight(skin.sharedMesh.GetBlendShapeIndex("Toe_heels"));
        }
        Require(Heel(saved) == 0 && Heel(source) == 100, "Original heel pose must survive");
        Require(saved.GetComponent<PipelineManager>().blueprintId == "" && !saved.transform.Find("Shinano Type2/Earrings")
            .GetComponent<SkinnedMeshRenderer>().enabled, "Upload ID or earrings");
        var test = Call("plan", new { instanceId = source.GetInstanceID(), slots });
        source.transform.position += Vector3.right;
        EditorUtility.SetDirty(source.transform);
        Call("apply", new { planId = test["planId"] }, true);
        source.transform.position -= Vector3.right;
        var mixed = Call("plan", new { prefab = Avatar, slots = new[] { Item(1, Dress), Item(2, "Top", "Chest") } });
        Require(Issue(mixed, "indivisible"), "Dress should conflict");
        var noRibbon = Call("plan", new { prefab = Avatar, slots = new[] {
            Item(1, Dress, null, false, new { path = "Ribbon", mode = "Skip" }) } });
        Require((bool)noRibbon["canApply"] && (bool)noRibbon["presetMatched"] && (bool)Slot(noRibbon, 1)["skirtAvailable"] &&
            noRibbon["shrink"].Any() && !Active(noRibbon, 1, "Ribbon"), "Decorative toggle discarded dress fit");
        var baseConflict = Call("plan", new { prefab = Avatar, slots = new[] { Item(1, "Top", "Chest") } });
        Require(Issue(baseConflict, "base") && baseConflict["conflicts"].Any(c => (string)c["path"] == "Cloth_dress"),
            "Do not hide the whole base dress for a shirt");
        Debug.Log("[WearSmoke] Real asset analysis, panel sync, stale edits, rendered preview and saved copy PASS");
    }

    public static void Run() => StandeeSmoke.RunChecks(() =>
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var originals = new[] { Avatar, Hair, HairB, Set, Dress, OnePiece }.ToDictionary(p => p, File.ReadAllBytes);
        Fixtures();
        var source = (GameObject)PrefabUtility.InstantiatePrefab(Load(Avatar));
        source.GetComponent<PipelineManager>().blueprintId = "avtr_local_test";
        EditorSceneManager.SaveScene(scene, AssetDatabase.GenerateUniqueAssetPath("Assets/Wear-Input.unity"));
        int before = EditorSceneManager.previewSceneCount;
        Resolution();
        EightSlots();
        Invalid();
        Require(!scene.isDirty && scene.rootCount == 1, "Source scene changed");
        Real(source);
        Require(source.GetComponent<PipelineManager>().blueprintId == "avtr_local_test" &&
            source.transform.Find("Cloth_boots").GetComponent<Renderer>().enabled && !source.transform.Find("Shinano Type2") &&
            scene.rootCount == 1 && EditorSceneManager.previewSceneCount == before, "Source changed or leaked previews");
        Require(originals.All(pair => File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)), "Input prefab changed");
        Debug.Log("[WearSmoke] PASS");
    }, true);

    public static void Reload() => StandeeSmoke.RunChecks(() =>
    {
        var receipt = JObject.Parse(File.ReadAllText("wear-test.json"));
        Call("validate", receipt);
        var avatar = Object.Instantiate(Load((string)receipt["prefab"]));
        try
        {
            var shoes = avatar.transform.Find("Shinano Type2/Sneakers").GetComponent<SkinnedMeshRenderer>();
            var hair = avatar.transform.Find(Load(Hair).name + "/hair").GetComponent<SkinnedMeshRenderer>();
            using var scope = new OverrideTemporaryDirectoryScope(null);
            var ctx = AvatarProcessor.ProcessAvatar(avatar, AmbientPlatform.DefaultPlatform);
            Require(ctx.Successful, "Combined NDMF failed");
            var animator = avatar.GetComponent<Animator>();
            Require(hair && hair.enabled && hair.bones.Any(t => t && t.IsChildOf(animator.GetBoneTransform(HumanBodyBones.Head))),
                "Hair not attached after build");
            Require(shoes && shoes.enabled && shoes.bones.Contains(animator.GetBoneTransform(HumanBodyBones.LeftFoot)),
                "Shoe not merged after build");
            Debug.Log("[WearSmoke] Fresh session and NDMF PASS");
        }
        finally { Object.DestroyImmediate(avatar); }
    }, true);
}
