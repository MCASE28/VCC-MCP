using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VccMcp.Editor
{
    // Keep only the rendered geometry. No avatar scripts, prefab edits or MA locks survive inspection.
    internal sealed class OutfitPreviewWindow : EditorWindow
    {
        readonly List<Mesh> owned = new List<Mesh>();
        Scene scene;
        Camera view;
        Bounds bounds;
        string label;
        float yaw, pitch, zoom = 1;
        Vector2 pan;

        internal static void Open(GameObject model, string outfit)
        {
            var window = GetWindow<OutfitPreviewWindow>("착장 미리보기");
            window.minSize = new Vector2(380, 400);
            window.Clear();
            try
            {
                window.Load(model);
                window.label = outfit;
                window.Show();
                window.Repaint();
            }
            catch { window.Clear(); throw; }
        }

        // Only called for an explicit preview request. No scene screenshot, disk file or model data.
        internal static ViewCapture Capture(GameObject model, string angle)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("착장 미리보기에는 그래픽 장치가 필요합니다.");
            var window = CreateInstance<OutfitPreviewWindow>();
            var previous = RenderTexture.active;
            RenderTexture target = null;
            Texture2D pixels = null;
            try
            {
                window.Load(model);
                window.yaw = angle switch
                {
                    "front" => 0, "side" => 90, "back" => 180,
                    _ => throw new ArgumentException("view는 front, side, back 중 하나를 선택하세요.")
                };
                target = RenderTexture.GetTemporary(720, 880, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
                window.Render(target);
                RenderTexture.active = target;
                pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                return new ViewCapture(angle, "wear-preview", pixels);
            }
            finally
            {
                RenderTexture.active = previous;
                if (pixels) DestroyImmediate(pixels);
                if (target) RenderTexture.ReleaseTemporary(target);
                DestroyImmediate(window);
            }
        }

        GameObject Temporary(string name, params Type[] types)
        {
            var go = EditorUtility.CreateGameObjectWithHideFlags(name, HideFlags.HideAndDontSave, types);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }

        void Load(GameObject model)
        {
            scene = EditorSceneManager.NewPreviewScene();
            bool any = false;
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r.forceRenderingOff) continue;
                Mesh mesh;
                var scale = Vector3.one;
                if (r is SkinnedMeshRenderer skin && skin.sharedMesh)
                {
                    mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                    owned.Add(mesh);
                    skin.BakeMesh(mesh);
                }
                else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter filter) && filter.sharedMesh)
                {
                    mesh = filter.sharedMesh;
                    scale = r.transform.lossyScale;
                }
                else continue;
                var frame = Temporary(r.name, typeof(MeshFilter), typeof(MeshRenderer));
                frame.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                frame.transform.localScale = scale;
                frame.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = frame.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = r.sharedMaterials;
                if (any) bounds.Encapsulate(renderer.bounds);
                else bounds = renderer.bounds;
                any = true;
            }
            if (!any || !(bounds.size.y > 0)) throw new InvalidOperationException("미리 볼 수 있는 메시가 없습니다.");
            view = Temporary("Preview", typeof(Camera)).GetComponent<Camera>();
            view.enabled = false;
            view.scene = scene;
            view.orthographic = true;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(.53f, .60f, .68f);
            view.nearClipPlane = .001f;
            view.farClipPlane = 6 * bounds.size.magnitude;
            var key = Temporary("Key", typeof(Light)).GetComponent<Light>();
            key.type = LightType.Directional;
            key.transform.rotation = Quaternion.Euler(32, 150, 0);
            key.intensity = .95f;
        }

        void Clear()
        {
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            scene = default;
            foreach (var mesh in owned) if (mesh) DestroyImmediate(mesh);
            owned.Clear();
            view = null;
        }

        void OnEnable() => EditorApplication.playModeStateChanged += ModeChanged;
        void ModeChanged(PlayModeStateChange state) { if (state == PlayModeStateChange.ExitingEditMode) Clear(); }
        void OnDisable()
        {
            EditorApplication.playModeStateChanged -= ModeChanged;
            Clear();
        }

        void Render(RenderTexture target)
        {
            view.aspect = target.width / (float)target.height;
            float span = Mathf.Max(bounds.size.y, Mathf.Max(bounds.size.x, bounds.size.z) / view.aspect);
            view.orthographicSize = .55f * span / zoom;
            var direction = Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
            view.transform.rotation = Quaternion.LookRotation(-direction);
            view.transform.position = bounds.center + direction * (bounds.size.magnitude * 2) +
                (view.transform.up * pan.y - view.transform.right * pan.x) * span;
            var active = RenderTexture.active;
            try { view.targetTexture = target; view.Render(); }
            finally { view.targetTexture = null; RenderTexture.active = active; }
        }

        void OnGUI()
        {
            if (!view)
            {
                EditorGUILayout.HelpBox("3D 뚜따 탭에서 착장 미리보기를 다시 누르세요.", MessageType.Info);
                return;
            }
            EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("정면")) { yaw = pitch = 0; }
                if (GUILayout.Button("측면")) { yaw = 90; pitch = 0; }
                if (GUILayout.Button("뒷면")) { yaw = 180; pitch = 0; }
                if (GUILayout.Button("초기화")) { yaw = pitch = 0; pan = default; zoom = 1; }
            }
            var rect = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            EditorGUILayout.LabelField("드래그로 회전 · 우클릭 드래그로 이동 · 휠로 확대", EditorStyles.centeredGreyMiniLabel);
            EditorGUILayout.LabelField("검사 시점의 기본 자세입니다. MA 빌드와 물리 동작은 Play Mode에서 확인하세요.", EditorStyles.wordWrappedMiniLabel);
            var e = Event.current;
            if (rect.Contains(e.mousePosition) && e.type == EventType.MouseDrag)
            {
                if (e.button == 0) { yaw += e.delta.x * .6f; pitch = Mathf.Clamp(pitch + e.delta.y * .5f, -70, 70); }
                else if (e.button == 1) pan += e.delta * (1.1f / (rect.height * zoom));
                e.Use();
                Repaint();
            }
            if (rect.Contains(e.mousePosition) && e.type == EventType.ScrollWheel)
            {
                zoom = Mathf.Clamp(zoom * Mathf.Exp(-e.delta.y * .05f), .7f, 6);
                e.Use();
                Repaint();
            }
            if (e.type != EventType.Repaint || rect.width < 2 || rect.height < 2) return;
            var rt = RenderTexture.GetTemporary(Mathf.RoundToInt(rect.width), Mathf.RoundToInt(rect.height), 24,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
            try { Render(rt); GUI.DrawTexture(rect, rt, ScaleMode.StretchToFill, false); }
            finally { RenderTexture.ReleaseTemporary(rt); }
        }
    }
}
