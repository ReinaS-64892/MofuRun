// SPDX-License-Identifier: AGPL-3.0-or-later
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
    // ExternalToolAsLayer tests these types to select its Unity-only path.
    // A Wgpu device must take TTT's own warning and empty-layer branch.
    internal abstract class TTCEUnity { }
    internal abstract class UnityRenderTexture { public abstract RenderTexture RenderTexture { get; } }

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
        internal static ColorWOAlpha ToTTCoreWOAlpha(this UnityEngine.Color value) => new(value.r, value.g, value.b);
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
