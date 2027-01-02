// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using MofuRun;
using Unilacrum;
using static MofuRun.PlaybackFields;
using static Unilacrum.ComponentValue;

internal static class LilToonUploadTests
{
    internal static void Verify(DirectoryInfo root,Action<bool,string> check)
    {
        var dir=root.CreateSubdirectory("lil-upload").FullName;
        var path=Path.Combine(dir,"lts.shader");
        File.WriteAllText(path,"""
            Shader "lilToon" {
                Properties {
                    _Fixed ("fixed", Float) = 1
                    _Missing ("missing", Float) = 1
                    _Animated ("animated", Float) = 1
                    _Different ("different", Float) = 1
                    _LightMinLimit ("protected", Float) = 0
                    [Gamma] _Gamma ("gamma", Range(0,1)) = 1
                    [HDR] _Glow ("glow", Color) = (1,1,1,1)
                    _Tint ("tint", Color) = (1,1,1,1)
                    _MainTex ("texture", 2D) = "white" {}
                }
            }
            """);
        string common=Path.Combine(dir,"lil_common_input.hlsl");
        string input=Path.Combine(dir,"lil_common_input_base.hlsl");
        string opt=Path.Combine(dir,"lil_common_input_opt.hlsl");
        File.WriteAllText(common,"#include \"lil_common_input_base.hlsl\"");
        File.WriteAllText(input,"""
            #ifndef LIL_INPUT_BASE_INCLUDED
            #define LIL_INPUT_BASE_INCLUDED
            float   _Fixed;
            float   _Missing;
            float   _Animated;
            float   _Different;
            float   _LightMinLimit;
            float   _Gamma;
            float4  _Glow;
            float4  _Tint;
            float4  _MainTex_ST;
            #endif
            """);
        var color=Mapping(("r",Text("0.5")),("g",Text("1")),("b",Text("0")),("a",Text("1")));
        var uv=Mapping(("m_Scale",Mapping(("x",Text("2")),("y",Text("3")))),
            ("m_Offset",Mapping(("x",Text("0")),("y",Text("1")))));
        ComponentValue Fields(bool first)=>Mapping(("m_SavedProperties",Mapping(
            ("m_Floats",Sequence(Mapping(("_Fixed",Text("2"))),Mapping(("_Animated",Text("1"))),
                Mapping((first?"_Missing":"_Other",Text("1"))),Mapping(("_LightMinLimit",Text("0"))),
                Mapping(("_Gamma",Text("0.5"))),Mapping(("_Different",Text(first?"0":"1"))))),
            ("m_Colors",Sequence(Mapping(("_Glow",color)),Mapping(("_Tint",color)))),
            ("m_TexEnvs",Sequence(Mapping(("_MainTex",uv)))))));
        var clip=new ObjectSnapshot("clip","AnimationClip",[Vec("curves","Curve",[
            Row("Curve",S("property","material._Animated")),Row("Curve",S("property","material._Tint.r"))])]);
        SceneBinding.OptimizeLilToonInputs(dir,[(path,Fields(true)),(path,Fields(false))],[clip]);
        string text=File.ReadAllText(opt);
        check(text.Contains("#define _Fixed (2)") && text.Contains("#define _Gamma (0.214") &&
            text.Contains("#define _Glow float4(0.5,1,0,1)") && text.Contains("#define _MainTex_ST float4(2,3,0,1)") &&
            File.ReadAllText(common).Contains("lil_common_input_opt.hlsl"),"Use upstream lilToon constants and color flags");
        foreach(var name in new[]{"_Animated","_Tint","_Missing","_Different","_LightMinLimit"})
            check(text.Contains(name+";"),"Keep variable lilToon input "+name);
        File.WriteAllText(Path.Combine(dir,"0.hlsl"),"""
            #include "lil_common_input.hlsl"
            #define UV(tex) tex##_ST
            float4 vert(float4 pos : POSITION) : SV_Position { return pos; }
            float4 frag() : SV_Target { return UV(_MainTex) * _Fixed; }
            """);
        NativeShaderCompiler.Compile(dir,1);
        check(!File.ReadAllText(Path.Combine(dir,"0.frag")).Contains("_MainTex_ST"),
            "Token-pasted texture transforms compile without a uniform binding");
        check(UnityEditor.AssetDatabase.GUIDToAssetPath("8ff7f7d9c86e1154fb3aac5a8a8681bb")!=input,
            "Do not retain staged headers across service builds");
    }
}
