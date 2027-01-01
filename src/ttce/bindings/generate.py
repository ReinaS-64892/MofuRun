# SPDX-License-Identifier: AGPL-3.0-or-later
"""Run upstream build.rs as a small standalone program without compiling Wgpu."""
from pathlib import Path
import shutil
import subprocess
import sys
import tomllib

here = Path(__file__).resolve().parent
root = here.parents[2]
upstream = root / "upstream/TTCE-Wgpu/ttce-wgpu-rust-core"
work = root / "obj/ttt/bindings"
crate = work / "generator"
(crate / "src").mkdir(parents=True, exist_ok=True)
(work / "TTCE-Wgpu").mkdir(exist_ok=True)
shutil.copyfile(upstream / "src/lib.rs", crate / "src/lib.rs")
shutil.copyfile(upstream / "build.rs", crate / "src/main.rs")
shutil.copyfile(here / "Cargo.toml", crate / "Cargo.toml")


# Cargo must prune the GPU dependencies and replace the root package. Allow
# those changes only in obj and verify every external package before building.
def packages(lock):
    with lock.open("rb") as stream:
        return {(p["name"], p["version"], p["source"], p.get("checksum"))
                for p in tomllib.load(stream)["package"] if "source" in p}


lock = here.parent / "Cargo.lock"
shutil.copyfile(lock, crate / "Cargo.lock")
subprocess.run(["cargo", "metadata", "--format-version", "1"], cwd=crate, stdout=subprocess.DEVNULL, check=True)
if not packages(crate / "Cargo.lock") <= packages(lock):
    sys.exit("TTCE bindings must use the same dependencies as the Rust core")
subprocess.run(["cargo", "run", "--locked", "--quiet", "--target-dir", work / "target"], cwd=crate, check=True)
