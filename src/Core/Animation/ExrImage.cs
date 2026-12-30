// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Runtime.InteropServices;
using V4=System.Numerics.Vector4;

namespace MofuRun;

// Some panorama exports have a .hdr suffix but contain OpenEXR (including PIZ).
// Use the optional OpenEXR C RGBA reader only for files with its signature.
internal static class ExrImage
{
    const string Library="OpenEXR";
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)]
    static extern IntPtr ImfOpenInputFile([MarshalAs(UnmanagedType.LPUTF8Str)]string path);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)]
    static extern int ImfCloseInputFile(IntPtr file);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)]
    static extern IntPtr ImfInputHeader(IntPtr file);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)]
    static extern void ImfHeaderDataWindow(IntPtr header,out int x,out int y,out int right,out int bottom);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)]
    static extern int ImfInputSetFrameBuffer(IntPtr file,IntPtr pixels,nuint xStride,nuint yStride);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)]
    static extern int ImfInputReadPixels(IntPtr file,int first,int last);

    internal static bool Matches(Stream stream)
    {
        Span<byte> magic=stackalloc byte[4];
        int count=stream.ReadAtLeast(magic,4,false);
        stream.Position=0;
        return count==4 && magic.SequenceEqual("\x76\x2f\x31\x01"u8);
    }

    internal static (int Width,int Height,V4[] Pixels) Read(string path,bool decode)
    {
        IntPtr file;
        try { file=ImfOpenInputFile(path); }
        catch(DllNotFoundException error)
        {
            throw new NotSupportedException("This HDR contains OpenEXR data. Install OpenEXR with libOpenEXR.so.",error);
        }
        if(file==IntPtr.Zero)throw new InvalidDataException("Cannot open OpenEXR image");
        try
        {
            ImfHeaderDataWindow(ImfInputHeader(file),out int x,out int y,out int right,out int bottom);
            if(x!=0 || y!=0 || right<0 || bottom<0 || (right+1L)*(bottom+1L)>67108864)
                throw new InvalidDataException("Unsupported OpenEXR data window");
            int w=right+1,h=bottom+1;
            if(!decode)return (w,h,null);
            var samples=new Half[checked(w*h*4)];
            var pin=GCHandle.Alloc(samples,GCHandleType.Pinned);
            try
            {
                if(ImfInputSetFrameBuffer(file,pin.AddrOfPinnedObject(),1,(nuint)w)==0 ||
                    ImfInputReadPixels(file,0,bottom)==0)throw new InvalidDataException("Cannot decode OpenEXR pixels");
            }
            finally { pin.Free(); }
            // The RGBA API converts float channels to half. A bright light
            // can overflow during that conversion. Clamp before filtering.
            int clipped=0;
            float Sample(Half value)
            {
                if(Half.IsFinite(value))return (float)value;
                clipped++;
                return Half.IsNaN(value)?0:Half.IsNegative(value)?-65504:65504;
            }
            var pixels=new V4[w*h];
            for(int i=0;i<pixels.Length;i++)
                pixels[i]=new(Sample(samples[i*4]),Sample(samples[i*4+1]),Sample(samples[i*4+2]),Sample(samples[i*4+3]));
            if(clipped!=0)Console.Error.WriteLine($"Warning: Replaced {clipped} non-finite OpenEXR channel values before filtering.");
            return (w,h,pixels);
        }
        finally { ImfCloseInputFile(file); }
    }
}
