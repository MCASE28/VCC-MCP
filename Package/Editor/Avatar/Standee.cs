using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.Core;
using VRC.SDK3.Avatars.Components;
using Object = UnityEngine.Object;

namespace VccMcp.Editor
{
    internal enum StandeeMode { Half, Full, Flat }

    // Inputs are read from disk so source texture import settings never change.
    internal sealed class Standee : IDisposable
    {
        const int Padding = 8;
        const int MaxSize = 4096;
        readonly Texture2D front, back;
        readonly RectInt a, b;

        public Standee(string sheet, string frontPath, string backPath)
        {
            try
            {
                if (!string.IsNullOrEmpty(sheet))
                {
                    if (!string.IsNullOrEmpty(frontPath) || !string.IsNullOrEmpty(backPath))
                        throw new ArgumentException("Choose sheet OR front + back.");
                    front = Read(sheet);
                    back = front;
                    int split = front.width / 2;
                    a = BoundsOf(front, 0, split);
                    b = BoundsOf(back, split, back.width);
                    if (a.xMax == split || b.xMin == split)
                        throw new ArgumentException("Leave a transparent gap between the views.");
                }
                else
                {
                    front = Read(frontPath);
                    back = Read(backPath);
                    a = BoundsOf(front, 0, front.width);
                    b = BoundsOf(back, 0, back.width);
                }
                if (a.width + b.width + Padding * 4 > MaxSize || Math.Max(a.height, b.height) + 2 * Padding > MaxSize)
                    throw new ArgumentException("Trimmed atlas exceeds 4096 px including 8 px borders.");
            }
            catch { Dispose(); throw; }
        }

        static Texture2D Read(string path)
        {
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal)
                || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                || path.IndexOfAny(new[] { '\\', ':', '\0' }) >= 0
                || path.Split('/').Any(s => s == "." || s == ".." || s.TrimEnd() != s || s.Length == 0))
                throw new ArgumentException("Expected PNG path under Assets/.");
            string absolute = Application.dataPath;
            foreach (string part in path.Split('/').Skip(1))
            {
                absolute = Path.Combine(absolute, part);
                if ((File.GetAttributes(absolute) & FileAttributes.ReparsePoint) != 0)
                    throw new ArgumentException("Symlink inputs are unsupported.");
            }
            if (new FileInfo(absolute).Length > 32 * 1024 * 1024)
                throw new ArgumentException("PNG exceeds 32 MiB.");
            var data = File.ReadAllBytes(absolute);
            uint Size(int i) => ((uint)data[i] << 24) | ((uint)data[i+1] << 16) | ((uint)data[i+2] << 8) | data[i+3];
            if (data.Length < 33 || Size(0) != 0x89504e47 || Size(4) != 0x0d0a1a0a
                || Size(8) != 13 || Size(12) != 0x49484452 || Size(16) > MaxSize || Size(20) > MaxSize)
                throw new ArgumentException("Expected PNG up to 4096 x 4096.");
            var image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (image.LoadImage(data)) return image;
            Object.DestroyImmediate(image);
            throw new ArgumentException("Unable to decode PNG.");
        }

        static RectInt BoundsOf(Texture2D image, int left, int right)
        {
            var pixels = image.GetPixels32();
            int x0 = right, y0 = image.height, x1 = -1, y1 = -1;
            int clear = 0;
            for (int y = 0; y < image.height; y++)
            for (int x = left; x < right; x++)
            {
                if (pixels[y * image.width + x].a < 128) { clear++; continue; }
                x0 = Math.Min(x0, x);
                x1 = Math.Max(x1, x);
                y0 = Math.Min(y0, y);
                y1 = Math.Max(y1, y);
            }
            if (clear == 0 || x1 <= x0 || y1 <= y0)
                throw new ArgumentException("Both views need visible art and transparent background.");
            return new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        }

        internal StandeeLayout Layout() => new StandeeLayout(new StandeeMask(front, a, false));
        internal Rect CropUV => new Rect((float)a.x / front.width, (float)a.y / front.height,
            (float)a.width / front.width, (float)a.height / front.height);
        internal float Aspect => (float)a.width / a.height;

        public object Inspect()
        {
            int[] Describe(RectInt r) => new[] { r.x, r.y, r.width, r.height };
            return new { front = Describe(a), back = Describe(b), origin = "bottom-left, xywh",
                joints = Layout().Describe(), jointSpace = "trimmed front, bottom-left [0..1, 0..1], avatar left = image right",
                aspectMismatch = Mathf.Abs((float)a.width * b.height / (a.height * b.width) - 1) > .05f };
        }

        static void CheckOutput(string path)
        {
            if (!Directory.Exists(path)) return;
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Output directory cannot be a link.");
        }

        public string Build(string name, float height, float eye, StandeeMode mode, StandeeLayout pins, float thickness, float sway, bool rearHands,
            float handAngle, float footAngle = StandeeTools.DefaultFootAngle,
            float toeLengthRatio = StandeeTools.DefaultToeLengthRatio)
        {
            if (UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Close Prefab Mode before building an avatar.");
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Wait for an idle Unity editor in Edit mode.");
            if (string.IsNullOrWhiteSpace(name) || name.Length > 48 ||
                name.Any(c => !char.IsLetterOrDigit(c) && c != '-' && c != '_'))
                throw new ArgumentException("Use 1–48 letters, digits, _ or -.");
            if (!(height >= .5f && height <= 3 && eye >= .5f && eye <= .99f))
                throw new ArgumentException("Height must be 0.5–3 m, eye ratio 0.5–0.99.");
            var layout = mode == StandeeMode.Flat ? null : pins ?? Layout();
            if (layout != null)
            {
                layout.Validate();
                if (!(thickness >= .003f && thickness <= .04f && sway >= 0 && sway <= 1 &&
                      handAngle >= 0 && handAngle <= 90 && footAngle >= 0 && footAngle <= 90))
                    throw new ArgumentException("Expected 0.003–0.04 m thickness, 0–1 sway and 0–90 degree handAngle and footAngle.");
                if (!(toeLengthRatio >= 0 && toeLengthRatio <= StandeeTools.MaxToeLengthRatio))
                    throw new ArgumentException($"Expected toeLengthRatio between 0 and {StandeeTools.MaxToeLengthRatio}.");
                if (name == "Hips" || name == "StandeeBoard" || Array.IndexOf(HumanTrait.BoneName, name) >= 0)
                    throw new ArgumentException("Use a name different from a humanoid bone.");
            }
            const string parent = "Assets/2D2VRC/Generated";
            CheckOutput("Assets/2D2VRC");
            CheckOutput(parent);
            if (!AssetDatabase.IsValidFolder("Assets/2D2VRC")) AssetDatabase.CreateFolder("Assets", "2D2VRC");
            if (!AssetDatabase.IsValidFolder(parent)) AssetDatabase.CreateFolder("Assets/2D2VRC", "Generated");
            string folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(parent, name));
            if (string.IsNullOrEmpty(folder)) throw new IOException("Cannot create output folder.");
            var root = new GameObject(name);
            try
            {
                string png = folder + "/Views.png";
                var atlas = new Texture2D(a.width + b.width + Padding * 4,
                    Math.Max(a.height, b.height) + Padding * 2, TextureFormat.RGBA32, false);
                var mesh = layout == null ? new Mesh { name = "Standee" } : null;
                try
                {
                    atlas.SetPixels32(new Color32[atlas.width * atlas.height]);
                    var positions = new Vector3[8];
                    var uv = new Vector2[8];
                    void Face(Texture2D input, RectInt crop, int start, int x, float side)
                    {
                        atlas.SetPixels(x, Padding, crop.width, crop.height,
                            input.GetPixels(crop.x, crop.y, crop.width, crop.height));
                        if (!mesh) return;
                        float half = side * .5f * height * crop.width / crop.height;
                        // Looking from +Z towards the front, camera-right is world -X.
                        for (int j = 0; j < 4; j++)
                        {
                            int u = j / 2, v = j % 2;
                            positions[start+j] = new Vector3((1 - 2*u) * half, height * v, 0);
                            uv[start+j] = new Vector2((x + u * crop.width) / (float)atlas.width,
                                (Padding + v * crop.height) / (float)atlas.height);
                        }
                    }
                    Face(front, a, 0, Padding, 1);
                    Face(back, b, 4, a.width + Padding * 3, -1);
                    if (mesh)
                    {
                        mesh.vertices = positions;
                        mesh.uv = uv;
                        mesh.triangles = new[] {0,1,2, 2,1,3, 4,5,6, 6,5,7};
                        mesh.RecalculateNormals();
                        mesh.RecalculateBounds();
                    }
                    File.WriteAllBytes(png, atlas.EncodeToPNG());
                }
                finally { Object.DestroyImmediate(atlas); }
                if (mesh) AssetDatabase.CreateAsset(mesh, folder + "/Standee.asset");
                AssetDatabase.ImportAsset(png, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(png);
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.maxTextureSize = MaxSize;
                importer.mipmapEnabled = true;
                importer.mipMapsPreserveCoverage = true;
                importer.SaveAndReimport();
                var mat = new Material(Shader.Find("Unlit/Transparent Cutout"))
                    { mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(png) };
                AssetDatabase.CreateAsset(mat, folder + "/Standee.mat");
                if (layout == null)
                {
                    var panel = new GameObject("Panel");
                    panel.transform.SetParent(root.transform, false);
                    panel.AddComponent<MeshFilter>().sharedMesh = mesh;
                    panel.AddComponent<MeshRenderer>().sharedMaterial = mat;
                    root.AddComponent<Animator>();
                }
                else
                {
                    var rig = new StandeeRig(root, folder, layout, height, height * Aspect, mode);
                    float w = mat.mainTexture.width, h = mat.mainTexture.height;
                    Rect UV(RectInt r, int offset) => new Rect(offset / w, Padding / h, r.width / w, r.height / h);
                    var board = new StandeeBoard(layout, rig, new StandeeMask(front, a, false),
                        new StandeeMask(back, b, true), UV(a, Padding), UV(b, a.width + Padding * 3),
                        thickness, rearHands, handAngle, footAngle, toeLengthRatio * height);
                    board.Create(root, folder, mat);
                }
                var avatar = root.AddComponent<VRCAvatarDescriptor>();
                avatar.ViewPosition = new Vector3(0, height * eye, .04f);
                if (layout != null) StandeeRig.ConfigureMotion(avatar, folder, sway, mode);
                if (!root.GetComponent<PipelineManager>()) root.AddComponent<PipelineManager>();
                string prefab = folder + "/" + name + ".prefab";
                if (!PrefabUtility.SaveAsPrefabAsset(root, prefab)) throw new IOException("Prefab creation failed.");
                return prefab;
            }
            catch
            {
                AssetDatabase.DeleteAsset(folder);
                throw;
            }
            finally { Object.DestroyImmediate(root); }
        }

        public void Dispose()
        {
            if (back && back != front) Object.DestroyImmediate(back);
            if (front) Object.DestroyImmediate(front);
        }
    }
}
