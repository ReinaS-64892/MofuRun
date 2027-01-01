#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
set -euo pipefail
tools=$1
suffix=${2:-}
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
printf '%s\n' 'float4 vert(float4 p : POSITION) : SV_POSITION { return p; }' > "$work/test.hlsl"
"$tools/glslang$suffix" -D -V -Os -S vert -e xlatMtlMain --source-entrypoint vert "$work/test.hlsl" -o "$work/test.spv"
"$tools/spirv-opt$suffix" --eliminate-dead-members "$work/test.spv" -o "$work/active.spv"
"$tools/spirv-cross$suffix" "$work/active.spv" --msl --msl-ios --msl-version 20100 > "$work/test.metal"
grep -q 'xlatMtlMain(' "$work/test.metal"
