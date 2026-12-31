#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
# Exercise the published compiler and include setup without Unity or an avatar.
set -euo pipefail
cd "$(dirname "$0")/../.."
binary="$PWD/unityeditor-integration/Binary~/Linux-x86_64"
export VKD3D_DEBUG=err VKD3D_SHADER_DEBUG=err
compiler=${1:-"$binary/mofurun-shader"}
if [[ $# == 0 ]]; then cmp "$compiler" "$(./build-vkd3d.sh)"; fi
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

# Pass the vertex instance ID through tessellation control points.
{
    echo '// ULAC_TESSELLATION'
    echo '#define SHADER_API_D3D11 1'
    echo '#define SHADER_TARGET 50'
    echo '#include "HLSLSupport.cginc"'
    echo '#include "UnityShaderVariables.cginc"'
    echo '#include "UnityShaderUtilities.cginc"'
    echo '#define control vert'
    echo '#define pixel frag'
    echo '#define makeHull hull'
    echo '#define evaluatePatch domain'
    sed -n '/^float _Factor;/,/^ENDHLSL/{ /^ENDHLSL/!p; }' src/tests/Fixtures/Triangle.shader
} > "$work/71.hlsl"
(cd "$work" && "$compiler" 71)
for stage in vert frag hull domain; do
    test "$(head -c4 "$work/71.$stage.dxbc")" = DXBC
done
echo 'PASS vkd3d tessellation SV_InstanceID'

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

# Pass the vertex instance ID through a geometry shader and append again
# after a conditional helper call, as in instanced lilToon Fur.
{
    echo '// ULAC_GEOMETRY'
    cat "$work/0.hlsl"
    cat <<'HLSL'
#ifdef SHADER_STAGE_GEOMETRY
void emitVertex(inout TriangleStream<Varyings> stream, Varyings v) {
    stream.Append(v);
}
[maxvertexcount(3)]
void geom(triangle Varyings input[3], inout TriangleStream<Varyings> stream) {
    emitVertex(stream, input[0]);
    if (input[0].id)
        emitVertex(stream, input[1]);
    emitVertex(stream, input[2]);
    stream.RestartStrip();
}
#endif
HLSL
} > "$work/3.hlsl"
(cd "$work" && "$compiler" 3)
for stage in vert geom frag; do
    test "$(head -c4 "$work/3.$stage.dxbc")" = DXBC
done
echo 'PASS instanced geometry stream helpers'
