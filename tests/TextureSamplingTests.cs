using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

internal static class TextureSamplingTests
{
    internal static void Verify(Action<bool,string> check)
    {
        Color32 clear=new(0,0,0,0),white=new(255,255,255,255);
        foreach(bool linear in new[]{true,false})
        {
            var image=new Texture2D(2,2,TextureFormat.RGBA32,true,linear);
            image.SetPixels32([clear,white,white,clear]);
            image.Apply();
            byte midpoint=linear ? (byte)128 : (byte)188;
            var expected=new Color32(midpoint,midpoint,midpoint,128);
            check(image.GetPixels32(1).Single()==expected,"mip filtering in linear light");
            var target=new RenderTexture(1,1,0,image.graphicsFormat);
            Graphics.Blit(image,target);
            check(target.pixels.Single()==expected,"bilinear interpolation in linear light");
            var raw=new RenderTexture(1,1,0,GraphicsFormat.R8G8B8A8_UNorm);
            Graphics.Blit(image,raw);
            check(raw.pixels.Single()==new Color32(128,128,128,128),"linear target encoding");
            image.SetPixelData([1,2,3,4],1);
            image.Apply(false);
            check(image.GetPixels32(1).Single()==new Color32(1,2,3,4) && image.GetPixels32()[1]==white,
                "update one mip without regeneration");
        }

        foreach(var (width,height) in new[]{(1,5),(5,1),(3,3),(7,5)})
        {
            var odd=new Texture2D(width,height,TextureFormat.RGBA32,true,true);
            odd.SetPixel(width-1,height-1,Color.white);
            odd.Apply();
            byte last=odd.GetPixels32(odd.mipmapCount-1).Single().a;
            check(Math.Abs(last-255f/(width*height))<=1,"preserve fractional edge coverage "+width+"x"+height);
            if(width*height==5)
                check(odd.GetPixels32(1).Select(p=>p.r).SequenceEqual(new byte[]{0,102}),"fractional mip footprint");
        }
    }
}
