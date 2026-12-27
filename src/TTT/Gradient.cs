using System;
using System.IO;
using System.Linq;
using Unilacrum;
using UnityEngine;
using RGB = System.Numerics.Vector3;

namespace MofuRun
{
    internal sealed partial class SceneBinding
    {
        internal static Gradient ReadGradient(ComponentValue data)
        {
            // Color and opacity share key slots, but have independent timelines.
            var result = new Gradient
            {
                mode = (GradientMode)Number(data, "m_Mode"),
                linear = Number(data, "m_ColorSpace") == 1
            };
            if (!Enum.IsDefined(result.mode)) throw new InvalidDataException("Unknown gradient mode");
            Gradient.Key[] ReadKeys(string count, string prefix)
            {
                int length = (int)Number(data, count);
                if (length is < 0 or > 8) throw new InvalidDataException("Invalid gradient key count");
                if (length == 0) return [new(0, Color.white)];
                var keys = new Gradient.Key[length];
                for (int i=0; i<length; ++i)
                {
                    var c = data["key"+i];
                    keys[i] = new(Number(data, prefix+i) / 65535f,
                        new Color(Number(c,"r"), Number(c,"g"), Number(c,"b"), Number(c,"a",1)));
                }
                return keys.OrderBy(k => k.Time).ToArray();
            }
            result.colors = ReadKeys("m_NumColorKeys", "ctime");
            result.alphas = ReadKeys("m_NumAlphaKeys", "atime");
            return result;
        }
    }
}

namespace UnityEngine
{
    public enum GradientMode { Blend, Fixed, PerceptualBlend }
    public sealed class Gradient
    {
        internal readonly record struct Key(float Time, Color Value);
        internal Key[] colors = [new(0, Color.white)], alphas = [new(0, Color.white)];
        internal bool linear;
        public GradientMode mode { get; set; }

        (Color A, Color B, float T) Segment(Key[] keys, float time)
        {
            var last = keys[0];
            foreach (var key in keys)
            {
                if (key.Time > time)
                {
                    if (mode == GradientMode.Fixed || key.Time == last.Time)
                        return (key.Value, key.Value, 0);
                    return (last.Value, key.Value, (time-last.Time)/(key.Time-last.Time));
                }
                last = key;
            }
            return (last.Value, last.Value, 0);
        }

        public Color Evaluate(float time)
        {
            time = Math.Clamp(time, 0, 1);
            var (a,b,t) = Segment(colors, time);
            var (c,d,u) = Segment(alphas, time);
            RGB first = new(a.r,a.g,a.b), second = new(b.r,b.g,b.b);
            var rgb = mode == GradientMode.PerceptualBlend && t > 0
                ? FromLab(RGB.Lerp(ToLab(first), ToLab(second), t))
                : RGB.Lerp(first, second, t);
            return new(rgb.X, rgb.Y, rgb.Z, float.Lerp(c.a, d.a, u));
        }

        // PerceptualBlend interpolates in Oklab. Convert the color keys to
        // linear sRGB before applying the Oklab matrices and back afterwards.
        RGB ToLab(RGB v)
        {
            static float Decode(float x) => x <= .04045f ? x/12.92f : MathF.Pow((x+.055f)/1.055f, 2.4f);
            if (!linear) v = new(Decode(v.X), Decode(v.Y), Decode(v.Z));
            float l = MathF.Cbrt(RGB.Dot(v, new(.41222147f,.53633254f,.05144599f)));
            float m = MathF.Cbrt(RGB.Dot(v, new(.2119035f,.68069955f,.10739696f)));
            float s = MathF.Cbrt(RGB.Dot(v, new(.08830246f,.28171884f,.6299787f)));
            return new(.21045426f*l+.7936178f*m-.00407205f*s,
                1.9779985f*l-2.4285922f*m+.4505937f*s, .02590404f*l+.78277177f*m-.80867577f*s);
        }
        RGB FromLab(RGB v)
        {
            static float Cube(float x) => x*x*x;
            static float Encode(float x) => x <= .0031308f ? 12.92f*x : 1.055f*MathF.Pow(x,1/2.4f)-.055f;
            float l = Cube(v.X+.39633778f*v.Y+.21580376f*v.Z);
            float m = Cube(v.X-.105561346f*v.Y-.06385417f*v.Z);
            float s = Cube(v.X-.08948418f*v.Y-1.29148555f*v.Z);
            RGB rgb = new(4.0767417f*l-3.3077116f*m+.23096994f*s, -1.268438f*l+2.6097574f*m-.3413194f*s,
                -.00419609f*l-.7034186f*m+1.7076147f*s);
            return linear ? rgb : new(Encode(rgb.X), Encode(rgb.Y), Encode(rgb.Z));
        }
    }
}
