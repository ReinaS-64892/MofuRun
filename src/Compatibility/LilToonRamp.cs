// SPDX-License-Identifier: AGPL-3.0-or-later
using System;

namespace UnityEngine;

public static partial class Graphics
{
    // lilToon bakeramp uses a horizontal ramp, with the third band over the second.
    static Func<float,float,Color> ShadowRamp(Material m)
    {
        float Number(string key,float fallback) => m.HasFloat(key) ? m.GetFloat(key) : fallback;
        Color Tint(string key,Color fallback) => LinearTint(m.HasColor(key) ? m.GetColor(key) : fallback);
        Func<float,float> Band(string suffix,float border,float range=0)
        {
            float edge = Number("_Shadow"+suffix+"Border",border);
            float half = Number("_Shadow"+suffix+"Blur",.1f)*.5f;
            float start = Mathf.Clamp01(edge-half-range), end = Mathf.Clamp01(edge+half);
            return u => end==start ? (u>=end ? 1 : 0) : Mathf.Clamp01((u-start)/(end-start));
        }
        var first = Band("",.5f);
        var second = Band("2nd",.15f);
        var third = Band("3rd",.25f);
        var border = Band("",.5f,Number("_ShadowBorderRange",.08f));
        var a = Tint("_ShadowColor",new(.82f,.76f,.85f));
        var b = Tint("_Shadow2ndColor",new(.68f,.66f,.79f));
        var c = Tint("_Shadow3rdColor",Color.clear);
        var glow = Tint("_ShadowBorderColor",new(1,.1f,0));
        float strength = Number("_ShadowStrength",1);
        return (u,v) =>
        {
            var shade = Color.Lerp(Color.Lerp(a,b,(1-second(u))*b.a),c,(1-third(u))*c.a);
            float k = border(u);
            return Color.Lerp(new(Mathf.Lerp(shade.r,1,k*glow.r),Mathf.Lerp(shade.g,1,k*glow.g),
                Mathf.Lerp(shade.b,1,k*glow.b)),Color.white,1-strength*(1-first(u)));
        };
    }
}
