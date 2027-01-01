// SPDX-License-Identifier: AGPL-3.0-or-later
// CPU equivalents of VRCQuestTools 3.0.4 Shader/vqt_*.shader (MIT, Copyright (c) 2020 kurotu).
using System;
using V = System.Numerics.Vector4;
using UV = System.Numerics.Vector2;

namespace UnityEngine;

public static partial class Graphics
{
    // Capture uniforms once per blit. Graphics.Blit binds source to _MainTex only;
    // the channel packing passes deliberately use null source and named inputs.
    static class QuestToolsBaking
    {
        const string Prefix = "Hidden/VRCQuestTools/";
        internal static Func<float,float,Color> Pass(Texture source, Material m) => m.shader.name switch
        {
            Prefix+"Multiply" => MultiplyMaps(m),
            Prefix+"MetallicSmoothnes" => Metallic(m), // spelling in vqt_msmap.shader
            Prefix+"Swizzle" => Swizzle(m),
            Prefix+"Standard" => Standard(source, m),
            Prefix+"lilToon" => LilToon(source, m, false),
            Prefix+"lilToon/Emission" => LilToon(source, m, true),
            _ => null
        };

        static float Number(Material m, string key, float fallback=1) => m.HasFloat(key) ? m.GetFloat(key) : fallback;
        static V Tint(Material m, string key, bool hdr=false)
        {
            if (!m.HasColor(key)) return V.One;
            var c = m.GetColor(key);
            return Channels(hdr ? c : LinearTint(c));
        }

        static V Channels(Color c) => new(c.r,c.g,c.b,c.a);
        static Color Pixel(V c) => new(c.X,c.Y,c.Z,c.W);
        static V Sample(Texture t, UV uv) => t ? Channels(t.Sample(uv.X,uv.Y)) : V.One;
        static V Rgb(float f) => new(f,f,f,1);

        readonly struct Coordinates(Material m, string key, bool rotate=false)
        {
            readonly Vector2 scale = m.GetTextureScale(key), offset = m.GetTextureOffset(key);
            readonly (float sin,float cos) rotation = MathF.SinCos(rotate ? m.GetVector(key+"_ScrollRotate").z : 0);

            internal UV At(float u, float v)
            {
                float x = u*scale.x+offset.x, y = v*scale.y+offset.y;
                if (rotation is (0,1)) return new(x,y);
                x -= .5f;
                y -= .5f;
                return new(.5f+rotation.cos*x-rotation.sin*y,.5f+rotation.sin*x+rotation.cos*y);
            }
        }

        static Func<float,float,Color> MultiplyMaps(Material m)
        {
            var a = m.GetTexture("_Texture0");
            var b = m.GetTexture("_Texture1");
            var tint = Tint(m,"_Texture0Color")*Tint(m,"_Texture1Color");
            var st = new Coordinates(m,"_Texture0");
            return (u,v) =>
            {
                var uv = st.At(u,v);
                return Pixel(Sample(a,uv)*Sample(b,uv)*tint);
            };
        }

        static Func<float,float,Color> Metallic(Material m)
        {
            var metal = m.GetTexture("_MetallicMap");
            var smooth = m.GetTexture("_SmoothnessMap");
            bool invertMetal = m.GetInt("_InvertMetallic")!=0, invertSmooth = m.GetInt("_InvertSmoothness")!=0;
            var st = new Coordinates(m,"_MetallicMap");
            return (u,v) =>
            {
                var uv = st.At(u,v);
                float r = Sample(metal,uv).X, a = Sample(smooth,uv).X;
                return new(invertMetal ? 1-r : r,0,0,invertSmooth ? 1-a : a);
            };
        }

        static Func<float,float,Color> Swizzle(Material m)
        {
            var maps = new (Texture texture,int input,int output)[4];
            for (int i=0;i<4;i++)
            {
                string key = "_Texture"+i;
                maps[i] = (m.GetTexture(key),(int)Number(m,key+"Input",i),(int)Number(m,key+"Output",-1));
            }
            var st = new Coordinates(m,"_Texture0");
            float scale = Number(m,"_Texture0Scale"), bias = m.GetFloat("_Texture0Offset");
            return (u,v) =>
            {
                var uv = st.At(u,v);
                var result = V.One;
                for (int i=0;i<4;i++)
                {
                    var (tex,input,output) = maps[i];
                    if ((uint)output>=4) continue;
                    var c = Sample(tex,uv);
                    float value = input switch
                    {
                        >=0 and <4 => c[input],
                        4 => c.X*.2126f+c.Y*.7152f+c.Z*.0722f,
                        _ => 0
                    };
                    result[output] = i==0 ? Mathf.Clamp01(value*scale+bias) : value;
                }
                return Pixel(result);
            };
        }

        // UnpackScaleNormal accepts both RG and DXT5nm (AG). VQT uses a fixed
        // light, a forward viewer, and Lambert plus a narrow Phong highlight.
        static float Light(Texture bump, UV uv, float scale)
        {
            var n = bump ? Sample(bump,uv) : new V(.5f,.5f,1,1);
            float x = (2*n.X*n.W-1)*scale, y = (2*n.Y-1)*scale;
            float z = MathF.Sqrt(Mathf.Clamp01(1-x*x-y*y));
            float inverseLength = 1/MathF.Sqrt(.5f+1.05f*1.05f);
            float dot = ((y-x)*.5f+1.05f*z)*inverseLength;
            float reflected = Math.Max(0,2*dot*z-1.05f*inverseLength);
            return Mathf.Clamp01(Math.Max(0,dot)+MathF.Pow(reflected,100));
        }

        static Func<float,float,Color> Standard(Texture source, Material m)
        {
            var st = new Coordinates(m,"_MainTex");
            var tint = Tint(m,"_Color");
            var bump = m.GetTexture("_BumpMap");
            float scale = Number(m,"_BumpScale"), brightness = Number(m,"_VQT_MainTexBrightness");
            bool shadows = Number(m,"_VQT_GenerateShadow")==1, emit = m.IsKeywordEnabled("_EMISSION");
            var emission = m.GetTexture("_EmissionMap");
            var color = Tint(m,"_EmissionColor",true);
            return (u,v) =>
            {
                var uv = st.At(u,v);
                float weight = shadows ? Light(bump,uv,scale)/.83f : 1;
                var result = Sample(source,uv)*tint*Rgb(brightness*weight);
                if (emit) result += Sample(emission,uv)*color;
                return Pixel(result);
            };
        }

        readonly record struct Band(float Border, float Blur, V Color)
        {
            internal float Max => Border+Blur*.5f;
            internal V Shade(float light)
            {
                if (light>=Max) return V.One;
                float t = Blur>0 ? Mathf.Clamp01((Max-light)/Blur) : 1;
                var shadow = V.Lerp(V.One,Color,t);
                return V.Lerp(V.One,shadow,shadow.W) with {W=1};
            }
        }

        static Func<float,float,V,V,V> Emission(Material m, bool second)
        {
            string key = second ? "_Emission2nd" : "_Emission";
            if (m.GetInt(second ? "_UseEmission2nd" : "_UseEmission")==0) return null;
            var map = m.GetTexture(key+"Map");
            var mask = m.GetTexture(key+"BlendMask");
            var mapST = new Coordinates(m,key+"Map",true);
            var maskST = new Coordinates(m,key+"BlendMask",true);
            var tint = Tint(m,key+"Color",true);
            float main = m.GetFloat(key+"MainStrength");
            int mode = (int)Number(m,key+"BlendMode");
            var gain = Rgb(Number(m,key+"Blend")*(1-m.GetFloat(key+"Fluorescence")));
            if (m.GetInt(key+"UseGrad")!=0)
                gain *= Sample(m.GetTexture(key+"GradTex"),UV.Zero) with {W=1};
            return (u,v,albedo,background) =>
            {
                var raw = Sample(map,mapST.At(u,v));
                var layer = raw*tint*Sample(mask,maskST.At(u,v))*V.Lerp(V.One,albedo,main)*gain;
                var mixed = mode switch
                {
                    0 => layer,
                    1 => background+layer,
                    2 => background+layer-background*layer,
                    3 => background*layer,
                    _ => throw new NotSupportedException("VQT emission blend mode "+mode)
                };
                // The second pass writes emissionRGB to .rgb only, keeping raw alpha.
                return V.Lerp(background,mixed,second ? raw.W : layer.W) with {W=background.W};
            };
        }

        static Func<float,float,Color> LilToon(Texture source, Material m, bool emissionOnly)
        {
            var st = new Coordinates(m,"_MainTex");
            var albedoMap = m.GetTexture("_VQT_AlbedoTex");
            var bump = m.GetTexture("_BumpMap");
            var bumpST = new Coordinates(m,"_BumpMap");
            bool shadows = Number(m,"_VQT_GenerateShadow")!=0 && m.GetInt("_UseShadow")!=0 && m.GetInt("_UseBumpMap")!=0;
            var strengthMap = m.GetTexture("_ShadowStrengthMask");
            float strength = Number(m,"_ShadowStrength"), scale = Number(m,"_BumpScale");
            Band GetBand(string suffix,float edge,float gray)
            {
                string key = "_Shadow"+suffix;
                var color = m.HasColor(key+"Color") ? Tint(m,key+"Color") : Channels(LinearTint(new Color(gray,gray,gray)));
                return new(Number(m,key+"Border",edge),Number(m,key+"Blur",edge),color);
            }
            var first = GetBand("",.5f,.5f);
            var second = GetBand("2nd",.3f,.3f);
            var third = GetBand("3rd",.1f,0);
            float brightness = Number(m,"_VQT_MainTexBrightness");
            bool matCap = m.GetInt("_VQT_UseToonStandardMatCap")!=0 && m.GetInt("_UseMatCap")!=0 && Number(m,"_MatCapBlendMode")==0;
            var matCapMask = m.GetTexture("_MatCapBlendMask");
            var matCapST = new Coordinates(m,"_MatCapBlendMask");
            float opacity = Tint(m,"_MatCapColor").W;
            var emit = Emission(m,false);
            var emit2 = Emission(m,true);
            return (u,v) =>
            {
                var uv = st.At(u,v);
                var albedo = emissionOnly ? (albedoMap ? Sample(albedoMap,new(u,v)) : Channels(Color.black)) : Sample(source,uv);
                if (!emissionOnly)
                {
                    if (shadows)
                    {
                        float light = Light(bump,bumpST.At(u,v),scale);
                        if (light<first.Max)
                            albedo *= V.Lerp(V.One,first.Shade(light)*second.Shade(light)*third.Shade(light),
                                Sample(strengthMap,uv).X*strength);
                    }
                    albedo *= Rgb(brightness);
                }
                var result = emissionOnly ? Channels(Color.black) : albedo;
                if (!emissionOnly && matCap) result *= Rgb(1-Sample(matCapMask,matCapST.At(u,v)).X*opacity);
                if (emit!=null) result = emit(u,v,albedo,result);
                if (emit2!=null) result = emit2(u,v,albedo,result);
                return Pixel(result);
            };
        }
    }
}
