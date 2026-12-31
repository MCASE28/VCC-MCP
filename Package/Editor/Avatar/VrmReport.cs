using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace VccMcp.Editor
{
    internal static class VrmReport
    {
        // Read the JSON chunk only. Do not import or instantiate the selected asset.
        internal static object Read(string vrm)
        {
            string prefix = Enum.GetValues(typeof(VSeeFaceTools.Destination)).Cast<VSeeFaceTools.Destination>()
                .Select(t => VSeeFaceTools.Folder(t) + "/").FirstOrDefault(dir => vrm?.StartsWith(dir, StringComparison.Ordinal) == true);
            if (prefix == null) throw new ArgumentException("Select a generated VRM under Assets/VSeeFace, Assets/Warudo or Assets/VRMExports.");
            VSeeFaceTools.CheckPath(vrm, prefix, ".vrm");
            using var reader = new BinaryReader(File.OpenRead(vrm));
            long bytes = reader.BaseStream.Length;
            if (reader.ReadUInt32() != 0x46546C67 || reader.ReadUInt32() != 2 || reader.ReadUInt32() != bytes)
                throw new InvalidDataException("Invalid GLB header.");
            int length = reader.ReadInt32();
            if (length <= 0 || length > 32 * 1024 * 1024 || length % 4 != 0 ||
                reader.ReadUInt32() != 0x4E4F534A || bytes < 28 + length)
                throw new InvalidDataException("Invalid GLB JSON chunk.");
            var doc = JObject.Parse(Encoding.UTF8.GetString(reader.ReadBytes(length)));
            if (reader.ReadUInt32() != bytes - length - 28 || reader.ReadUInt32() != 0x004E4942)
                throw new InvalidDataException("Invalid GLB binary chunk.");
            var ext = doc["extensions"]?["VRM"];
            string spec = (string)ext?["specVersion"];
            if (spec == null || !spec.StartsWith("0.", StringComparison.Ordinal) ||
                ext["humanoid"]?["humanBones"] is not JArray bones || bones.Count == 0 ||
                doc["meshes"] is not JArray meshes || meshes.Count == 0)
                throw new InvalidDataException("Expected VRM 0.x with a humanoid and meshes.");

            var bound = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var group in ext["blendShapeMaster"]?["blendShapeGroups"] ?? new JArray())
            {
                string preset = (string)group["presetName"];
                foreach (var bind in group["binds"] ?? new JArray())
                {
                    int mesh = (int?)bind["mesh"] ?? -1, index = (int?)bind["index"] ?? -1;
                    if (mesh < 0 || mesh >= meshes.Count || index < 0 ||
                        !(meshes[mesh]["primitives"]?.Any(p => p["targets"] is JArray a && index < a.Count) ?? false))
                        throw new InvalidDataException("Invalid morph binding: " + preset);
                    if ((float?)bind["weight"] > 0 && !string.IsNullOrEmpty(preset)) bound.Add(preset);
                }
            }
            var expected = new[] { "A", "I", "U", "E", "O", "Blink", "Blink_L", "Blink_R" };
            var eyeBones = bones.Select(b => (string)b["bone"]).ToArray();
            var morphNames = meshes.SelectMany(m => (m["primitives"] ?? new JArray()).Prepend(m))
                .SelectMany(p => p["extras"]?["targetNames"]?.Values<string>() ?? Enumerable.Empty<string>())
                .Distinct().OrderBy(n => n).ToArray();
            return new { vrm, bytes, spec, morphs = morphNames.Length, meshes = meshes.Count, bones = bones.Count,
                title = (string)ext["meta"]?["title"], author = (string)ext["meta"]?["author"],
                boundPresets = bound.OrderBy(s => s).ToArray(), missingBindings = expected.Where(p => !bound.Contains(p)).ToArray(),
                eyeBones = eyeBones.Contains("leftEye") && eyeBones.Contains("rightEye"),
                springGroups = ext["secondaryAnimation"]?["boneGroups"]?.Count() ?? 0,
                scope = "GLB, VRM0 metadata and morph bindings only. Check tracking in VSeeFace or Warudo." };
        }
    }
}
