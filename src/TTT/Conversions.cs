using System;
using System.Runtime.InteropServices;
using net.rs64.TexTransCore;
using net.rs64.TexTransCore.TTMathUtil;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Format = net.rs64.TexTransCore.TexTransCoreTextureFormat;
using Channel = net.rs64.TexTransCore.TexTransCoreTextureChannel;
using N = System.Numerics;

namespace net.rs64.TexTransCoreEngineForUnity
{
    internal static class TTRt2
    {
        internal static RenderTexture Get(int w, int h) => new(w, h, 0);
        internal static void Rel(RenderTexture target) => RenderTexture.ReleaseTemporary(target);
        internal static void SetRGBAFormat(Format format)
        {
            if (format != Format.Byte) throw new NotSupportedException(format.ToString());
        }
    }
    internal static class Conversions
    {
        internal static N.Vector2 ToSysNum(this Vector2 value) => value;
        internal static N.Vector3 ToSysNum(this Vector3 value) => value;
        internal static N.Vector4 ToSysNum(this Vector4 value) => new(value.x, value.y, value.z, value.w);
        internal static Vector2 ToUnity(this N.Vector2 value) => value;
        internal static Vector4 ToUnity(this N.Vector4 value) => new(value.X, value.Y, value.Z, value.W);
        internal static UnityEngine.Color ToUnity(this ColorWOAlpha value, float alpha=1) => new(value.R, value.G, value.B, alpha);
        internal static TexTransCore.Color ToTTCore(this UnityEngine.Color value) => new(value.r, value.g, value.b, value.a);
        internal static RayIntersect.Ray ToTTCore(this Ray value) => new() { Position = value.origin, Direction = value.direction };
        internal static TextureFormat ToUnityTextureFormat(this Format format) => format switch
        {
            Format.Byte => TextureFormat.RGBA32,
            Format.UShort => TextureFormat.RGBA64,
            Format.Half => TextureFormat.RGBAHalf,
            Format.Float => TextureFormat.RGBAFloat,
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        internal static (Format, Channel) ToTTCTextureFormat(this GraphicsFormat format) => (Format.Byte, Channel.RGBA);
        internal static void DownloadFromRenderTexture<T>(this RenderTexture rt, Span<T> target) where T : unmanaged =>
            MemoryMarshal.AsBytes(rt.pixels.AsSpan(0, rt.width * rt.height)).CopyTo(MemoryMarshal.AsBytes(target));
    }
}
namespace UnityEngine
{
    public partial class Texture { public TextureWrapMode wrapModeW; }
    public static partial class Graphics
    {
        public static void CopyTexture(Texture source, int element, int mip, Texture destination, int dstElement, int dstMip)
        {
            if (element != 0 || mip != 0 || dstElement != 0 || dstMip != 0 ||
                source.width != destination.width || source.height != destination.height) throw new NotSupportedException();
            source.pixels.AsSpan(0, source.width * source.height).CopyTo(destination.pixels);
        }
    }
}
namespace UnityEngine.Experimental.Rendering
{
    public static partial class GraphicsFormatUtility
    {
        public static bool HasAlphaChannel(TextureFormat format) => format is not
            (TextureFormat.R8 or TextureFormat.R16 or TextureFormat.RFloat or TextureFormat.RHalf or
            TextureFormat.RG16 or TextureFormat.RG32 or TextureFormat.RGHalf or TextureFormat.RGFloat or
            TextureFormat.RGB24 or TextureFormat.RGB48 or TextureFormat.RGB565 or TextureFormat.RGB9e5Float or
            TextureFormat.BC4 or TextureFormat.BC5 or TextureFormat.BC6H or TextureFormat.DXT1 or TextureFormat.DXT1Crunched or
            TextureFormat.ETC_RGB4 or TextureFormat.ETC2_RGB or TextureFormat.ATC_RGB4 or TextureFormat.PVRTC_RGB2 or
            TextureFormat.PVRTC_RGB4 or TextureFormat.EAC_R or TextureFormat.EAC_RG or TextureFormat.EAC_R_SIGNED or
            TextureFormat.EAC_RG_SIGNED or TextureFormat.YUY2);
    }
}
