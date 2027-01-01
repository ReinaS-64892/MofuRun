#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
# Force a fresh libtool build without copying the entire checkout.
set -euo pipefail
cd "$(dirname "$0")/../.."
export Uni="${Uni:-$PWD/Unilacrum}"
sandbox=$(mktemp -d)
trap 'rm -rf -- "$sandbox"' EXIT
root="$sandbox/Programming Projects/MofuRun"
mkdir -p "$root"
cp build-vkd3d.sh check-build-deps.sh "$root/"
ln -s "$PWD/src" "$root/src"
compiler=$(TMPDIR="$root" "$root/build-vkd3d.sh")
[[ $compiler == "$root/obj/vkd3d/"*/mofurun-shader && -x $compiler ]]
bash src/tests/vkd3d.sh "$compiler"
