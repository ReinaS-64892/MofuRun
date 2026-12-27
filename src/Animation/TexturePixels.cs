// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Runtime.InteropServices;
using BCnEncoder.Decoder;
using BCnEncoder.Shared;
using UnityEngine;
using static System.Buffers.Binary.BinaryPrimitives;

namespace MofuRun;

// Serialized pixel order and format IDs follow the public TextureFormat API
// and https://github.com/Perfare/AssetStudio/blob/master/AssetStudioUtility/Texture2DConverter.cs
internal static class TexturePixels
{
    internal static byte[] Decode(int width,int height,int levels,TextureFormat format,byte[] source)
    {
        if(width<=0||height<=0||(long)width*height>67108864||levels<1||
            levels>1+System.Numerics.BitOperations.Log2((uint)Math.Max(width,height)))
            throw new InvalidDataException("Invalid serialized texture dimensions");
        (int bytes,CompressionFormat? block)=format switch
        {
            TextureFormat.DXT1=>(8,(CompressionFormat?)CompressionFormat.Bc1WithAlpha),
            TextureFormat.DXT5=>(16,CompressionFormat.Bc3),
            TextureFormat.BC4=>(8,CompressionFormat.Bc4),
            TextureFormat.BC5=>(16,CompressionFormat.Bc5),
            TextureFormat.BC7=>(16,CompressionFormat.Bc7),
            TextureFormat.Alpha8 or TextureFormat.R8=>(1,null),
            TextureFormat.ARGB4444 or TextureFormat.RGBA4444 or TextureFormat.RGB565 or TextureFormat.R16
                or TextureFormat.RG16 or TextureFormat.RHalf=>(2,null),
            TextureFormat.RGB24=>(3,null),
            TextureFormat.RGBA32 or TextureFormat.BGRA32 or TextureFormat.ARGB32 or TextureFormat.RG32
                or TextureFormat.RGHalf or TextureFormat.RFloat=>(4,null),
            TextureFormat.RGB48=>(6,null),
            TextureFormat.RGBA64 or TextureFormat.RGBAHalf or TextureFormat.RGFloat=>(8,null),
            TextureFormat.RGBAFloat=>(16,null),
            _=>throw new NotSupportedException("Cannot decode Texture2D format "+format)
        };
        int Size(int w,int h)=>checked(bytes*(block.HasValue?((w+3)/4)*((h+3)/4):w*h));
        int expected=0,pixels=0;
        int w=width,h=height;
        for(int level=0;level<levels;level++)
        {
            expected=checked(expected+Size(w,h));
            pixels=checked(pixels+w*h);
            w=Math.Max(w/2,1);
            h=Math.Max(h/2,1);
        }
        if(source.Length!=expected)throw new InvalidDataException($"Expected {expected} bytes for {format}, got {source.Length}");
        if(format==TextureFormat.RGBA32)return source;
        byte[] output=new byte[checked(pixels*4)];
        Span<Color32> result=MemoryMarshal.Cast<byte,Color32>(output);
        if(block is {} compression)
        {
            var decoder=new BcDecoder();
            using var stream=new MemoryStream(source,false);
            w=width;h=height;
            for(int level=0;level<levels;level++)
            {
                var decoded=decoder.DecodeRaw(stream,w,h,compression);
                if(decoded.Length!=w*h)throw new InvalidDataException("Incorrect number of decompressed pixels");
                for(int i=0;i<decoded.Length;i++)
                {
                    var p=decoded[i];
                    result[i]=new(p.r,p.g,p.b,p.a);
                }
                result=result[decoded.Length..];
                w=Math.Max(w/2,1);
                h=Math.Max(h/2,1);
            }
        }
        else
        {
            for(int i=0;i<pixels;i++)result[i]=Unpack(source.AsSpan(i*bytes,bytes),format);
        }
        return output;
    }
    static Color32 Unpack(ReadOnlySpan<byte> data,TextureFormat format)
    {
        static byte Four(int bits)=>(byte)((bits&15)*17);
        static byte Five(int bits)=>(byte)(((bits&31)<<3)|((bits&31)>>2));
        static byte Six(int bits)=>(byte)(((bits&63)<<2)|((bits&63)>>4));
        static byte U16(ReadOnlySpan<byte> bytes)=>(byte)((ReadUInt16LittleEndian(bytes)+128)/257);
        static byte Unit(float v)=>(byte)(Math.Clamp(v,0,1)*255+.5f);
        static byte Half(ReadOnlySpan<byte> bytes)=>Unit((float)ReadHalfLittleEndian(bytes));
        static byte Float(ReadOnlySpan<byte> bytes)=>Unit(ReadSingleLittleEndian(bytes));
        int bits=data.Length==2?ReadUInt16LittleEndian(data):0;
        return format switch
        {
            TextureFormat.Alpha8=>new(255,255,255,data[0]),
            TextureFormat.R8=>new(data[0],0,0,255),
            TextureFormat.RG16=>new(data[0],data[1],0,255),
            TextureFormat.RGB24=>new(data[0],data[1],data[2],255),
            TextureFormat.ARGB32=>new(data[1],data[2],data[3],data[0]),
            TextureFormat.BGRA32=>new(data[2],data[1],data[0],data[3]),
            TextureFormat.ARGB4444=>new(Four(bits>>8),Four(bits>>4),Four(bits),Four(bits>>12)),
            TextureFormat.RGBA4444=>new(Four(bits>>12),Four(bits>>8),Four(bits>>4),Four(bits)),
            TextureFormat.RGB565=>new(Five(bits>>11),Six(bits>>5),Five(bits),255),
            TextureFormat.R16=>new(U16(data),0,0,255),
            TextureFormat.RG32=>new(U16(data),U16(data[2..]),0,255),
            TextureFormat.RGB48=>new(U16(data),U16(data[2..]),U16(data[4..]),255),
            TextureFormat.RGBA64=>new(U16(data),U16(data[2..]),U16(data[4..]),U16(data[6..])),
            TextureFormat.RHalf=>new(Half(data),0,0,255),
            TextureFormat.RGHalf=>new(Half(data),Half(data[2..]),0,255),
            TextureFormat.RGBAHalf=>new(Half(data),Half(data[2..]),Half(data[4..]),Half(data[6..])),
            TextureFormat.RFloat=>new(Float(data),0,0,255),
            TextureFormat.RGFloat=>new(Float(data),Float(data[4..]),0,255),
            TextureFormat.RGBAFloat=>new(Float(data),Float(data[4..]),Float(data[8..]),Float(data[12..])),
            _=>throw new NotSupportedException("Invalid pixel format "+format)
        };
    }
}
