#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
# Exercise the published compiler and include setup without Unity or an avatar.
set -euo pipefail
cd "$(dirname "$0")/../.."
binary="$PWD/unityeditor-integration/Binary~/Linux-x86_64"
export VKD3D_DEBUG=err VKD3D_SHADER_DEBUG=err
compiler="$binary/mofurun-shader"
cmp "$compiler" "$(./build-vkd3d.sh)"
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
mkdir "$work/Shaders"
cp -R unityeditor-integration/BuiltinShaders~/Shaders/CGIncludes "$work/Shaders/"
cat > "$work/0.hlsl" <<'HLSL'
#define SHADER_API_D3D11 1
#define SHADER_TARGET 50
#include "UnityShaderVariables.cginc"
struct Varyings {
    float4 pos : SV_Position;
    nointerpolation uint id : SV_InstanceID;
};
Varyings vert(float4 pos : POSITION, uint instance : SV_InstanceID) {
    Varyings result;
    result.pos = pos;
    result.id = instance + 7;
    return result;
}
float4 frag(Varyings input) : SV_Target {
    return float4(input.id, 0, 0, 1);
}
HLSL
(cd "$work" && "$compiler" 0)
grep -qx 'input POSITION 0' "$work/0.vert"
for stage in vert frag; do
    test "$(head -c4 "$work/0.$stage.dxbc")" = DXBC
done
echo 'PASS vkd3d SV_InstanceID'

# Unilacrum's authored pass aliases collide with the separate surface vert()
# declared by the same BRP include. Exercise both regular and stereo variants.
cat > "$work/1.hlsl" <<'HLSL'
#define UNITY_VERSION 600000
#define SHADER_API_D3D11 1
#define SHADER_TARGET 50
#define UNITY_PBS_USE_BRDF1 1
#define UNITY_PASS_FORWARDBASE 1
#include "HLSLSupport.cginc"
#include "UnityShaderVariables.cginc"
#include "UnityShaderUtilities.cginc"
#define vertParticleUnlit vert
#define fragParticleUnlit frag
#include "UnityCG.cginc"
#include "UnityStandardParticles.cginc"
HLSL
{ echo '#define STEREO_INSTANCING_ON 1'; cat "$work/1.hlsl"; } > "$work/2.hlsl"
for job in 1 2; do
    (cd "$work" && "$compiler" "$job")
    grep -qx 'input POSITION 0' "$work/$job.vert"
    grep -q '^texture _MainTex ' "$work/$job.frag"
    test -s "$work/$job.vert.dxbc"
    test -s "$work/$job.frag.dxbc"
done
echo 'PASS authored particle entry points'
