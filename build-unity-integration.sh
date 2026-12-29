#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
set -euo pipefail
cd "$(dirname "$0")"
export Uni="${Uni:-$(realpath external/Unilacrum)}"
tools="$Uni/checks/LocalAvatar"
out="$PWD/unityeditor-integration/Binary~/Linux-x86_64"
dotnet publish MofuRun.csproj -c Release --no-self-contained -o "$out" "$@"
mkdir -p "$out/checks/LocalAvatar/LilToon"
cp "$tools/local-test.json" "$out/checks/LocalAvatar/"
cp "$tools"/LilToon/{Compile.c,compile.sh,shader_cache.py} "$out/checks/LocalAvatar/LilToon/"
# Keep the standalone compiler external. Do not distribute the local path.
if [[ -n ${ULAC_D3DCOMPILER:-} ]]; then
    path=$(realpath -e -- "$ULAC_D3DCOMPILER")
    printf '%s\n' "$path" > "$out/ULAC_D3DCOMPILER.path"
fi
