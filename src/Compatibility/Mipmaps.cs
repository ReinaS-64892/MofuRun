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
        public Color[] GetPixels()=>Array.ConvertAll(GetPixels32(),p=>(Color)p);
        public T[] GetRawTextureData<T>() where T:struct => MemoryMarshal.Cast<Color32,T>(pixels.AsSpan()).ToArray();
        public void LoadRawTextureData(ReadOnlySpan<byte> data)
        {
            if(data.Length!=pixels.Length*4) throw new ArgumentException("Texture data has incorrect length");
            data.CopyTo(MemoryMarshal.AsBytes(pixels.AsSpan()));
        }
        public void SetPixelData(byte[] data,int level)
        {
            if(level!=0) throw new NotSupportedException("Nonzero mip offset");
            data.AsSpan().CopyTo(MemoryMarshal.AsBytes(pixels.AsSpan()));
        }
        public void Apply(bool updateMipmaps=true,bool makeNoLongerReadable=false)
        {
            discarded |= makeNoLongerReadable;
            if(!updateMipmaps || mipmapCount==1) return;
            int offset=0,w=width,h=height;
            for(int i=1;i<mipmapCount;i++)
            {
                int dest=offset+w*h, dw=Math.Max(1,w/2),dh=Math.Max(1,h/2);
                for(int y=0;y<dh;y++)
                for(int x=0;x<dw;x++)
                {
                    int start=offset+2*y*w+2*x;
                    int dx=w>1 ? 1:0,dy=h>1 ? w:0;
                    var a=pixels[start];
                    var b=pixels[start+dx];
                    var c=pixels[start+dy];
                    var d=pixels[start+dx+dy];
                    static byte Avg(int sum)=>(byte)((sum+2)/4);
                    pixels[dest+y*dw+x]=new(Avg(a.r+b.r+c.r+d.r),Avg(a.g+b.g+c.g+d.g),
                        Avg(a.b+b.b+c.b+d.b),Avg(a.a+b.a+c.a+d.a));
                }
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
