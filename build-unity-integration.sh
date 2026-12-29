#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
set -euo pipefail
cd "$(dirname "$0")"
export Uni="${Uni:-$(realpath ../Unilacrum)}"
tools="$Uni/checks/LocalAvatar"
out="$PWD/unityeditor-integration/Binary~/Linux-x86_64"
dotnet publish MofuRun.csproj -c Release --no-self-contained -o "$out" "$@"
mkdir -p "$out/checks/LocalAvatar/LilToon"
cp "$tools/local-test.json" "$out/checks/LocalAvatar/"
cp "$tools"/LilToon/{Compile.c,compile.sh,shader_cache.py} "$out/checks/LocalAvatar/LilToon/"
# Optional, local absolute paths only. Do not distribute these machine settings.
for key in ULAC_D3DCOMPILER ULAC_BUILTIN_SHADERS; do
    if [[ -n ${!key:-} ]]; then
        path=$(realpath -e -- "${!key}")
        printf '%s\n' "$path" > "$out/$key.path"
    fi
done
