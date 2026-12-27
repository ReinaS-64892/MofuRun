#!/usr/bin/env bash
# Optional local installation for Arch Linux hosts with Mesa's dependencies.
set -euo pipefail
cd "$(dirname "$0")"
out=$PWD/obj/lavapipe
mkdir -p "$out"
read -r hash url < <(pacman -Sp --print-format '%n %h %l' vulkan-swrast | awk '$1 == "vulkan-swrast" {print $2, $3}')
[[ $hash =~ ^[0-9a-f]{64}$ && $url == https://* ]] || exit 1
curl --fail --location --retry 3 --output "$out/driver.pkg.tar.zst" "$url"
echo "$hash  $out/driver.pkg.tar.zst" | sha256sum --check -
tar -xf "$out/driver.pkg.tar.zst" -C "$out" usr
# Use a full path in our local manifest so no system library path changes are needed.
python3 - "$out" <<'PY'
import json, pathlib, sys
root = pathlib.Path(sys.argv[1])
manifest = next((root / "usr/share/vulkan/icd.d").glob("lvp_icd*.json"))
data = json.loads(manifest.read_text())
data["ICD"]["library_path"] = str((root / "usr/lib/libvulkan_lvp.so").resolve(strict=True))
(root / "lvp_icd.json").write_text(json.dumps(data))
PY
./with-lavapipe.sh vulkaninfo --summary
