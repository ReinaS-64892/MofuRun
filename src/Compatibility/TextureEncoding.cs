// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Runtime.InteropServices;
using AstcSharp;
using AstcSharp.Core;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using Unilacrum.AssetBundle;
using UnityEngine;
using static System.Buffers.Binary.BinaryPrimitives;

namespace MofuRun;

internal static partial class TexturePixels
{
    static Footprint AstcFootprint(int size) => Footprint.FromFootprintType(size switch
    {
        4 => FootprintType.Footprint4x4,
        5 => FootprintType.Footprint5x5,
        6 => FootprintType.Footprint6x6,
        8 => FootprintType.Footprint8x8,
        10 => FootprintType.Footprint10x10,
        12 => FootprintType.Footprint12x12,
        _ => throw new ArgumentOutOfRangeException(nameof(size))
    });

    internal static Color[] DecodeAstcHdr(byte[] data,int offset,int width,int height,int size)
    {
        int count=checked(width*height);
        using var input=new MemoryStream(data,offset,data.Length-offset,false);
        using var output=new MemoryStream(checked(count*16));
        AstcDecoder.DecompressHdrImage(input,output,width,height,AstcFootprint(size));
        if(output.Length!=count*16)throw new InvalidDataException("Incomplete ASTC HDR image");
        return MemoryMarshal.Cast<byte,Color>(output.GetBuffer().AsSpan(0,count*16)).ToArray();
    }

    // A NativeArray can edit the compressed bytes in place. Key the block cache
    // by its contents, not by the identity of the texture.
    [ThreadStatic] static (UInt128 Bits,int Size,Color[] Colors) lastHdrBlock;
    internal static Color ReadAstcHdr(byte[] data,int width,int index,int size)
    {
        int x=index%width,y=index/width;
        int offset=16*((y/size)*((width+size-1)/size)+x/size);
        var bits=ReadUInt128LittleEndian(data.AsSpan(offset,16));
        if(lastHdrBlock.Size!=size || lastHdrBlock.Bits!=bits)
            lastHdrBlock=(bits,size,DecodeAstcHdr(data,offset,size,size,size));
        return lastHdrBlock.Colors[(y%size)*size+x%size];
    }

    static Layout AstcHdr(int size) => new(16, (data, width, height, rgba) =>
    {
        using var input = new MemoryStream(data.ToArray(), false);
        using var decoded = new MemoryStream(checked(rgba.Length * 2));
        AstcDecoder.DecompressHdrImageHalf(input, decoded, width, height, AstcFootprint(size));
        if (decoded.Length != rgba.Length * 2) throw new InvalidDataException("Incomplete ASTC HDR image");
        var half = decoded.GetBuffer();
        for (int i = 0; i < rgba.Length; i++)
            rgba[i] = (byte)(Math.Clamp((float)ReadHalfLittleEndian(half.AsSpan(i * 2)), 0, 1) * 255 + .5f);
        return data.Length;
    }, size, size);

    // Material and menu passes can request target compression even if the
    // result will go straight to Unilacrum. Encode lazily for raw-data users.
    // Each level has already been filtered in the correct color space.
    internal static byte[] Encode(int width, int height, int levels, TextureFormat format, ReadOnlySpan<Color32> pixels,
        bool srgb = false)
    {
        var layout = PixelLayout(format);
        if (format is TextureFormat.DXT1 or TextureFormat.DXT3 or TextureFormat.DXT5 or
            TextureFormat.BC4 or TextureFormat.BC5 or TextureFormat.BC7 ||
            (format is >= TextureFormat.ASTC_4x4 and <= TextureFormat.ASTC_RGBA_12x12 && TextureBlockEncoder.NativeAvailable))
        {
            int target = (int)format;
            if (format >= TextureFormat.ASTC_RGBA_4x4) target -= 6;
            return TextureBlockEncoder.Encode(MemoryMarshal.AsBytes(pixels), width, height, levels,
                (TextureBlockFormat)target, srgb);
        }
        var encoder = format == TextureFormat.BC6H ? new BcEncoder(CompressionFormat.Bc6U) : null;
        if (encoder != null) encoder.OutputOptions.GenerateMipMaps = false;
        using var stream = new MemoryStream();
        for (int i = 0; i < levels; i++)
        {
            int w = Math.Max(1, width >> i), h = Math.Max(1, height >> i);
            var level = pixels[..(w * h)];
            pixels = pixels[level.Length..];
            long start = stream.Position;
            if (format == TextureFormat.BC6H)
            {
                var hdr = new ColorRgbFloat[level.Length];
                for (int j = 0; j < level.Length; j++)
                    hdr[j] = new(level[j].r / 255f, level[j].g / 255f, level[j].b / 255f);
                stream.Write(encoder.EncodeToRawBytesHdr(new(hdr, h, w))[0]);
            }
            else if (format is >= TextureFormat.ASTC_4x4 and <= TextureFormat.ASTC_RGBA_12x12)
            {
                using var input = new MemoryStream(MemoryMarshal.AsBytes(level).ToArray(), false);
                AstcEncoder.CompressImage(input, stream, w, h, AstcFootprint(layout.Width));
            }
            else if (format is >= TextureFormat.ASTC_HDR_4x4 and <= TextureFormat.ASTC_HDR_12x12)
            {
                var bytes = new byte[checked(level.Length * 8)];
                for (int j = 0; j < level.Length; j++)
                    Pack(level[j], bytes.AsSpan(j * 8, 8), TextureFormat.RGBAHalf);
                using var input = new MemoryStream(bytes, false);
                AstcEncoder.CompressHdrImage(input, stream, w, h, AstcFootprint(layout.Width));
            }
            else
            {
                if (layout.Decode != null) throw new NotSupportedException("Cannot encode Texture2D format " + format);
                var data = new byte[layout.Size(w, h)];
                for (int j = 0; j < level.Length; j++)
                    Pack(level[j], data.AsSpan(j * layout.Bytes, layout.Bytes), format);
                stream.Write(data);
            }
            if (stream.Position - start != layout.Size(w, h))
                throw new InvalidDataException($"Incorrect encoded size for {format} level {i}");
        }
        return stream.ToArray();
    }

    static void Pack(Color32 p, Span<byte> bytes, TextureFormat format)
    {
        static int Four(byte channel) => (channel * 15 + 127) / 255;
        switch (format)
        {
            case TextureFormat.RGBA32: MemoryMarshal.Write(bytes, in p); break;
            case TextureFormat.Alpha8: bytes[0] = p.a; break;
            case TextureFormat.R8: bytes[0] = p.r; break;
            case TextureFormat.RG16: bytes[0] = p.r; bytes[1] = p.g; break;
            case TextureFormat.RGB24: bytes[0] = p.r; bytes[1] = p.g; bytes[2] = p.b; break;
            case TextureFormat.ARGB32: bytes[0] = p.a; bytes[1] = p.r; bytes[2] = p.g; bytes[3] = p.b; break;
            case TextureFormat.BGRA32: bytes[0] = p.b; bytes[1] = p.g; bytes[2] = p.r; bytes[3] = p.a; break;
            case TextureFormat.R16 or TextureFormat.RG32 or TextureFormat.RGB48 or TextureFormat.RGBA64:
            case TextureFormat.RHalf or TextureFormat.RGHalf or TextureFormat.RGBAHalf:
            case TextureFormat.RFloat or TextureFormat.RGFloat or TextureFormat.RGBAFloat or TextureFormat.RGB9e5Float:
                WriteColor(p, bytes, format);
                break;
            case TextureFormat.RGB565:
                WriteUInt16LittleEndian(bytes, (ushort)(((p.r * 31 + 127) / 255 << 11) |
                    ((p.g * 63 + 127) / 255 << 5) | ((p.b * 31 + 127) / 255)));
                break;
            case TextureFormat.ARGB4444:
                WriteUInt16LittleEndian(bytes, (ushort)((Four(p.a) << 12) | (Four(p.r) << 8) | (Four(p.g) << 4) | Four(p.b)));
                break;
            case TextureFormat.RGBA4444:
                WriteUInt16LittleEndian(bytes, (ushort)((Four(p.r) << 12) | (Four(p.g) << 8) | (Four(p.b) << 4) | Four(p.a)));
                break;
            default: throw new NotSupportedException("Cannot encode Texture2D format " + format);
        }
    }
}
