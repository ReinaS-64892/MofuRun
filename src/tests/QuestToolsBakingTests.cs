// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using UnityEditor;
using Formats = KRT.VRCQuestTools.Utils.TextureUtility;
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
        check(Formats.IsSupportedTextureFormat(TextureFormat.ASTC_6x6,BuildTarget.Android) &&
            !Formats.IsSupportedTextureFormat(TextureFormat.BC7,BuildTarget.Android) &&
            Formats.IsSupportedTextureFormat(TextureFormat.BC7,BuildTarget.StandaloneWindows64) &&
            Formats.IsSupportedTextureFormat(TextureFormat.PVRTC_RGBA4,BuildTarget.iOS) &&
            !Formats.IsSupportedTextureFormat(TextureFormat.PVRTC_RGBA4,BuildTarget.Android) &&
            !Formats.IsKnownTextureFormat((TextureFormat)999),"VQT platform texture formats");
        Material Pass(string name) => new(Shader.Find("Hidden/VRCQuestTools/"+name));
        var output = new RenderTexture(1,1,0,GraphicsFormat.R8G8B8A8_UNorm);
        // Unity 6000.0.67f1, Linear, Vulkan, VRCQuestTools 3.0.4 and lilToon 2.4.1. Allow one byte step for rounding.
        void Expect(Material mat,Texture source,Color32 expected,string label)
        {
            Graphics.Blit(source,output,mat);
            var p = output.pixels[0];
            check(Near(p,expected),
                $"VQT {label}: {p} expected {expected}");
        }

        var first = Map(new Color32(128,64,32,128));
        var second = Map(new Color32(32,255,0,255));
        var mask = new Material(Shader.Find("Hidden/LNU/AlphaMaskNormalizer"));
        mask.SetInt("_AlphaMaskMode",1);
        mask.SetTexture("_AlphaMask",first);
        mask.SetFloat("_AlphaMaskScale",.5f);
        mask.SetFloat("_AlphaMaskValue",.25f);
        Expect(mask,null,new(128,96,80,128),"LNU mask scale and bias");
        mask.SetInt("_AlphaMaskMode",0);
        Expect(mask,null,new(255,255,255,255),"LNU disabled mask");
        var tint = new Material(Shader.Find("Hidden/ltsother_baker"));
        tint.SetColor("_Color",new(1,0,1,.5f));
        Expect(tint,first,new(128,0,32,64),"lilToon tint");
        var corner = new Texture2D(4,4,TextureFormat.RGBA32,false,true);
        var pixels = new Color32[16];
        pixels[0] = new(255,0,0,255);
        corner.SetPixels32(pixels);
        Formats.DownscaleBlit(corner,false,output);
        check(output.Owner != null && Near(output.pixels[0],new(16,0,0,16)),"VQT successive bilinear reductions");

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
        VerifyLayersAndNormals(check);
    }

    static bool Near(Color32 p,Color32 expected) =>
        Math.Abs(p.r-expected.r)<=1 && Math.Abs(p.g-expected.g)<=1 &&
        Math.Abs(p.b-expected.b)<=1 && Math.Abs(p.a-expected.a)<=1;

    static void VerifyLayersAndNormals(Action<bool,string> check)
    {
        var src = new Texture2D(4,2,TextureFormat.RGBA32,false,true);
        src.filterMode = FilterMode.Point;
        src.SetPixels32(new Color32[] {new(255,128,128,0),new(128,255,128,128),new(128,128,255,255),new(0,128,128,255),
            new(128,0,128,128),new(255,128,128,255),new(128,128,255,0),new(128,255,128,128)});
        src.Apply();
        var baker = new Material(Shader.Find("Hidden/ltsother_baker"));
        baker.SetInt("_UseMain2ndTex",1);
        baker.SetColor("_Color2nd",new Color(1,0,.5f,.5f));
        baker.SetTexture("_Main2ndBlendMask",src);
        baker.SetInt("_UseMain3rdTex",1);
        baker.SetTexture("_Main3rdTex",src);
        baker.SetTextureScale("_Main3rdTex",new Vector2(-1,1));
        baker.SetTextureOffset("_Main3rdTex",new Vector2(1,0));
        baker.SetColor("_Color3rd",new Color(.5f,1,0,.5f));
        for (int i=0;i<4;i++)
        {
            baker.SetInt("_Main3rdTexBlendMode",i);
            Test("mode"+i);
        }
        baker.SetInt("_UseMain2ndTex",0);
        baker.SetInt("_Main3rdTexBlendMode",0);
        baker.SetColor("_Color3rd",Color.white);
        baker.SetTextureScale("_Main3rdTex",new Vector2(1,1));
        baker.SetTextureOffset("_Main3rdTex",new Vector2(.25f,0));
        baker.SetInt("_Main3rdTexIsDecal",1);
        baker.SetInt("_Main3rdTexIsRightOnly",1);
        Test("right");
        baker.SetInt("_Main3rdTexIsRightOnly",0);
        Test("decal");
        baker.SetInt("_Main3rdTexShouldCopy",1);
        baker.SetInt("_Main3rdTexShouldFlipCopy",1);
        baker.SetFloat("_Main3rdTexAngle",3.14159265f);
        Test("copy");
        baker.SetInt("_Main3rdTexIsDecal",0);
        baker.SetVector("_Main3rdTexDecalAnimation",new Vector4(2,2,4,30));
        Test("atlas");
        baker.SetInt("_Main3rdTexIsMSDF",1);
        Test("msdf");

        void Test(string label)
        {
            var output = new RenderTexture(4,2,0,GraphicsFormat.R8G8B8A8_UNorm);
            Graphics.Blit(src,output,baker);
            Compare(label,output.pixels);
        }

        // TextureUtility.DownscaleNormalMap loads the compute asset by GUID.
        var path = AssetDatabase.GUIDToAssetPath("dfdb9399f59780a47b40e0be254b49af");
        var shader = AssetDatabase.LoadAssetAtPath<ComputeShader>(path);
        int kernel = shader.FindKernel("CSMain");
        Normals(2,1,"rgb","ag");
        src = new Texture2D(7,5,TextureFormat.RGBA32,false,true);
        src.filterMode = FilterMode.Point; // Keep the pre-dispatch blit pixel-exact in Unity.
        var ramp = new Color32[35];
        for (int i=0;i<ramp.Length;i++)
            ramp[i] = new Color32((byte)(i*57),(byte)(i*37),240,(byte)(i*79));
        src.SetPixels32(ramp);
        src.Apply();
        Normals(3,2,"oddRGB","oddAG");

        void Normals(int width,int height,string rgbLabel,string agLabel)
        {
            var desc = new RenderTextureDescriptor(src.width,src.height,RenderTextureFormat.ARGB32) { sRGB=false, enableRandomWrite=true };
            var input = RenderTexture.GetTemporary(desc);
            Graphics.Blit(src,input);
            desc.width = width;
            desc.height = height;
            var result = RenderTexture.GetTemporary(desc);
            shader.SetTexture(kernel,"_Input",input);
            shader.SetTexture(kernel,"_Result",result);
            shader.SetInts("_InputSize",src.width,src.height);
            shader.SetInts("_OutputSize",width,height);
            foreach (bool rgb in new[]{true,false})
            {
                shader.SetBool("_InputRGB",rgb);
                shader.Dispatch(kernel,1,1,1);
                Compare(rgb ? rgbLabel : agLabel,result.pixels);
            }
            RenderTexture.ReleaseTemporary(input);
            RenderTexture.ReleaseTemporary(result);
        }

        void Compare(string label,Color32[] pixels)
        {
            Color32[] expected = label switch
            {
                "mode0" => [new(128,96,46,0),new(94,160,55,128),new(127,136,153,255),new(0,128,128,255),new(127,64,82,128),new(255,64,91,255),new(107,112,102,0),new(127,143,82,128)],
                "mode1" => [new(255,128,91,0),new(174,255,110,128),new(167,160,205,255),new(0,128,128,255),new(167,64,110,128),new(255,64,91,255),new(187,160,205,0),new(167,191,110,128)],
                "mode2" => [new(255,112,91,0),new(165,207,110,128),new(162,136,205,255),new(0,128,128,255),new(162,64,110,128),new(255,64,91,255),new(170,136,205,0),new(162,191,110,128)],
                "mode3" => [new(128,48,46,0),new(89,143,55,128),new(124,96,153,255),new(0,128,128,255),new(124,0,82,128),new(255,64,91,255),new(97,72,102,0),new(124,143,82,128)],
                "right" or "decal" => [new(191,192,128,0),new(128,128,255,128),new(64,128,192,255),new(0,128,128,255),new(255,128,128,128),new(255,128,128,255),new(128,160,223,0),new(128,255,128,128)],
                "copy" => [new(255,128,128,0),new(128,255,128,128),new(128,128,255,255),new(255,128,128,255),new(128,0,128,128),new(255,128,128,255),new(128,128,255,0),new(128,255,128,128)],
                "atlas" => [new(191,192,128,0),new(128,255,128,128),new(255,128,128,255),new(64,64,128,255),new(128,128,128,128),new(255,128,128,255),new(255,128,128,0),new(128,127,128,128)],
                "msdf" => [new(255,153,153,0),new(153,255,153,128),new(153,153,255,255),new(50,153,153,255),new(153,50,153,128),new(255,153,153,255),new(153,153,255,0),new(153,255,153,128)],
                "rgb" => [new(199,157,228,255),new(86,232,188,255)],
                "ag" => [new(217,218,128,255),new(149,253,128,255)],
                "oddRGB" => [new(112,65,237,255),new(110,134,254,255),new(121,194,236,255),new(134,68,240,255),new(121,140,254,255),new(107,197,233,255)],
                "oddAG" => [new(137,39,219,255),new(120,136,254,255),new(108,228,204,255),new(144,40,218,255),new(130,143,254,255),new(88,225,199,255)],
                _ => throw new ArgumentException(label)
            };
            for (int i=0;i<expected.Length;i++)
                check(Near(pixels[i],expected[i]),$"VQT {label} pixel {i}: {pixels[i]} expected {expected[i]}");
        }
    }
}
