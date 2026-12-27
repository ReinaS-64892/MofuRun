using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace UnityEngine.Experimental.Rendering
{
    public enum GraphicsFormat { None, R8G8B8A8_UNorm,R8G8B8A8_SRGB }
    public enum FormatUsage { Render }
    public static partial class GraphicsFormatUtility
    {
        public static GraphicsFormat GetGraphicsFormat(RenderTextureFormat format,RenderTextureReadWrite mode) => GraphicsFormat.R8G8B8A8_UNorm;
    }
}
namespace UnityEngine
{
    public static partial class SystemInfo
    {
        public static GraphicsFormat GetCompatibleFormat(GraphicsFormat format,FormatUsage usage)=>format;
    }
    public enum RenderTextureReadWrite { Default, Linear, sRGB }
    public enum FilterMode { Point, Bilinear, Trilinear }
    public partial class Texture
    {
        internal Color32[] pixels;
        internal string Id;
        public TextureWrapMode wrapModeU,wrapModeV;
        public FilterMode filterMode=FilterMode.Bilinear;
        internal void Allocate(int w,int h,int levels=1)
        {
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
            pixels=new Color32[count];
        }
        internal Color Sample(float u,float v)
        {
            static int Wrap(int i,int size,TextureWrapMode mode)
            {
                if(mode==TextureWrapMode.Clamp) return Math.Clamp(i,0,size-1);
                if(mode==TextureWrapMode.MirrorOnce) return Math.Min(i<0 ? -1-i : i,size-1);
                int period=mode==TextureWrapMode.Mirror ? 2*size : size;
                int j=((i%period)+period)%period;
                return j<size? j:period-1-j;
            }
            Color Pixel(int x,int y) => pixels[width*Wrap(y,height,wrapModeV)+Wrap(x,width,wrapModeU)];
            if(filterMode==FilterMode.Point) return Pixel(Mathf.FloorToInt(u*width),Mathf.FloorToInt(v*height));
            u=u*width-.5f;
            v=v*height-.5f;
            int x=Mathf.FloorToInt(u), y=Mathf.FloorToInt(v);
            static Color Lerp(Color a,Color b,float t) => (Vector4)a*(1-t)+(Vector4)b*t;
            return Lerp(Lerp(Pixel(x,y),Pixel(x+1,y),u-x),Lerp(Pixel(x,y+1),Pixel(x+1,y+1),u-x),v-y);
        }
    }
    public partial class Texture2D
    {
        public TextureFormat format {get;internal set;}
        public bool streamingMipmaps;
        public int streamingMipmapsPriority;
        public Texture2D(int width,int height,TextureFormat format=TextureFormat.RGBA32,bool mipChain=true,bool linear=false)
            :this(width,height,format,mipChain ? -1:1,linear) {}
        public Texture2D(int width,int height,TextureFormat format,int mipCount,bool linear)
        {
            int levels=1+System.Numerics.BitOperations.Log2((uint)Math.Max(width,height));
            if(mipCount==-1) mipCount=levels;
            if(mipCount<1 || mipCount>levels) throw new ArgumentOutOfRangeException(nameof(mipCount));
            Allocate(width,height,mipCount);
            this.format=format;
            mipmapCount=mipCount;
            isDataSRGB=!linear;
        }
        public void ReadPixels(Rect rect,int x,int y)
        {
            var source=RenderTexture.active;
            for(int row=0;row<(int)rect.height;row++)
                Array.Copy(source.pixels,((int)rect.y+row)*source.width+(int)rect.x,pixels,(y+row)*width+x,(int)rect.width);
        }

    }
    public partial class RenderTexture:Texture
    {
        public static RenderTexture active;
        public RenderTexture(int w,int h,int depth,GraphicsFormat format)
        {
            Allocate(w,h);
            isDataSRGB=format==GraphicsFormat.R8G8B8A8_SRGB;
        }
    }
    public static partial class Graphics
    {
        // AAO's atlas passes only draw a scaled rectangle with a UV transform.
        public static void Blit(Texture source,RenderTexture target,Material material)
        {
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
                if(!clip || color.a>=.0001f) target.pixels[y*target.width+x]=color;
            }
        }
    }
}
namespace UnityEditor
{
    public enum TextureCompressionQuality { Normal }
    public static partial class EditorUtility
    {
        // Unilacrum stores uncompressed RGBA. Keep the requested target format as metadata.
        public static void CompressTexture(Texture2D texture,TextureFormat format,TextureCompressionQuality quality) => texture.format=format;
    }
}
