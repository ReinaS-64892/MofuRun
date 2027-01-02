// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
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
        int colors=mode==1?1:3;
        if(mode is not (1 or 3) || depth is not (8 or 16 or 32) || channels<colors || channels>56)
            throw new NotSupportedException($"Unsupported PSD composite mode {mode}, depth {depth}, channels {channels}.");
        for(int i=0;i<3;i++)
        {
            int length=Number(input,i==2 && psb?8:4);
            if(length>input.Length-input.Position)throw new InvalidDataException("Truncated PSD section.");
            input.Seek(length,SeekOrigin.Current);
        }
        int compression=Number(input,2);
        int count=checked(width*height),used=Math.Min(channels,colors+1);
        int bytes=depth/8,size=checked(count*used*bytes);
        byte[] planes;
        if(compression==0)
        {
            if(input.Length-input.Position<(long)count*channels*bytes)throw new InvalidDataException("Truncated PSD composite.");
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
            if(psb)ChannelImageDataParser.ParseRLECompressedWithPSB(encoded,(uint)(width*bytes),(uint)rows,planes);
            else ChannelImageDataParser.ParseRLECompressed(encoded,(uint)(width*bytes),(uint)rows,planes);
        }
        else throw new NotSupportedException($"Unsupported PSD composite compression {compression}.");

        var rgba=new byte[checked(count*4*bytes)];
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
}
