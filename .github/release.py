# SPDX-License-Identifier: AGPL-3.0-or-later
"""Create release ZIPs on each runner and index the exact tested files on Linux."""
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import zipfile

out = Path("artifacts")
out.mkdir(exist_ok=True)
package = Path("unityeditor-integration")
version = json.loads((package / "package.json").read_text())["version"]
if os.getenv("GITHUB_REF_TYPE") == "tag":
    tag = os.environ["GITHUB_REF_NAME"]
    if not re.fullmatch(r"v\d+\.\d+\.\d+(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?", tag):
        sys.exit("Expected vMAJOR.MINOR.PATCH[-PRERELEASE]")
    version = tag[1:]
revision = subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip()
metadata = dict(schema=1, version=version, commit=revision, serviceProtocol=1)
targets = ["linux-x64", "linux-arm64", "win-x64", "win-arm64", "osx-x64", "osx-arm64"]


def archive(name, root, files):
    with zipfile.ZipFile(out / name, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as dest:
        for path in sorted(files):
            if path.is_file():
                dest.write(path, path.relative_to(root))


if sys.argv[1] == "index":
    assets = []
    for rid in targets:
        path = out / f"MofuRun-{version}-{rid}.zip"
        with zipfile.ZipFile(path) as z:
            if json.loads(z.read("manifest.json")) != dict(metadata, rid=rid):
                sys.exit(f"Unexpected build in {path}")
        with path.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        assets.append(dict(rid=rid, file=path.name, size=path.stat().st_size, sha256=digest))
    (out / "manifest.json").write_text(json.dumps(dict(metadata, assets=assets), indent=2))
else:
    rid, root = sys.argv[1], Path(sys.argv[2])
    if rid not in targets:
        sys.exit("Unknown runtime")
    prefix, suffix = ("", "dll") if rid.startswith("win-") else ("lib", "dylib" if rid.startswith("osx-") else "so")
    required = [root / f"{prefix}ttce_wgpu_rust_core.{suffix}",
                root / "TexTransCore" / f"{prefix}dxcompiler.{suffix}",
                root / "licenses/TTCE-Rust.txt"]
    if os.getenv("MOFU_TTCE") == "false":
        if any(p.exists() for p in required):
            sys.exit("Unexpected native TTCE-Wgpu files in opt-out build")
    elif not all(p.is_file() and p.stat().st_size for p in required) or not any((root / "licenses").glob("DXC-*.txt")):
        sys.exit(f"Incomplete TTCE-Wgpu backend for {rid}")
    (root / "manifest.json").write_text(json.dumps(dict(metadata, rid=rid)))
    archive(f"MofuRun-{version}-{rid}.zip", root, root.rglob("*"))
    if rid == "linux-x64":
        paths = subprocess.check_output(["git", "ls-files", "-z", str(package)]).decode().split("\0")
        archive(f"MofuRun-UnityIntegration-{version}.zip", package,
                (Path(p) for p in paths if p and not any(part.endswith("~") for part in Path(p).parts)))
