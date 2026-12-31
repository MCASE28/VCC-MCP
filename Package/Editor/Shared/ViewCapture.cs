using System;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace VccMcp.Editor
{
    internal sealed class ViewCapture
    {
        internal readonly object[] Content;

        internal ViewCapture(string view, string source, Texture2D pixels)
        {
            Content = new object[] {
                new { type = "text", text = JsonConvert.SerializeObject(new { view, source,
                    width = pixels.width, height = pixels.height }) },
                new { type = "image", mimeType = "image/png", data = Convert.ToBase64String(pixels.EncodeToPNG()) }
            };
        }

        // Unity 2022.3 does not expose these view textures publicly. Only read an existing
        // Unity render target, never the desktop, and use a labelled camera render if absent.
        static RenderTexture ViewTexture(bool scene)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            if (scene)
                return typeof(SceneView).GetField("m_SceneTargetTexture", flags)
                    ?.GetValue(SceneView.lastActiveSceneView) as RenderTexture;

            var type = typeof(EditorWindow).Assembly.GetType("UnityEditor.PlayModeView");
            var window = type?.GetMethod("GetMainPlayModeView", BindingFlags.Static | BindingFlags.NonPublic)
                ?.Invoke(null, null) as EditorWindow;
            if (!window || window.GetType().FullName != "UnityEditor.GameView") return null;
            return type.GetField("m_TargetTexture", flags)?.GetValue(window) as RenderTexture;
        }

        // Immediately after a reload even a visible view can still contain an
        // unpainted frame. Prefer a fresh camera render to an empty PNG.
        static bool IsBlack(Texture2D pixels)
        {
            var rgb = pixels.GetRawTextureData<byte>();
            for (int i = 0; i < rgb.Length; i++)
                if (rgb[i] != 0) return false;
            return true;
        }

        internal static ViewCapture Take(string view, int maxSize)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("Captures require a graphics device. Do not use -nographics.");
            bool scene = view == "scene";
            if (scene && !SceneView.lastActiveSceneView)
                throw new InvalidOperationException("Open a Scene view first.");
            // In batch mode a window can own a valid, never-painted black texture.
            var frame = Application.isBatchMode ? null : ViewTexture(scene);
            bool useFrame = frame && frame.IsCreated() && frame.width > 1 && frame.height > 1;
            var camera = scene ? SceneView.lastActiveSceneView.camera :
                Camera.allCameras.Where(c => !c.targetTexture && c.targetDisplay == 0)
                    .OrderByDescending(c => c.CompareTag("MainCamera")).ThenByDescending(c => c.depth).FirstOrDefault();
            if (!useFrame && !camera)
                throw new InvalidOperationException("No Game view frame or active display camera. Open Game view or start ClientSim.");
            int w = useFrame ? frame.width : camera.pixelWidth;
            int h = useFrame ? frame.height : camera.pixelHeight;
            if (w < 2 || h < 2) { w = 1280; h = 720; }
            float ratio = Mathf.Min(1f, (float)maxSize / Mathf.Max(w, h));
            w = Mathf.Max(1, Mathf.RoundToInt(w * ratio));
            h = Mathf.Max(1, Mathf.RoundToInt(h * ratio));

            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            GameObject copy = null;
            Texture2D pixels = null;
            try
            {
                pixels = new Texture2D(w, h, TextureFormat.RGB24, false);
                var rect = new Rect(0, 0, w, h);
                if (useFrame)
                {
                    Graphics.Blit(frame, target);
                    RenderTexture.active = target;
                    pixels.ReadPixels(rect, 0, 0, false);
                    if (camera && IsBlack(pixels)) useFrame = false;
                }
                if (!useFrame)
                {
                    RenderTexture.active = target;
                    GL.Clear(true, true, Color.black);
                    copy = new GameObject("VCC-MCP Capture") { hideFlags = HideFlags.HideAndDontSave };
                    copy.SetActive(false);
                    var render = copy.AddComponent<Camera>();
                    render.CopyFrom(camera);
                    render.rect = new Rect(0, 0, 1, 1);
                    render.transform.SetPositionAndRotation(camera.transform.position, camera.transform.rotation);
                    render.targetTexture = target;
                    render.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(rect, 0, 0, false);
                }
                return new ViewCapture(view, useFrame ? "view" : "camera", pixels);
            }
            finally
            {
                RenderTexture.active = previous;
                if (copy) Object.DestroyImmediate(copy);
                if (pixels) Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
