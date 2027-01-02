// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Runtime.InteropServices;
using StbImageSharp;
using UnityEditor;
using UnityEngine;
using Unilacrum.AssetBundle;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    static bool IsHdr(string path)=>path.EndsWith(".hdr",StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".exr",StringComparison.OrdinalIgnoreCase);

    static byte[] ReadHdr(ImageJob job)
    {
        var (image,_,stream,w,h,_,_)=job;
        if(ExrImage.Matches(stream))return ExrImage.Read(stream,w,h,image.format);
        var decoded=ImageResultFloat.FromStream(stream,ColorComponents.RedGreenBlueAlpha);
        if(decoded.Width!=w || decoded.Height!=h)throw new InvalidDataException("HDR dimensions changed");
        return MemoryMarshal.AsBytes(decoded.Data.AsSpan()).ToArray();
    }

    // Cubemaps keep their projection source until the writer has made each face.
    static TextureFormat HdrTarget(Texture2D image,int format,int compression)
    {
        if(image.format is not (TextureFormat.RGBAHalf or TextureFormat.RGBAFloat) ||
            EditorUserBuildSettings.activeBuildTarget is BuildTarget.Android or BuildTarget.iOS)return image.format;
        var target=format<0 ? (compression==0 ? TextureFormat.RGBAHalf : TextureFormat.BC6H) : (TextureFormat)format;
        return target switch
        {
            TextureFormat.BC6H when (image.width|image.height)%4==0=>target,
            TextureFormat.RGBAHalf or TextureFormat.RGBAFloat=>target,
            _=>image.format
        };
    }

    static void ImportHdrFormat(ImageJob job)
    {
        var image=job.Image;
        if(job.Target==image.format)return;
        if(job.Target==TextureFormat.RGBAFloat)
        {
            var source=MemoryMarshal.Cast<byte,Half>(image.StoredBytes);
            var floats=new byte[checked(source.Length*4)];
            var target=MemoryMarshal.Cast<byte,float>(floats);
            for(int i=0;i<source.Length;i++)target[i]=(float)source[i];
            image.AttachEncoding(TextureFormat.RGBAFloat,floats);
            return;
        }

        if(image.format==TextureFormat.RGBAFloat)job.SourceFloat=image.StoredBytes;
        var half=job.SourceFloat==null ? image.StoredBytes : HalfPreview(job.SourceFloat);
        if(job.Target==TextureFormat.RGBAHalf)
        {
            image.AttachEncoding(TextureFormat.RGBAHalf,half);
            return;
        }
        job.SourceHalf=half;
        var blocks=TextureBlockEncoder.Encode(half,image.width,image.height,image.mipmapCount,TextureBlockFormat.BC6H,false);
        image.AttachEncoding(TextureFormat.BC6H,null);
        image.LoadRawTextureData(blocks);
    }

    // Older bundle writers consume linear RGBAHalf. Keep the float buffer
    // authoritative, even for highlights outside the half range.
    static byte[] HalfPreview(ReadOnlySpan<byte> data)
    {
        var values=MemoryMarshal.Cast<byte,float>(data);
        byte[] result=new byte[checked(values.Length*2)];
        var half=MemoryMarshal.Cast<byte,Half>(result);
        for(int i=0;i<values.Length;i++)
            half[i]=(Half)(float.IsNaN(values[i])?0:Math.Clamp(values[i],-65504,65504));
        return result;
    }
}
