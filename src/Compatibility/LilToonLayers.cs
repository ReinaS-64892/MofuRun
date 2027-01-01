// SPDX-License-Identifier: AGPL-3.0-or-later
using System;

namespace UnityEngine;

public static partial class Graphics
{
    // ltspass_baker.shader uses lilGetSubTexWithoutAnimation, even for animated decals.
    static Func<float,float,Color,Color> MainLayer(Material m, string suffix, RenderTexture target)
    {
        string key = "_Main"+suffix+"Tex";
        if (m.GetInt("_UseMain"+suffix+"Tex")==0) return null;
        var texture = m.GetTexture(key);
        var mask = m.GetTexture("_Main"+suffix+"BlendMask");
        var tint = m.HasColor("_Color"+suffix) ? LinearTint(m.GetColor("_Color"+suffix)) : Color.white;
        int mode = m.GetInt(key+"BlendMode");
        var scale = m.GetTextureScale(key);
        var offset = m.GetTextureOffset(key);
        var (sin,cos) = MathF.SinCos(m.GetFloat(key+"Angle"));
        bool Enabled(string flag) => m.GetInt(key+flag)!=0;
        bool copy = Enabled("ShouldCopy"), flip = Enabled("ShouldFlipCopy");
        // Graphics.Blit supplies positive tangent.w on the full-screen quad.
        bool mirror = Enabled("ShouldFlipMirror"), hide = Enabled("IsLeftOnly");
        bool decal = Enabled("IsDecal"), msdf = Enabled("IsMSDF");
        var atlas = m.HasVector(key+"DecalAnimation") ? m.GetVector(key+"DecalAnimation") : new Vector4(1,1,1,30);
        var sub = m.HasVector(key+"DecalSubParam") ? m.GetVector(key+"DecalSubParam") : new Vector4(1,1,0,1);
        float stepX = 1f/target.width, stepY = 1f/target.height;

        Vector2 Coordinates(float u, float v)
        {
            float x = copy ? Math.Abs(u-.5f)+.5f : u;
            if (hide || mirror || (flip && u<.5f))
            {
                x = x*scale.x+offset.x;
                if (flip && u<.5f) x = 1-x;
                if (mirror) x = 1-x;
                if (hide) x = -1;
                x = scale.x==0 ? 0 : (x-offset.x)/scale.x;
            }
            x -= .5f;
            v -= .5f;
            return new((x*cos-v*sin+.5f)*scale.x+offset.x,(x*sin+v*cos+.5f)*scale.y+offset.y);
        }

        Color SampleLayer(Vector2 uv)
        {
            if (!texture) return Color.white;
            float x = (uv.x*(1-sub.z)+.5f*sub.z)*sub.x/Math.Max(1,atlas.x);
            float y = 1-((1-uv.y)*(1-sub.z)+.5f*sub.z)*sub.y/Math.Max(1,atlas.y);
            return texture.Sample(x,y);
        }

        static float Median(Color c) => Math.Max(Math.Min(c.r,c.g),Math.Min(Math.Max(c.r,c.g),c.b));
        static float Edge(float x) => .5f-Math.Abs(x-.5f);
        static float Coverage(float center,float dx,float dy,float min,float max) =>
            Mathf.Clamp01(center/Math.Clamp(Math.Abs(dx-center)+Math.Abs(dy-center),min,max));

        return (u,v,background) =>
        {
            var uv = Coordinates(u,v);
            var layer = SampleLayer(uv);
            if (msdf || decal)
            {
                // Approximate fwidth with the other lanes of the same 2x2 fragment quad.
                var dx = Coordinates(u+(((int)(u*target.width)&1)==0 ? stepX : -stepX),v);
                var dy = Coordinates(u,v+(((int)(v*target.height)&1)==0 ? stepY : -stepY));
                if (msdf)
                    layer = new(1,1,1,Coverage(Median(layer)-.5f,Median(SampleLayer(dx))-.5f,Median(SampleLayer(dy))-.5f,.01f,1));
                if (decal)
                    layer.a *= Coverage(Edge(uv.x),Edge(dx.x),Edge(dy.x),.0001f,.95f)
                             * Coverage(Edge(uv.y),Edge(dx.y),Edge(dy.y),.0001f,.95f);
            }
            layer = Multiply(layer,tint);
            float alpha = layer.a*(mask ? mask.Sample(u,v).r : 1);
            float Blend(float dst,float src)
            {
                float result = mode switch
                {
                    0 => src,
                    1 => dst+src,
                    2 => Math.Max(dst+src-dst*src,dst),
                    3 => dst*src,
                    _ => throw new NotSupportedException("lilToon layer blend mode "+mode)
                };
                return dst+(result-dst)*alpha;
            }
            return new(Blend(background.r,layer.r),Blend(background.g,layer.g),Blend(background.b,layer.b),background.a);
        };
    }
}
