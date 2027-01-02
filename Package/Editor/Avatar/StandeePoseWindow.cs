using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Pose = VccMcp.Editor.StandeeMotion.Pose;

namespace VccMcp.Editor
{
    // Separate preview scene: no AnimationMode, scene overrides, or changes
    // to the user's current arm rotations, selection, and active avatar.
    internal sealed class StandeePreview : IDisposable
    {
        readonly Scene scene;
        readonly Camera camera;
        readonly GameObject marker;
        readonly Material material;
        readonly SkinnedMeshRenderer skin;
        readonly Mesh frame;
        internal StandeeMotion Motion { get; }
        internal int ShoulderSide { get; set; }
        internal bool FocusFeet { get; set; }

        public StandeePreview(GameObject asset)
        {
            if (!asset || !PrefabUtility.IsPartOfPrefabAsset(asset) || !StandeeTools.IsStandee(asset))
                throw new ArgumentException("관절형 등신대 프리팹을 선택하세요.");
            scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
                model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                model.transform.localScale = Vector3.one;
                model.SetActive(true);
                skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
                Motion = new StandeeMotion(model);
                skin.enabled = false;
                frame = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                frame.MarkDynamic();
                var display = Temporary("Pose", typeof(MeshFilter), typeof(MeshRenderer));
                display.transform.SetParent(skin.transform, false);
                display.GetComponent<MeshFilter>().sharedMesh = frame;
                display.GetComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
                camera = Temporary("Camera", typeof(Camera)).GetComponent<Camera>();
                camera.enabled = false;
                camera.scene = scene;
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.59f, .67f, .76f);
                camera.nearClipPlane = .01f;
                camera.farClipPlane = Motion.Height * 6;
                marker = Temporary("Grip", typeof(MeshFilter), typeof(MeshRenderer));
                marker.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                material = new Material(Shader.Find("Standard")) { color = new Color(1, .64f, .15f), hideFlags = HideFlags.HideAndDontSave };
                marker.GetComponent<MeshRenderer>().sharedMaterial = material;
                marker.transform.localScale = Vector3.one * Motion.PropSize;
                var light = Temporary("Key", typeof(Light)).GetComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.25f;
                light.transform.rotation = Quaternion.Euler(44, -145, 0);
                var fill = Temporary("Fill", typeof(Light)).GetComponent<Light>();
                fill.type = LightType.Directional;
                fill.intensity = .65f;
                fill.transform.rotation = Quaternion.Euler(15, 120, 0);
            }
            catch { Dispose(); throw; }
        }

        GameObject Temporary(string name, params Type[] types)
        {
            var go = EditorUtility.CreateGameObjectWithHideFlags(name, HideFlags.HideAndDontSave, types);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }

        internal void Render(RenderTexture output, Pose pose, float phase, bool left, float yaw, float pitch, float zoom)
        {
            if (pose == Pose.T && ShoulderSide != 0)
                Motion.RaiseShoulder(ShoulderSide < 0, 180 * Mathf.Min(phase, 1 - phase));
            else Motion.Sample(pose, phase, left);
            // Scrubbing can request multiple poses before the next player loop.
            // Deform now so SceneView culling and the previous frame cannot leak in.
            skin.BakeMesh(frame);
            marker.SetActive(pose == Pose.Pickup);
            if (pose == Pose.Pickup)
                marker.transform.SetPositionAndRotation(Motion.Target, Motion.PropRotation);
            float height = Motion.Height;
            float aspect = output.width / (float)output.height;
            float width = pose == Pose.T ? .53f : .4f;
            camera.aspect = aspect;
            camera.orthographicSize = height * Mathf.Max(.56f, width / aspect) / zoom;
            float focus = pose == Pose.Sit ? .39f : pose == Pose.T ? .78f : pose == Pose.Pickup ? .72f : .49f;
            Vector3 center = Vector3.up * (height * Mathf.Lerp(.49f, focus, Mathf.Clamp01(zoom - 1)));
            if (pose == Pose.Pickup) center += height * new Vector3(left ? -.04f : .04f, 0, .10f);
            if (pose == Pose.Sit) center += height * .046f * Vector3.forward;
            if (FocusFeet)
            {
                // Keep the feet in view when sitting, or crossing the legs at speed.
                bool moving = pose == Pose.Walk || pose == Pose.Run;
                center = Motion.FeetCenter;
                float halfWidth = Mathf.Max(height * (moving ? .275f : .17f),
                    height * (moving ? .22f : .11f) + Motion.FootDepth * .5f);
                camera.orthographicSize = Mathf.Max(height * (moving ? .23f : .15f), halfWidth / aspect) / zoom;
            }
            camera.transform.position = center + Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward * (3 * height);
            camera.transform.LookAt(center);
            var previous = RenderTexture.active;
            try { camera.targetTexture = output; camera.Render(); }
            finally { camera.targetTexture = null; RenderTexture.active = previous; }
        }

        public void Dispose()
        {
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            if (frame) Object.DestroyImmediate(frame);
            if (material) Object.DestroyImmediate(material);
        }
    }

    internal sealed class StandeePoseWindow : EditorWindow
    {
        [SerializeField] GameObject asset;
        [SerializeField] Pose pose;
        [SerializeField] int shoulder;
        [SerializeField] bool left, focusFeet;
        [SerializeField] float phase = .5f, yaw, pitch, zoom = 1;
        [NonSerialized] StandeePreview preview;
        [NonSerialized] bool playing;
        [NonSerialized] double tick;
        [NonSerialized] string error;

        [MenuItem("Tools/VCC-MCP/등신대 자세 테스트")]
        internal static void Open()
        {
            var window = GetWindow<StandeePoseWindow>("등신대 자세 테스트");
            window.minSize = new Vector2(380, 460);
            var selected = Resolve(Selection.activeGameObject);
            if (selected) window.SetAsset(selected);
            window.Show();
        }

        static GameObject Resolve(GameObject go)
        {
            if (!go) return null;
            var root = PrefabUtility.GetNearestPrefabInstanceRoot(go);
            var source = root ? PrefabUtility.GetCorrespondingObjectFromSource(root) : go.transform.root.gameObject;
            return source && PrefabUtility.IsPartOfPrefabAsset(source) && StandeeTools.IsStandee(source) ? source : null;
        }

        void SetAsset(GameObject next)
        {
            Clear();
            asset = Resolve(next);
            error = next && !asset ? "관절형 등신대 프리팹 또는 그 씬 인스턴스를 지정하세요." : null;
            Repaint();
        }

        void Clear()
        {
            playing = false;
            preview?.Dispose();
            preview = null;
        }

        void OnDisable() => Clear();

        void Update()
        {
            if (!playing) return;
            double now = EditorApplication.timeSinceStartup;
            phase = Mathf.Repeat(phase + (float)(now - tick) / StandeeMotion.Seconds[(int)pose], 1);
            tick = now;
            Repaint();
        }

        void OnGUI()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Clear();
                EditorGUILayout.HelpBox("재생 모드를 종료한 뒤 사용하세요.", MessageType.Info);
                return;
            }
            EditorGUI.BeginChangeCheck();
            var next = EditorGUILayout.ObjectField("프리팹", asset, typeof(GameObject), true) as GameObject;
            if (EditorGUI.EndChangeCheck()) SetAsset(next);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("선택한 등신대 불러오기")) SetAsset(Selection.activeGameObject);
                using (new EditorGUI.DisabledScope(!asset))
                    if (GUILayout.Button("다시 읽기")) SetAsset(asset);
            }
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Warning);
            if (!asset || error != null)
            {
                EditorGUILayout.HelpBox("프리팹 파일 또는 씬의 등신대를 끌어오세요. 저장된 프리팹을 별도 공간에서 검사합니다.", MessageType.Info);
                return;
            }
            bool half = asset.GetComponent<Animator>()?.avatar?.name == StandeeHalf.AvatarName;
            var mode = (Pose)GUILayout.Toolbar((int)pose, StandeeMotion.Names);
            if (mode != pose)
            {
                pose = mode;
                shoulder = 0;
                yaw = pose == Pose.T ? 0 : pose == Pose.Pickup ? (left ? 40 : -40) : 33;
                pitch = pose == Pose.Sit ? 14 : pose == Pose.T ? 0 : 6;
                phase = pose == Pose.Walk || pose == Pose.Run ? 0 : .5f;
                zoom = 1;
            }
            if (half && (pose == Pose.Walk || pose == Pose.Run))
                EditorGUILayout.HelpBox("Half는 보폭 없이 선 자세로 이동합니다. 제자리 검사에서는 그림이 멈춰 보입니다.", MessageType.Info);
            if (pose == Pose.T)
            {
                int side = GUILayout.Toolbar(shoulder, new[] { "양팔", "왼쪽 어깨만", "오른쪽 어깨만" });
                if (side != shoulder)
                {
                    shoulder = side;
                    phase = side == 0 ? .5f : .375f;
                }
            }
            if (pose == Pose.Pickup)
            {
                bool hand = GUILayout.Toolbar(left ? 1 : 0, new[] { "오른손", "왼손" }) == 1;
                if (hand != left) { left = hand; yaw = -yaw; }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(playing ? "정지" : "재생", GUILayout.Width(54)))
                {
                    playing = !playing;
                    tick = EditorApplication.timeSinceStartup;
                }
                EditorGUI.BeginChangeCheck();
                phase = GUILayout.HorizontalSlider(phase, 0, 1);
                if (EditorGUI.EndChangeCheck()) playing = false;
                GUILayout.Label(pose == Pose.T && shoulder != 0 ? $"{180 * Mathf.Min(phase, 1-phase):F1}°" :
                    phase.ToString("P0"), GUILayout.Width(50));
            }
            var rect = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            using (new EditorGUILayout.HorizontalScope())
            {
                bool feet = GUILayout.Toggle(focusFeet, "발 확대", GUI.skin.button);
                if (feet != focusFeet) { focusFeet = feet; zoom = 1; }
                if (GUILayout.Button("정면")) { yaw = 0; pitch = 0; }
                if (GUILayout.Button("사선")) { yaw = 45; pitch = 8; }
                if (GUILayout.Button("측면")) { yaw = 90; pitch = 0; }
            }
            yaw = EditorGUILayout.Slider("좌우 각도", yaw, -180, 180);
            pitch = EditorGUILayout.Slider("상하 각도", pitch, -40, 40);
            zoom = EditorGUILayout.Slider("확대", zoom, 1, 2.6f);
            EditorGUILayout.HelpBox("어깨·손목·골반·발목이 벌어지는지 확인하세요. 이 동작은 본 검사용이며 실제 집기와 착석은 VRChat에서 확인합니다.", MessageType.Info);
            if (Event.current.type != EventType.Repaint || rect.width < 2 || rect.height < 2) return;
            var target = RenderTexture.GetTemporary(Mathf.RoundToInt(rect.width), Mathf.RoundToInt(rect.height), 24,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
            try
            {
                preview ??= new StandeePreview(asset);
                preview.FocusFeet = focusFeet;
                preview.ShoulderSide = shoulder == 1 ? -1 : shoulder == 2 ? 1 : 0;
                preview.Render(target, pose, phase, left, yaw, pitch, zoom);
                GUI.DrawTexture(rect, target, ScaleMode.StretchToFill, false);
            }
            catch (Exception ex) { Clear(); error = ex.Message; }
            finally { RenderTexture.ReleaseTemporary(target); }
        }
    }
}
