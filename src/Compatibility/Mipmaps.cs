using System;
using Unity.Collections;
using System.Runtime.InteropServices;
using UnityEngine;
using MofuRun;
using UnityEngine.Experimental.Rendering;

namespace UnityEngine.Rendering
{
    public enum TextureDimension { Tex2D,Tex2DArray,Cube,CubeArray,Tex3D }
}
namespace UnityEngine.Experimental.Rendering
{
    // AAO uses these strides when copying whole texture blocks and extracting mips.
    public static partial class GraphicsFormatUtility
    {
        public static bool IsCrunchFormat(TextureFormat format)=>format is TextureFormat.DXT1Crunched or TextureFormat.DXT5Crunched;
        static TexturePixels.Layout Layout(TextureFormat format)=>TexturePixels.PixelLayout(format switch
        {
            TextureFormat.DXT1Crunched=>TextureFormat.DXT1,
            TextureFormat.DXT5Crunched=>TextureFormat.DXT5,
            _=>format
        });
        public static bool IsCompressedFormat(TextureFormat format)=>Layout(format).BlockHeight>1;
        public static int GetBlockWidth(TextureFormat format)=>Layout(format).BlockWidth;
        public static int GetBlockHeight(TextureFormat format)=>Layout(format).BlockHeight;
        public static int GetBlockSize(TextureFormat format)=>Layout(format).Bytes;
        public static int ComputeMipmapSize(int w,int h,TextureFormat format)=>Layout(format).Size(w,h);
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
        public GraphicsFormat graphicsFormat=>GraphicsFormatUtility.GetGraphicsFormat(
            this is Texture2D image?image.format:TextureFormat.RGBA32,isDataSRGB);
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

        // The renderer and Unilacrum use RGBA8. Keep a second, immutable view
        // for AAO while the source byte layout is still valid. Pixel edits
        // invalidate it because the CPU renderer does not re-encode blocks.
        byte[] encoded;
        internal void AttachEncoding(TextureFormat encoding,byte[] bytes)
        {
            format=encoding;
            encoded=bytes;
        }
        internal void InvalidateEncoding()
        {
            if(encoded!=null)AttachEncoding(TextureFormat.RGBA32,null);
        }
        internal void CopyEncoding(Texture2D original)
        {
            if(original==null || original.format!=format)InvalidateEncoding();
            else encoded=original.encoded;
        }

        public void SetPixel(int x,int y,Color c)
        {
            pixels[y*width+x]=c;
            InvalidateEncoding();
        }
        public Color[] GetPixels(int level=0)=>Array.ConvertAll(GetPixels32(level),p=>(Color)p);
        Span<Color32> Level(int level)=>pixels.AsSpan()[LevelRange(level)];
        Range LevelRange(int level)
        {
            if((uint)level>=mipmapCount)throw new ArgumentOutOfRangeException(nameof(level));
            int offset=0,w=width,h=height;
            while(level-->0)
            {
                offset+=w*h;
                w=Math.Max(1,w/2);
                h=Math.Max(1,h/2);
            }
            return offset..(offset+w*h);
        }
        int ByteOffset(int level)
        {
            var layout=TexturePixels.PixelLayout(format);
            int offset=0;
            for(int i=0;i<level;i++)
                offset=checked(offset+layout.Size(Math.Max(1,width>>i),Math.Max(1,height>>i)));
            return offset;
        }

        public NativeArray<T> GetRawTextureData<T>() where T:struct
        {
            if(format==TextureFormat.RGBA32)return NativeArray<T>.Wrap(pixels);
            if(GraphicsFormatUtility.IsCrunchFormat(format))return default;
            encoded??=TexturePixels.Encode(width,height,mipmapCount,format,pixels,isDataSRGB);
            return NativeArray<T>.Wrap(encoded);
        }

        public void LoadRawTextureData<T>(NativeArray<T> data) where T:struct =>
            LoadRawTextureData(MemoryMarshal.AsBytes(data.AsReadOnlySpan()));
        public void LoadRawTextureData(ReadOnlySpan<byte> data)
        {
            if(format==TextureFormat.RGBA32)
            {
                if(data.Length!=pixels.Length*4)throw new ArgumentException("Texture data has incorrect length");
                data.CopyTo(MemoryMarshal.AsBytes(pixels.AsSpan()));
                return;
            }
            var raw=data.ToArray();
            var rgba=TexturePixels.Decode(width,height,mipmapCount,format,raw);
            rgba.CopyTo(MemoryMarshal.AsBytes(pixels.AsSpan()));
            encoded=raw;
        }

        public void SetPixelData(byte[] data,int level)
        {
            var destination=MemoryMarshal.AsBytes(Level(level));
            if(format==TextureFormat.RGBA32)
            {
                data.AsSpan(0,destination.Length).CopyTo(destination);
                return;
            }
            var w=Math.Max(1,width>>level);
            var h=Math.Max(1,height>>level);
            var count=TexturePixels.PixelLayout(format).Size(w,h);
            var raw=data.AsSpan(0,count).ToArray();
            var rgba=TexturePixels.Decode(w,h,1,format,raw);
            if(mipmapCount==1)encoded=raw;
            else
            {
                var copy=encoded==null?new byte[ByteOffset(mipmapCount)]:(byte[])encoded.Clone();
                raw.CopyTo(copy,ByteOffset(level));
                encoded=copy;
            }
            rgba.CopyTo(destination);
        }
        void InvalidateReadback()
        {
            if(pixelState!=PixelState.Borrowed)pixelState=PixelState.Dirty;
        }
        internal void ImportImage(byte[] data,int w,int h)
        {
            InvalidateReadback();
            if(w!=width || h!=height)
            {
                Resample(data,0,w,h,0,width,height);
                return;
            }
            var source=MemoryMarshal.Cast<byte,Color32>(data.AsSpan());
            for(int y=0;y<h;y++)source.Slice(y*w,w).CopyTo(pixels.AsSpan((h-1-y)*w,w));
        }

        void Resample(byte[] image,int offset,int w,int h,int dest,int dw,int dh)
        {
            // Each row owns a disjoint destination. Finish all rows before the
            // next mip reads this one. Preserve accumulation order within pixels.
            int threshold=image==null ? 32768 : 262144;
            int jobs=(long)w*h<threshold && (long)dw*dh<threshold ? 1 : Math.Min(ImportWorkers.Count,dh);
            var buffer=PixelStorage;
            void Rows(int i)
            {
                ReadOnlySpan<Color32> source=image==null ? buffer.AsSpan(offset,w*h)
                    : MemoryMarshal.Cast<byte,Color32>(image.AsSpan());
                ResampleRows(source,w,h,buffer.AsSpan(dest,dw*dh),dw,dh,image!=null,
                    (int)((long)i*dh/jobs),(int)((long)(i+1)*dh/jobs));
            }
            if(jobs==1)Rows(0);
            else System.Threading.Tasks.Parallel.For(0,jobs,Rows);
        }

        void ResampleRows(ReadOnlySpan<Color32> source,int w,int h,Span<Color32> target,int dw,int dh,bool flipY,int start,int end)
        {
            // Compute overlap in integer units (dw horizontally and
            // dh vertically per input texel). An odd edge contributes
            // to the last pixel instead of being truncated.
            double area=(double)w*h;
            for(int y=start;y<end;y++)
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
            encoded=null;
            // ReadPixels defaults to rebuilding the entire chain. MA immediately
            // calls Apply again before compressing each menu icon.
            if(pixelState==PixelState.ReadbackMipsCurrent)return;
            GenerateMips(null);
        }

        void GenerateMips(Color32[] output)
        {
            int offset=0,w=width,h=height;
            for(int i=1;i<mipmapCount;i++)
            {
                int dest=offset+w*h, dw=Math.Max(1,w/2),dh=Math.Max(1,h/2);
                // Background jobs already parallelize across icons.
                if(output==null)Resample(null,offset,w,h,dest,dw,dh);
                else ResampleRows(output.AsSpan(offset,w*h),w,h,output.AsSpan(dest,dw*dh),dw,dh,false,0,dh);
                offset=dest;
                w=dw;
                h=dh;
            }
        }
    }
    public static partial class Graphics
    {
        public static void CopyTexture(Texture source,Texture target)
        {
            if(source.width!=target.width || source.height!=target.height || source.mipmapCount!=target.mipmapCount)
                throw new ArgumentException("Texture dimensions must match");
            source.ReadPixelsSpan.CopyTo(target.pixels);
            if(target is Texture2D texture)texture.CopyEncoding(source as Texture2D);
        }
    }
}
