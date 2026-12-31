#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
set -euo pipefail
export LC_ALL=C
cd "$(dirname "$0")/.."

fail() { echo "$*" >&2; exit 1; }

if [[ ${GITHUB_REF_TYPE:-} == tag ]]; then
    version=${GITHUB_REF_NAME#v}
else
    version=$(jq -er .version unityeditor-integration/package.json)
fi

# Match RuntimeStore.Valid, including the length limit for installation paths.
number='(0|[1-9][0-9]*)'
pre='(0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)'
build='[0-9A-Za-z-]+'
semver="^$number[.]$number[.]$number(-$pre([.]$pre)*)?([+]$build([.]$build)*)?$"
[[ ${#version} -lt 100 && $version =~ $semver ]] || fail "Expected a SemVer version with optional v prefix, got $version"
if [[ $1 == version ]]; then
    echo "$version"
    exit 0
fi

targets=(linux-x64 linux-arm64 win-x64 win-arm64 osx-x64 osx-arm64)
out="$PWD/artifacts"
mkdir -p "$out"
revision=$(git rev-parse HEAD)
metadata=$(jq -n --arg version "$version" --arg commit "$revision" \
    '{schema:1, $version, $commit, serviceProtocol:1}')
unity="$out/MofuRun-UnityIntegration-$version.zip"

if [[ $1 == index || $1 == publish ]]; then
    assets='[]'
    files=()
    for rid in "${targets[@]}"; do
        file="MofuRun-$version-$rid.zip"
        path="$out/$file"
        unzip -p "$path" manifest.json | jq -es --argjson meta "$metadata" --arg rid "$rid" \
            '. == [($meta + {$rid})]' >/dev/null || fail "Unexpected build in $path"
        digest=$(sha256sum "$path")
        size=$(wc -c < "$path")
        assets=$(jq --arg rid "$rid" --arg file "$file" --arg sha256 "${digest%% *}" --argjson size "$size" \
            '. + [{$rid, $file, $size, $sha256}]' <<< "$assets")
        files+=("$path")
    done
    unzip -tq "$unity"
    jq --argjson assets "$assets" '. + {$assets}' <<< "$metadata" > "$out/manifest.json"
    if [[ $1 == publish ]]; then
        [[ ${GITHUB_EVENT_NAME:-} == push && ${GITHUB_REF_TYPE:-} == tag ]] || fail "Only tag pushes can publish"
        flags=(--verify-tag --generate-notes)
        if [[ ${version%%+*} == *-* ]]; then flags+=(--prerelease --latest=false); fi
        gh release create "$GITHUB_REF_NAME" "${flags[@]}" "${files[@]}" "$unity" "$out/manifest.json"
    fi
    exit 0
fi

rid=$1
root=$2
case "$rid" in
    win-x64|win-arm64) prefix=; suffix=dll ;;
    osx-x64|osx-arm64) prefix=lib; suffix=dylib ;;
    linux-x64|linux-arm64) prefix=lib; suffix=so ;;
    *) fail "Unknown runtime $rid" ;;
esac
shopt -s nullglob
licenses=("$root"/licenses/DXC-*.txt)
required=("$root/${prefix}ttce_wgpu_rust_core.$suffix" "$root/TexTransCore/${prefix}dxcompiler.$suffix"
          "$root/licenses/TTCE-Rust.txt" "${licenses[@]}")
for path in "${required[@]}"; do
    if [[ ${MOFU_TTCE:-true} == false ]]; then
        [[ ! -e $path ]] || fail "Unexpected TTCE-Wgpu file $path"
    else
        [[ -f $path && -s $path ]] || fail "Missing or empty $path"
    fi
done
[[ ${MOFU_TTCE:-true} == false || ${#licenses[@]} -gt 0 ]] || fail "Missing DXC license"

jq --arg rid "$rid" '. + {$rid}' <<< "$metadata" > "$root/manifest.json"
# Unity expects paths relative to the ZIP root, without directory entries.
archiver=bsdtar
if [[ $OSTYPE == darwin* ]]; then archiver=/usr/bin/tar; fi
(
    cd "$root"
    find . -type f -print0 | "$archiver" --format=zip -cf "$out/MofuRun-$version-$rid.zip" -s ',^\./,,' --null -T -
)
if [[ $rid == linux-x64 ]]; then
    git archive --format=zip -o "$unity" HEAD:unityeditor-integration -- . ':(exclude,glob)**/*~/**'
fi
