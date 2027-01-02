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
        public static bool IsCrunchFormat(TextureFormat format)=>format is TextureFormat.DXT1Crunched or TextureFormat.DXT5Crunched
            or TextureFormat.ETC_RGB4Crunched or TextureFormat.ETC2_RGBA8Crunched;
        static TexturePixels.Layout Layout(TextureFormat format)=>TexturePixels.PixelLayout(format switch
        {
            TextureFormat.DXT1Crunched=>TextureFormat.DXT1,
            TextureFormat.DXT5Crunched=>TextureFormat.DXT5,
            TextureFormat.ETC_RGB4Crunched=>TextureFormat.ETC_RGB4,
            TextureFormat.ETC2_RGBA8Crunched=>TextureFormat.ETC2_RGBA8,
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
        public GraphicsFormat graphicsFormat=>this is RenderTexture rt ? rt.SurfaceFormat : GraphicsFormatUtility.GetGraphicsFormat(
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
            EditorPackages.Rendering?.Release(this);
            Allocate(width,height,mipmapCount,defer:EditorPackages.Rendering!=null);
            AllocateSurface();
            return true;
        }
        public static RenderTexture GetTemporary(int width,int height,int depth,GraphicsFormat format,int aa,
            RenderTextureMemoryless mode,VRTextureUsage usage,bool dynamicScale)=>new(width,height,depth,format);
        public static void ReleaseTemporary(RenderTexture target)=>DestroyImmediate(target);
    }
    public partial class Texture2D
    {

        // Imported bytes and the RGBA8 preview have independent lifetimes.
        byte[] encoded;
        internal void AttachEncoding(TextureFormat encoding,byte[] bytes)
        {
            directStride=encoding!=TextureFormat.RGBA32 && !GraphicsFormatUtility.IsCrunchFormat(encoding) &&
                TexturePixels.PixelLayout(encoding) is { Decode:null } layout ? layout.Bytes : 0;
            format=encoding;
            encoded=bytes;
            rawBorrowed=false;
        }
        internal void InvalidateEncoding()
        {
            if(encoded!=null)AttachEncoding(TextureFormat.RGBA32,null);
        }
        public void SetPixel(int x,int y,Color c)
        {
            if((uint)x>=width || (uint)y>=height)throw new ArgumentOutOfRangeException();
            if(DirectPixels) { WriteColor(y*width+x,c); return; }
            pixels[y*width+x]=c;
            InvalidateEncoding();
        }
        public Color[] GetPixels(int level=0)
        {
            if(!HighPrecisionRead)return Array.ConvertAll(GetPixels32(level),p=>(Color)p);
            var (start,count)=LevelRange(level).GetOffsetAndLength(PixelCount);
            if(AstcHdr)return TexturePixels.DecodeAstcHdr(NativeBytes,ByteOffset(level),
                Math.Max(1,width>>level),Math.Max(1,height>>level),TexturePixels.PixelLayout(format).Width);
            var result=new Color[count];
            if(format==TextureFormat.BC6H)
                DecodeBc6(NativeBytes.AsSpan(ByteOffset(level),ByteOffset(level+1)-ByteOffset(level)),
                    Math.Max(1,width>>level),Math.Max(1,height>>level),result);
            else for(int i=0;i<count;i++)result[i]=ReadColor(start+i);
            return result;
        }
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
            rawBorrowed=true;
            return NativeArray<T>.Wrap(NativeBytes);
        }

        public void LoadRawTextureData<T>(NativeArray<T> data) where T:struct =>
            LoadRawTextureData(MemoryMarshal.AsBytes(data.AsReadOnlySpan()));
        public void LoadRawTextureData(byte[] data)=>LoadRawTextureData(data.AsSpan());
        public unsafe void LoadRawTextureData(IntPtr data,int size)
        {
            if(data==IntPtr.Zero)throw new ArgumentNullException(nameof(data));
            LoadRawTextureData(new ReadOnlySpan<byte>((void*)data,size));
        }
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
            AttachEncoding(format,raw);
        }

        [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
        public void SetPixelData(byte[] data,int level)=>SetPixelBytes(data,level);
        public void SetPixelData<T>(T[] data,int level,int sourceDataStartIndex=0) where T:unmanaged =>
            SetPixelBytes(MemoryMarshal.AsBytes(data.AsSpan(sourceDataStartIndex)),level);
        void SetPixelBytes(ReadOnlySpan<byte> data,int level)
        {
            var destination=MemoryMarshal.AsBytes(Level(level));
            if(format==TextureFormat.RGBA32)
            {
                data[..destination.Length].CopyTo(destination);
                return;
            }
            var w=Math.Max(1,width>>level);
            var h=Math.Max(1,height>>level);
            var count=TexturePixels.PixelLayout(format).Size(w,h);
            var raw=data[..count].ToArray();
            var rgba=TexturePixels.Decode(w,h,1,format,raw);
            if(encoded==null && mipmapCount==1)encoded=raw;
            else
            {
                encoded??=new byte[ByteOffset(mipmapCount)];
                raw.CopyTo(encoded,ByteOffset(level));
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

        internal void ImportNativeImage(byte[] data,int w,int h)
        {
            int stride=checked(w*directStride);
            if(data.Length!=checked(stride*h))throw new ArgumentException("Invalid image size");
            AttachEncoding(format,new byte[ByteOffset(mipmapCount)]);
            if(w==width && h==height)
            {
                for(int y=0;y<h;y++)
                    data.AsSpan((h-1-y)*stride,stride).CopyTo(encoded.AsSpan(y*stride));
                AdoptPixels(TexturePixels.Decode(width,height,mipmapCount,format,encoded));
            }
            else ResampleRows(default,w,h,default,width,height,true,0,height,data);
            Apply();
        }

        void ResampleRows(ReadOnlySpan<Color32> source,int w,int h,Span<Color32> target,int dw,int dh,bool flipY,int start,int end,ReadOnlySpan<byte> nativeSource=default,int nativeDest=0)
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
                            if(!nativeSource.IsEmpty)
                            {
                                int index=(flipY?h-1-sy:sy)*w+sx;
                                var p=TexturePixels.ReadColor(nativeSource.Slice(index*directStride,directStride),format);
                                if(isDataSRGB)p=p.linear;
                                r+=weight*p.r;
                                g+=weight*p.g;
                                b+=weight*p.b;
                                a+=weight*p.a;
                                continue;
                            }
                            var color=source[(flipY ? h-1-sy : sy)*w+sx];
                            r+=weight*Decode(color.r);
                            g+=weight*Decode(color.g);
                            b+=weight*Decode(color.b);
                            a+=weight*color.a;
                        }
                    }
                    if(!nativeSource.IsEmpty)
                    {
                        float Channel(double sum)
                        {
                            double v=sum/area;
                            return (float)(!isDataSRGB?v:v<=.0031308?12.92*v:1.055*Math.Pow(v,1/2.4)-.055);
                        }
                        WriteColor(nativeDest+y*dw+x,new(Channel(r),Channel(g),Channel(b),(float)(a/area)));
                        continue;
                    }
                    target[y*dw+x]=new(Encode(r/area),Encode(g/area),Encode(b/area),(byte)(a/area+0.5));
                }
            }
        }

        public void Apply(bool updateMipmaps=true,bool makeNoLongerReadable=false)
        {
            discarded |= makeNoLongerReadable;
            RefreshPreview();
            if(!updateMipmaps || mipmapCount==1) return;
            if(DirectPixels) { GenerateMips(null,true); return; }
            // Compressed images already contain their authored blocks. There
            // may be no encoder for this layout, even for the first mip.
            if(encoded!=null)return;
            // ReadPixels defaults to rebuilding the entire chain. MA immediately
            // calls Apply again before compressing each menu icon.
            if(pixelState==PixelState.ReadbackMipsCurrent)return;
            GenerateMips(null);
        }

        void GenerateMips(Color32[] output,bool native=false)
        {
            int offset=0,w=width,h=height;
            for(int i=1;i<mipmapCount;i++)
            {
                int dest=offset+w*h, dw=Math.Max(1,w/2),dh=Math.Max(1,h/2);
                // Background jobs already parallelize across icons.
                if(native)ResampleRows(default,w,h,default,dw,dh,false,0,dh,NativeBytes.AsSpan(offset*directStride),dest);
                else if(output==null)Resample(null,offset,w,h,dest,dw,dh);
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
            if(EditorPackages.Rendering is {} pass)
            {
                if(target is RenderTexture rt)
                {
                    pass.Blit(source,rt,copy:true);
                    return;
                }
                if(source is RenderTexture input)pass.Read(input,input.pixels);
            }
            if(ReferenceEquals(source,target))return;
            if(target is Texture2D texture)
            {
                if(source is Texture2D src && texture.format==src.format && src.format!=TextureFormat.RGBA32)
                {
                    texture.LoadRawTextureData(src.NativeBytes);
                    return;
                }
                if(texture.DirectPixels)
                {
                    for(int i=0;i<texture.mipmapCount;i++)texture.CopyLevel(source,i,i);
                    return;
                }
                texture.InvalidateEncoding();
            }
            if(source is Texture2D input)input.RefreshPreview();
            if(target is RenderTexture rt)rt.CopySurface(source,source.PixelCount);
            source.ReadPixelsSpan.CopyTo(target.pixels);
        }
    }
}
