// SPDX-License-Identifier: AGPL-3.0-or-later
Shader "Example/Literal" {
Properties {}
SubShader {
Pass {
Tags {"LightMode"="ForwardBase"}
Name "SAMPLE_FIRST"
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
float4 vert(float4 p:POSITION):SV_Position{return p;}
float4 frag():SV_Target{return 1;}
ENDHLSL
}
Pass {
Tags {"LightMode"="ForwardAdd"}
Name "SAMPLE_SECOND"
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
void adjust(float n) {
 if ((2.0)==(2.0)) (2.0) += n;
}
float4 vert(float4 p:POSITION):SV_Position{return p;}
float4 frag():SV_Target{adjust(1.0);return 1;}
ENDHLSL
}
}
}
