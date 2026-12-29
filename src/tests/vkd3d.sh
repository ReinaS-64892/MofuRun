#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
# Exercise the published compiler and include setup without Unity or an avatar.
set -euo pipefail
cd "$(dirname "$0")/../.."
binary="$PWD/unityeditor-integration/Binary~/Linux-x86_64"
export ULAC_BUILTIN_SHADERS="$PWD/unityeditor-integration/BuiltinShaders~"
ULAC_D3DCOMPILER="$binary/checks/LocalAvatar/LilToon/d3dcompiler_47.dll"
export ULAC_D3DCOMPILER ULAC_SHADER_CACHE=0 VKD3D_DEBUG=err VKD3D_SHADER_DEBUG=err
cmp "$ULAC_D3DCOMPILER" "$(./build-vkd3d.sh)"
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
touch "$work/liltoon-license.txt"
cat > "$work/0.hlsl" <<'HLSL'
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
bash "$binary/checks/LocalAvatar/LilToon/compile.sh" "$work" 1
grep -qx 'input POSITION 0' "$work/0.vert"
for stage in vert frag; do
    test "$(head -c4 "$work/0.$stage.dxbc")" = DXBC
done
echo 'PASS vkd3d SV_InstanceID'
