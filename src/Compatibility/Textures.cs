using System.Runtime.InteropServices;
using Google.Protobuf;
using MofuRun;
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace UnityEngine.Experimental.Rendering
{
    public enum GraphicsFormat
    {
        None, R8G8B8A8_UNorm, R8G8B8A8_SRGB, R8_SRGB, R8_UNorm,
        R8_SNorm, R8_UInt, R8_SInt, R8G8_SRGB, R8G8_UNorm,
        R8G8_SNorm, R8G8_UInt, R8G8_SInt, R8G8B8_SRGB, R8G8B8_UNorm,
        R8G8B8_SNorm, R8G8B8_UInt, R8G8B8_SInt, B8G8R8_SRGB, B8G8R8_UNorm,
        B8G8R8_SNorm, B8G8R8_UInt, B8G8R8_SInt, R8G8B8A8_SNorm, R8G8B8A8_UInt,
        R8G8B8A8_SInt, B8G8R8A8_SRGB, B8G8R8A8_UNorm, B8G8R8A8_SNorm, B8G8R8A8_UInt,
        B8G8R8A8_SInt, R16_UNorm, R16_SNorm, R16_UInt, R16_SInt,
        R16_SFloat, R16G16_UNorm, R16G16_SNorm, R16G16_UInt, R16G16_SInt,
        R16G16_SFloat, R16G16B16_UNorm, R16G16B16_SNorm, R16G16B16_UInt, R16G16B16_SInt,
        R16G16B16_SFloat, R16G16B16A16_UNorm, R16G16B16A16_SNorm, R16G16B16A16_UInt, R16G16B16A16_SInt,
        R16G16B16A16_SFloat, R32_UInt, R32_SInt, R32_SFloat, R32G32_UInt,
        R32G32_SInt, R32G32_SFloat, R32G32B32_UInt, R32G32B32_SInt, R32G32B32_SFloat,
        R32G32B32A32_UInt, R32G32B32A32_SInt, R32G32B32A32_SFloat, R4G4B4A4_UNormPack16, B4G4R4A4_UNormPack16,
        R5G6B5_UNormPack16, B5G6R5_UNormPack16, R5G5B5A1_UNormPack16, B5G5R5A1_UNormPack16, A1R5G5B5_UNormPack16,
        E5B9G9R9_UFloatPack32, B10G11R11_UFloatPack32, A2B10G10R10_UNormPack32, A2B10G10R10_UIntPack32, A2B10G10R10_SIntPack32,
        A2R10G10B10_UNormPack32, A2R10G10B10_UIntPack32, A2R10G10B10_SIntPack32, A2R10G10B10_XRSRGBPack32, A2R10G10B10_XRUNormPack32,
        R10G10B10_XRSRGBPack32, R10G10B10_XRUNormPack32, A10R10G10B10_XRSRGBPack32, A10R10G10B10_XRUNormPack32, RGBA_DXT1_SRGB,
        RGBA_DXT1_UNorm, R_BC4_UNorm, R_BC4_SNorm, RGB_ETC_UNorm, RGB_ETC2_SRGB,
        RGB_ETC2_UNorm, RGB_A1_ETC2_SRGB, RGB_A1_ETC2_UNorm, R_EAC_UNorm, R_EAC_SNorm,
        RGBA_DXT3_SRGB, RGBA_DXT3_UNorm, RGBA_DXT5_SRGB, RGBA_DXT5_UNorm, RG_BC5_UNorm,
        RG_BC5_SNorm, RGB_BC6H_UFloat, RGB_BC6H_SFloat, RGBA_BC7_SRGB, RGBA_BC7_UNorm,
        RGBA_ETC2_SRGB, RGBA_ETC2_UNorm, RG_EAC_UNorm, RG_EAC_SNorm, RGB_PVRTC_2Bpp_SRGB,
        RGB_PVRTC_2Bpp_UNorm, RGBA_PVRTC_2Bpp_SRGB, RGBA_PVRTC_2Bpp_UNorm, RGB_PVRTC_4Bpp_SRGB, RGB_PVRTC_4Bpp_UNorm,
        RGBA_PVRTC_4Bpp_SRGB, RGBA_PVRTC_4Bpp_UNorm, RGBA_ASTC4X4_SRGB, RGBA_ASTC4X4_UNorm, RGBA_ASTC4X4_UFloat,
        RGBA_ASTC5X5_SRGB, RGBA_ASTC5X5_UNorm, RGBA_ASTC5X5_UFloat, RGBA_ASTC6X6_SRGB, RGBA_ASTC6X6_UNorm,
        RGBA_ASTC6X6_UFloat, RGBA_ASTC8X8_SRGB, RGBA_ASTC8X8_UNorm, RGBA_ASTC8X8_UFloat, RGBA_ASTC10X10_SRGB,
        RGBA_ASTC10X10_UNorm, RGBA_ASTC10X10_UFloat, RGBA_ASTC12X12_SRGB, RGBA_ASTC12X12_UNorm, RGBA_ASTC12X12_UFloat,
        YUV2, D16_UNorm, D24_UNorm, D24_UNorm_S8_UInt, D32_SFloat,
        D32_SFloat_S8_UInt, S8_UInt, D16_UNorm_S8_UInt
    }
    public enum FormatUsage { Render,ReadPixels }
    public static partial class GraphicsFormatUtility
    {
        public static GraphicsFormat GetGraphicsFormat(RenderTextureFormat format,RenderTextureReadWrite mode)=>
            format switch
            {
                RenderTextureFormat.ARGBFloat=>GraphicsFormat.R32G32B32A32_SFloat,
                RenderTextureFormat.ARGBHalf=>GraphicsFormat.R16G16B16A16_SFloat,
                RenderTextureFormat.R16=>GraphicsFormat.R16_UNorm,
                _=>GetGraphicsFormat(TextureFormat.RGBA32,mode!=RenderTextureReadWrite.Linear)
            };
    }
}
namespace UnityEngine
{
    public static partial class SystemInfo
    {
        public static GraphicsFormat GetCompatibleFormat(GraphicsFormat format,FormatUsage usage)=>
            format is GraphicsFormat.None or GraphicsFormat.R16_UNorm or GraphicsFormat.R16G16_UNorm or
                GraphicsFormat.R16G16B16_UNorm or GraphicsFormat.R16G16B16A16_UNorm or GraphicsFormat.R16_SFloat or
                GraphicsFormat.R16G16_SFloat or GraphicsFormat.R16G16B16_SFloat or GraphicsFormat.R16G16B16A16_SFloat or
                GraphicsFormat.R32_SFloat or GraphicsFormat.R32G32_SFloat or GraphicsFormat.R32G32B32A32_SFloat
                ? format : GraphicsFormatUtility.IsSRGBFormat(format) ?
                GraphicsFormat.R8G8B8A8_SRGB : GraphicsFormat.R8G8B8A8_UNorm;
    }
    public enum RenderTextureReadWrite { Default, Linear, sRGB }
    public enum FilterMode { Point, Bilinear, Trilinear }
    public partial class Texture
    {
        Color32[] writable;
        ByteString frozen;
        internal int PixelCount {get;private set;}
        internal System.Threading.Tasks.Task pendingPixels;
        internal void FinishPixels()
        {
            pendingPixels?.GetAwaiter().GetResult();
            pendingPixels=null;
        }
        internal ReadOnlySpan<Color32> ReadPixelsSpan
        {
            get
            {
                if(pendingPixels!=null)FinishPixels();
                return frozen==null ? writable : MemoryMarshal.Cast<byte,Color32>(frozen.Span);
            }
        }

        // Workers sample the original filter and wrap modes. Frozen imports
        // share immutable storage. Copy only level zero for mutable sources.
        internal Texture SamplingSnapshot()
        {
            FinishPixels();
            var copy=(Texture)MemberwiseClone();
            if(copy is Texture2D image)image.CopyNativeStorage();
            if(frozen==null)copy.writable=writable.AsSpan(0,width*height).ToArray();
            return copy;
        }
        internal bool CanQueueBlit=>frozen!=null || width*height<=1024*1024;
        internal bool CanDeferWrites=>pixelState!=PixelState.Borrowed;
        internal Color32[] OutputBuffer=>PixelStorage;
        internal Color32[] PendingOutput=>writable;

        // Only a fresh, unpublished import can transfer ownership. Raw native
        // views always borrow writable storage, so they cannot mutate the scene.
        internal void AdoptPixels(byte[] owned)=>SharePixels(UnsafeByteOperations.UnsafeWrap(owned));
        internal void SharePixels(ByteString owned)
        {
            if(writable!=null || frozen!=null || owned.Length!=PixelCount*4)
                throw new InvalidOperationException();
            frozen=owned;
        }
        internal ByteString SnapshotPixels()=>frozen??ByteString.CopyFrom(MemoryMarshal.AsBytes(ReadPixelsSpan));
        // A raw array or NativeArray can be written long after it was borrowed.
        // Only reuse generated mips while storage has never escaped.
        protected enum PixelState { Dirty, ReadbackMipsCurrent, Borrowed }
        protected PixelState pixelState;
        internal Color32[] pixels
        {
            get { pixelState=PixelState.Borrowed; return PixelStorage; }
        }
        protected Color32[] PixelStorage
        {
            get
            {
                FinishPixels();
                if(writable==null && PixelCount!=0)
                {
                    writable=frozen==null ? new Color32[PixelCount] : ReadPixelsSpan.ToArray();
                    frozen=null;
                }
                return writable;
            }
        }
        internal string Id;
        public TextureWrapMode wrapModeU,wrapModeV;
        public TextureWrapMode wrapMode {get=>wrapModeU;set=>wrapModeU=wrapModeV=value;}
        public FilterMode filterMode=FilterMode.Bilinear;
        internal void Allocate(int w,int h,int levels=1,bool defer=false)
        {
            FinishPixels();
            if(w<=0 || h<=0 || (long)w*h>67108864) throw new ArgumentOutOfRangeException(nameof(w),$"Invalid texture size {w}x{h}");
            width=w;
            height=h;
            int count=0;
            for(int level=0;level<levels;level++)
            {
                count=checked(count+w*h);
                w=Math.Max(1,w/2);
                h=Math.Max(1,h/2);
            }
            PixelCount=count;
            pixelState=PixelState.Dirty;
            frozen=null;
            writable=defer ? null : new Color32[count];
        }
        // Decode before filtering, encode only at the destination. Alpha
        // and data textures stay linear. See https://www.w3.org/TR/css-color-4/#predefined-sRGB
        static readonly double[] linearLight=Enumerable.Range(0,256).Select(i=>
            {
                double c=i/255d;
                return c<=0.04045 ? c/12.92 : Math.Pow((c+0.055)/1.055,2.4);
            }).ToArray();
        internal double Decode(byte value)=>isDataSRGB ? linearLight[value] : value/255d;
        internal byte Encode(double value)
        {
            if(isDataSRGB)value=value<=0.0031308 ? 12.92*value : 1.055*Math.Pow(value,1/2.4)-0.055;
            return (byte)Math.Clamp(value*255+0.5,0,255);
        }
        internal Color32 Encode(Color c)=>new(Encode(c.r),Encode(c.g),Encode(c.b),(byte)Math.Clamp(c.a*255+0.5f,0,255));
        protected int PixelIndex(int x,int y)
        {
            static int Wrap(int i,int size,TextureWrapMode mode)
            {
                if(mode==TextureWrapMode.Clamp) return Math.Clamp(i,0,size-1);
                if(mode==TextureWrapMode.MirrorOnce) return Math.Min(i<0 ? -1-i : i,size-1);
                int period=mode==TextureWrapMode.Mirror ? 2*size : size;
                int j=((i%period)+period)%period;
                return j<size? j:period-1-j;
            }
            return width*Wrap(y,height,wrapModeV)+Wrap(x,width,wrapModeU);
        }
        internal Color Sample(float u,float v,bool rawBilinear=false)
        {
            Color Pixel(int x,int y)
            {
                int index=PixelIndex(x,y);
                if(this is Texture2D image && image.HighPrecisionRead)
                {
                    var value=image.ReadColor(index);
                    return !rawBilinear && isDataSRGB ? value.linear : value;
                }
                if(this is RenderTexture { Surface: {} surface })return surface[index];
                var p=ReadPixelsSpan[index];
                if(rawBilinear)return p;
                return new Color((float)Decode(p.r),(float)Decode(p.g),(float)Decode(p.b),p.a/255f);
            }
            if(!rawBilinear && filterMode==FilterMode.Point) return Pixel(Mathf.FloorToInt(u*width),Mathf.FloorToInt(v*height));
            u=u*width-.5f;
            v=v*height-.5f;
            int x=Mathf.FloorToInt(u), y=Mathf.FloorToInt(v);
            static Color Lerp(Color a,Color b,float t) => (Vector4)a*(1-t)+(Vector4)b*t;
            return Lerp(Lerp(Pixel(x,y),Pixel(x+1,y),u-x),Lerp(Pixel(x,y+1),Pixel(x+1,y+1),u-x),v-y);
        }
    }
    public partial class Texture2D
    {
        public TextureFormat format {get;private set;}
        public Color GetPixel(int x,int y)
        {
            int index=PixelIndex(x,y);
            return HighPrecisionRead ? ReadColor(index) : (Color)ReadPixelsSpan[index];
        }
        public Color GetPixelBilinear(float u,float v)=>Sample(u,v,rawBilinear:true);
        public bool streamingMipmaps;
        public int streamingMipmapsPriority;
        // A missing object compares equal to null in editor code. Its
        // serialized ID still survives a copy of the enclosing control.
        internal Texture2D(string missingIcon) { Id=missingIcon; destroyed=true; }
        public Texture2D(int width,int height,TextureFormat format=TextureFormat.RGBA32,bool mipChain=true,bool linear=false)
            :this(width,height,format,mipChain ? -1:1,linear) {}
        public Texture2D(int width,int height,TextureFormat format,int mipCount,bool linear)
            :this(width,height,format,mipCount,linear,false) {}
        internal Texture2D(int width,int height,TextureFormat format,int mipCount,bool linear,bool defer)
        {
            int levels=1+System.Numerics.BitOperations.Log2((uint)Math.Max(width,height));
            if(mipCount==-1) mipCount=levels;
            if(mipCount<1 || mipCount>levels) throw new ArgumentOutOfRangeException(nameof(mipCount));
            Allocate(width,height,mipCount,defer);
            AttachEncoding(format,null);
            mipmapCount=mipCount;
            isDataSRGB=!linear;
        }
        public void Compress(bool highQuality)=>UnityEditor.EditorUtility.CompressTexture(this,TextureFormat.DXT5,highQuality?100:50);
        public void ReadPixels(Rect rect,int x,int y,bool recalculateMipMaps=true)
        {
            if(DirectPixels)
            {
                var input=RenderTexture.active;
                for(int row=0;row<(int)rect.height;row++)
                for(int col=0;col<(int)rect.width;col++)
                    SetPixel(x+col,y+row,input.ReadColor(((int)rect.y+row)*input.width+(int)rect.x+col));
                Apply(recalculateMipMaps);
                return;
            }
            InvalidateEncoding();
            InvalidateReadback();
            var source=RenderTexture.active;
            source.Pass?.Read(source,source.pixels.AsSpan(0,source.width*source.height));
            var destination=PixelStorage;
            if(recalculateMipMaps && CanDeferWrites && TextureWork.Current is {} work &&
                source.pendingPixels is {} blit && source.width==width && source.height==height &&
                x==0 && y==0 && rect.x==0 && rect.y==0 && rect.width==width && rect.height==height)
            {
                // Protect both arrays until the copy completes. Metadata-only
                // operations such as CompressTexture can proceed immediately.
                var input=source.PendingOutput;
                pendingPixels=source.pendingPixels=work.Submit(()=>
                {
                    Array.Copy(input,destination,width*height);
                    GenerateMips(destination);
                },blit);
                pixelState=PixelState.ReadbackMipsCurrent;
                return;
            }
            for(int row=0;row<(int)rect.height;row++)
                Array.Copy(source.pixels,((int)rect.y+row)*source.width+(int)rect.x,destination,(y+row)*width+x,(int)rect.width);
            if(recalculateMipMaps)
            {
                Apply();
                if(pixelState!=PixelState.Borrowed)pixelState=PixelState.ReadbackMipsCurrent;
            }
        }

    }
    public partial class RenderTexture:Texture
    {
        public static RenderTexture active;
        internal RenderTexture(int width, int height, RenderPass owner)
        {
            Allocate(width,height,defer:true);
            Owner=owner;
            enableRandomWrite=true;
        }
        internal RenderPass Owner;
        internal RenderPass Pass => Owner ?? EditorPackages.Rendering;
        public bool enableRandomWrite;
        public void DiscardContents() { }
        public void Release()
        {
            Pass?.Release(this);
            Allocate(width,height,mipmapCount,defer:true);
            Surface=null;
        }
        internal readonly GraphicsFormat SurfaceFormat;
        internal Color[] Surface;
        void AllocateSurface()
        {
            if(SurfaceFormat is not (GraphicsFormat.R8G8B8A8_UNorm or GraphicsFormat.R8G8B8A8_SRGB or GraphicsFormat.None))
                Surface=new Color[PixelCount];
        }
        internal Color ReadColor(int index)=>Surface==null ? (Color)ReadPixelsSpan[index] : Surface[index];
        internal void CopySurface(Texture source,int count)
        {
            if(Surface==null)return;
            for(int i=0;i<count;i++)
                Surface[i]=source switch
                {
                    Texture2D image when image.HighPrecisionRead=>image.ReadColor(i),
                    RenderTexture rt=>rt.ReadColor(i),
                    _=>(Color)source.ReadPixelsSpan[i]
                };
        }
        internal void WriteSurface(Color32[] output,int index,Color color)
        {
            if(Surface!=null)Surface[index]=color;
            output[index]=Encode(color);
        }
        internal bool temporary;
        public RenderTexture(int w,int h,int depth,GraphicsFormat format)
        {
            Allocate(w,h,defer:EditorPackages.Rendering!=null);
            SurfaceFormat=SystemInfo.GetCompatibleFormat(format,FormatUsage.Render);
            AllocateSurface();
            isDataSRGB=SurfaceFormat==GraphicsFormat.R8G8B8A8_SRGB;
        }
    }
    public static partial class Graphics
    {
        // AAO's atlas passes only draw a scaled rectangle with a UV transform.
        public static void Blit(Texture source,RenderTexture target,Material material)
        {
            if(target.Pass!=null || source is RenderTexture { Owner: not null }) throw new NotSupportedException($"Unsupported texture pass shader {material.shader.name}");
            if(BlitBaker(source,target,material)) return;
            bool v2=material.shader.name=="MergeTextureHelperV2";
            if(!v2 && material.shader.name!="MergeTextureHelper") throw new NotSupportedException(material.shader.name);
            Vector4 r=material.GetVector("_Rect");
            Vector4 src=material.HasVector("_SrcRect") ? material.GetVector("_SrcRect") : new(0,0,1,1);
            bool clip=material.GetInt("_NoClip")==0;
            Matrix4x4 matrix=v2?material.matrices[Shader.PropertyToID("_MainTexTransform")]:default;
            int x0=Math.Max(0,(int)MathF.Ceiling(r.x*target.width-.5f));
            int y0=Math.Max(0,(int)MathF.Ceiling(r.y*target.height-.5f));
            int x1=Math.Min(target.width,(int)MathF.Ceiling((r.x+r.z)*target.width-.5f));
            int y1=Math.Min(target.height,(int)MathF.Ceiling((r.y+r.w)*target.height-.5f));
            for(int y=y0;y<y1;y++)
            for(int x=x0;x<x1;x++)
            {
                float u=((x+.5f)/target.width-r.x)/r.z, v=((y+.5f)/target.height-r.y)/r.w;
                var uv=v2 ? matrix.MultiplyVector(new(u,v,1)) : new Vector3(src.z*u+src.x,src.w*v+src.y,0);
                var color=source ? source.Sample(uv.x,uv.y) : Color.white;
                if(!clip || color.a>=.0001f) target.WriteSurface(target.pixels,y*target.width+x,color);
            }
        }
    }
}
namespace UnityEditor
{
    public enum TextureCompressionQuality { Normal, Best }
    public static partial class EditorUtility
    {
        // Unilacrum stores uncompressed RGBA. Keep the requested target format as metadata.
        // Keep decoded pixels for export. Raw consumers encode on first access.
        public static void CompressTexture(Texture2D texture,TextureFormat format,TextureCompressionQuality quality)
        {
            if(texture.format==format)return;
            texture.RefreshPreview();
            texture.AttachEncoding(format,null);
        }
    }
}
namespace UnityEngine
{
    public partial class Texture
    {
        public Hash128 imageContentsHash=>new(GetInstanceID());
        internal bool importedNormalMap;
        internal (int MaxTextureSize,TextureFormat Format)? mobileOverride;
    }
    public partial class RenderTexture
    {
        public bool sRGB => isDataSRGB;
        public RenderTexture(int width,int height,int depth,RenderTextureFormat format,
            RenderTextureReadWrite read=RenderTextureReadWrite.Default)
            :this(width,height,depth,GraphicsFormatUtility.GetGraphicsFormat(format,read)) { }
        public static RenderTexture GetTemporary(int width,int height,int depth=0,RenderTextureFormat format=RenderTextureFormat.Default,RenderTextureReadWrite read=RenderTextureReadWrite.Default)
            =>new(width,height,depth,format,read){temporary=true};
    }
    public static partial class Graphics
    {
        public static void Blit(Texture source,RenderTexture target)
        {
            if((target.Pass ?? (source as RenderTexture)?.Owner) is {} pass)
            {
                pass.Blit(source,target,copy:false);
                return;
            }
            int w=target.width,h=target.height;
            var output=target.OutputBuffer;
            bool background=TextureWork.Current!=null && source is Texture2D && target.temporary &&
                target.CanDeferWrites && w*h>=4096 && w<=256 && h<=256 && source.CanQueueBlit;
            int jobs=background || ReferenceEquals(source,target) ? 1 :
                Math.Min(Math.Min(ImportWorkers.Count,h),Math.Max(1,w*h/4096));
            void Rows(int i)
            {
                int end=(i+1)*h/jobs;
                for(int y=i*h/jobs;y<end;y++)
                    for(int x=0;x<w;x++)
                        target.WriteSurface(output,y*w+x,source.Sample((x+.5f)/w,(y+.5f)/h));
            }
            if(background)
            {
                source=source.SamplingSnapshot();
                target.pendingPixels=TextureWork.Current.Submit(()=>Rows(0));
            }
            else if(jobs==1)Rows(0);
            else System.Threading.Tasks.Parallel.For(0,jobs,Rows);
        }
    }
}
