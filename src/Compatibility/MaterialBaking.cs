// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using MofuRun;

namespace UnityEngine;

public static partial class Graphics
{
    // The caller chooses inputs and target size. Work in linear light, encoding once on output.
    static bool BlitBaker(Texture source, RenderTexture target, Material material)
    {
        bool Transform(Texture texture, Vector4 scale, float bias = 0)
        {
            BlitPass(texture, target).Draw(texture, target, BlitRegion.Full(target) with
            {
                Scale = scale, Bias = new(bias, bias, bias, bias)
            });
            return true;
        }

        Func<float, float, Color> pixel;
        switch (material.shader.name)
        {
            case "Hidden/ltsother_bakeramp":
                pixel = ShadowRamp(material);
                break;
            case "Hidden/ltsother_baker":
                if (material.GetInt("_UseMain2ndTex") == 0 && material.GetInt("_UseMain3rdTex") == 0 &&
                    material.GetFloat("_MainGradationStrength") == 0 &&
                    (!material.HasVector("_MainTexHSVG") || material.GetVector("_MainTexHSVG").Equals(new Vector4(0,1,1,1))))
                    return Transform(source, material.HasColor("_Color") ? LinearTint(material) : Color.white);
                pixel = MainBaker(source, material, target);
                break;
            case "Hidden/LNU/ColorNormalizer":
            case "Hidden/LNU/ColorNormalizerWithDefaultBlack":
            {
                var texture = material.GetTexture("_ColorTex");
                var background = material.shader.name == "Hidden/LNU/ColorNormalizer" ? Color.white : Color.black;
                var color = material.GetInt("_Use") != 0 ? LinearTint(material) : Color.clear;
                return Transform(texture, texture ? color : Multiply(background, color));
            }
            case "Hidden/LNU/FloatNormalizer":
            {
                var texture = material.GetTexture("_MaskTex");
                float factor = material.GetInt("_Use") == 0 ? 0 : material.GetFloat("_Value") / material.GetFloat("_MaxValue");
                return Transform(texture, new(factor, factor, factor, factor));
            }
            case "Hidden/LNU/AlphaMaskNormalizer":
            {
                var texture = material.GetTexture("_AlphaMask");
                bool enabled = material.GetInt("_AlphaMaskMode") != 0;
                float scale = material.GetFloat("_AlphaMaskScale"), bias = material.GetFloat("_AlphaMaskValue");
                return enabled ? Transform(texture, new(scale, scale, scale, scale), bias) : Transform(null, Color.white);
            }
            default:
                pixel = QuestToolsBaking.Pass(source, material);
                if (pixel == null) return false;
                break;
        }
        // CPU-only bakers cannot detach a surface borrowed from TTT or TSE.
        static bool Borrowed(Texture texture) => texture is RenderTexture { Pass: {} pass } &&
            pass != EditorContext.Active?.Blits;
        if (Borrowed(target) || Borrowed(source) || System.Linq.Enumerable.Any(material.textures.Values, Borrowed))
            throw new NotSupportedException($"Cannot run {material.shader.name} on a borrowed TTCE surface.");
        var output = target.pixels;
        for (int y = 0; y < target.height; y++)
        for (int x = 0; x < target.width; x++)
            output[y * target.width + x] = target.Encode(pixel((x + .5f) / target.width, (y + .5f) / target.height));
        return true;
    }

    static Color LinearTint(Material material) => material.GetColor("_Color").linear;
    internal static Color LinearTint(Color tint) => tint.linear;

    static Color Multiply(Color a, Color b) => new(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);

    // ltspass_baker.shader, main stage. LNU also uses this for outlines.
    static Func<float, float, Color> MainBaker(Texture source, Material material, RenderTexture target)
    {
        var tint = material.HasColor("_Color") ? LinearTint(material) : Color.white;
        var hsvg = material.HasVector("_MainTexHSVG") ? material.GetVector("_MainTexHSVG") : new Vector4(0,1,1,1);
        var second = MainLayer(material, "2nd", target);
        var third = MainLayer(material, "3rd", target);
        var mask = material.GetTexture("_MainColorAdjustMask");
        var map = material.GetTexture("_MainGradationTex");
        float strength = material.GetFloat("_MainGradationStrength");
        float Grade(float value, int channel)
        {
            if (strength == 0) return value;
            // lilGradationMap looks up each channel at its sRGB coordinate
            // using a clamped sampler, then blends in linear space.
            static float Decode(float c) => c * (c * (c * .305306011f + .682171111f) + .012522878f);
            float coord = Mathf.Clamp01(1.055f * MathF.Pow(value, 1f / 2.4f) - .055f);
            float mapped = 1;
            if (map)
            {
                float half = .5f / map.width;
                var color = map.Sample(Math.Clamp(coord, half, 1 - half), .5f);
                mapped = channel == 0 ? color.r : channel == 1 ? color.g : color.b;
            }
            return Decode(coord) * (1 - strength) + Decode(mapped) * strength;
        }
        return (u, v) =>
        {
            var original = source ? source.Sample(u, v) : Color.white;
            var adjusted = ToneCorrection(original, hsvg);
            float weight = mask ? mask.Sample(u, v).r : 1;
            var color = Multiply(new(
                original.r * (1 - weight) + Grade(adjusted.r, 0) * weight,
                original.g * (1 - weight) + Grade(adjusted.g, 1) * weight,
                original.b * (1 - weight) + Grade(adjusted.b, 2) * weight,
                original.a), tint);
            if (second != null) color = second(u,v,color);
            if (third != null) color = third(u,v,color);
            return color;
        };
    }

    static Color ToneCorrection(Color original, Vector4 hsvg)
    {
        float r = MathF.Pow(original.r, hsvg.w), g = MathF.Pow(original.g, hsvg.w), b = MathF.Pow(original.b, hsvg.w);
        float max = Math.Max(r, Math.Max(g, b)), range = max - Math.Min(r, Math.Min(g, b));
        float hue = range == 0 ? 0 : max == r ? (g - b) / range : max == g ? 2 + (b - r) / range : 4 + (r - g) / range;
        hue += hsvg.x * 6;
        float value = Mathf.Clamp01(max * hsvg.z);
        float chroma = max == 0 ? 0 : value * Mathf.Clamp01(range / max * hsvg.y);
        float Channel(float offset)
        {
            float h = hue + offset;
            h -= 6 * MathF.Floor(h / 6);
            return value - chroma * Mathf.Clamp01(Math.Min(h - 1, 5 - h));
        }
        return new(Channel(0), Channel(4), Channel(2), original.a);
    }
}
