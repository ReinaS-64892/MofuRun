// SPDX-License-Identifier: AGPL-3.0-or-later
Shader "Probe/TriPatch" {
Properties { _Factor ("Factor", Range(1,8)) = 2 }
SubShader { Pass {
HLSLPROGRAM
#pragma target 5.0
#pragma vertex control
#pragma hull makeHull
#pragma domain evaluatePatch
#pragma fragment pixel
#pragma require tesshw tessellation
float _Factor;
struct Point { float4 p: INTERNALTESSPOS; nointerpolation uint id : SV_InstanceID; };
struct Factors { float edge[3] : SV_TessFactor; float inside : SV_InsideTessFactor; };
Point control(float4 p:POSITION, uint id:SV_InstanceID) { Point o; o.p=p; o.id=id+5; return o; }
Factors factors(InputPatch<Point,3> patch) {
 Factors f;
 f.edge[0]=_Factor; f.edge[1]=_Factor; f.edge[2]=_Factor; f.inside=_Factor;
 return f;
}
[domain("tri")]
[partitioning("fractional_odd")]
[outputtopology("triangle_cw")]
[outputcontrolpoints(3)]
[patchconstantfunc("factors")]
Point makeHull(InputPatch<Point,3> input, uint i:SV_OutputControlPointID) { return input[i]; }
[domain("tri")]
float4 evaluatePatch(Factors f, const OutputPatch<Point,3> patch, float3 bary:SV_DomainLocation): SV_Position
{ return patch[0].id + bary.x*patch[0].p+bary.y*patch[1].p+bary.z*patch[2].p; }
float4 pixel():SV_Target { return 1; }
ENDHLSL
} } }
