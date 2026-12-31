"""Build the reproducible VPM archive, then refresh the repo listing."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import zipfile

root = Path(__file__).resolve().parents[1]
os.chdir(root)
parser = argparse.ArgumentParser()
mode = parser.add_mutually_exclusive_group()
mode.add_argument("--archive-only", action="store_true", help="Build without advertising an unpublished release")
mode.add_argument("--with-vrm", action="store_true", help="Also list the matching ZIP from build_vseeface.py")
args = parser.parse_args()
package = Path("Package")
manifest = json.loads((package / "package.json").read_text(encoding="utf-8"))
name, version = manifest["name"], manifest["version"]
repo = "https://github.com/MCASE28/VCC-MCP"
listing = "https://raw.githubusercontent.com/MCASE28/VCC-MCP/main/index.json"
dist = Path("dist")
dist.mkdir(exist_ok=True)
archive = dist / f"{name}-{version}.zip"
assert manifest["url"] == f"{repo}/releases/download/v{version}/{archive.name}"
files = {}
for path in package.rglob("*"):
    key = path.relative_to(package).as_posix()
    if path.is_dir():
        continue
    if key == "Samples~/Navi/sheet.png":
        files[key] = path.read_bytes()
        assert files[key].startswith(b"\x89PNG\r\n\x1a\n")
        continue
    if key not in {"package.json", "package.json.meta", "Editor.meta", "Runtime.meta"}:
        if not key.startswith(("Editor/", "Runtime/")) or path.suffix not in {".cs", ".meta", ".asset", ".asmdef"}:
            raise ValueError(f"Unexpected package file: {key}")
    if path.suffix != ".meta":
        assert Path(str(path) + ".meta").is_file(), path
    # Keep the ZIP identical across checkout line endings.
    files[key] = path.read_text(encoding="utf-8").encode("utf-8")
guids = [re.search(rb"(?m)^guid: ([a-f0-9]{32})", data).group(1)
         for key, data in files.items() if key.endswith(".meta")]
assert len(guids) == len(set(guids))
with zipfile.ZipFile(archive, "w") as z:
    for key, data in sorted(files.items()):
        info = zipfile.ZipInfo(key, (2025, 1, 1, 0, 0, 0))
        z.writestr(info, data, compress_type=zipfile.ZIP_DEFLATED, compresslevel=9)
digest = hashlib.sha256(archive.read_bytes()).hexdigest().upper()
if args.archive_only:
    print(archive, digest)
    raise SystemExit(0)
index = Path("index.json")
data = json.loads(index.read_text(encoding="utf-8")) if index.exists() else {
    "name": "VCC-MCP", "id": "io.github.mcase28.vcc-mcp.repo", "url": listing,
    "author": "MCASE28", "packages": {name: {"versions": {}}}
}
data["packages"][name]["versions"][version] = {**manifest, "zipSHA256": digest}
if args.with_vrm:
    module = dist / "vseeface.zip"
    with zipfile.ZipFile(module) as z:
        info = json.loads(z.read("package.json"))
        if info["name"] != name + ".vseeface" or info["version"] != version or \
                info.get("vpmDependencies", {}).get(name) != ">=" + version or \
                z.read("Editor/Bridge.cs").decode("utf-8") != (root / "VSeeFace/Bridge.cs").read_text("utf-8"):
            raise ValueError("Rebuild the matching VRM module with scripts/build_vseeface.py")
        if z.testzip() or "Third Party Notices.md" not in z.namelist():
            raise ValueError("Invalid VRM archive or missing third-party notices")
    module_digest = hashlib.sha256(module.read_bytes()).hexdigest().upper()
    data["packages"].setdefault(info["name"], {"versions": {}})["versions"][version] = {
        **info, "author": manifest["author"], "documentationUrl": manifest["documentationUrl"],
        "description": "VRChat 아바타를 VSeeFace와 Warudo용 VRM 0.x로 내보내는 선택 모듈입니다. UniVRM 0.131.2 (VRM 0.x)를 별도로 설치하세요.",
        "url": f"{repo}/releases/download/v{version}/{module.name}", "zipSHA256": module_digest
    }
    print(module, module_digest)
index.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
print(archive, digest)
