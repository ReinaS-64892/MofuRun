// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Runtime.InteropServices;
using StbImageSharp;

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
