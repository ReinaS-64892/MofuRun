using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace UnityEngine.Rendering
{
    public enum TextureDimension { Tex2D,Tex2DArray,Cube,CubeArray,Tex3D }
}
namespace UnityEngine.Experimental.Rendering
{
    // SceneTexture holds decoded RGBA8, including when the requested target is a compressed format.
    public static partial class GraphicsFormatUtility
    {
        public static bool IsCrunchFormat(TextureFormat format)=>format is TextureFormat.DXT1Crunched or TextureFormat.DXT5Crunched;
        public static bool IsCompressedFormat(TextureFormat format)=>false;
        public static int GetBlockWidth(TextureFormat format)=>1;
        public static int GetBlockHeight(TextureFormat format)=>1;
        public static int GetBlockSize(TextureFormat format)=>4;
        public static int ComputeMipmapSize(int w,int h,TextureFormat format)=>checked(w*h*4);
    }
}
namespace UnityEngine
{
    public enum RenderTextureMemoryless { None }
    public enum VRTextureUsage { None }
    public class CubemapArray:Texture {public int cubemapCount;}
    public class Texture2DArray:Texture {public int depth;}
    public class Texture3D:Texture
    {
        public int depth;
        public Texture3D(int width,int height,int depth,TextureFormat format,bool mipChain)
        {
            if(depth<=0 || width<=0 || height<=0)throw new ArgumentOutOfRangeException();
            this.depth=depth;
            this.width=width;
            this.height=height;
            mipmapCount=mipChain?1+System.Numerics.BitOperations.Log2((uint)Math.Max(depth,Math.Max(width,height))):1;
        }
    }
    public partial class Texture
    {
        public int mipmapCount {get;protected set;}=1;
        public bool isDataSRGB {get;protected set;}
        public int anisoLevel=1;
        public float mipMapBias;
        public Rendering.TextureDimension dimension=>Rendering.TextureDimension.Tex2D;
        public GraphicsFormat graphicsFormat=>isDataSRGB ? GraphicsFormat.R8G8B8A8_SRGB:GraphicsFormat.R8G8B8A8_UNorm;
    }
    public partial class RenderTexture
    {
        public int volumeDepth=1;
        public bool useMipMap,autoGenerateMips;
        public RenderTexture(int width,int height,int depth):this(width,height,depth,GraphicsFormat.R8G8B8A8_UNorm){}
        public bool Create()
        {
            mipmapCount=useMipMap?1+System.Numerics.BitOperations.Log2((uint)Math.Max(width,height)):1;
            Allocate(width,height,mipmapCount);
            return true;
        }
        public static RenderTexture GetTemporary(int width,int height,int depth,GraphicsFormat format,int aa,
            RenderTextureMemoryless mode,VRTextureUsage usage,bool dynamicScale)=>new(width,height,depth,format);
        public static void ReleaseTemporary(RenderTexture target)=>DestroyImmediate(target);
    }
    public partial class Texture2D
    {

        public void SetPixel(int x,int y,Color c)=>pixels[y*width+x]=c;
        public Color[] GetPixels(int level=0)=>Array.ConvertAll(GetPixels32(level),p=>(Color)p);
        Span<Color32> Level(int level)
        {
            if((uint)level>=mipmapCount)throw new ArgumentOutOfRangeException(nameof(level));
            int offset=0,w=width,h=height;
            while(level-->0)
            {
                offset+=w*h;
                w=Math.Max(1,w/2);
                h=Math.Max(1,h/2);
            }
            return pixels.AsSpan(offset,w*h);
        }
        public T[] GetRawTextureData<T>() where T:struct => MemoryMarshal.Cast<Color32,T>(pixels.AsSpan()).ToArray();
        public void LoadRawTextureData(ReadOnlySpan<byte> data)
        {
            if(data.Length!=pixels.Length*4) throw new ArgumentException("Texture data has incorrect length");
            data.CopyTo(MemoryMarshal.AsBytes(pixels.AsSpan()));
        }
        public void SetPixelData(byte[] data,int level)
        {
            var destination=MemoryMarshal.AsBytes(Level(level));
            data.AsSpan(0,destination.Length).CopyTo(destination);
        }
        internal void ImportImage(ReadOnlySpan<Color32> source,int w,int h)
        {
            if(w!=width || h!=height)
            {
                Resample(source,w,h,Level(0),width,height,true);
                return;
            }
            for(int y=0;y<h;y++)source.Slice(y*w,w).CopyTo(pixels.AsSpan((h-1-y)*w,w));
        }

        void Resample(ReadOnlySpan<Color32> source,int w,int h,Span<Color32> target,int dw,int dh,bool flipY)
        {
            // Compute overlap in integer units (dw horizontally and
            // dh vertically per input texel). An odd edge contributes
            // to the last pixel instead of being truncated.
            double area=(double)w*h;
            for(int y=0;y<dh;y++)
            {
                long top=(long)y*h, bottom=top+h;
                for(int x=0;x<dw;x++)
                {
                    long left=(long)x*w, right=left+w;
                    double r=0,g=0,b=0,a=0;
                    for(int sy=(int)(top/dh);(long)sy*dh<bottom;sy++)
                    {
                        long wy=Math.Min(bottom,(long)(sy+1)*dh)-Math.Max(top,(long)sy*dh);
                        for(int sx=(int)(left/dw);(long)sx*dw<right;sx++)
                        {
                            long wx=Math.Min(right,(long)(sx+1)*dw)-Math.Max(left,(long)sx*dw);
                            double weight=wx*wy;
                            var color=source[(flipY ? h-1-sy : sy)*w+sx];
                            r+=weight*Decode(color.r);
                            g+=weight*Decode(color.g);
                            b+=weight*Decode(color.b);
                            a+=weight*color.a;
                        }
                    }
                    target[y*dw+x]=new(Encode(r/area),Encode(g/area),Encode(b/area),(byte)(a/area+0.5));
                }
            }
        }

        public void Apply(bool updateMipmaps=true,bool makeNoLongerReadable=false)
        {
            discarded |= makeNoLongerReadable;
            if(!updateMipmaps || mipmapCount==1) return;
            int offset=0,w=width,h=height;
            for(int i=1;i<mipmapCount;i++)
            {
                int dest=offset+w*h, dw=Math.Max(1,w/2),dh=Math.Max(1,h/2);
                Resample(pixels.AsSpan(offset,w*h),w,h,pixels.AsSpan(dest,dw*dh),dw,dh,false);
                offset=dest;
                w=dw;
                h=dh;
            }
        }
    }
    public static partial class Graphics
    {
        public static void CopyTexture(Texture source,Texture target)=>source.pixels.CopyTo(target.pixels,0);
    }
}
