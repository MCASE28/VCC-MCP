"""Build the optional embedded Unity package from a verified MIT source archive."""
import argparse
import hashlib
import io
import json
from pathlib import Path
import urllib.request
import uuid
import zipfile

ROOT = Path(__file__).resolve().parents[1]
REV = "3b3e25f40970c915c31f5af7e6d89bc68d59b5d8"
SHA = "8e57918849853638fc4954a42a71073ff128c7d78b7f54028a0adb4cf2d5db04"
URL = f"https://codeload.github.com/ouor/vrc-to-vrm/zip/{REV}"
NAME = "io.github.mcase28.vcc-mcp.vseeface"
CORE = ("LilToonToMToon", "Localization", "LocalizationTable", "PhysBoneToSpringBone",
        "ShapeNameHeuristics", "VrcAvatarAnalysis", "VrcToVrmConverter")


def adapt_converter(code):
    # Never allow the upstream replace-on-rerun flow, or save unrelated dirty assets.
    start = code.index("        const string MarkerFile")
    end = code.index('            EnsureFolder(folder + "/Materials");', start)
    code = code[:start] + '''        static bool PrepareOutputFolder(string folder, GameObject source, List<string> log)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(folder, @"^Assets/(VSeeFace|VRMExports|Warudo)/Avatar_[a-f0-9]{32}$") ||
                Directory.Exists(folder) || File.Exists(folder))
                throw new IOException("Expected a fresh VRM destination.");
            EnsureFolder(folder);
''' + code[end:]
    code = code.replace("AssetDatabase.SaveAssets();", """foreach (var guid in AssetDatabase.FindAssets("", new[] { folder }))
                    AssetDatabase.SaveAssetIfDirty(new GUID(guid));""")
    if any(s in code for s in ("MoveAssetToTrash", "DeleteAsset(", "SaveAssets()")):
        raise ValueError("Unexpected asset mutation in converter")
    return code


def build(data):
    if hashlib.sha256(data).hexdigest() != SHA:
        raise ValueError("Unexpected converter archive digest")
    version = json.loads((ROOT / "Package/package.json").read_text("utf-8"))["version"]
    manifest = dict(name=NAME, version=version, displayName="VCC-MCP VRM (VSeeFace + Warudo)", unity="2022.3",
                    vpmDependencies={"io.github.mcase28.vcc-mcp": ">=" + version,
                                     "com.vrchat.avatars": ">=3.10.4", "jp.lilxyzw.liltoon": ">=2.3.4"})
    files = {"package.json": json.dumps(manifest, indent=2),
             "Editor/Bridge.cs": (ROOT / "VSeeFace/Bridge.cs").read_text("utf-8")}
    with zipfile.ZipFile(io.BytesIO(data)) as upstream:
        def read(path):
            return upstream.read(f"vrc-to-vrm-{REV}/{path}").decode("utf-8-sig")
        files["Third Party Notices.md"] = f"https://github.com/ouor/vrc-to-vrm/tree/{REV}\n\n" + read("LICENSE")
        asm = json.loads(read("Editor/VrcToVrm.Editor.asmdef"))
        asm.update(name="VccMcp.VSeeFace.Editor", rootNamespace="VccMcp.Conversion",
                   defineConstraints=["UNITY_2022_3", "VCC_MCP_AVATAR", "!VCC_MCP_WORLD"],
                   versionDefines=json.loads((ROOT / "Package/Editor/Avatar/VccMcp.Avatar.Editor.asmdef").read_text())["versionDefines"])
        for dep, minimum, symbol in (("com.vrmc.univrm", "0.131.2", "VCC_MCP_VRM0"),
                                     ("com.vrmc.gltf", "0.131.2", "VCC_MCP_GLTF"),
                                     ("jp.lilxyzw.liltoon", "2.3.4", "VCC_MCP_LILTOON")):
            asm["versionDefines"].append(dict(name=dep, expression=minimum, define=symbol))
            asm["defineConstraints"].append(symbol)
        asm["references"].extend(["VccMcp.Avatar.Editor", "VRC.SDK3A"])
        files["Editor/VccMcp.VSeeFace.Editor.asmdef"] = json.dumps(asm, indent=2)
        for name in CORE:
            key = f"Editor/{name}.cs"
            code = read(key).replace("namespace VrcToVrm", "namespace VccMcp.Conversion")
            files[key] = adapt_converter(code) if name == "VrcToVrmConverter" else code
    for key in ["Editor", *files]:
        guid = uuid.uuid5(uuid.NAMESPACE_URL, NAME + "/" + key).hex
        files[key + ".meta"] = f"fileFormatVersion: 2\nguid: {guid}\n" + ("folderAsset: yes\n" if key == "Editor" else "")
    archive = ROOT / "dist/vseeface.zip"
    archive.parent.mkdir(exist_ok=True)
    with zipfile.ZipFile(archive, "w") as z:
        for key, content in sorted(files.items()):
            z.writestr(zipfile.ZipInfo(key), content.encode("utf-8"), compress_type=zipfile.ZIP_DEFLATED)
    print(archive, hashlib.sha256(archive.read_bytes()).hexdigest())


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--source", type=Path, help="Use a local copy of the pinned upstream ZIP")
    args = parser.parse_args()
    build(args.source.read_bytes() if args.source else urllib.request.urlopen(URL, timeout=45).read())
