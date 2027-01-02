// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Runtime.InteropServices;
using UnityEngine;
using static System.Buffers.Binary.BinaryPrimitives;

namespace MofuRun
{
    internal static partial class TexturePixels
    {
        // Native texture buffers use little-endian channels even on big-endian hosts.
        internal static Color ReadColor(ReadOnlySpan<byte> data, TextureFormat format)
        {
            static float U(ReadOnlySpan<byte> p) => ReadUInt16LittleEndian(p) / 65535f;
            static float H(ReadOnlySpan<byte> p) => (float)ReadHalfLittleEndian(p);
            static float F(ReadOnlySpan<byte> p) => ReadSingleLittleEndian(p);
            switch (format)
            {
                case TextureFormat.R16: return new(U(data), 0, 0);
                case TextureFormat.RG32: return new(U(data), U(data[2..]), 0);
                case TextureFormat.RGB48: return new(U(data), U(data[2..]), U(data[4..]));
                case TextureFormat.RGBA64: return new(U(data), U(data[2..]), U(data[4..]), U(data[6..]));
                case TextureFormat.RHalf: return new(H(data), 0, 0);
                case TextureFormat.RGHalf: return new(H(data), H(data[2..]), 0);
                case TextureFormat.RGBAHalf: return new(H(data), H(data[2..]), H(data[4..]), H(data[6..]));
                case TextureFormat.RFloat: return new(F(data), 0, 0);
                case TextureFormat.RGFloat: return new(F(data), F(data[4..]), 0);
                case TextureFormat.RGBAFloat: return new(F(data), F(data[4..]), F(data[8..]), F(data[12..]));
                case TextureFormat.RGB9e5Float:
                    uint bits = ReadUInt32LittleEndian(data);
                    float scale = MathF.ScaleB(1, (int)(bits >> 27) - 24);
                    return new((bits & 511) * scale, ((bits >> 9) & 511) * scale, ((bits >> 18) & 511) * scale);
                default: return Unpack(data, format);
            }
        }

        internal static void WriteColor(Color color, Span<byte> data, TextureFormat format)
        {
            ReadOnlySpan<float> channels = [color.r, color.g, color.b, color.a];
            switch (format)
            {
                case TextureFormat.R16 or TextureFormat.RG32 or TextureFormat.RGB48 or TextureFormat.RGBA64:
                    for (int i = 0; i < data.Length; i += 2)
                        WriteUInt16LittleEndian(data[i..], (ushort)Math.Clamp(MathF.Round(channels[i/2] * 65535), 0, 65535));
                    break;
                case TextureFormat.RHalf or TextureFormat.RGHalf or TextureFormat.RGBAHalf:
                    for (int i = 0; i < data.Length; i += 2) WriteHalfLittleEndian(data[i..], (Half)channels[i/2]);
                    break;
                case TextureFormat.RFloat or TextureFormat.RGFloat or TextureFormat.RGBAFloat:
                    for (int i = 0; i < data.Length; i += 4) WriteSingleLittleEndian(data[i..], channels[i/4]);
                    break;
                case TextureFormat.RGB9e5Float:
                    // https://registry.khronos.org/OpenGL/extensions/EXT/EXT_texture_shared_exponent.txt
                    float max = Math.Clamp(Math.Max(color.r, Math.Max(color.g, color.b)), 0, 65408);
                    int exponent = max == 0 ? 0 : Math.Clamp(MathF.ILogB(max) + 16, 0, 31);
                    uint Mantissa(float v) => (uint)(MathF.ScaleB(Math.Clamp(v, 0, 65408), 24 - exponent) + .5f);
                    if (Mantissa(max) == 512) exponent++;
                    WriteUInt32LittleEndian(data, Mantissa(color.r) | Mantissa(color.g) << 9 |
                        Mantissa(color.b) << 18 | (uint)exponent << 27);
                    break;
                default: Pack(color, data, format); break;
            }
        }
    }
}

namespace UnityEngine
{
    public partial class Texture2D
    {
        // The serialized buffer is authoritative for non-RGBA8 formats. A
        // NativeArray may outlive Apply, so a borrowed buffer remains mutable.
        bool rawBorrowed;
        int directStride;
        internal bool DirectPixels => directStride != 0;
        internal byte[] NativeBytes => encoded ??= MofuRun.TexturePixels.Encode(width, height, mipmapCount, format, PixelStorage, isDataSRGB);
        internal byte[] StoredBytes => encoded;
        internal void CopyNativeStorage()
        {
            if (encoded != null) encoded = (byte[])encoded.Clone();
            rawBorrowed = false;
        }
        bool AstcHdr => format is >=TextureFormat.ASTC_HDR_4x4 and <=TextureFormat.ASTC_HDR_12x12;
        internal bool HighPrecisionRead => DirectPixels || format==TextureFormat.BC6H || AstcHdr;
        internal Color ReadColor(int index)
        {
            if(AstcHdr)return MofuRun.TexturePixels.ReadAstcHdr(NativeBytes,width,index,MofuRun.TexturePixels.PixelLayout(format).Width);
            if(format==TextureFormat.BC6H)
            {
                int x=index%width,y=index/width;
                int offset=16*((y/4)*((width+3)/4)+x/4);
                Span<Color> block=stackalloc Color[16];
                DecodeBc6(NativeBytes.AsSpan(offset,16),4,4,block);
                return block[(y%4)*4+x%4];
            }
            return MofuRun.TexturePixels.ReadColor(NativeBytes.AsSpan(index * directStride, directStride), format);
        }
        static void DecodeBc6(ReadOnlySpan<byte> bytes,int width,int height,Span<Color> destination) =>
            AssetRipper.TextureDecoder.Bc.Bc6h.Decompress<AssetRipper.TextureDecoder.Rgb.Formats.ColorRGBA<float>,float>(
                bytes,width,height,false,MemoryMarshal.AsBytes(destination));
        internal void WriteColor(int index, Color color)
        {
            var pixel = NativeBytes.AsSpan(index * directStride, directStride);
            MofuRun.TexturePixels.WriteColor(color, pixel, format);
            PixelStorage[index] = MofuRun.TexturePixels.ReadColor(pixel, format);
        }
        internal void RefreshPreview()
        {
            if (!rawBorrowed || encoded == null) return;
            var rgba = MofuRun.TexturePixels.Decode(width, height, mipmapCount, format, encoded);
            rgba.CopyTo(MemoryMarshal.AsBytes(PixelStorage.AsSpan()));
        }

        public byte[] GetRawTextureData() => format == TextureFormat.RGBA32
            ? MemoryMarshal.AsBytes(ReadPixelsSpan).ToArray() : (byte[])NativeBytes.Clone();

        public void SetPixels(Color[] colors, int level = 0)
        {
            var (start, count) = LevelRange(level).GetOffsetAndLength(PixelCount);
            if (colors.Length != count) throw new ArgumentException("Incorrect pixel count.");
            if (DirectPixels)
                for (int i = 0; i < count; i++) WriteColor(start + i, colors[i]);
            else SetPixels32(Array.ConvertAll(colors, c => (Color32)c), level);
        }

        internal void CopyLevel(Texture source, int srcMip, int dstMip)
        {
            if (source is Texture2D src && src.format == format && format != TextureFormat.RGBA32)
            {
                int offset = src.ByteOffset(srcMip);
                SetPixelBytes(src.NativeBytes.AsSpan(offset, src.ByteOffset(srcMip + 1) - offset), dstMip);
                return;
            }
            if (source is Texture2D image && image.HighPrecisionRead && DirectPixels)
            {
                SetPixels(image.GetPixels(srcMip), dstMip);
                return;
            }
            int start = 0;
            for (int i = 0; i < srcMip; i++)
                start += Math.Max(1, source.width >> i) * Math.Max(1, source.height >> i);
            var (target, count) = LevelRange(dstMip).GetOffsetAndLength(PixelCount);
            if (source is RenderTexture { Surface: {} surface } && DirectPixels)
            {
                for (int i = 0; i < count; i++) WriteColor(target + i, surface[start + i]);
                return;
            }
            if (source is Texture2D input) input.RefreshPreview();
            SetPixels32(source.ReadPixelsSpan.Slice(start, count).ToArray(), dstMip);
        }
    }
}
