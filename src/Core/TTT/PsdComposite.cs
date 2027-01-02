// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using static System.Buffers.Binary.BinaryPrimitives;
using net.rs64.PSDParser;

namespace MofuRun;

// TextureImporter consumes the saved composite. Avoid parsing adjustment
// layers and allocating layer pixels just to locate the image data section.
internal static class PsdComposite
{
    internal static bool Matches(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".psd" or ".psb";

    static int Number(Stream input,int bytes)
    {
        Span<byte> buffer=stackalloc byte[8];
        buffer.Clear();
        input.ReadExactly(buffer[(8-bytes)..]);
        return checked((int)ReadUInt64BigEndian(buffer));
    }

    internal static (int Width,int Height) Header(Stream input,out int depth)
    {
        Span<byte> header=stackalloc byte[26];
        input.ReadExactly(header);
        if(!header[..4].SequenceEqual(PSDLowLevelParser.OctBPSSignature) ||
            ReadUInt16BigEndian(header[4..]) is not (1 or 2))
            throw new InvalidDataException("Invalid PSD header.");
        depth=ReadUInt16BigEndian(header[22..]);
        return (ReadInt32BigEndian(header[18..]),ReadInt32BigEndian(header[14..]));
    }

    internal static byte[] Read(Stream input,int width,int height)
    {
        input.Position=4;
        bool psb=Number(input,2)==2;
        input.Position=12;
        int channels=Number(input,2);
        if(Number(input,4)!=height || Number(input,4)!=width)throw new InvalidDataException("PSD dimensions changed.");
        int depth=Number(input,2),mode=Number(input,2);
        int colors=mode switch {0 or 1 or 2=>1,3 or 9=>3,4=>4,_=>0};
        if(colors==0 || channels<colors || channels>56 || (mode switch
            {
                0=>depth!=1, 2=>depth!=8, 9=>depth is not (8 or 16), _=>depth is not (8 or 16 or 32)
            }))
            throw new NotSupportedException($"Unsupported PSD composite mode {mode}, depth {depth}, channels {channels}.");
        byte[] palette=null;
        for(int i=0;i<3;i++)
        {
            int length=Number(input,i==2 && psb?8:4);
            if(length>input.Length-input.Position)throw new InvalidDataException("Truncated PSD section.");
            if(i==0 && mode==2)
            {
                if(length!=768)throw new InvalidDataException("Invalid PSD color table.");
                palette=new byte[length];
                input.ReadExactly(palette);
            }
            else input.Seek(length,SeekOrigin.Current);
        }
        int compression=Number(input,2);
        int count=checked(width*height),used=Math.Min(channels,colors+1);
        int bytes=Math.Max(1,depth/8),rowBytes=checked((width*depth+7)/8);
        int size=checked(rowBytes*height*used);
        byte[] planes;
        if(compression==0)
        {
            if(input.Length-input.Position<(long)rowBytes*height*channels)throw new InvalidDataException("Truncated PSD composite.");
            planes=new byte[size];
            input.ReadExactly(planes);
        }
        else if(compression==1)
        {
            // Extra alpha/spot channels follow the first alpha plane. Their
            // row lengths still count towards the start of the PackBits data.
            int stride=psb?4:2,rows=checked(height*used);
            int table=checked(rows*stride);
            var lengths=new byte[table];
            input.ReadExactly(lengths);
            long total=0;
            for(int i=0;i<table;i+=stride)
                total+=psb?ReadUInt32BigEndian(lengths.AsSpan(i)):ReadUInt16BigEndian(lengths.AsSpan(i));
            input.Seek((long)(channels-used)*height*stride,SeekOrigin.Current);
            if(total>input.Length-input.Position || total>2L*size+rows)throw new InvalidDataException("Invalid PSD composite row sizes.");
            var encoded=new byte[checked(table+(int)total)];
            lengths.CopyTo(encoded,0);
            input.ReadExactly(encoded.AsSpan(table));
            planes=new byte[size];
            if(psb)ChannelImageDataParser.ParseRLECompressedWithPSB(encoded,(uint)rowBytes,(uint)rows,planes);
            else ChannelImageDataParser.ParseRLECompressed(encoded,(uint)rowBytes,(uint)rows,planes);
        }
        else if(compression is 2 or 3)
        {
            planes=new byte[size];
            using var zip=new ZLibStream(input,CompressionMode.Decompress,leaveOpen:true);
            zip.ReadExactly(planes);
            if(compression==3)UndoPrediction(planes,rowBytes,depth);
        }
        else throw new NotSupportedException($"Unsupported PSD composite compression {compression}.");

        var rgba=new byte[checked(count*4*bytes)];
        if(mode is 0 or 2)
        {
            for(int i=0;i<count;i++)
            {
                if(mode==0)
                {
                    int x=i%width;
                    bool black=(planes[i/width*rowBytes+x/8]&(128>>(x%8)))!=0;
                    rgba.AsSpan(4*i,3).Fill(black?(byte)0:(byte)255);
                }
                else for(int c=0;c<3;c++)rgba[4*i+c]=palette[c*256+planes[i]];
                rgba[4*i+3]=mode==2 && used>1?planes[count+i]:(byte)255;
            }
            return rgba;
        }
        if(mode is 4 or 9)
        {
            float Sample(int channel,int i)
            {
                var p=planes.AsSpan((channel*count+i)*bytes);
                return depth switch {8=>p[0]/255f,16=>ReadUInt16BigEndian(p)/65535f,_=>ReadSingleBigEndian(p)};
            }
            var format=depth switch {8=>TextureFormat.RGBA32,16=>TextureFormat.RGBA64,_=>TextureFormat.RGBAFloat};
            for(int i=0;i<count;i++)
            {
                float a=used>colors?Sample(colors,i):1;
                // Photoshop stores inverted CMYK samples. This is a device
                // conversion without an embedded ICC profile transform.
                var color=mode==4
                    ? new Color(Sample(0,i)*Sample(3,i),Sample(1,i)*Sample(3,i),Sample(2,i)*Sample(3,i),a)
                    : Lab(Sample(0,i)*100,Sample(1,i)*255-128,Sample(2,i)*255-128,a);
                TexturePixels.WriteColor(color,rgba.AsSpan(4*i*bytes,4*bytes),format);
            }
            return rgba;
        }
        if(depth>8)
        {
            for(int i=0;i<count;i++)
            for(int c=0;c<4;c++)
            {
                int plane=c==3?colors:colors==1?0:c;
                var target=rgba.AsSpan((4*i+c)*bytes,bytes);
                if(plane==used)
                {
                    if(depth==16)target.Fill(255);
                    else WriteSingleLittleEndian(target,1);
                }
                else
                {
                    planes.AsSpan((plane*count+i)*bytes,bytes).CopyTo(target);
                    target.Reverse();
                }
            }
            return rgba;
        }
        var data=new PSDLowLevelParser.PSDImageDataSectionData {Width=(uint)width,Height=(uint)height,Channels=(ushort)used};
        if(colors==1)
        {
            PSDLowLevelParser.ExpandChannelRToRGBPlusFillA(rgba,planes.AsSpan(0,count));
            if(used==2)for(int i=0;i<count;i++)rgba[4*i+3]=planes[count+i];
        }
        else if(used==3)PSDLowLevelParser.PackingR8ImageArray3ToRGBA32(data,rgba,planes);
        else PSDLowLevelParser.PackingR8ImageArray4ToRGBA32(data,rgba,planes);
        return rgba;
    }

    // ZIP prediction restarts on each channel row. Float rows first group
    // bytes by significance, then delta-code across the entire shuffled row.
    static void UndoPrediction(byte[] planes,int stride,int depth)
    {
        var scratch=depth==32?new byte[stride]:null;
        for(int start=0;start<planes.Length;start+=stride)
        {
            var row=planes.AsSpan(start,stride);
            if(depth==16)
            {
                for(int i=2;i<stride;i+=2)
                    WriteUInt16BigEndian(row[i..],unchecked((ushort)(ReadUInt16BigEndian(row[i..])+ReadUInt16BigEndian(row[(i-2)..]))));
                continue;
            }
            for(int i=1;i<stride;i++)row[i]=unchecked((byte)(row[i]+row[i-1]));
            if(depth!=32)continue;
            row.CopyTo(scratch);
            for(int i=0;i<stride;i++)row[i]=scratch[(i%4)*(stride/4)+i/4];
        }
    }

    static Color Lab(float l,float a,float b,float alpha)
    {
        // D50 Lab to D50 XYZ, then chromatically adapted sRGB.
        static float Xyz(float t)=>t>6f/29?t*t*t:(t-4f/29)*108/841;
        static float Srgb(float v)=>v<=.0031308f?12.92f*v:1.055f*MathF.Pow(v,1/2.4f)-.055f;
        float f=(l+16)/116,x=.96422f*Xyz(f+a/500),y=Xyz(f),z=.82521f*Xyz(f-b/200);
        return new(Srgb(3.1338561f*x-1.6168667f*y-.4906146f*z),
            Srgb(-.9787684f*x+1.9161415f*y+.033454f*z),
            Srgb(.0719453f*x-.2289914f*y+1.4052427f*z),alpha);
    }
}
