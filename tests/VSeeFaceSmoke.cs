using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UniGLTF;
using VRM;
using VRC.SDK3.Dynamics.PhysBone.Components;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using static StandeeSmoke;

// Add alongside StandeeSmoke.cs in a disposable project with the VSeeFace module.
public static class VSeeFaceSmoke
{
    public static void Run() => StandeeSmoke.RunChecks(CheckExport);

    static void CheckExport()
    {
        string dir = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets",
            "Rig_" + Guid.NewGuid().ToString("N")));
        var source = new GameObject("TestRig");
        var human = new List<HumanBone>();
        Transform Bone(string name, Transform parent, float x, float y, float z = 0)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = new Vector3(x,y,z);
            human.Add(new HumanBone { boneName = name, humanName = name, limit = new HumanLimit { useDefaultValues = true } });
            return t;
        }
        var hips = Bone("Hips", source.transform, 0, 1);
        var spine = Bone("Spine", hips, 0, .16f);
        var chest = Bone("Chest", spine, 0, .22f);
        var head = Bone("Head", Bone("Neck", chest, 0, .15f), 0, .1f);
        foreach (int side in new[] { -1, 1 })
        {
            string s = side < 0 ? "Left" : "Right";
            var upper = Bone(s+"UpperArm", chest, side*.18f, .09f);
            var lower = Bone(s+"LowerArm", upper, side*.3f, 0);
            Bone(s+"Hand", lower, side*.26f, 0);
            var thigh = Bone(s+"UpperLeg", hips, side*.1f, -.05f);
            var knee = Bone(s+"LowerLeg", thigh, 0, -.45f, .03f);
            Bone(s+"Foot", knee, 0, -.43f, -.03f);
            Bone(s+"Eye", head, side*.03f, .05f, .07f);
        }
        var rig = AvatarBuilder.BuildHumanAvatar(source, new HumanDescription {
            human = human.ToArray(), skeleton = source.GetComponentsInChildren<Transform>().Select(t =>
                new SkeletonBone { name=t.name, position=t.localPosition, rotation=t.localRotation, scale=t.localScale }).ToArray(),
            upperArmTwist=.5f, lowerArmTwist=.5f, upperLegTwist=.5f, lowerLegTwist=.5f, armStretch=.05f, legStretch=.05f
        });
        if (!rig.isValid || !rig.isHuman) throw new Exception("Invalid fixture");
        AssetDatabase.CreateAsset(rig, dir + "/Rig.asset");
        source.AddComponent<Animator>().avatar = rig;
        var face = new GameObject("Face").AddComponent<SkinnedMeshRenderer>();
        face.transform.SetParent(source.transform, false);
        var hair = new GameObject("Hair").transform;
        hair.SetParent(head, false);
        var tip = new GameObject("Tip").transform;
        tip.SetParent(hair, false);
        tip.localPosition = Vector3.down * .15f;
        hair.gameObject.AddComponent<VRCPhysBone>().rootTransform = hair;
        var mesh = new Mesh { name = "Face", vertices = new[] { new Vector3(-.1f,1.6f,0), new Vector3(0,1.8f,0), new Vector3(.1f,1.6f,0) },
            uv = new[] { Vector2.zero, Vector2.up, Vector2.right }, triangles = new[] { 0,1,2 },
            bindposes = new[] { head.worldToLocalMatrix, hair.worldToLocalMatrix }, boneWeights = Enumerable.Range(0,3).Select(i => new BoneWeight { weight0=1, boneIndex0=i%2 }).ToArray() };
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        var names = Enumerable.Range(0,15).Select(i => "Mouth" + i).ToArray();
        foreach (string n in names.Concat(new[] { "Blink", "Blink_L", "Blink_R", "UnusedSmile" }))
            mesh.AddBlendShapeFrame(n,100,new[] { Vector3.up*.02f, Vector3.zero, Vector3.zero },null,null);
        AssetDatabase.CreateAsset(mesh, dir + "/Face.asset");
        face.sharedMesh = mesh;
        face.bones = new[] { head, hair };
        face.rootBone = head;
        var mat = new Material(Shader.Find("lilToon")) { name = "TestFace" };
        AssetDatabase.CreateAsset(mat,dir + "/Face.mat");
        face.sharedMaterial = mat;
        var d = source.AddComponent<VRCAvatarDescriptor>();
        d.ViewPosition = new Vector3(0,1.68f,.08f);
        d.VisemeSkinnedMesh = face;
        d.VisemeBlendShapes = names;
        var serialized = new SerializedObject(d);
        serialized.FindProperty("lipSync").intValue = 3;
        var settings = serialized.FindProperty("customEyeLookSettings");
        settings.FindPropertyRelative("eyelidType").intValue = 2;
        settings.FindPropertyRelative("eyelidsSkinnedMesh").objectReferenceValue = face;
        var lids = settings.FindPropertyRelative("eyelidsBlendshapes");
        lids.arraySize = 3;
        for (int i=0;i<3;i++) lids.GetArrayElementAtIndex(i).intValue = i==0 ? 15 : -1;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        string prefab = dir + "/Test.prefab";
        PrefabUtility.SaveAsPrefabAsset(source, prefab);
        AssetDatabase.SaveAssets();
        var before = Directory.GetFiles(dir).ToDictionary(p => p, File.ReadAllBytes);
        int instanceId = source.GetInstanceID();
        Call("3davatar_inspect", new { instanceId });
        Call("3davatar_inspect", new { prefab, instanceId }, true);
        Call("3davatar_export", new { prefab, author = "" }, true);
        Call("3davatar_export", new { prefab, author = "Fixture", target = "../other" }, true);
        string first = null;
        foreach (var args in new object[] { new { prefab, author = "Fixture" }, new { instanceId, author = "Fixture", target = "both" },
            new { prefab, author = "Fixture", target = "warudo" }, new { prefab, author = "Fixture", target = "vseeface" } })
        {
            var result = Call("3davatar_export", args);
            string vrm = (string)result["vrm"];
            var report = Call("3davatar_validate", new { vrm });
            string app = (string)result["destination"];
            string folder = app == "both" ? "VRMExports" : app == "warudo" ? "Warudo" : "VSeeFace";
            if (!vrm.StartsWith("Assets/" + folder + "/Avatar_", StringComparison.Ordinal) ||
                (int)report["morphs"] < 8 || first == vrm || (first != null && !File.Exists(first)) || (string)report["author"] != "Fixture" ||
                report["missingBindings"].Any() || (int)report["springGroups"] < 1 ||
                !AssetDatabase.LoadAssetAtPath<GameObject>((string)result["setupPrefab"]))
                throw new Exception("Invalid output: " + report);
            using var data = new GlbFileParser(Path.GetFullPath(vrm)).Parse();
            using var context = new VRMImporterContext(new VRMData(data));
            using var loaded = context.Load();
            if (!loaded.GetComponent<Animator>().isHuman || !loaded.GetComponent<VRMBlendShapeProxy>() ||
                !loaded.GetComponentInChildren<VRMSpringBone>() ||
                !loaded.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial.shader.name.Contains("MToon"))
                throw new Exception("VRM reimport failed");
            bool extra = loaded.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh.GetBlendShapeIndex("UnusedSmile") >= 0;
            if (extra != (app != "vseeface")) throw new Exception("Unexpected morph reduction for " + app);
            first = vrm;
        }
        if (before.Any(kv => !File.ReadAllBytes(kv.Key).SequenceEqual(kv.Value)) || face.sharedMaterial != mat || face.sharedMesh != mesh)
            throw new Exception("Modified source");
        CheckSdkScene();
        Debug.Log("[VSeeFaceSmoke] PASS");
    }

    static void CheckSdkScene()
    {
        // Exercise a complete existing avatar, including its original descriptor,
        // model importer, renderer hierarchy, and SDK PhysBones. Never save the scene.
        const string path = "Packages/com.vrchat.avatars/Samples/Dynamics/Robot Avatar/Avatar Dynamics Robot Avatar PC.unity";
        var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            var root = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<VRCAvatarDescriptor>(true)).Single().gameObject;
            int instanceId = root.GetInstanceID();
            var info = Call("3davatar_inspect", new { instanceId });
            if (!(bool)info["humanoid"] || (bool)info["standee"]) throw new Exception("Expected a 3D SDK humanoid");
            var result = Call("3davatar_export", new { instanceId, author = "VRChat SDK sample", target = "both" });
            var vrm = (string)result["vrm"];
            var report = Call("3davatar_validate", new { vrm });
            using var data = new GlbFileParser(Path.GetFullPath(vrm)).Parse();
            using var context = new VRMImporterContext(new VRMData(data));
            using var loaded = context.Load();
            if (!loaded.GetComponent<Animator>().isHuman || !loaded.GetComponentInChildren<SkinnedMeshRenderer>() ||
                !loaded.GetComponent<VRMBlendShapeProxy>() || report["missingBindings"].Any() ||
                (int)report["morphs"] < (int)info["meshes"][0]["shapes"] || (int)report["springGroups"] == 0)
                throw new Exception("SDK avatar reimport failed");
            Debug.Log($"[VSeeFaceSmoke] SDK sample reimport PASS, bones {report["bones"]}, meshes {report["meshes"]}, " +
                $"morphs {report["morphs"]}, springGroups {report["springGroups"]}");
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }
}
