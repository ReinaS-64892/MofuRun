// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Runtime.InteropServices;
using AstcSharp;
using AstcSharp.Core;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;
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

    // Material and menu passes can request target compression even if the
    // result will go straight to Unilacrum. Encode lazily for raw-data users.
    // Each level has already been filtered in the correct color space.
    internal static byte[] Encode(int width, int height, int levels, TextureFormat format, ReadOnlySpan<Color32> pixels)
    {
        var layout = PixelLayout(format);
        CompressionFormat? bc = format switch
        {
            TextureFormat.DXT1 => CompressionFormat.Bc1WithAlpha,
            TextureFormat.DXT3 => CompressionFormat.Bc2,
            TextureFormat.DXT5 => CompressionFormat.Bc3,
            TextureFormat.BC4 => CompressionFormat.Bc4,
            TextureFormat.BC5 => CompressionFormat.Bc5,
            TextureFormat.BC7 => CompressionFormat.Bc7,
            _ => null
        };
        BcEncoder encoder = null;
        if (bc.HasValue)
        {
            encoder = new BcEncoder(bc.Value);
            encoder.OutputOptions.GenerateMipMaps = false;
        }
        using var stream = new MemoryStream();
        for (int i = 0; i < levels; i++)
        {
            int w = Math.Max(1, width >> i), h = Math.Max(1, height >> i);
            var level = pixels[..(w * h)];
            pixels = pixels[level.Length..];
            long start = stream.Position;
            if (encoder != null)
                stream.Write(encoder.EncodeToRawBytes(MemoryMarshal.AsBytes(level), w, h, PixelFormat.Rgba32)[0]);
            else if (format is >= TextureFormat.ASTC_4x4 and <= TextureFormat.ASTC_RGBA_12x12)
            {
                using var input = new MemoryStream(MemoryMarshal.AsBytes(level).ToArray(), false);
                AstcEncoder.CompressImage(input, stream, w, h, AstcFootprint(layout.Width));
            }
            else
            {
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
            case TextureFormat.Alpha8: bytes[0] = p.a; break;
            case TextureFormat.R8: bytes[0] = p.r; break;
            case TextureFormat.RG16: bytes[0] = p.r; bytes[1] = p.g; break;
            case TextureFormat.RGB24: bytes[0] = p.r; bytes[1] = p.g; bytes[2] = p.b; break;
            case TextureFormat.ARGB32: bytes[0] = p.a; bytes[1] = p.r; bytes[2] = p.g; bytes[3] = p.b; break;
            case TextureFormat.BGRA32: bytes[0] = p.b; bytes[1] = p.g; bytes[2] = p.r; bytes[3] = p.a; break;
            case TextureFormat.R16: WriteUInt16LittleEndian(bytes, (ushort)(p.r * 257)); break;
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
