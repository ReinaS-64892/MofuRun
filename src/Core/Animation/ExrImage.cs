// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using TinyEXR;
using static System.Buffers.Binary.BinaryPrimitives;
using UnityEngine;

namespace MofuRun;

internal static class ExrImage
{
    // Only load the library shipped with this CLI. Plain dotnet builds and
    // in-memory images use the managed reader, without a system EXR runtime.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int ReadNative([MarshalAs(UnmanagedType.LPUTF8Str)] string path,ref int width,ref int height,
        ref int bytes,[Out] byte[] dst,int capacity);

    static readonly Lazy<ReadNative> Native=new(()=>
    {
        string filename=OperatingSystem.IsWindows()?"mofurun_openexr.dll":
            OperatingSystem.IsMacOS()?"libmofurun_openexr.dylib":"libmofurun_openexr.so";
        string path=Path.Combine(AppContext.BaseDirectory,filename);
        if(!File.Exists(path))return null;
        var library=NativeLibrary.Load(path);
        return Marshal.GetDelegateForFunctionPointer<ReadNative>(NativeLibrary.GetExport(library,"mofu_read_exr"));
    });

    // Some panorama exports have a .hdr suffix but contain OpenEXR.
    internal static bool Matches(Stream stream)
    {
        Span<byte> magic=stackalloc byte[4];
        int count=stream.ReadAtLeast(magic,4,false);
        stream.Position=0;
        return count==4 && magic.SequenceEqual("\x76\x2f\x31\x01"u8);
    }

    internal static (int Width,int Height) Header(Stream stream,out TextureFormat format)
    {
        if(stream is FileStream file && Native.Value is {} read)
        {
            int width=0,height=0,size=0;
            if(read(file.Name,ref width,ref height,ref size,null,0)==0)
                throw new InvalidDataException("Cannot read OpenEXR header: "+file.Name);
            format=size==2?TextureFormat.RGBAHalf:TextureFormat.RGBAFloat;
            return (width,height);
        }
        var status=Exr.ParseEXRHeaderFromStream(stream,out _,out var header);
        if(status!=ExrResult.Success)throw new InvalidDataException($"Cannot read OpenEXR header: {status}");
        if(header.IsDeep)throw new NotSupportedException("Deep OpenEXR has no single color per pixel.");
        format=header.Channels.All(c=>c.PixelType==PixelType.Half)?TextureFormat.RGBAHalf:TextureFormat.RGBAFloat;
        return (checked((int)header.DataWindow.Width),checked((int)header.DataWindow.Height));
    }

    internal static byte[] Read(Stream stream,int width,int height,TextureFormat format)
    {
        if(stream is FileStream file && Native.Value is {} read)
        {
            int size=format==TextureFormat.RGBAHalf?2:4;
            var pixels=new byte[checked(width*height*4*size)];
            if(read(file.Name,ref width,ref height,ref size,pixels,pixels.Length)==0)
                throw new InvalidDataException("Cannot decode OpenEXR image: "+file.Name);
            return pixels;
        }
        var status=Exr.LoadEXRImageFromStream(stream,out var image);
        if(status!=ExrResult.Success)throw new InvalidDataException($"Cannot decode OpenEXR image: {status}");
        var level=image.GetLevel(0,0);
        if(level.Width!=width || level.Height!=height)throw new InvalidDataException("OpenEXR dimensions changed");

        // Prefer unqualified color channels, otherwise use one layer consistently.
        // TinyEXR's convenience loader also copies a single Y channel to alpha.
        var names=level.Channels.Select(c=>c.Name).ToArray();
        bool ColorChannel(string name)=>name[(name.LastIndexOf('.')+1)..] is "R" or "G" or "B" or "Y" or "A";
        var name=names.Where(ColorChannel).OrderBy(n=>n.Contains('.')).FirstOrDefault()
            ??throw new NotSupportedException("No OpenEXR color channels.");
        string prefix=name[..(name.LastIndexOf('.')+1)];
        ChannelBuffer Find(string suffix)=>level.Channels.FirstOrDefault(c=>c.Name==prefix+suffix);
        var gray=Find("Y");
        ChannelBuffer[] channels=[Find("R")??gray,Find("G")??gray,Find("B")??gray,Find("A")];
        int bytes=format==TextureFormat.RGBAHalf?2:4,count=checked(width*height);
        var data=new byte[checked(count*4*bytes)];
        for(int c=0;c<4;c++)
        {
            var channel=channels[c];
            if(channel!=null && channel.SampleCount!=count)
                throw new NotSupportedException("Subsampled OpenEXR color channels are unsupported.");
            int size=channel?.PixelType==PixelType.Half?2:4;
            for(int i=0;i<count;i++)
            {
                var dst=data.AsSpan((i*4+c)*bytes,bytes);
                if(channel==null)
                {
                    if(c!=3)continue;
                    if(bytes==2)WriteHalfLittleEndian(dst,(Half)1);
                    else WriteSingleLittleEndian(dst,1);
                    continue;
                }
                var src=channel.Data.Slice(i*size,size);
                if(channel.PixelType==PixelType.UInt)WriteSingleLittleEndian(dst,ReadUInt32LittleEndian(src));
                else if(size==bytes)src.CopyTo(dst);
                else WriteSingleLittleEndian(dst,(float)ReadHalfLittleEndian(src));
            }
        }
        return data;
    }
}
