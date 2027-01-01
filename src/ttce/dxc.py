# SPDX-License-Identifier: AGPL-3.0-or-later
"""Install the matching SPIR-V enabled DXC beside the TexTransCore shaders."""
import hashlib
from pathlib import Path
import shutil
import subprocess
import sys
import tarfile
import zipfile

rid, directory = sys.argv[1:]
out = Path(directory)
dest = out / "bin"
repo = "https://github.com/microsoft/DirectXShaderCompiler"
tag = "v1.10.2611"
commit = "b6a4228f970e6900a4caaf54e8ba95bf0d22f939"


def download(name, filename, sha256):
    path = out / filename
    if not path.exists():
        part = path.with_suffix(".part")
        subprocess.run(["curl", "-fL", "--retry", "3", "-o", part,
                        f"{repo}/releases/download/{tag}/{name}"], check=True)
        part.replace(path)
    if hashlib.sha256(path.read_bytes()).hexdigest() != sha256:
        sys.exit(f"DXC checksum mismatch: {path}")
    return path


if rid == "linux-x64":
    archive = download("linux_dxc_2026_11_25.x86_x64.tar.gz", "dxc.tar.gz",
                       "71ee050836a94a9086dd8dfae37c7aa82e7bec55743f4601c3c38d6fb648f005")
    with tarfile.open(archive) as tar:
        for item in tar:
            name = Path(item.name).name
            if name in ("libdxcompiler.so", "LICENSE-LLVM.txt", "LICENSE-MS.txt"):
                (dest / (name if name.endswith(".so") else "DXC-" + name)).write_bytes(tar.extractfile(item).read())
elif rid.startswith("win-"):
    archive = download("dxc_2026_11_26.zip", "dxc.zip",
                       "c3a3a2ae487b80907671eb2b141749a875fe316f50de228d1bf20eb96374f113")
    with zipfile.ZipFile(archive) as z:
        paths = {p.replace("\\", "/"): p for p in z.namelist()}
        (dest / "dxcompiler.dll").write_bytes(z.read(paths[f"bin/{rid[4:]}/dxcompiler.dll"]))
        for name in ("LICENSE-LLVM.txt", "LICENSE-MS.txt"):
            (dest / ("DXC-" + name)).write_bytes(z.read(name))
else:
    # Microsoft does not distribute a native archive for macOS or Linux Arm64.
    source = out / "dxc-source"
    build = out / "dxc-build"
    if not source.exists():
        subprocess.run(["git", "clone", "--depth=1", "--branch", tag, repo, source], check=True)
    if subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=source, text=True).strip() != commit:
        sys.exit(f"Expected DXC {commit} at {source}")
    subprocess.run(["git", "submodule", "update", "--init", "--depth=1"], cwd=source, check=True)
    target = []
    if rid == "osx-x64":
        target = ["-DCMAKE_OSX_ARCHITECTURES=x86_64", "-DLLVM_HOST_TRIPLE=x86_64-apple-darwin"]
    subprocess.run(["cmake", "-S", source, "-B", build, "-G", "Ninja",
                    "-C", source / "cmake/caches/PredefinedParams.cmake", "-DCMAKE_BUILD_TYPE=Release",
                    "-DHLSL_INCLUDE_TESTS=OFF", "-DSPIRV_BUILD_TESTS=OFF",
                    "-DCMAKE_POLICY_VERSION_MINIMUM=3.5", *target], check=True)
    subprocess.run(["cmake", "--build", build, "--target", "dxcompiler", "--parallel", "3"], check=True)
    library = "libdxcompiler.dylib" if rid.startswith("osx-") else "libdxcompiler.so"
    shutil.copyfile(build / "lib" / library, dest / library)
    shutil.copyfile(source / "LICENSE.TXT", dest / "DXC-LICENSE.txt")
    for package in ("SPIRV-Headers", "SPIRV-Tools", "DirectX-Headers"):
        for notice in (source / "external" / package).glob("LICENSE*"):
            if notice.is_file():
                shutil.copyfile(notice, dest / f"DXC-{package}-{notice.name}.txt")
