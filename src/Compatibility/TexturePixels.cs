// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Runtime.InteropServices;
using AssetRipper.TextureDecoder.Astc;
using AssetRipper.TextureDecoder.Atc;
using AssetRipper.TextureDecoder.Bc;
using AssetRipper.TextureDecoder.Etc;
using AssetRipper.TextureDecoder.Pvrtc;
using AssetRipper.TextureDecoder.Yuy2;
using Rgba = AssetRipper.TextureDecoder.Rgb.Formats.ColorRGBA<byte>;
using Rgb9e5 = AssetRipper.TextureDecoder.Rgb.Formats.ColorRGB9e5;
using UnityEngine;
using static System.Buffers.Binary.BinaryPrimitives;

namespace MofuRun;

// Serialized pixel order and format IDs follow the public TextureFormat API
// and https://github.com/Perfare/AssetStudio/blob/master/AssetStudioUtility/Texture2DConverter.cs
internal static partial class TexturePixels
{
    internal delegate int Decoder(ReadOnlySpan<byte> source, int width, int height, Span<byte> rgba);

    internal readonly record struct Layout(int Bytes, Decoder Decode = null, int Width = 4, int Height = 4, int MinBlocks = 1)
    {
        internal bool IndependentBlocks => Decode != null && MinBlocks == 1 && Height > 1;
        internal int BlockWidth => Decode == null ? 1 : Width;
        internal int BlockHeight => Decode == null ? 1 : Height;
        internal int Size(int w, int h) => Decode == null ? checked(Bytes * w * h) :
            checked(Bytes * Math.Max(MinBlocks, (w + Width - 1) / Width) * Math.Max(MinBlocks, (h + Height - 1) / Height));
    }

    static Layout Astc(int size) => new(16, (data, w, h, output) =>
        AstcDecoder.DecodeASTC<Rgba, byte>(data, w, h, size, size, output), size, size);

    // PVRTC uses a twiddled grid with at least four blocks even for 1x1 mips.
    static Layout Pvrtc(bool twoBit, bool alpha) => new(8, (data, w, h, output) =>
    {
        if (!System.Numerics.BitOperations.IsPow2(w) || !System.Numerics.BitOperations.IsPow2(h))
            throw new InvalidDataException("PVRTC requires power-of-two dimensions");
        PvrtcDecoder.DecompressPVRTC<Rgba, byte>(data, w, h, twoBit, output);
        if (!alpha)
            for (int i = 3; i < output.Length; i += 4) output[i] = 255;
        return data.Length;
    }, twoBit ? 8 : 4, 4, 2);

    internal static Layout PixelLayout(TextureFormat format) => format switch
    {
        TextureFormat.DXT1 => new(8, Bc1.Decompress<Rgba, byte>),
        TextureFormat.DXT3 => new(16, Bc2.Decompress<Rgba, byte>),
        TextureFormat.DXT5 => new(16, Bc3.Decompress<Rgba, byte>),
        TextureFormat.BC4 => new(8, Bc4.Decompress<Rgba, byte>),
        TextureFormat.BC5 => new(16, Bc5.Decompress<Rgba, byte>),
        TextureFormat.BC6H => new(16, (data, w, h, output) => Bc6h.Decompress<Rgba, byte>(data, w, h, false, output)),
        TextureFormat.BC7 => new(16, Bc7.Decompress<Rgba, byte>),
        TextureFormat.ETC_RGB4 => new(8, EtcDecoder.DecompressETC<Rgba, byte>),
        TextureFormat.ETC2_RGB => new(8, EtcDecoder.DecompressETC2<Rgba, byte>),
        TextureFormat.ETC2_RGBA1 => new(8, EtcDecoder.DecompressETC2A1<Rgba, byte>),
        TextureFormat.ETC2_RGBA8 => new(16, EtcDecoder.DecompressETC2A8<Rgba, byte>),
        TextureFormat.EAC_R => new(8, EtcDecoder.DecompressEACRUnsigned<Rgba, byte>),
        TextureFormat.EAC_R_SIGNED => new(8, EtcDecoder.DecompressEACRSigned<Rgba, byte>),
        TextureFormat.EAC_RG => new(16, EtcDecoder.DecompressEACRGUnsigned<Rgba, byte>),
        TextureFormat.EAC_RG_SIGNED => new(16, EtcDecoder.DecompressEACRGSigned<Rgba, byte>),
        TextureFormat.ASTC_4x4 or TextureFormat.ASTC_RGBA_4x4 => Astc(4),
        TextureFormat.ASTC_5x5 or TextureFormat.ASTC_RGBA_5x5 => Astc(5),
        TextureFormat.ASTC_6x6 or TextureFormat.ASTC_RGBA_6x6 => Astc(6),
        TextureFormat.ASTC_8x8 or TextureFormat.ASTC_RGBA_8x8 => Astc(8),
        TextureFormat.ASTC_10x10 or TextureFormat.ASTC_RGBA_10x10 => Astc(10),
        TextureFormat.ASTC_12x12 or TextureFormat.ASTC_RGBA_12x12 => Astc(12),
        TextureFormat.ASTC_HDR_4x4 => AstcHdr(4),
        TextureFormat.ASTC_HDR_5x5 => AstcHdr(5),
        TextureFormat.ASTC_HDR_6x6 => AstcHdr(6),
        TextureFormat.ASTC_HDR_8x8 => AstcHdr(8),
        TextureFormat.ASTC_HDR_10x10 => AstcHdr(10),
        TextureFormat.ASTC_HDR_12x12 => AstcHdr(12),
        TextureFormat.ATC_RGB4 => new(8, AtcDecoder.DecompressAtcRgb4<Rgba, byte>),
        TextureFormat.ATC_RGBA8 => new(16, AtcDecoder.DecompressAtcRgba8<Rgba, byte>),
        TextureFormat.PVRTC_RGB2 => Pvrtc(true, false),
        TextureFormat.PVRTC_RGBA2 => Pvrtc(true, true),
        TextureFormat.PVRTC_RGB4 => Pvrtc(false, false),
        TextureFormat.PVRTC_RGBA4 => Pvrtc(false, true),
        TextureFormat.YUY2 => new(4, (data, w, h, output) => (w & 1) == 0
            ? Yuy2Decoder.DecompressYUY2<Rgba, byte>(data, w, h, output)
            : throw new InvalidDataException("YUY2 requires pairs of pixels"), 2, 1),
        TextureFormat.Alpha8 or TextureFormat.R8 => new(1),
        TextureFormat.ARGB4444 or TextureFormat.RGBA4444 or TextureFormat.RGB565 or TextureFormat.R16
            or TextureFormat.RG16 or TextureFormat.RHalf => new(2),
        TextureFormat.RGB24 => new(3),
        TextureFormat.RGBA32 or TextureFormat.BGRA32 or TextureFormat.ARGB32 or TextureFormat.RG32
            or TextureFormat.RGHalf or TextureFormat.RFloat or TextureFormat.RGB9e5Float => new(4),
        TextureFormat.RGB48 => new(6),
        TextureFormat.RGBA64 or TextureFormat.RGBAHalf or TextureFormat.RGFloat => new(8),
        TextureFormat.RGBAFloat => new(16),
        _ => throw new NotSupportedException("Cannot decode Texture2D format " + format)
    };

    internal static byte[] Decode(int width, int height, int levels, TextureFormat format, byte[] source)
    {
        if (width <= 0 || height <= 0 || (long)width * height > 67108864 || levels < 1 ||
            levels > 1 + System.Numerics.BitOperations.Log2((uint)Math.Max(width, height)))
            throw new InvalidDataException("Invalid serialized texture dimensions");

        var layout = PixelLayout(format);
        int expected = 0, pixels = 0;
        for (int level = 0; level < levels; level++)
        {
            int w = Math.Max(1, width >> level), h = Math.Max(1, height >> level);
            expected = checked(expected + layout.Size(w, h));
            pixels = checked(pixels + w * h);
        }
        if (source.Length != expected)
            throw new InvalidDataException($"Expected {expected} bytes for {format}, got {source.Length}");
        if (format == TextureFormat.RGBA32) return source;
        byte[] output = new byte[checked(pixels * 4)];
        if (layout.Decode is { } decode)
        {
            int read = 0, written = 0;
            for (int level = 0; level < levels; level++)
            {
                int w = Math.Max(1, width >> level), h = Math.Max(1, height >> level);
                int size = layout.Size(w, h);
                int used = decode(source.AsSpan(read, size), w, h, output.AsSpan(written, w * h * 4));
                if (used != size) throw new InvalidDataException($"Invalid {format} block count at mip {level}");
                read += size;
                written += w * h * 4;
            }
        }
        else
        {
            Span<Color32> result = MemoryMarshal.Cast<byte, Color32>(output);
            for (int i = 0; i < pixels; i++)
                result[i] = Unpack(source.AsSpan(i * layout.Bytes, layout.Bytes), format);
        }
        return output;
    }

    static Color32 Unpack(ReadOnlySpan<byte> data, TextureFormat format)
    {
        static byte Four(int bits) => (byte)((bits & 15) * 17);
        static byte Five(int bits) => (byte)(((bits & 31) << 3) | ((bits & 31) >> 2));
        static byte Six(int bits) => (byte)(((bits & 63) << 2) | ((bits & 63) >> 4));
        static byte U16(ReadOnlySpan<byte> bytes) => (byte)((ReadUInt16LittleEndian(bytes) + 128) / 257);
        static byte Unit(float v) => (byte)(Math.Clamp(v, 0, 1) * 255 + .5f);
        static byte Half(ReadOnlySpan<byte> bytes) => Unit((float)ReadHalfLittleEndian(bytes));
        static byte Float(ReadOnlySpan<byte> bytes) => Unit(ReadSingleLittleEndian(bytes));
        if (format == TextureFormat.RGB9e5Float)
        {
            var rgb = MemoryMarshal.Read<Rgb9e5>(data);
            return new(Unit((float)rgb.R), Unit((float)rgb.G), Unit((float)rgb.B), 255);
        }
        int bits = data.Length == 2 ? ReadUInt16LittleEndian(data) : 0;
        return format switch
        {
            TextureFormat.Alpha8 => new(255, 255, 255, data[0]),
            TextureFormat.R8 => new(data[0], 0, 0, 255),
            TextureFormat.RG16 => new(data[0], data[1], 0, 255),
            TextureFormat.RGB24 => new(data[0], data[1], data[2], 255),
            TextureFormat.ARGB32 => new(data[1], data[2], data[3], data[0]),
            TextureFormat.BGRA32 => new(data[2], data[1], data[0], data[3]),
            TextureFormat.ARGB4444 => new(Four(bits >> 8), Four(bits >> 4), Four(bits), Four(bits >> 12)),
            TextureFormat.RGBA4444 => new(Four(bits >> 12), Four(bits >> 8), Four(bits >> 4), Four(bits)),
            TextureFormat.RGB565 => new(Five(bits >> 11), Six(bits >> 5), Five(bits), 255),
            TextureFormat.R16 => new(U16(data), 0, 0, 255),
            TextureFormat.RG32 => new(U16(data), U16(data[2..]), 0, 255),
            TextureFormat.RGB48 => new(U16(data), U16(data[2..]), U16(data[4..]), 255),
            TextureFormat.RGBA64 => new(U16(data), U16(data[2..]), U16(data[4..]), U16(data[6..])),
            TextureFormat.RHalf => new(Half(data), 0, 0, 255),
            TextureFormat.RGHalf => new(Half(data), Half(data[2..]), 0, 255),
            TextureFormat.RGBAHalf => new(Half(data), Half(data[2..]), Half(data[4..]), Half(data[6..])),
            TextureFormat.RFloat => new(Float(data), 0, 0, 255),
            TextureFormat.RGFloat => new(Float(data), Float(data[4..]), 0, 255),
            TextureFormat.RGBAFloat => new(Float(data), Float(data[4..]), Float(data[8..]), Float(data[12..])),
            _ => throw new NotSupportedException("Invalid pixel format " + format)
        };
    }
}
