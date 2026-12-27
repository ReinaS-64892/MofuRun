#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
# Build a standalone Local Test scene, then delegate the bundle to Unilacrum.
set -euo pipefail
umask 077
ulimit -c 0
replace=false
if [[ ${1:-} == --replace ]]; then
    replace=true
    shift
fi
if (( $# < 3 )) || [[ $3 != *.vrca ]]; then
    echo "Usage: $0 [--replace] PROJECT INPUT.prefab|INPUT.ulac OUTPUT.vrca [BUILD_OPTIONS...]" >&2
    exit 2
fi
root=$(dirname "$(realpath -e -- "$0")")
Uni=${Uni:-$(dotnet msbuild -nologo "$root/MofuRun.csproj" -getProperty:Uni)}
export Uni
project=$(realpath -e -- "$1")
input=$(realpath -e -- "$2")
output=$3
shift 3
destination=$(dirname -- "$output")
notices=$output.licenses.txt
check_destination() {
    if "$replace"; then
        if [[ ! -f $output || ! -f $notices || -L $output || -L $notices ||
              $input -ef $output || $input -ef $notices ]]; then
            echo "Use --replace with an existing regular .vrca and .licenses.txt pair. Specify the physical files." >&2
            exit 1
        fi
    elif [[ -e $output || -L $output || -e $notices || -L $notices ]]; then
        echo "Choose a new output and license file or explicitly use --replace." >&2
        exit 1
    fi
}
check_destination
writer="$Uni/checks/LocalAvatar/Writer/Writer.csproj"
if [[ ! -x $root/bin/Release/net11.0/MofuRun || ! -f $writer ]]; then
    echo "Build MofuRun in Release and set Uni to the Unilacrum checkout." >&2
    exit 1
fi
artifacts="$root/obj/local-test"
dotnet build -c Release --artifacts-path "$artifacts" "$writer"
stage=$(mktemp -d "${TMPDIR:-/tmp}/mofurun-local.XXXXXXXX")
publish=
cleanup() {
    for name in "$stage"/scene.ulac{,.licenses.txt}; do
        if [[ -f $name ]]; then unlink -- "$name"; fi
    done
    rmdir -- "$stage"
    if [[ -n $publish ]]; then
        for name in "$publish"/avatar.tmp{,.licenses.txt} "$publish/previous.txt"; do
            if [[ -f $name ]]; then unlink -- "$name"; fi
        done
        rmdir -- "$publish"
    fi
}
trap cleanup EXIT
publish=$(mktemp -d -- "$destination/.mofurun.XXXXXXXX")
"$root/with-lavapipe.sh" "$root/bin/Release/net11.0/MofuRun" "$input" "$stage/scene.ulac" \
    --project "$project" --local-test "$@"
dotnet "$artifacts/bin/Writer/release/Writer.dll" --compiled "$stage/scene.ulac" \
    "$Uni/checks/LocalAvatar/local-test.json" "$publish/avatar.tmp"
# Stage on the destination filesystem so the client only sees complete bundles.
test -s "$publish/avatar.tmp"
test -s "$publish/avatar.tmp.licenses.txt"
exec {lock}<"$destination"
flock -x "$lock"
check_destination
if "$replace"; then
    ln -T -- "$notices" "$publish/previous.txt"
    mv -fT -- "$publish/avatar.tmp.licenses.txt" "$notices"
    if ! mv -fT -- "$publish/avatar.tmp" "$output"; then
        mv -fT -- "$publish/previous.txt" "$notices"
        exit 1
    fi
else
    ln -T -- "$publish/avatar.tmp.licenses.txt" "$notices"
    if ! ln -T -- "$publish/avatar.tmp" "$output"; then
        if [[ $publish/avatar.tmp.licenses.txt -ef $notices ]]; then unlink -- "$notices"; fi
        exit 1
    fi
fi
echo "Local Test file: $output"
