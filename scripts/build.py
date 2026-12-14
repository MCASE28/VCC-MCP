"""Build the Win64 modeler and reproducible VPM archive, then refresh the repo listing."""
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import zipfile

root = Path(__file__).resolve().parents[1]
os.chdir(root)
package = Path("Package")
manifest = json.loads((package / "package.json").read_text(encoding="utf-8"))
name, version = manifest["name"], manifest["version"]
repo = "https://github.com/MCASE28/VCC-MCP"
listing = "https://raw.githubusercontent.com/MCASE28/VCC-MCP/main/index.json"
dist = Path("dist")
dist.mkdir(exist_ok=True)
archive = dist / f"{name}-{version}.zip"
assert manifest["url"] == f"{repo}/releases/download/v{version}/{archive.name}"
assert os.name == "nt", "Build on Windows x64"

env = os.environ.copy()
cargo_home = Path(os.environ.get("CARGO_HOME", Path.home() / ".cargo"))
env["CARGO_ENCODED_RUSTFLAGS"] = "\x1f".join(
    f"--remap-path-prefix={p}={target}" for p, target in
    [(cargo_home, "cargo"), (root, "source"), (Path.home(), "home")]
)
subprocess.run(["cargo", "build", "--release", "--locked", "--manifest-path", "vrc-3d/Cargo.toml"],
               env=env, check=True)
exe = Path("vrc-3d/target/release/vrc-3d.exe").read_bytes()
assert b"c:\\users\\" not in exe.lower(), "Binary contains a local build path"
tool = package / "Tools~"
tool.mkdir(exist_ok=True)
(tool / "vrc-3d.exe").write_bytes(exe)

# Carry dependency notices alongside the executable, including the Unicode data notice.
deps = subprocess.check_output(["cargo", "metadata", "--format-version", "1", "--locked",
                                "--manifest-path", "vrc-3d/Cargo.toml"], env=env)
notices = []
for dep in sorted(json.loads(deps)["packages"], key=lambda d: d["name"]):
    if not dep["source"]:
        continue
    folder = Path(dep["manifest_path"]).parent
    licenses = [p for p in folder.iterdir() if p.name.lower() in {
        "license-mit", "license-mit.md", "license-unicode", "license.md"}]
    assert licenses, dep["name"]
    notices.append(f'{dep["name"]} {dep["version"]}')
    notices.extend(p.read_text(encoding="utf-8") for p in sorted(licenses))

files = {}
for path in package.rglob("*"):
    key = path.relative_to(package).as_posix()
    if path.is_dir() or key.startswith("Tools~/"):
        continue
    assert path.suffix in {".cs", ".meta", ".asset", ".asmdef"} or key == "package.json", key
    if path.suffix != ".meta":
        assert Path(str(path) + ".meta").is_file(), path
    files[key] = path.read_bytes()
files["Tools~/vrc-3d.exe"] = exe
files["Tools~/ThirdPartyNotices.txt"] = "\n\n".join(notices).encode("utf-8")
guids = [re.search(rb"(?m)^guid: ([a-f0-9]{32})", data).group(1)
         for key, data in files.items() if key.endswith(".meta")]
assert len(guids) == len(set(guids))
with zipfile.ZipFile(archive, "w") as z:
    for key, data in sorted(files.items()):
        info = zipfile.ZipInfo(key, (2025, 1, 1, 0, 0, 0))
        z.writestr(info, data, compress_type=zipfile.ZIP_DEFLATED, compresslevel=9)
digest = hashlib.sha256(archive.read_bytes()).hexdigest().upper()
index = Path("index.json")
data = json.loads(index.read_text(encoding="utf-8")) if index.exists() else {
    "name": "VCC-MCP", "id": "io.github.mcase28.vcc-mcp.repo", "url": listing,
    "author": "MCASE28", "packages": {name: {"versions": {}}}
}
data["packages"][name]["versions"][version] = {**manifest, "zipSHA256": digest}
index.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(archive, digest)
