using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using VRC.SDK3.Avatars.Components;
using static StandeeSmoke;
using Object = UnityEngine.Object;
using Bone = UnityEngine.HumanBodyBones;

internal static class RigSmoke
{
    const string Proxies = "Packages/com.vrchat.avatars/Samples/AV3 Demo Assets/Animation/ProxyAnim/";
    static void Verify(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    static void CompareHands(string sheet)
    {
        const int w = 380, h = 410;
        var camera = new GameObject("HandPreview").AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.84f,.88f,.92f);
        camera.orthographic = true;
        camera.orthographicSize = .145f;
        var target = RenderTexture.GetTemporary(w,h,24);
        var previous = RenderTexture.active;
        camera.targetTexture = target;
        var image = new Texture2D(w*3,h*2,TextureFormat.RGB24,false);
        try
        {
            int column = 0;
            foreach (float angle in new[] {35f,45f,55f})
            {
                var result = Call("2davatar_build", new {sheet, name = "Hands", handAngle = angle, sway = 0});
                var report = result["validation"];
                Verify(!(bool)report["idle"] && Mathf.Abs((float)report["handDegrees"]-angle) < .02f, "Hand angles");
                string path = (string)result["prefab"];
                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                try
                {
                    var wrist = go.GetComponent<Animator>().GetBoneTransform(Bone.RightHand);
                    var center = wrist.position + Vector3.down * .05f;
                    for (int i = 0; i <= 1; i++)
                    {
                        camera.transform.position = center + (i == 0 ? Vector3.forward : Vector3.right) * 3;
                        camera.transform.LookAt(center);
                        camera.Render();
                        RenderTexture.active = target;
                        image.ReadPixels(new Rect(0,0,w,h),w*column,h*(1-i));
                    }
                    column++;
                }
                finally { Object.DestroyImmediate(go); }
                AssetDatabase.DeleteAsset(Path.GetDirectoryName(path).Replace('\\','/'));
            }
            File.WriteAllBytes("hands.png", image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(camera.gameObject);
            Object.DestroyImmediate(image);
        }
    }

    internal static void CheckOptions(string front, string back)
    {
        var inspection = Call("2davatar_inspect", new {front, back});
        var wrist = (JArray)inspection["joints"]["rightWrist"];
        var ankle = (JArray)inspection["joints"]["rightAnkle"];
        var joints = new { rightWrist = new[] {(float)wrist[0] + .006f, (float)wrist[1] + .001f},
            rightAnkle = new[] {(float)ankle[0] + .006f, (float)ankle[1] + .001f} };
        Vector3[] flatFeet = null;
        foreach (var (angle, footAngle, toeLengthRatio) in new[] {
            (90f, 0f, 0f), (45f, 45f, 0f), (0f, 90f, 0f), (45f, 0f, .085f), (45f, 90f, .14f) })
        {
            var result = Call("2davatar_build", new {front, back, name = "RearHand", handAngle = angle,
                handBack = "back", footAngle, toeLengthRatio, sway = 0, thickness = .003f, joints});
            string path = (string)result["prefab"];
            var validation = result["validation"];
            Verify(!(bool)validation["idle"] && Mathf.Abs((float)validation["handDegrees"]-angle) < .02f &&
                Mathf.Abs((float)validation["footDegrees"]-footAngle) < .02f && (bool)validation["seams"]["connected"] &&
                Mathf.Abs((float)validation["thickness"] - .003f) < .00001f, "Thickness or plate rotation override");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var renderer = prefab.GetComponentInChildren<SkinnedMeshRenderer>();
            var mesh = renderer.sharedMesh;
            var positions = mesh.vertices;
            var weights = mesh.boneWeights;
            var uv = mesh.uv;
            flatFeet ??= positions;
            Verify(positions.Length == flatFeet.Length, "Foot angle changed the mesh topology");
            foreach (string side in new[] {"Left", "Right"})
            {
                int foot = Array.FindIndex(renderer.bones, b => b.name == side + "Foot");
                int shin = Array.FindIndex(renderer.bones, b => b.name == side + "LowerLeg");
                var pivot = renderer.bones[foot].position;
                float height = mesh.bounds.size.y;
                if (side == "Right")
                {
                    float width = height * (float)inspection["front"][2] / (float)inspection["front"][3];
                    var pin = new Vector3(width * (.5f - joints.rightAnkle[0]), height * joints.rightAnkle[1], 0);
                    Verify(Vector3.Distance(pivot, pin) < .0001f, "Ankle override");
                }
                var yaw = Quaternion.AngleAxis(side == "Left" ? -footAngle : footAngle, Vector3.up);
                float sole = float.PositiveInfinity, toe = 0, heel = 0;
                float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
                for (int i = 0; i < positions.Length; ++i)
                {
                    int bone = weights[i].boneIndex0;
                    if (bone != foot && bone != shin) continue;
                    Verify(Mathf.Abs(positions[i].y - flatFeet[i].y) < .00001f, "Shoe height changed");
                    if (bone == foot)
                    {
                        var expected = pivot + yaw * (flatFeet[i] - pivot);
                        Vector3 shift = positions[i] - expected;
                        bool frontFace = i % 4 < 2;
                        Verify(Mathf.Abs(shift.x) < .0001f && (frontFace ? shift.z : -shift.z) >= -.0001f,
                            "Toe and heel must project in opposite directions without splaying sideways");
                        toe = Mathf.Max(toe, shift.z);
                        heel = Mathf.Max(heel, -shift.z);
                        minZ = Mathf.Min(minZ, positions[i].z);
                        maxZ = Mathf.Max(maxZ, positions[i].z);
                        sole = Mathf.Min(sole, positions[i].y);
                    }
                    else if (positions[i].y >= pivot.y + .04f * height)
                        Verify(Vector3.Distance(positions[i], flatFeet[i]) < .0001f, "Foot twist reached upper shin");
                }
                Verify(Mathf.Abs(sole) < .00001f, "Sole missed ground level");
                float reach = height * toeLengthRatio;
                Verify(Mathf.Abs(toe - reach) < .0001f && heel >= .1f * reach && heel < .5f * reach + .0001f,
                    "Incorrect toe or heel reach");
                Verify(Mathf.Abs((float)validation["footDepthMeters"][side.ToLowerInvariant()] - (maxZ - minZ)) < .0001f,
                    "Measured heel-to-toe distance");
            }
            foreach (string name in new[] {"LeftHand", "RightHand"})
            {
                int hand = Array.FindIndex(renderer.bones, b => b.name == name);
                if (name == "RightHand")
                {
                    float x = mesh.bounds.size.y * (float)inspection["front"][2] / (float)inspection["front"][3] * (.5f - joints.rightWrist[0]);
                    Verify(Mathf.Abs(renderer.bones[hand].position.x - x) < .001f, "Wrist override");
                }
                int index = Array.FindIndex(weights, w => w.boneIndex0 == hand);
                var outward = (positions[index] - positions[index+2]).normalized;
                float sign = name == "LeftHand" ? -1 : 1;
                var expected = Quaternion.Euler(0,sign*angle,0) * Vector3.forward;
                Verify(Vector3.Distance(outward,expected) < .001f && uv[index].x > .50f && uv[index+2].x < .50f,
                    "Hand back must face forward and outward without mirroring the wrist position");
            }
            AssetDatabase.DeleteAsset(Path.GetDirectoryName(path).Replace('\\','/'));
        }
        Debug.Log("[RigSmoke] Wrist and ankle overrides, 0/45/90 plates, toe reach, heel depth and level soles PASS");
    }

    internal static void Check(string sheet, JObject inspection)
    {
        Call("2davatar_build", new {sheet, name = "Bad", mode = "unknown"}, true);
        Call("2davatar_build", new {sheet, name = "Bad", mode = "Half", rigged = false}, true);
        var half = Call("2davatar_build", new {sheet, name = "HalfTest", mode = "Half"});
        string halfPath = (string)half["prefab"];
        var halfReport = Call("2davatar_validate", new {prefab = halfPath});
        Verify((string)halfReport["mode"] == "Half" && !(bool)halfReport["idle"] &&
            (bool)halfReport["seams"]["connected"], "Half report");
        CheckHalf(halfPath);
        Call("2davatar_build", new {sheet, name = "Bad", joints = new { leftWrist = new[] { .1f, .5f } } }, true);
        Call("2davatar_build", new {sheet, name = "Bad", thickness = 0}, true);
        Call("2davatar_build", new {sheet, name = "Bad", handAngle = 91}, true);
        Call("2davatar_build", new {sheet, name = "Bad", footAngle = -1}, true);
        Call("2davatar_build", new {sheet, name = "Bad", footAngle = 91}, true);
        Call("2davatar_build", new {sheet, name = "Bad", toeLengthRatio = -.001f}, true);
        Call("2davatar_build", new {sheet, name = "Bad", toeLengthRatio = .141f}, true);
        Call("2davatar_build", new {sheet, name = "Bad", toeLengthRatio = false}, true);
        Call("2davatar_build", new {sheet, name = "Bad", handBack = "side"}, true);
        Call("2davatar_build", new {sheet, name = "Bad", sway = -.1f}, true);
        Call("2davatar_build", new {sheet, name = "Bad", joints = new { leftHip = new[] {.64f,.50f}, rightHip = new[] {.36f,.55f} }}, true);
        CompareHands(sheet);
        var result = Call("2davatar_build", new {sheet, name = "RigTest"});
        string path = (string)result["prefab"];
        var report = Call("2davatar_validate", new {prefab = path});
        Verify((string)report["mode"] == "Full" && (bool)report["humanoid"] && (int)report["bones"] == 19 && (int)report["fingerBones"] == 0 &&
            (bool)report["idle"] && Mathf.Abs((float)report["handDegrees"]-45f) < .02f &&
            Mathf.Abs((float)report["footDegrees"]-35f) < .02f &&
            (float)report["footDepthMeters"]["left"] > .085f * (float)report["height"] &&
            (float)report["footDepthMeters"]["right"] > .085f * (float)report["height"] &&
            (bool)report["seams"]["connected"] && (bool)report["seams"]["sideWalls"], "Rig report");
        Call("3davatar_export", new {prefab = path, author = "Fixture", target = "both"}, true);
        CheckPose(path, (float)report["height"], (float)inspection["joints"]["leftWrist"][1]);
        File.WriteAllText("rig-test.json", new JObject {["path"] = path, ["halfPath"] = halfPath, ["height"] = report["height"],
            ["wristY"] = inspection["joints"]["leftWrist"][1]}.ToString());
    }

    // Invoke in a separate Unity session, with the same disposable project.
    public static void Reload()
    {
        Verify(Application.isBatchMode, "Disposable batch project only");
        var saved = JObject.Parse(File.ReadAllText("rig-test.json"));
        string path = (string)saved["path"];
        Verify(path.StartsWith("Assets/2D2VRC/Generated/RigTest") && !path.Contains("..") && path.EndsWith("/RigTest.prefab"), "Invalid fixture");
        UnityEditor.SceneManagement.EditorSceneManager.NewScene(
            UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
        CheckPose(path, (float)saved["height"], (float)saved["wristY"]);
        CheckHalf((string)saved["halfPath"]);
        Debug.Log("[RigSmoke] Reopened prefab PASS");
    }

    // Validate a negative case on a private mesh copy, without changing assets.
    static void CheckWalls(Mesh source)
    {
        var check = Type.GetType("VccMcp.Editor.StandeeTools, VccMcp.Avatar.Editor", true)
            .GetMethod("HasSideWalls", BindingFlags.Static | BindingFlags.NonPublic);
        bool Closed(Mesh m) => (bool)check.Invoke(null, new object[] { m });
        Verify(Closed(source), "Incomplete side wall");
        var broken = Object.Instantiate(source);
        try
        {
            broken.SetTriangles(source.GetTriangles(1).Skip(3).ToArray(), 1);
            Verify(!Closed(broken), "Missing side triangle went undetected");
        }
        finally { Object.DestroyImmediate(broken); }
    }

    // The SDK proxy assets include single-frame poses. Exercise full cycles
    // separately, including both grip directions and all intermediate samples.
    internal static void CheckCycles(GameObject prefab, bool half = false)
    {
        Verify(Application.isBatchMode, "Disposable batch project only");
        var go = Object.Instantiate(prefab);
        var frame = new Mesh();
        try
        {
            var skin = go.GetComponentInChildren<SkinnedMeshRenderer>();
            var animator = go.GetComponent<Animator>();
            Vector3 P(Bone b) => animator.GetBoneTransform(b).position;
            var mesh = skin.sharedMesh;
            CheckWalls(mesh);
            var p = mesh.vertices;
            var weights = mesh.boneWeights;
            float h = mesh.bounds.size.y;
            var bones = skin.bones;
            int[] shoes = Enumerable.Range(0, weights.Length).Where(i =>
                bones[weights[i].boneIndex0].name.EndsWith("Foot", StringComparison.Ordinal)).ToArray();
            Verify(shoes.Length > 0, "Missing shoe vertices");
            var seen = new Dictionary<(Vector3, BoneWeight), int>();
            var pairs = new List<(int a, int b)>();
            // Exclude the duplicated rim corners and same-row caps.
            for (int i = 0; i < p.Length; ++i)
            {
                if (i % 8 >= 4) continue;
                var key = (p[i], weights[i]);
                if (seen.TryGetValue(key, out int other) && i / 8 != other / 8)
                    pairs.Add((i, other));
                else seen[key] = i;
            }
            Verify(pairs.Count >= 16, "Missing shared edges");
            var type = Type.GetType("VccMcp.Editor.StandeeMotion, VccMcp.Avatar.Editor", true);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var motion = Activator.CreateInstance(type, flags, null, new object[] { go }, null);
            var sample = type.GetMethod("Sample", flags);
            var raise = type.GetMethod("RaiseShoulder", flags);
            var poseType = sample.GetParameters()[0].ParameterType;
            var verts = new List<Vector3>(p.Length);
            float worst = 0;
            float hip = P(Bone.Hips).y;
            int count = 0;
            foreach (string test in new[] { "T", "ShoulderLeft", "ShoulderRight", "Walk", "Run", "Pickup", "PickupLeft", "Sit" })
            {
                bool left = test.EndsWith("Left");
                bool shoulder = test.StartsWith("Shoulder");
                object pose = Enum.Parse(poseType, shoulder ? "T" : left ? "Pickup" : test);
                float forward = 0, backward = 0, maxLift = 0;
                Vector3[] start = null;
                for (int i = 0; i <= 32; ++i)
                {
                    if (shoulder)
                    {
                        // Rotating the clavicle in the editor moves the shoulder
                        // pivot too. This is a separate case from a Humanoid T.
                        float angle = 90f * Mathf.Min(i, 32 - i) / 16;
                        raise.Invoke(motion, new object[] { left, angle });
                        var joint = animator.GetBoneTransform(left ? Bone.LeftShoulder : Bone.RightShoulder);
                        var expected = Quaternion.Euler(0, 0, left ? -angle : angle);
                        Verify(Quaternion.Angle(joint.localRotation, expected) < .1f, "Shoulder rotation");
                    }
                    else sample.Invoke(motion, new[] { pose, (object)(i / 32f), left });
                    skin.BakeMesh(frame);
                    frame.GetVertices(verts);
                    Verify(verts.Count == p.Length && frame.bounds.size.sqrMagnitude < 9 * h * h, test + " invalid geometry");
                    if (test == "Walk" || test == "Run")
                    {
                        float sole = float.PositiveInfinity;
                        foreach (int vertex in shoes) sole = Mathf.Min(sole, verts[vertex].y);
                        Verify(sole >= -.0001f, test + " shoe below ground");
                        if (test == "Walk") Verify(sole < .0001f, "Walking without a support foot");
                    }
                    foreach (var pair in pairs)
                        worst = Mathf.Max(worst, Vector3.Distance(verts[pair.a], verts[pair.b]));
                    if (i == 0) start = verts.ToArray();
                    if (half && (test == "Walk" || test == "Run"))
                        for (int j = 0; j < verts.Count; j++)
                            Verify((verts[j] - start[j]).sqrMagnitude < 1e-8f, "Half changed during " + test);
                    if (i == 32)
                        for (int j = 0; j < p.Length; ++j)
                            Verify((verts[j] - start[j]).sqrMagnitude < 1e-8f, "Cycle does not return to start");
                    var foot = P(Bone.RightFoot) - P(Bone.LeftFoot);
                    forward = Mathf.Max(forward, foot.z);
                    backward = Mathf.Min(backward, foot.z);
                    maxLift = Mathf.Max(maxLift, Mathf.Abs(foot.y));
                    if (i == 16 && test == "T")
                        foreach (bool right in new[] { false, true })
                        {
                            var span = P(right ? Bone.RightHand : Bone.LeftHand) - P(right ? Bone.RightUpperArm : Bone.LeftUpperArm);
                            Verify(Mathf.Abs(span.y) < .001f && Mathf.Abs(span.x) > .13f * h, "T-pose");
                        }
                    if (test.StartsWith("Pickup"))
                    {
                        bool held = (bool)type.GetProperty("Held", flags).GetValue(motion);
                        Verify(held == (i >= 9 && i <= 23), "Grip timing");
                        if (held)
                        {
                            var palm = (Vector3)type.GetProperty("Palm", flags).GetValue(motion);
                            var target = (Vector3)type.GetProperty("Target", flags).GetValue(motion);
                            float size = (float)type.GetProperty("PropSize", flags).GetValue(motion);
                            Verify(Mathf.Abs(Vector3.Distance(palm, target) - size * .5f) < .0001f &&
                                palm.z > .08f * h && (left ? palm.x < 0 : palm.x > 0), "Grip contact");
                        }
                    }
                    if (test == "Sit" && i == 16)
                    {
                        var thigh = P(Bone.LeftUpperLeg);
                        var knee = P(Bone.LeftLowerLeg);
                        float bend = Vector3.Angle(knee - thigh, P(Bone.LeftFoot) - knee);
                        Verify(bend > 65 && bend < 115 && hip - P(Bone.Hips).y > .13f * h, "Seated posture");
                    }
                    count++;
                }
                if (!half && (test == "Walk" || test == "Run"))
                    Verify(forward > .1f * h && backward < -.1f * h && maxLift > (test == "Walk" ? .035f : .10f) * h, "Stride");
            }
            Verify(worst < .0001f, "Detached joint");
            Debug.Log($"[RigSmoke] {prefab.name} T/shoulder/walk/run/left+right pickup/sit PASS {count} samples, {pairs.Count} seam pairs, max gap {1000*worst:F4} mm");
        }
        finally { Object.DestroyImmediate(frame); Object.DestroyImmediate(go); }
    }

    static void CheckHalf(string path)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        CheckCycles(prefab, true);
        RenderHalf(prefab);
        var go = Object.Instantiate(prefab);
        var graph = PlayableGraph.Create("Half locomotion");
        try
        {
            var animator = go.GetComponent<Animator>();
            var descriptor = go.GetComponent<VRCAvatarDescriptor>();
            var controller = (AnimatorController)descriptor.baseAnimationLayers.Single(l =>
                l.type == VRCAvatarDescriptor.AnimLayerType.Base).animatorController;
            var additive = descriptor.baseAnimationLayers.Single(l => l.type == VRCAvatarDescriptor.AnimLayerType.Additive);
            Verify(!additive.isDefault && additive.animatorController && additive.animatorController.animationClips.Length == 0 &&
                !descriptor.autoFootsteps && descriptor.specialAnimationLayers.All(l => l.isDefault) &&
                controller && controller.animationClips.Length == 2 && controller.animationClips.All(c => c.humanMotion) &&
                !controller.parameters.Any(p => p.name.StartsWith("Velocity")), "Half layers");
            foreach (var state in controller.layers[0].stateMachine.states)
            {
                var ik = state.state.behaviours.OfType<VRCAnimatorTrackingControl>().Single();
                const VRC.SDKBase.VRC_AnimatorTrackingControl.TrackingType tracking = VRC.SDKBase.VRC_AnimatorTrackingControl.TrackingType.Tracking;
                Verify(ik.trackingLeftHand == tracking && ik.trackingRightHand == tracking &&
                    ik.trackingHip == VRC.SDKBase.VRC_AnimatorTrackingControl.TrackingType.Animation, "Half pickup tracking");
            }
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "Half", animator);
            var play = AnimatorControllerPlayable.Create(graph, controller);
            output.SetSourcePlayable(play);
            graph.Play();
            Vector3 P(Bone b) => animator.GetBoneTransform(b).position;
            float Bend() => Vector3.Angle(P(Bone.LeftLowerLeg)-P(Bone.LeftUpperLeg), P(Bone.LeftFoot)-P(Bone.LeftLowerLeg));
            void Sample(bool seated, bool grounded, float upright, string expected)
            {
                play.SetBool("Seated", seated);
                play.SetBool("Grounded", grounded);
                play.SetFloat("Upright", upright);
                for (int i = 0; i < 24; i++) graph.Evaluate(1f / 60f);
                Debug.Log($"[Half] {expected} knee={Bend():F1} hip={P(Bone.Hips):F3} foot={P(Bone.LeftFoot):F3} hand={P(Bone.LeftHand):F3}");
                Verify(play.GetCurrentAnimatorStateInfo(0).IsName(expected), "Half transition to " + expected);
            }
            Sample(false, true, 1, "Stand");
            float hip = P(Bone.Hips).y;
            var foot = P(Bone.LeftFoot);
            Verify(Bend() < 25 && P(Bone.LeftHand).y < P(Bone.LeftUpperArm).y - .2f, "Half neutral stance");
            Sample(false, false, .4f, "Stand");
            Verify(Vector3.Distance(foot, P(Bone.LeftFoot)) < .0001f, "Unexpected jump motion");
            Sample(true, false, 1, "Sit");
            Verify(Bend() > 60 && Bend() < 120 && P(Bone.Hips).y < hip - .18f, "Half seated posture");
            Sample(false, true, 1, "Stand");
            Sample(false, true, .45f, "Sit");
            Sample(false, true, .6f, "Sit");
            Sample(false, true, 1, "Stand");
            Verify(Vector3.Distance(foot, P(Bone.LeftFoot)) < .0001f, "Half did not return to rest");
            Debug.Log("[Half] Controller PASS");
        }
        finally { graph.Destroy(); Object.DestroyImmediate(go); }
    }

    static void RenderHalf(GameObject prefab)
    {
        var type = Type.GetType("VccMcp.Editor.StandeePreview, VccMcp.Avatar.Editor", true);
        using var preview = (IDisposable)Activator.CreateInstance(type, new object[] { prefab });
        var render = type.GetMethod("Render", BindingFlags.Instance | BindingFlags.NonPublic);
        var poseType = render.GetParameters()[1].ParameterType;
        const int width = 408, height = 680;
        var image = new Texture2D(width * 3, height, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
        try
        {
            int i = 0;
            foreach (var (pose, angle) in new[] { ("Walk", 0f), ("Pickup", -42f), ("Sit", 51f) })
            {
                render.Invoke(preview, new object[] { target, Enum.Parse(poseType, pose), .5f, false, angle, 5f, 1.12f });
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), width * i++, 0);
                RenderTexture.active = previous;
            }
            File.WriteAllBytes("half-preview.png", image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(image);
        }
    }

    static void CheckPose(string path, float height, float wristY)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        CheckCycles(prefab);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        try
        {
            var animator = go.GetComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var renderer = go.GetComponentInChildren<SkinnedMeshRenderer>();
            var desc = go.GetComponent<VRCAvatarDescriptor>();
            Verify(animator.avatar && animator.avatar.isHuman && animator.avatar.isValid && renderer.sharedMesh &&
                renderer.sharedMaterials.All(m => m && m.mainTexture), "Missing rig asset");
            var builder = new VRC.SDK3A.Editor.VRCSdkControlPanelAvatarBuilder();
            var analyze = builder.GetType().GetMethod("AnalyzeIK", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Verify(analyze != null && (bool)analyze.Invoke(builder, new object[] {desc, animator}), "VRChat IK validation failed");
            Debug.Log("[RigSmoke] VRChat SDK AnalyzeIK PASS");
            Transform T(Bone bone) => animator.GetBoneTransform(bone);
            foreach (var bone in new[] {Bone.Neck, Bone.LeftShoulder, Bone.RightShoulder})
                Verify(T(bone).parent == T(Bone.Chest), "Chest hierarchy");
            foreach (var bone in new[] {Bone.LeftHand,Bone.RightHand,Bone.LeftFoot,Bone.RightFoot})
                Verify(T(bone) && T(bone).childCount == 0, "End bone missing or unexpected fingers");
            Verify(Mathf.Abs(T(Bone.LeftHand).position.y - height*wristY) < .001f, "Wrist placement");
            var controller = (AnimatorController)desc.baseAnimationLayers.Single(l =>
                l.type == VRCAvatarDescriptor.AnimLayerType.Additive).animatorController;
            Verify(desc.specialAnimationLayers.All(l => l.isDefault) && controller &&
                controller.animationClips.Length == 1 && controller.animationClips[0].isLooping, "Motion defaults");
            var idle = controller.animationClips[0];
            Verify(AnimationUtility.GetCurveBindings(idle).Length == 4 && idle.humanMotion, "Expected four muscle curves");
            var preview = new Texture2D(4*440, 2*800, TextureFormat.RGB24, false);
            var camera = new GameObject("RigPreview").AddComponent<Camera>();
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.82f,.86f,.91f);
            var target = RenderTexture.GetTemporary(440, 800, 24);
            camera.targetTexture = target;
            var previous = RenderTexture.active;
            void Render(int index, float angle, Vector3? at = null, float size = .91f)
            {
                var center = at ?? new Vector3(0,height*.5f,0);
                camera.orthographicSize = size;
                camera.transform.position = center + Quaternion.Euler(0,angle,0) * Vector3.forward * 3;
                camera.transform.LookAt(center);
                var bakedView = new Mesh();
                renderer.BakeMesh(bakedView);
                var display = new GameObject("BakedView");
                display.transform.SetParent(renderer.transform, false);
                display.AddComponent<MeshFilter>().sharedMesh = bakedView;
                display.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
                renderer.enabled = false;
                camera.Render();
                renderer.enabled = true;
                Object.DestroyImmediate(display);
                Object.DestroyImmediate(bakedView);
                RenderTexture.active = target;
                preview.ReadPixels(new Rect(0,0,440,800),440*(index%4),800*(1-index/4));
            }
            try
            {
                var proof = new Texture2D(1160, 444, TextureFormat.RGB24, false);
                try
                {
                    void Detail(int x, int width, Vector3 center, Vector3 direction, float size)
                    {
                        var detail = RenderTexture.GetTemporary(width, proof.height, 24);
                        try
                        {
                            camera.targetTexture = detail;
                            camera.orthographicSize = size;
                            camera.transform.position = center + direction * 3;
                            camera.transform.LookAt(center);
                            camera.Render();
                            RenderTexture.active = detail;
                            proof.ReadPixels(new Rect(0, 0, width, proof.height), x, 0);
                        }
                        finally
                        {
                            camera.targetTexture = target;
                            RenderTexture.active = previous;
                            RenderTexture.ReleaseTemporary(detail);
                        }
                    }
                    Detail(0, 802, Vector3.up * .892f, Vector3.forward, .206f);
                    Detail(802, 358, T(Bone.RightHand).position + Vector3.down*.043f, Vector3.right, .153f);
                    File.WriteAllBytes("hands-default.png", proof.EncodeToPNG());
                }
                finally { Object.DestroyImmediate(proof); }
                Render(0,0); Render(1,50); Render(2,90); Render(3,180);
                Render(4,90,T(Bone.RightHand).position + Vector3.down*.048f,.19f);
                var graph = PlayableGraph.Create("Rig retarget test");
                try
                {
                    graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    var output = AnimationPlayableOutput.Create(graph,"Motion",animator);
                    var mixer = AnimationLayerMixerPlayable.Create(graph,2);
                    output.SetSourcePlayable(mixer);
                    var sway = AnimatorControllerPlayable.Create(graph,controller);
                    graph.Connect(sway,0,mixer,1);
                    mixer.SetLayerAdditive(1,true);
                    graph.Play();
                    Vector3 neutralHand = default, neutralHip = default, neutralFoot = default;
                    void Motion(string action, float normalized, int index, float yaw)
                    {
                        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Proxies + "proxy_" + action + ".anim");
                        Verify(clip && clip.humanMotion,"Missing VRChat SDK humanoid clip " + action);
                        var main = AnimationClipPlayable.Create(graph,clip);
                        main.SetApplyFootIK(false);
                        main.SetTime(clip.length * normalized);
                        main.SetSpeed(0);
                        graph.Connect(main,0,mixer,0);
                        mixer.SetInputWeight(0,1);
                        mixer.SetInputWeight(1,0);
                        graph.Evaluate(0);
                        var hip = T(Bone.Hips).position;
                        var knee = T(Bone.LeftLowerLeg).position;
                        var ankle = T(Bone.LeftFoot).position;
                        var hand = T(Bone.RightHand).position;
                        var left = T(Bone.LeftHand).position;
                        var bend = Vector3.Angle(knee - hip,ankle - knee);
                        Debug.Log($"[RigSmoke] {action} hip={hip:F3} knee={knee:F3} foot={ankle:F3} knee bend={bend:F1} R={hand:F3} L={left:F3}");
                        var baked = new Mesh();
                        renderer.BakeMesh(baked);
                        Debug.Log($"[RigSmoke] mesh {baked.bounds.min:F3} .. {baked.bounds.max:F3}");
                        var center = renderer.transform.TransformPoint(baked.bounds.center);
                        if (index >= 0) Render(index,yaw,center,Mathf.Max(.87f,baked.bounds.size.y*.55f));
                        var bounds = baked.bounds;
                        Object.DestroyImmediate(baked);
                        Verify(Mathf.Abs(bounds.min.y) < .05f && bounds.max.y > 1.2f, "Feet or head out of place");
                        if (action == "stand_point")
                        {
                            Verify(hand.z - neutralHand.z > .20f && bounds.max.z > hand.z + .05f, "Hand or plate did not reach forward");
                        }
                        if (action == "sit")
                        {
                            Verify(bend > 60 && bend < 110 && neutralHip.y - hip.y > .25f && ankle.z - neutralFoot.z > .2f,
                                "Seated legs or hips did not bend");
                            Verify(bounds.max.y < 1.42f, "Mesh did not follow seated skeleton");
                        }
                        if (action == "tpose")
                            Verify(Mathf.Abs(hand.y - T(Bone.RightUpperArm).position.y) < .06f, "SDK T-pose");
                        if (index == -1)
                        {
                            Verify(Vector3.Distance(neutralHip, hip) < .001f && Vector3.Distance(neutralFoot,ankle) < .001f &&
                                Vector3.Distance(neutralHand,hand) < .001f, "Did not recover from seated pose");
                            Debug.Log("[RigSmoke] Return to standing PASS");
                        }
                        else if (action == "idle")
                        {
                            neutralHand = hand;
                            neutralHip = hip;
                            neutralFoot = ankle;
                            mixer.SetInputWeight(1,1);
                            sway.Play("Idle",0,.25f);
                            graph.Evaluate(0);
                            Debug.Log($"[RigSmoke] sway {T(Bone.LeftFoot).position:F4} knee {T(Bone.LeftLowerLeg).position:F4} hip {T(Bone.Hips).position:F4}");
                            var wristDelta = Vector3.Distance(hand,T(Bone.RightHand).position);
                            var footDelta = Vector3.Distance(ankle,T(Bone.LeftFoot).position);
                            Verify(wristDelta > .0001f && wristDelta < .003f && footDelta > .00003f && footDelta < .002f, "Sway amplitude");
                            Debug.Log($"[RigSmoke] idle sway, wrist {1000*wristDelta:F3} mm foot {1000*footDelta:F3} mm");
                            void WaitForState(string state)
                            {
                                for (int step=0; step<24; ++step) graph.Evaluate(1/60f);
                                Verify(sway.GetCurrentAnimatorStateInfo(0).IsName(state), "Expected " + state);
                            }
                            sway.SetBool("Seated",true);
                            WaitForState("Moving or seated");
                            Verify(Vector3.Distance(ankle,T(Bone.LeftFoot).position) < .002f, "Sitting idle suppression");
                            sway.SetBool("Seated",false);
                            WaitForState("Idle");
                            sway.SetFloat("VelocityMagnitude",.3f);
                            WaitForState("Moving or seated");
                            sway.SetFloat("VelocityMagnitude",0);
                            WaitForState("Idle");
                        }
                        graph.Disconnect(mixer,0);
                        main.Destroy();
                    }
                    Motion("idle",.25f,5,0);
                    Motion("tpose",0,-2,0);
                    Motion("walk_forward",0,-2,0);
                    Motion("run_forward",0,-2,0);
                    Motion("stand_point",.5f,6,60);
                    Motion("sit",.5f,7,65);
                    Motion("idle",.25f,-1,0);
                }
                finally {graph.Destroy();}
                File.WriteAllBytes("rig-preview.png",preview.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(camera.gameObject);
                Object.DestroyImmediate(preview);
            }
        }
        finally {Object.DestroyImmediate(go);}
        Debug.Log("[RigSmoke] PASS");
    }
}
