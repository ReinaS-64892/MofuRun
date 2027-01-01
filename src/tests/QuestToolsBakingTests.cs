// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

internal static class QuestToolsBakingTests
{
    static Texture2D Map(params Color32[] colors)
    {
        var map = new Texture2D(colors.Length,1,TextureFormat.RGBA32,false,true);
        map.SetPixels32(colors);
        map.filterMode = FilterMode.Point;
        return map;
    }

    internal static void Verify(Action<bool,string> check)
    {
        Material Pass(string name) => new(Shader.Find("Hidden/VRCQuestTools/"+name));
        var output = new RenderTexture(1,1,0,GraphicsFormat.R8G8B8A8_UNorm);
        // Unity 6000.0.67f1, Linear, Vulkan, VRCQuestTools 3.0.4. Allow one byte step for rounding.
        static bool Near(Color32 p,Color32 expected) =>
            Math.Abs(p.r-expected.r)<=1 && Math.Abs(p.g-expected.g)<=1 &&
                Math.Abs(p.b-expected.b)<=1 && Math.Abs(p.a-expected.a)<=1;
        void Expect(Material mat,Texture source,Color32 expected,string label)
        {
            Graphics.Blit(source,output,mat);
            var p = output.pixels[0];
            check(Near(p,expected),
                $"VQT {label}: {p} expected {expected}");
        }

        var first = Map(new Color32(128,64,32,128));
        var second = Map(new Color32(32,255,0,255));
        var multiply = Pass("Multiply");
        multiply.SetTexture("_Texture0",first);
        multiply.SetTexture("_Texture1",second);
        multiply.SetColor("_Texture1Color",new(1,.5f,1,.5f));
        Expect(multiply,null,new(16,14,0,64),"multiply and linearized tint");

        var packed = Pass("MetallicSmoothnes");
        packed.SetTexture("_MetallicMap",first);
        packed.SetTexture("_SmoothnessMap",second);
        packed.SetInt("_InvertMetallic",1);
        Expect(packed,null,new(127,0,0,32),"metallic and smoothness use red channels");

        var swizzle = Pass("Swizzle");
        swizzle.SetTexture("_Texture0",second);
        swizzle.SetInt("_Texture0Input",4);
        swizzle.SetInt("_Texture0Output",3);
        swizzle.SetFloat("_Texture0Scale",.5f);
        swizzle.SetFloat("_Texture0Offset",.1f);
        swizzle.SetTexture("_Texture2",first);
        swizzle.SetInt("_Texture2Output",0);
        Expect(swizzle,null,new(32,255,255,120),"Rec.709 swizzle and unused channels");

        var standard = Pass("Standard");
        standard.SetInt("_VQT_GenerateShadow",0);
        standard.SetFloat("_VQT_MainTexBrightness",.5f);
        standard.SetTexture("_EmissionMap",second);
        Expect(standard,first,new(64,32,16,128),"Standard keyword disabled");
        standard.EnableKeyword("_EMISSION");
        Expect(standard,first,new(96,255,16,255),"Standard keyword enabled");

        var lil = Pass("lilToon");
        lil.SetInt("_UseEmission",1);
        lil.SetColor("_EmissionColor",new(.25f,0,0,.5f));
        lil.SetInt("_UseEmission2nd",1);
        lil.SetTexture("_Emission2ndMap",Map(new Color32(0,128,0,128)));
        lil.SetColor("_Emission2ndColor",new(1,1,1,0));
        Expect(lil,first,new(160,128,32,128),"emission layers preserve albedo alpha");
        lil.SetInt("_UseEmission2nd",0);
        lil.SetInt("_EmissionBlendMode",2);
        Expect(lil,first,new(144,64,32,128),"screen");
        lil.SetInt("_EmissionBlendMode",3);
        Expect(lil,first,new(80,32,16,128),"multiply blend");
        lil.SetInt("_EmissionBlendMode",0);
        Expect(lil,first,new(96,32,16,128),"normal blend");

        var emission = Pass("lilToon/Emission");
        emission.SetInt("_UseEmission",1);
        emission.SetTexture("_VQT_AlbedoTex",first);
        emission.SetTexture("_EmissionMap",Map(new(255,0,0,255),new(0,255,0,255)));
        emission.SetTextureOffset("_EmissionMap",new(.25f,0));
        emission.SetVector("_EmissionMap_ScrollRotate",new(0,0,MathF.PI,0));
        emission.SetFloat("_EmissionMainStrength",1);
        Expect(emission,null,new(64,0,0,255),"emission-only UV rotation and albedo strength");

        var shadow = Pass("lilToon");
        shadow.SetInt("_UseShadow",1);
        shadow.SetInt("_UseBumpMap",1);
        shadow.SetTexture("_BumpMap",Map(new Color32(255,128,128,255)));
        shadow.SetColor("_ShadowColor",Color.red);
        shadow.SetColor("_Shadow2ndColor",Color.white);
        shadow.SetColor("_Shadow3rdColor",Color.white);
        shadow.SetFloat("_ShadowStrength",.5f);
        Expect(shadow,first,new(128,32,16,128),"normal-derived shadow strength");
        shadow.SetInt("_VQT_GenerateShadow",0);
        shadow.SetInt("_UseMatCap",1);
        shadow.SetInt("_VQT_UseToonStandardMatCap",1);
        shadow.SetInt("_MatCapBlendMode",0);
        shadow.SetTexture("_MatCapBlendMask",first);
        Expect(shadow,first,new(64,32,16,128),"MatCap mask");

        var gradient = new Texture2D(2,2,TextureFormat.RGBA32,false,false);
        gradient.anisoLevel = 0; // Reference captured with anisotropic filtering disabled.
        gradient.SetPixels32(new Color32[] {new(255,64,0,128),new(64,255,0,255),new(0,0,255,64),new(255,255,255,32)});
        gradient.Apply();
        var blend = Pass("lilToon");
        blend.SetTexture("_EmissionMap",gradient);
        blend.SetTextureScale("_EmissionMap",new(2,.5f));
        blend.SetTextureOffset("_EmissionMap",new(.25f,-.25f));
        blend.SetInt("_UseEmission",1);
        blend.SetFloat("_EmissionFluorescence",.25f);
        blend.SetFloat("_EmissionBlend",.6f);
        blend.SetColor("_EmissionColor",new(.6f,.35f,.7f,1));
        blend.SetFloat("_VQT_MainTexBrightness",.6f);
        output = new RenderTexture(2,2,0,GraphicsFormat.R8G8B8A8_UNorm);
        Graphics.Blit(gradient,output,blend);
        Color32[] reference = [new(171,22,21,128),new(26,167,21,255),new(16,31,169,64),new(169,184,169,32)];
        for (int i=0;i<reference.Length;i++)
            check(Near(output.pixels[i],reference[i]),
                $"VQT bilinear sRGB emission pixel {i}: {output.pixels[i]} expected {reference[i]}");
    }
}
