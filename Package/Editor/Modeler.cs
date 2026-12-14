using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace VccMcp.Editor
{
    internal static class Modeler
    {
        internal static string Binary => Path.Combine(UnityEditor.PackageManager.PackageInfo
            .FindForAssembly(typeof(Modeler).Assembly).resolvedPath, "Tools~", "vrc-3d.exe");
        internal static bool Available => Application.platform == RuntimePlatform.WindowsEditor && File.Exists(Binary);
        internal const string Root = "Assets/VRC-3d";

        static void Run(string verb, string input, string output = null)
        {
            if (!Available) throw new InvalidOperationException("VRC-3d requires the Windows release package.");
            string Quote(string path) => "\"" + Path.GetFullPath(path) + "\"";
            var info = new ProcessStartInfo(Binary, verb + " " + Quote(input) + (output == null ? "" : " " + Quote(output))) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = output != null
            };
            using var proc = Process.Start(info);
            if (output == null) return;
            if (!proc.WaitForExit(15000))
            {
                proc.Kill();
                throw new TimeoutException("VRC-3d export timed out.");
            }
            if (proc.ExitCode != 0) throw new InvalidDataException(proc.StandardError.ReadToEnd());
        }

        internal static void Edit(string source) => Run("edit", source);

        internal static string Export(string source)
        {
            if (!source.EndsWith(".vrc3d.json", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Select a .vrc3d.json file.");
            string asset = source.Substring(0, source.Length - ".vrc3d.json".Length) + ".vrcmesh";
            string tmp = Path.Combine("Library", Guid.NewGuid().ToString("N") + ".vrcmesh");
            try
            {
                Run("export", source, tmp);
                File.Copy(tmp, asset, true);
                AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
                if (!AssetDatabase.LoadAssetAtPath<GameObject>(asset)) throw new IOException("Mesh import failed.");
                return asset;
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        internal static string Create(JObject a)
        {
            string name = (string)a["modelName"];
            if (!Regex.IsMatch(name, @"\A[a-zA-Z0-9_-]{1,64}\z") ||
                Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM\d|LPT\d)$", RegexOptions.IgnoreCase))
                throw new ArgumentException("Use letters A-Z, a-z, numbers, - or _ for modelName.");
            if (!AssetDatabase.IsValidFolder(Root)) AssetDatabase.CreateFolder("Assets", "VRC-3d");
            if ((File.GetAttributes(Root) & FileAttributes.ReparsePoint) != 0) throw new IOException("Use a local VRC-3d folder.");
            string source = Root + "/" + name + ".vrc3d.json";
            if (File.Exists(source) || File.Exists(Root + "/" + name + ".vrcmesh")) throw new IOException("Model already exists. Use a new modelName.");
            string json = JsonConvert.SerializeObject(new { name, parts = a["parts"], materials = a["materials"] }, Formatting.Indented);
            using (var file = new FileStream(source, FileMode.CreateNew))
            using (var writer = new StreamWriter(file)) writer.Write(json);
            try {
                string asset = Export(source);
                AssetDatabase.ImportAsset(source);
                return asset;
            }
            catch { File.Delete(source); throw; }
        }
    }
}
