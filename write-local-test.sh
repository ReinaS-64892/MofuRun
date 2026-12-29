#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
# Build and stage a Local Test bundle with the in-process Unilacrum writer.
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
Uni=${Uni:-$(dotnet msbuild -nologo "$root/src/cli/MofuRun.csproj" -getProperty:Uni)}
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
if [[ ! -x $root/src/cli/bin/Release/net11.0/MofuRun || ! -f $Uni/checks/LocalAvatar/local-test.json ]]; then
    echo "Build MofuRun in Release and set Uni to the Unilacrum checkout." >&2
    exit 1
fi
ULAC_D3DCOMPILER=${ULAC_D3DCOMPILER:-$("$root/build-vkd3d.sh")}
export ULAC_D3DCOMPILER
publish=
cleanup() {
    if [[ -n $publish ]]; then
        for name in "$publish"/avatar.vrca{,.licenses.txt} "$publish/previous.txt"; do
            if [[ -f $name ]]; then unlink -- "$name"; fi
        done
        rmdir -- "$publish"
    fi
}
trap cleanup EXIT
publish=$(mktemp -d -- "$destination/.mofurun.XXXXXXXX")
"$root/with-lavapipe.sh" "$root/src/cli/bin/Release/net11.0/MofuRun" "$input" "$publish/avatar.vrca" \
    --project "$project" --local-test "$@"
# Stage on the destination filesystem so the client only sees complete bundles.
test -s "$publish/avatar.vrca"
test -s "$publish/avatar.vrca.licenses.txt"
exec {lock}<"$destination"
flock -x "$lock"
check_destination
if "$replace"; then
    ln -T -- "$notices" "$publish/previous.txt"
    mv -fT -- "$publish/avatar.vrca.licenses.txt" "$notices"
    if ! mv -fT -- "$publish/avatar.vrca" "$output"; then
        mv -fT -- "$publish/previous.txt" "$notices"
        exit 1
    fi
else
    ln -T -- "$publish/avatar.vrca.licenses.txt" "$notices"
    if ! ln -T -- "$publish/avatar.vrca" "$output"; then
        if [[ $publish/avatar.vrca.licenses.txt -ef $notices ]]; then unlink -- "$notices"; fi
        exit 1
    fi
fi
echo "Local Test file: $output"
