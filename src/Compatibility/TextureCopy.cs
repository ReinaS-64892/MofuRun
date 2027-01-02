// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using UnityEngine;

namespace UnityEngine
{
    public partial class Texture { public TextureWrapMode wrapModeW; }
    public static partial class Graphics
    {
        static bool CopySurface(Texture source, Texture target)
        {
            var pass = (target as RenderTexture)?.Pass ?? (source as RenderTexture)?.Pass;
            if (pass == null) return false;
            if (target is RenderTexture rt)
            {
                pass.Blit(source, rt, copy: true);
                return true;
            }
            if (source is RenderTexture input)
            {
                if (target is Texture2D { DirectPixels: true })
                {
                    input.ResolveForCpu();
                    return false;
                }
                pass.Read(input, target.pixels.AsSpan(0, input.width * input.height));
                if (target is Texture2D image) image.InvalidateEncoding();
                return true;
            }
            return false;
        }

        public static void CopyTexture(Texture source, int element, int mip, Texture destination, int dstElement, int dstMip)
        {
            if (element != 0 || dstElement != 0 || (uint)mip >= source.mipmapCount || (uint)dstMip >= destination.mipmapCount ||
                Math.Max(1,source.width >> mip) != Math.Max(1,destination.width >> dstMip) ||
                Math.Max(1,source.height >> mip) != Math.Max(1,destination.height >> dstMip)) throw new NotSupportedException();
            if (mip == 0 && dstMip == 0 && CopySurface(source, destination)) return;
            if (destination is Texture2D texture)
            {
                texture.CopyLevel(source, mip, dstMip);
                return;
            }
            if (mip != 0 || dstMip != 0) throw new NotSupportedException();
            if (source is Texture2D image) image.RefreshPreview();
            if (destination is RenderTexture rt) rt.CopySurface(source, source.width * source.height);
            source.ReadPixelsSpan.Slice(0, source.width * source.height).CopyTo(destination.pixels);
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
