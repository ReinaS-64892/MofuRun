// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Runtime.InteropServices;
using StbImageSharp;
using V4=System.Numerics.Vector4;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    static bool IsHdr(string path)=>path.EndsWith(".hdr",StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".exr",StringComparison.OrdinalIgnoreCase);

    // Keep the linear radiance separate from the compatibility API's RGBA8
    // view. Filtering after clipping would discard the energy of bright texels.
    static void FillHdr(ImageJob job)
    {
        var (image,_,stream,w,h,_,_)=job;
        Span<V4> src;
        if(ExrImage.Matches(stream))
        {
            var decoded=ExrImage.Read(job.Path,true);
            if(decoded.Width!=w || decoded.Height!=h)throw new InvalidDataException("HDR dimensions changed");
            src=decoded.Pixels;
        }
        else
        {
            var decoded=ImageResultFloat.FromStream(stream,ColorComponents.RedGreenBlueAlpha);
            if(decoded.Width!=w || decoded.Height!=h)throw new InvalidDataException("HDR dimensions changed");
            src=MemoryMarshal.Cast<float,V4>(decoded.Data.AsSpan());
        }
        var rgba=new byte[checked(image.PixelCount*4)];
        job.HalfPixels=new byte[checked(image.PixelCount*8)];
        var half=MemoryMarshal.Cast<byte,Half>(job.HalfPixels);
        int dw=image.width,dh=image.height,offset=0;
        for(int level=0;level<image.mipmapCount;level++)
        {
            var dst=new V4[dw*dh];
            for(int y=0;y<dh;y++)
            for(int x=0;x<dw;x++)
            {
                long top=(long)y*h,left=(long)x*w;
                V4 sum=default;
                for(int sy=(int)(top/dh);(long)sy*dh<top+h;sy++)
                {
                    long wy=Math.Min(top+h,(long)(sy+1)*dh)-Math.Max(top,(long)sy*dh);
                    for(int sx=(int)(left/dw);(long)sx*dw<left+w;sx++)
                    {
                        long wx=Math.Min(left+w,(long)(sx+1)*dw)-Math.Max(left,(long)sx*dw);
                        sum+=src[(level==0?h-1-sy:sy)*w+sx]*(wx*wy);
                    }
                }
                var value=dst[y*dw+x]=sum/((float)w*h);
                for(int c=0;c<4;c++)
                {
                    int i=offset++;
                    float sample=value[c];
                    if(!float.IsFinite(sample))throw new InvalidDataException("Non-finite HDR sample");
                    half[i]=(Half)Math.Clamp(sample,-65504,65504);
                    rgba[i]=(byte)(Math.Clamp(sample,0,1)*255+.5f);
                }
            }
            src=dst;
            w=dw;h=dh;
            dw=Math.Max(1,w/2);dh=Math.Max(1,h/2);
        }
        image.AdoptPixels(rgba);
        image.AttachEncoding(UnityEngine.TextureFormat.RGBAHalf,job.HalfPixels);
    }
}
