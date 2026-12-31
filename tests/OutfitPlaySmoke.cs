using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using VRC.SDK3.Dynamics.PhysBone.Components;
using Object = UnityEngine.Object;

// Run after OutfitSmoke.Run. Omit -quit so the SDK can simulate PhysBones.
public static class OutfitPlaySmoke
{
    const string Key = "VccTest.OutfitPlay";
    const string Proxy = "Packages/com.vrchat.avatars/Samples/AV3 Demo Assets/Animation/ProxyAnim/proxy_";
    static readonly string[] Looks = { "01 Classical Dress", "02 Day dreaming", "03 Melty Phantasma", "04 Multi" };
    static readonly string[] Poses = { "idle", "walk_forward", "sit", "idle" };
    static readonly float[] Angles = { 0, 50, -35, 165 };
    static double start;
    static int step, frame;
    static PlayableGraph graph;
    static AnimationMixerPlayable[] mixers;
    static Transform[] avatars;
    static Camera camera;
    static Transform hem;
    static Quaternion from;
    static float turn;

    public static void Start() => Run(false);
    public static void StartWear() => Run(true);

    static void Run(bool includeWear)
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use a disposable test project.");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var paths = JObject.Parse(File.ReadAllText("outfit-test.json"));
        if (includeWear) paths["wear"] = JObject.Parse(File.ReadAllText("wear-test.json"))["prefab"];
        int i = 0;
        foreach (var path in paths.Properties())
        {
            var avatar = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>((string)path.Value));
            avatar.transform.position = Vector3.right * (1 - i) * 1.55f;
            avatar.name = Looks[i++];
            PrefabUtility.RecordPrefabInstancePropertyModifications(avatar.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(avatar);
        }
        var light = new GameObject("Key light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = .94f;
        light.transform.rotation = Quaternion.Euler(32, 150, 0);
        camera = new GameObject("Front").AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 1.26f;
        camera.transform.position = new Vector3(0, .68f, 5f);
        camera.transform.LookAt(Vector3.up * .68f);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.53f,.6f,.68f);
        var scenePath = AssetDatabase.GenerateUniqueAssetPath("Assets/Shinano-Outfits.unity");
        if (!EditorSceneManager.SaveScene(scene, scenePath)) throw new IOException(scenePath);
        Debug.Log("[OutfitPlay] Scene " + scenePath);
        SessionState.SetBool(Key, true);
        Init();
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Init()
    {
        if (!Application.isBatchMode || !SessionState.GetBool(Key, false)) return;
        start = EditorApplication.timeSinceStartup;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup - start > 110) throw new TimeoutException("Outfit play test");
            if (!Application.isPlaying || Time.frameCount < 15 || Time.frameCount == frame) return;
            frame = Time.frameCount;
            if (!graph.IsValid())
            {
                camera = GameObject.Find("Front").GetComponent<Camera>();
                camera.enabled = false;
                camera.orthographicSize = .78f;
                int count = GameObject.Find(Looks[3]) ? 4 : 3;
                avatars = Looks.Take(count).Select(name => GameObject.Find(name).transform).ToArray();
                graph = PlayableGraph.Create("OutfitPlay");
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                mixers = avatars.Select(t => {
                    var anim = t.GetComponent<Animator>();
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    int bones = t.GetComponentsInChildren<VRCPhysBone>().Length;
                    if (bones < 1 || !anim.isHuman) throw new Exception("No PhysBones or Humanoid");
                    Debug.Log($"[OutfitPlay] {t.name} PhysBones={bones}");
                    var mixer = AnimationMixerPlayable.Create(graph, Poses.Length);
                    AnimationPlayableOutput.Create(graph, t.name, anim).SetSourcePlayable(mixer);
                    return mixer;
                }).ToArray();
                hem = Chain("DressSkirt_06_2");
                from = hem.localRotation;
                graph.Play();
                Pose();
                return;
            }
            // PhysBones need a continuous transition so that colliders stay inside the skirt.
            float weight = step == 0 ? 1 : Mathf.SmoothStep(0, 1, (frame - mark) / 50f);
            foreach (var mixer in mixers)
            {
                if (step > 0) mixer.SetInputWeight(step - 1, 1 - weight);
                mixer.SetInputWeight(step, weight);
            }
            graph.Evaluate(0);
            turn = Mathf.Max(turn, Quaternion.Angle(hem.localRotation, from));
            if (Time.time < until || frame - mark < 110) return;
            foreach (var t in avatars)
            {
                var animator = t.GetComponent<Animator>();
                float y = animator.GetBoneTransform(HumanBodyBones.Hips).position.y - t.position.y;
                if (step == 2 ? y > .62f : y < .65f) throw new Exception($"Unexpected pose {step} {t.name} {y}");
                if (animator.GetBoneTransform(HumanBodyBones.LeftHand).position.y - t.position.y > 1f)
                    throw new Exception("Arm stuck in T pose " + t.name);
            }
            if (avatars.Length == 4)
            {
                var multi = avatars[3];
                var animator = multi.GetComponent<Animator>();
                var meshes = multi.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var shoe = meshes.First(s => s.name == "Sneakers");
                var hair = meshes.First(s => s.name == "hair");
                var body = meshes.First(s => s.name == "Body_base");
                if (!shoe.enabled || !shoe.bones.Contains(animator.GetBoneTransform(HumanBodyBones.LeftFoot)) ||
                    !hair.enabled || !hair.bones.Any(b => b && b.IsChildOf(animator.GetBoneTransform(HumanBodyBones.Head))) ||
                    meshes.Any(s => s.name == "Earrings" && s.enabled && s.gameObject.activeInHierarchy) ||
                    body.GetBlendShapeWeight(body.sharedMesh.GetBlendShapeIndex("Toe_heels")) != 0)
                    throw new Exception("Multi-slot attachment, hidden parts or foot pose changed");
                Debug.Log("[OutfitPlay] Multi PASS " + Poses[step]);
            }
            if (step == 2)
            {
                var front = new[] { Chain("DressSkirt_05_3"), Chain("DressSkirt_06_3"), Chain("DressSkirt_07_3") };
                var points = front.Select(t => avatars[0].InverseTransformPoint(t.position)).ToArray();
                if (points.Any(p => p.z < .20f) || points[0].x >= points[1].x || points[1].x >= points[2].x)
                    throw new Exception("Front skirt folded through the legs or crossed");
                Debug.Log("[OutfitPlay] Seated skirt " + string.Join(", ", points.Select(p => p.ToString("F3"))));
            }
            Capture();
            if (++step < Poses.Length) { Pose(); return; }
            if (turn < .2f) throw new Exception("Skirt PhysBone did not move");
            Debug.Log($"[OutfitPlay] PASS skirt delta {turn:F2} degrees");
            Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); Exit(1); }
    }

    static Transform Chain(string name) => avatars[0].GetComponentsInChildren<Transform>().First(t => t.name.Contains(name));

    static float until;
    static int mark;
    static void Pose()
    {
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Proxy + Poses[step] + ".anim");
        foreach (var mixer in mixers)
        {
            var motion = AnimationClipPlayable.Create(graph, clip);
            motion.SetApplyFootIK(false);
            motion.SetTime(clip.length * .23f);
            motion.SetSpeed(0);
            graph.Connect(motion, 0, mixer, step);
            mixer.SetInputWeight(step, step == 0 ? 1 : 0);
        }
        mark = frame;
        until = Time.time + 1.6f;
    }

    static void Capture()
    {
        const int w = 520, h = 720;
        var sheet = new Texture2D(w * avatars.Length, h, TextureFormat.RGB24, false);
        var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
        var prev = RenderTexture.active;
        try
        {
            camera.targetTexture = rt;
            for (int i = 0; i < avatars.Length; i++)
            {
                var center = avatars[i].position + Vector3.up * .69f;
                if (step == 2) center = avatars[i].GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Hips).position + new Vector3(0,.12f,.15f);
                camera.transform.position = center + Quaternion.Euler(-4, Angles[step], 0) * Vector3.forward * 3;
                camera.transform.LookAt(center);
                camera.Render();
                RenderTexture.active = rt;
                sheet.ReadPixels(new Rect(0,0,w,h), w*i,0);
            }
            sheet.Apply();
            File.WriteAllBytes("play-" + step + ".png", sheet.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = null;
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(sheet);
        }
    }

    static void Exit(int status)
    {
        EditorApplication.update -= Tick;
        SessionState.EraseBool(Key);
        if (graph.IsValid()) graph.Destroy();
        EditorApplication.Exit(status);
    }
}
