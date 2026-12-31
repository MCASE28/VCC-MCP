using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using nadena.dev.ndmf;
using nadena.dev.ndmf.platform;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using VRC.Core;
using Object = UnityEngine.Object;

// Only copy into a disposable project containing the privately imported test assets.
public static class OutfitSmoke
{
    const string Shinano = "Assets/Shinano/Prefab/Shinano.prefab";
    const string Dress = "Assets/Idosiki/ClassicalDress/Prefabs/White_Shirt/ClassicalDress_White_Navy.prefab";
    const string DD = "Assets/DD_shinano/sinanotora22.prefab";
    const string Melty = "Assets/久遠/Melty Phantasma/Prefab/Melty Phantasma_Shinano.prefab";
    static readonly string[] Cases = { Dress, DD, Melty };

    static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Run() => StandeeSmoke.RunChecks(Check, true);
    static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);
    static JObject Call(string action, object args, bool error = false) =>
        StandeeSmoke.Call("3davatar_outfit_" + action, args, error);

    static void Check()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var original = (GameObject)PrefabUtility.InstantiatePrefab(Load(Shinano));
        original.transform.position = Vector3.right * 2;
        original.GetComponent<PipelineManager>().blueprintId = "avtr_test";
        PrefabUtility.RecordPrefabInstancePropertyModifications(original.GetComponent<PipelineManager>());
        Require(EditorSceneManager.SaveScene(scene, AssetDatabase.GenerateUniqueAssetPath("Assets/Outfit-Test-Input.unity")), "Save input scene");
        var status = StandeeSmoke.Call("3davatar_status", new {})["outfit"];
        Require((bool)status["available"] && status["shinano"] == null && status["examples"] == null, "Unexpected outfit status");
        string[] Search(string term) => StandeeSmoke.Call("3davatar_status", new { prefabQuery = term })
            ["prefabs"]["paths"].Values<string>().ToArray();
        Require(Search("Shinano").First() == Shinano, "Expected exact prefab name first");
        var examples = new[] { "ClassicalDress", "sinanotora22", "Melty Phantasma_Shinano" }
            .SelectMany(term => Search(term).Where(p => Path.GetFileNameWithoutExtension(p).StartsWith(term, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        Require(examples.Length == 18 && Cases.All(examples.Contains), "Unexpected outfit list " + string.Join(", ", examples));
        var states = examples.Append(Shinano).ToDictionary(p => p, File.ReadAllBytes);
        foreach (string outfit in examples)
        {
            var check = Call("inspect", new { prefab = Shinano, outfit });
            Require(check["hidden"].Values<string>().Contains("Cloth_dress") && check["shrink"].Any(), "No preset for " + outfit);
            Require((bool)check["adjustSkirt"] == outfit.Contains("ClassicalDress"), "Wrong skirt preset " + outfit);
        }
        Debug.Log("[OutfitSmoke] Inspected " + examples.Length + " outfit prefabs");
        Preview(original);
        Call("apply", new { prefab = Shinano, outfit = Shinano }, true);
        Call("apply", new { prefab = Shinano, outfit = DD, hide = new[] { "Body_base" } }, true);
        Call("apply", new { prefab = Shinano, outfit = DD, shrink = new[] { "Unknown" } }, true);
        Call("apply", new { prefab = Shinano, outfit = DD, adjustSkirt = true }, true);
        Call("apply", new { prefab = Shinano, outfit = Dress, adjustSkirt = "false" }, true);
        var defaults = Call("inspect", new { prefab = Shinano, outfit = Dress, adjustSkirt = false });
        Require((bool)defaults["skirtAvailable"] && !(bool)defaults["adjustSkirt"], "Original physics option");
        Call("apply", new { prefab = Shinano, outfit = DD, hide = new[] { "Cloth_dress", "Cloth_dress" } }, true);
        Call("apply", new { prefab = Shinano, outfit = "Assets/../missing.prefab" }, true);
        Call("apply", new { prefab = Shinano, instanceId = original.GetInstanceID(), outfit = DD }, true);
        var keep = Call("inspect", new { prefab = Shinano, outfit = DD, hide = new string[0], shrink = new string[0] });
        Require(!keep["hidden"].Any() && !keep["shrink"].Any(), "Explicit empty selections must win");
        var saved = new JObject();
        foreach (var outfit in Cases)
        {
            object args = outfit == DD ? new { instanceId = original.GetInstanceID(), outfit } : new { prefab = Shinano, outfit };
            var plan = Call("inspect", args);
            Require((bool)plan["binding"]["added"] == (outfit == DD), "MA author setup");
            Require((int)plan["binding"]["bones"] > 10 && (string)plan["profile"] == "Humanoid" && (bool)plan["presetMatched"], "Rig mapping");
            Require(plan["hidden"].Values<string>().Contains("Cloth_boots") == (outfit == Melty), "Existing boots");
            Require(plan["hidden"].Values<string>().Contains("Cloth_tights") == (outfit == Melty), "Existing tights");
            var output = Call("apply", args);
            string path = (string)output["prefab"];
            saved[outfit] = path;
            var validation = Call("validate", new { prefab = path, outfit });
            Require(JToken.DeepEquals(validation, output["validation"]), "Reload mismatch");
            Require((bool)validation["skirtAdjusted"] == (outfit == Dress), "Unexpected skirt physics");
            Call("validate", new { prefab = path, outfit = outfit == DD ? Melty : DD }, true);
            Require(!scene.isDirty && scene.rootCount == 1 && original.transform.position == Vector3.right * 2 &&
                original.GetComponent<PipelineManager>().blueprintId == "avtr_test" &&
                original.transform.Find("Cloth_dress").GetComponent<SkinnedMeshRenderer>().enabled &&
                !original.transform.Find(Load(outfit).name), "Source scene changed");
            Call("apply", new { prefab = path, outfit }, true);
            Debug.Log("[OutfitSmoke] Saved " + path);
        }
        Require(states.All(k => File.ReadAllBytes(k.Key).SequenceEqual(k.Value)), "Source asset changed");
        File.WriteAllText("outfit-test.json", saved.ToString());
        Reload();
        Debug.Log("[OutfitSmoke] PASS");
    }

    static void Preview(GameObject original)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var type = Type.GetType("VccMcp.Editor.OutfitPanel, VccMcp.Avatar.Editor", true);
        var window = type.Assembly.GetType("VccMcp.Editor.OutfitPreviewWindow", true);
        var panel = Activator.CreateInstance(type, true);
        UnityEngine.SceneManagement.Scene previous = default;
        foreach (string path in Cases)
        {
            int revision = (int)StandeeSmoke.Call("3davatar_status", new {})["outfit"]["wear"]["panelRevision"];
            var report = StandeeSmoke.Call("3davatar_wear_plan", new { panelRevision = revision,
                instanceId = original.GetInstanceID(), slots = new[] { new { slot = 1, prefab = path } } });
            Require((bool)report["canApply"], "Panel inspection " + path + " " + report["conflicts"]);
            type.GetMethod("Preview", flags).Invoke(panel, null);
            Require(type.GetField("error", flags).GetValue(panel) == null && !previous.IsValid(),
                "Panel preview " + path + " " + type.GetField("error", flags).GetValue(panel));
            var instance = Resources.FindObjectsOfTypeAll(window).Single();
            previous = (UnityEngine.SceneManagement.Scene)window.GetField("scene", flags).GetValue(instance);
            Require(previous.IsValid() && EditorSceneManager.IsPreviewScene(previous) && previous.rootCount > 2, "Empty preview");
            Require(!original.scene.isDirty && original.scene.rootCount == 1, "Preview changed source scene");
        }
        ((EditorWindow)Resources.FindObjectsOfTypeAll(window).Single()).Close();
        Require(!previous.IsValid(), "Preview scene leaked");
        Debug.Log("[OutfitSmoke] Panel previews PASS");
    }

    public static void Reload()
    {
        Require(Application.isBatchMode, "Disposable batch project only");
        var paths = JObject.Parse(File.ReadAllText("outfit-test.json"));
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        foreach (var outfit in Cases)
        {
            var avatar = Object.Instantiate(Load((string)paths[outfit]));
            var child = avatar.transform.Find(Load(outfit).name);
            Require(child && string.IsNullOrEmpty(avatar.GetComponent<PipelineManager>().blueprintId), "Invalid prefab");
            var meshes = child.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh).ToArray();
            using var scope = new OverrideTemporaryDirectoryScope(null);
            var ctx = AvatarProcessor.ProcessAvatar(avatar, AmbientPlatform.DefaultPlatform);
            Require(ctx.Successful, "NDMF errors on " + outfit);
            var animator = avatar.GetComponent<Animator>();
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Require(hips && meshes.All(r => r && r.bones.Any(b => b && b.IsChildOf(hips))), "Detached mesh");
            Require(!avatar.transform.Find("Cloth_dress").GetComponent<SkinnedMeshRenderer>().enabled, "Dress visible");
            Debug.Log("[OutfitSmoke] NDMF PASS " + outfit + " meshes=" + meshes.Length);
            Render(avatar, animator, meshes, Array.IndexOf(Cases, outfit));
            Object.DestroyImmediate(avatar);
        }
    }

    static void Render(GameObject avatar, Animator animator, SkinnedMeshRenderer[] meshes, int index)
    {
        const string proxies = "Packages/com.vrchat.avatars/Samples/AV3 Demo Assets/Animation/ProxyAnim/proxy_";
        var camera = new GameObject("Camera").AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = .78f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.52f, .59f, .67f);
        camera.enabled = false;
        var light = new GameObject("Light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.15f;
        light.transform.rotation = Quaternion.Euler(35, 155, 0);
        const int w = 490, h = 700;
        var sheet = new Texture2D(w * 4, h, TextureFormat.RGB24, false);
        var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
        var prev = RenderTexture.active;
        var frames = new Dictionary<SkinnedMeshRenderer, MeshFilter>();
        var graph = PlayableGraph.Create("Outfit motion");
        try
        {
            camera.targetTexture = rt;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            // Camera.Render in one editor tick can otherwise show the preceding pose.
            foreach (var r in avatar.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled && r.sharedMesh))
            {
                var frame = new GameObject(r.name, typeof(MeshFilter), typeof(MeshRenderer));
                frame.GetComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
                var filter = frame.GetComponent<MeshFilter>();
                filter.sharedMesh = new Mesh();
                frames.Add(r, filter);
                r.forceRenderingOff = true;
            }
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "Motion", animator);
            graph.Play();
            var poses = new[] { "idle", "idle", "walk_forward", "sit" };
            var angles = new[] { 0f, 168f, 58f, -35f };
            var rest = new Vector3[meshes.Length];
            for (int i = 0; i < poses.Length; i++)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(proxies + poses[i] + ".anim");
                var motion = AnimationClipPlayable.Create(graph, clip);
                motion.SetApplyFootIK(false);
                motion.SetTime(clip.length * .23f);
                motion.SetSpeed(0);
                output.SetSourcePlayable(motion);
                graph.Evaluate(0);
                var center = Vector3.up * .69f;
                if (i == 3) center = animator.GetBoneTransform(HumanBodyBones.Hips).position + new Vector3(0,.12f,.15f);
                camera.transform.position = center + Quaternion.Euler(-4, angles[i], 0) * Vector3.forward * 3;
                camera.transform.LookAt(center);
                foreach (var pair in frames)
                {
                    var t = pair.Key.transform;
                    pair.Value.transform.SetPositionAndRotation(t.position, t.rotation);
                    pair.Key.BakeMesh(pair.Value.sharedMesh);
                }
                for (int j = 0; j < meshes.Length; j++)
                {
                    var mesh = meshes[j];
                    var bounds = frames[mesh].sharedMesh.bounds;
                    var point = frames[mesh].transform.TransformPoint(bounds.center);
                    Require(bounds.size.sqrMagnitude > 0 && point.magnitude < 3, "Invalid skin on " + mesh.name + " " + point);
                    if (i == 0) rest[j] = point;
                    if (i == 3) Require(Vector3.Distance(rest[j], point) > .005f, "Static in seated pose " + mesh.name);
                }
                camera.Render();
                RenderTexture.active = rt;
                sheet.ReadPixels(new Rect(0, 0, w, h), w * i, 0);
            }
            sheet.Apply();
            File.WriteAllBytes("outfit-" + index + ".png", sheet.EncodeToPNG());
        }
        finally
        {
            graph.Destroy();
            camera.targetTexture = null;
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(sheet);
            foreach (var frame in frames.Values)
            {
                Object.DestroyImmediate(frame.sharedMesh);
                Object.DestroyImmediate(frame.gameObject);
            }
            Object.DestroyImmediate(light.gameObject);
            Object.DestroyImmediate(camera.gameObject);
        }
    }
}
