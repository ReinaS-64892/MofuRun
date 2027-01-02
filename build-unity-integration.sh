#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
set -euo pipefail
cd "$(dirname "$0")"
if [[ ${1:-} == --check-deps ]]; then exec bash ./check-build-deps.sh unity; fi
if [[ ${1:-} == --without-ttce ]]; then
    shift
    export MOFU_TTCE=false
else
    if [[ ${1:-} == --with-ttce ]]; then shift; fi
    export MOFU_TTCE=true
fi
source ./check-build-deps.sh unity --advisory
if [[ $MOFU_TTCE == true ]]; then ./build-ttce.sh; else ./fetch.sh; fi
./build-ufbx.sh
./build-openexr.sh
export Uni="${Uni:-$(realpath Unilacrum)}"
tools="$Uni/checks/LocalAvatar"
out="$PWD/unityeditor-integration/Binary~/Linux-x86_64"
compiler=$(MOFU_DEPS_CHECKED=1 ./build-vkd3d.sh)
metal=$(bash "$Uni/native/metal/build.sh")
dotnet publish src/cli/MofuRun.csproj -c Release --no-self-contained -o "$out" "$@"
# dotnet publish does not prune a previous publication in the same folder.
if [[ $MOFU_TTCE == false ]]; then
    for file in "$out/libttce_wgpu_rust_core.so" "$out/TexTransCore/libdxcompiler.so" \
        "$out/licenses/TTCE-Rust.txt" "$out/licenses"/DXC-*.txt; do
        if [[ -f $file ]]; then unlink "$file"; fi
    done
fi
mkdir -p "$out/checks/LocalAvatar"
cp "$tools/local-test.json" "$out/checks/LocalAvatar/"
install -m755 "$compiler" "$out/mofurun-shader"
mkdir -p "$out/metal"
cp -R "$metal/." "$out/metal/"
# Remove only files produced by older Windows compiler builds.
for name in Compile.c compile.sh shader_cache.py d3dcompiler_47.dll; do
    old="$out/checks/LocalAvatar/LilToon/$name"
    if [[ -f $old ]]; then unlink "$old"; fi
done
mkdir -p "$out/licenses/vkd3d"
cp "$Uni/native/vkd3d"/{LICENSE,AUTHORS} "$out/licenses/vkd3d/"
git -C "$Uni/native/vkd3d" rev-parse HEAD > "$out/licenses/vkd3d/revision"
if [[ -f $out/ULAC_D3DCOMPILER.path ]]; then unlink "$out/ULAC_D3DCOMPILER.path"; fi

python3 -c 'import uuid; print(uuid.uuid4().hex)' > "$out/build-id"
package="$PWD/unityeditor-integration"
target=/path/to/UnityProject/Packages/net.rs64.mofurun.unity
printf '\nUnity package ready. Choose one (replace /path/to/UnityProject):\n'
printf '  ln -sT %q %s\n  cp -aT %q %s\n' "$package" "$target" "$package" "$target"
