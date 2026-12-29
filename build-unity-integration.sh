#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
set -euo pipefail
cd "$(dirname "$0")"
if [[ ${1:-} == --with-ttce ]]; then
    shift
    ./build-ttce.sh
else
    ./fetch.sh
fi
./build-ufbx.sh
export Uni="${Uni:-$(realpath Unilacrum)}"
tools="$Uni/checks/LocalAvatar"
out="$PWD/unityeditor-integration/Binary~/Linux-x86_64"
compiler=$(./build-vkd3d.sh)
dotnet publish src/cli/MofuRun.csproj -c Release --no-self-contained -o "$out" "$@"
mkdir -p "$out/checks/LocalAvatar/LilToon"
cp "$tools/local-test.json" "$out/checks/LocalAvatar/"
cp "$tools"/LilToon/{Compile.c,compile.sh,shader_cache.py} "$out/checks/LocalAvatar/LilToon/"
# Keep the package relocatable, including when copied into Packages/.
cp "$compiler" "$out/checks/LocalAvatar/LilToon/d3dcompiler_47.dll"
mkdir -p "$out/licenses/vkd3d"
cp "$Uni/native/vkd3d"/{LICENSE,AUTHORS} "$out/licenses/vkd3d/"
git -C "$Uni/native/vkd3d" rev-parse HEAD > "$out/licenses/vkd3d/revision"
if [[ -f $out/ULAC_D3DCOMPILER.path ]]; then unlink "$out/ULAC_D3DCOMPILER.path"; fi

package="$PWD/unityeditor-integration"
target=/path/to/UnityProject/Packages/net.rs64.mofurun.unity
printf '\nUnity package ready. Choose one (replace /path/to/UnityProject):\n'
printf '  ln -sT %q %s\n  cp -aT %q %s\n' "$package" "$target" "$package" "$target"
