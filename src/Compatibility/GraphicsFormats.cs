// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using G = UnityEngine.Experimental.Rendering.GraphicsFormat;
using T = UnityEngine.TextureFormat;

namespace UnityEngine.Experimental.Rendering;

// AAO computes the size of a texture from the format in the current build.
// CPU render targets use a separate, decoded format (SystemInfo below).
public static partial class GraphicsFormatUtility
{
    static readonly Dictionary<T, (G linear, G srgb)> formats = new();
    static readonly Dictionary<G, T> textures = new();

    static GraphicsFormatUtility()
    {
        void Map(T texture, G linear, G srgb = G.None)
        {
            formats.Add(texture, (linear, srgb == G.None ? linear : srgb));
            textures.TryAdd(linear, texture);
            if (srgb != G.None) textures.TryAdd(srgb, texture);
        }

        Map(T.R8, G.R8_UNorm, G.R8_SRGB);
        Map(T.Alpha8, G.R8_UNorm);
        Map(T.RG16, G.R8G8_UNorm, G.R8G8_SRGB);
        Map(T.RGB24, G.R8G8B8_UNorm, G.R8G8B8_SRGB);
        Map(T.RGBA32, G.R8G8B8A8_UNorm, G.R8G8B8A8_SRGB);
        Map(T.ARGB32, G.R8G8B8A8_UNorm, G.R8G8B8A8_SRGB);
        Map(T.BGRA32, G.B8G8R8A8_UNorm, G.B8G8R8A8_SRGB);
        Map(T.RGB565, G.R5G6B5_UNormPack16);
        Map(T.RGBA4444, G.R4G4B4A4_UNormPack16);
        Map(T.ARGB4444, G.B4G4R4A4_UNormPack16);
        Map(T.R16, G.R16_UNorm);
        Map(T.RG32, G.R16G16_UNorm);
        Map(T.RGB48, G.R16G16B16_UNorm);
        Map(T.RGBA64, G.R16G16B16A16_UNorm);
        Map(T.RHalf, G.R16_SFloat);
        Map(T.RGHalf, G.R16G16_SFloat);
        Map(T.RGBAHalf, G.R16G16B16A16_SFloat);
        Map(T.RFloat, G.R32_SFloat);
        Map(T.RGFloat, G.R32G32_SFloat);
        Map(T.RGBAFloat, G.R32G32B32A32_SFloat);
        Map(T.YUY2, G.YUV2);
        Map(T.RGB9e5Float, G.E5B9G9R9_UFloatPack32);
        Map(T.DXT1, G.RGBA_DXT1_UNorm, G.RGBA_DXT1_SRGB);
        Map(T.DXT3, G.RGBA_DXT3_UNorm, G.RGBA_DXT3_SRGB);
        Map(T.DXT5, G.RGBA_DXT5_UNorm, G.RGBA_DXT5_SRGB);
        Map(T.DXT1Crunched, G.RGBA_DXT1_UNorm, G.RGBA_DXT1_SRGB);
        Map(T.DXT5Crunched, G.RGBA_DXT5_UNorm, G.RGBA_DXT5_SRGB);
        Map(T.BC4, G.R_BC4_UNorm);
        Map(T.BC5, G.RG_BC5_UNorm);
        Map(T.BC6H, G.RGB_BC6H_UFloat);
        Map(T.BC7, G.RGBA_BC7_UNorm, G.RGBA_BC7_SRGB);
        Map(T.ETC_RGB4, G.RGB_ETC_UNorm, G.RGB_ETC2_SRGB);
        Map(T.ETC2_RGB, G.RGB_ETC2_UNorm, G.RGB_ETC2_SRGB);
        Map(T.ETC2_RGBA1, G.RGB_A1_ETC2_UNorm, G.RGB_A1_ETC2_SRGB);
        Map(T.ETC2_RGBA8, G.RGBA_ETC2_UNorm, G.RGBA_ETC2_SRGB);
        Map(T.EAC_R, G.R_EAC_UNorm);
        Map(T.EAC_R_SIGNED, G.R_EAC_SNorm);
        Map(T.EAC_RG, G.RG_EAC_UNorm);
        Map(T.EAC_RG_SIGNED, G.RG_EAC_SNorm);
        Map(T.PVRTC_RGB2, G.RGB_PVRTC_2Bpp_UNorm, G.RGB_PVRTC_2Bpp_SRGB);
        Map(T.PVRTC_RGB4, G.RGB_PVRTC_4Bpp_UNorm, G.RGB_PVRTC_4Bpp_SRGB);
        Map(T.PVRTC_RGBA2, G.RGBA_PVRTC_2Bpp_UNorm, G.RGBA_PVRTC_2Bpp_SRGB);
        Map(T.PVRTC_RGBA4, G.RGBA_PVRTC_4Bpp_UNorm, G.RGBA_PVRTC_4Bpp_SRGB);
        Map(T.ASTC_4x4, G.RGBA_ASTC4X4_UNorm, G.RGBA_ASTC4X4_SRGB);
        Map(T.ASTC_5x5, G.RGBA_ASTC5X5_UNorm, G.RGBA_ASTC5X5_SRGB);
        Map(T.ASTC_6x6, G.RGBA_ASTC6X6_UNorm, G.RGBA_ASTC6X6_SRGB);
        Map(T.ASTC_8x8, G.RGBA_ASTC8X8_UNorm, G.RGBA_ASTC8X8_SRGB);
        Map(T.ASTC_10x10, G.RGBA_ASTC10X10_UNorm, G.RGBA_ASTC10X10_SRGB);
        Map(T.ASTC_12x12, G.RGBA_ASTC12X12_UNorm, G.RGBA_ASTC12X12_SRGB);
        Map(T.ASTC_HDR_4x4, G.RGBA_ASTC4X4_UFloat);
        Map(T.ASTC_HDR_5x5, G.RGBA_ASTC5X5_UFloat);
        Map(T.ASTC_HDR_6x6, G.RGBA_ASTC6X6_UFloat);
        Map(T.ASTC_HDR_8x8, G.RGBA_ASTC8X8_UFloat);
        Map(T.ASTC_HDR_10x10, G.RGBA_ASTC10X10_UFloat);
        Map(T.ASTC_HDR_12x12, G.RGBA_ASTC12X12_UFloat);
        for (T legacy = T.ASTC_RGBA_4x4; legacy <= T.ASTC_RGBA_12x12; legacy++)
            formats.Add(legacy, formats[legacy - 6]);
    }

    public static G GetGraphicsFormat(T format, bool isSRGB)
    {
        if (!formats.TryGetValue(format, out var mapping)) mapping = formats[T.RGBA32];
        return isSRGB ? mapping.srgb : mapping.linear;
    }

    public static bool IsSRGBFormat(G format) => format.ToString().Contains("SRGB", StringComparison.Ordinal);
    public static T GetTextureFormat(G format) => format == G.None ? 0 : textures.GetValueOrDefault(format, T.RGBA32);
}
