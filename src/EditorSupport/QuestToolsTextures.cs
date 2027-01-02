// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using UnityEngine;

namespace KRT.VRCQuestTools.Utils;

// Readback and texture generation finish synchronously in the in-memory editor.
public class AsyncCallbackRequest
{
    public void WaitForCompletion() { }
}
public sealed class ResultRequest : AsyncCallbackRequest
{
    public ResultRequest(Action completion) => completion?.Invoke();
}
public sealed class ResultRequest<T> : AsyncCallbackRequest
{
    public ResultRequest(T value, Action<T> completion) => completion?.Invoke(value);
}

public static class MaterialGeneratorUtility
{
    internal static Func<object,TextureFormat?> MobileFormat;
    public static AsyncCallbackRequest GenerateTexture(Material source, object settings, string slot, bool save,
        string path, Func<Action<Texture2D>,AsyncCallbackRequest> generate, Action<Texture2D> complete,
        (int MaxTextureSize,TextureFormat Format)? platform, bool preview)
    {
        if (save || preview) throw new NotSupportedException("VQT requires in-memory build mode.");
        return generate(t =>
        {
            t.name = source.name+"_"+slot;
            t.streamingMipmaps = t.mipmapCount>1;
            if ((platform?.Format ?? MobileFormat(settings)) is {} format) t.AttachEncoding(format,null);
            complete(t);
        });
    }

    public static AsyncCallbackRequest GenerateNormalMap(Material source, object settings, string slot, bool save,
        string path, Func<Action<Texture2D>,AsyncCallbackRequest> generate, Action<Texture2D> complete,
        (int MaxTextureSize,TextureFormat Format)? platform, bool preview) =>
        GenerateTexture(source,settings,slot,save,path,generate,complete,platform,preview);
}

public static class TextureUtility
{
    public static bool IsUncompressedFormat(TextureFormat format) => format is
        TextureFormat.Alpha8 or TextureFormat.ARGB32 or TextureFormat.ARGB4444 or TextureFormat.BGRA32 or
        TextureFormat.R16 or TextureFormat.R8 or TextureFormat.RFloat or TextureFormat.RG16 or TextureFormat.RG32 or
        TextureFormat.RGB24 or TextureFormat.RGB48 or TextureFormat.RGB565 or TextureFormat.RGB9e5Float or
        TextureFormat.RGBA32 or TextureFormat.RGBA4444 or TextureFormat.RGBA64 or TextureFormat.RGBAFloat or
        TextureFormat.RGBAHalf or TextureFormat.RGFloat or TextureFormat.RGHalf or TextureFormat.RHalf or TextureFormat.YUY2;
    static bool Desktop(TextureFormat f) => f is TextureFormat.DXT1 or TextureFormat.DXT5 or
        >= TextureFormat.BC6H and <= TextureFormat.DXT5Crunched;
    static bool Mobile(TextureFormat f) => f is TextureFormat.ETC_RGB4 or
        >= TextureFormat.EAC_R and <= TextureFormat.ASTC_12x12 or
        >= TextureFormat.ETC_RGB4Crunched and <= TextureFormat.ASTC_HDR_12x12;
    static bool Pvrtc(TextureFormat f) => f is >= TextureFormat.PVRTC_RGB2 and <= TextureFormat.PVRTC_RGBA4;
    public static bool IsKnownTextureFormat(TextureFormat f) => IsUncompressedFormat(f) || Desktop(f) || Mobile(f) || Pvrtc(f);
    public static bool IsSupportedTextureFormat(TextureFormat f,UnityEditor.BuildTarget target) => target switch
    {
        UnityEditor.BuildTarget.StandaloneWindows or UnityEditor.BuildTarget.StandaloneWindows64 => IsUncompressedFormat(f) || Desktop(f),
        UnityEditor.BuildTarget.Android => IsUncompressedFormat(f) || Mobile(f),
        UnityEditor.BuildTarget.iOS => IsUncompressedFormat(f) || Mobile(f) || Pvrtc(f),
        _ => throw new NotSupportedException($"Unsupported build target: {target}")
    };
    public static TextureFormat GetCompressionFormat(System.Enum format) => System.Convert.ToInt32(format) is 0 ? TextureFormat.ASTC_6x6 : (TextureFormat)System.Convert.ToInt32(format);
    public static Texture2D CompressTextureForBuildTarget(Texture2D texture,UnityEditor.BuildTarget target,TextureFormat format)
    {
        if (target is UnityEditor.BuildTarget.Android or UnityEditor.BuildTarget.iOS) texture.AttachEncoding(format,null);
        return texture;
    }
    public static (int MaxTextureSize,TextureFormat Format)? GetBestPlatformOverrideSettings(params Texture[] textures)
    {
        int limit=0, format=int.MaxValue;
        foreach (var texture in textures)
        {
            if (texture?.mobileOverride is not {} mobile) continue;
            limit=Math.Max(limit,mobile.MaxTextureSize);
            format=Math.Min(format,(int)mobile.Format);
        }
        return format==int.MaxValue ? null : (limit,(TextureFormat)format);
    }
    public static int? NormalizeMaxTextureSize(int? value) => value>0 ? value : null;
    public static int? MinDefinedMaxTextureSize(int? a,int? b) => a==null ? b : b==null ? a : Math.Min(a.Value,b.Value);
    public static (int,int) AspectFitReduction(int w,int h,int max)
    {
        int size = Math.Max(w,h);
        return max<=0 || size<=max ? (w,h) : (Math.Max(1,w*max/size),Math.Max(1,h*max/size));
    }
    public static bool IsNormalMapAsset(Texture texture) => texture && texture.importedNormalMap;
    public static Texture2D CreateColorTexture(Color color,int width,int height)
    {
        var texture = new Texture2D(width,height,TextureFormat.RGBA32,true);
        Array.Fill(texture.pixels,(Color32)color);
        texture.Apply();
        return texture;
    }
    public static void SetStreamingMipMaps(Texture2D texture,bool enabled) => texture.streamingMipmaps=enabled;
    public static Texture2D SaveUncompressedTexture(string path,Texture2D texture,TextureFormat format) =>
        throw new NotSupportedException("VQT requires in-memory build mode.");
    public static Texture2D CreateMinimumEmptyTexture() => new(4,4,TextureFormat.RGBA32,false);
    public static Texture2D LoadUncompressedTexture(Texture source)
    {
        if (!source) return null;
        var t = new Texture2D(source.width,source.height,TextureFormat.RGBA32,false,!source.isDataSRGB)
            {filterMode=source.filterMode,wrapModeU=source.wrapModeU,wrapModeV=source.wrapModeV};
        source.ReadPixelsSpan[..(source.width*source.height)].CopyTo(t.pixels);
        return t;
    }
    public static AsyncCallbackRequest RequestReadbackRenderTexture(RenderTexture rt,bool mip,bool linear,Action<Texture2D> completion)
    {
        var t = new Texture2D(rt.width,rt.height,TextureFormat.RGBA32,mip,linear);
        Graphics.CopyTexture(rt,0,0,t,0,0);
        t.Apply();
        return new ResultRequest<Texture2D>(t,completion);
    }
    public static void DownscaleBlit(Texture input,bool srgb,RenderTexture output)
    {
        // VQT halves both dimensions together. Keep only the two adjacent levels alive.
        var mode = srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear;
        var current = RenderTexture.GetTemporary(input.width,input.height,0,RenderTextureFormat.ARGB32,mode);
        try
        {
            Graphics.Blit(input,current);
            while (current.width > output.width || current.height > output.height)
            {
                int w = current.width / 2, h = current.height / 2;
                if (w < output.width || h < output.height || (w == output.width && h == output.height)) break;
                var previous = current;
                current = RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32,mode);
                try { Graphics.Blit(previous,current); }
                finally { RenderTexture.ReleaseTemporary(previous); }
            }
            Graphics.Blit(current,output);
        }
        finally { RenderTexture.ReleaseTemporary(current); }
    }
    public static AsyncCallbackRequest BakeTexture(Texture source,bool srgb,int width,int height,bool mip,Material baker,Action<Texture2D> complete) =>
        BakeTexture(source,srgb,width,height,mip,baker,false,complete);
    public static AsyncCallbackRequest BakeTexture(Texture source,bool srgb,int width,int height,bool mip,Material baker,bool clearRenderTarget,Action<Texture2D> complete)
    {
        var rt = RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32,srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
        try
        {
            if (clearRenderTarget) rt.pixels.AsSpan().Clear();
            Graphics.Blit(source,rt,baker);
            return RequestReadbackRenderTexture(rt,mip,!srgb,complete);
        }
        finally { RenderTexture.ReleaseTemporary(rt); }
    }
    public static Texture2D DownscaleNormalMap(Texture2D source,bool rgb,int width,int height)
    {
        var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
            UnityEditor.AssetDatabase.GUIDToAssetPath("dfdb9399f59780a47b40e0be254b49af"));
        var dst = RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
        try
        {
            int kernel = shader.FindKernel("CSMain");
            shader.SetTexture(kernel,"_Input",source);
            shader.SetTexture(kernel,"_Result",dst);
            shader.SetBool("_InputRGB",source.format is not (TextureFormat.DXT5 or TextureFormat.DXT5Crunched or TextureFormat.BC7));
            shader.SetInts("_InputSize",source.width,source.height);
            shader.SetInts("_OutputSize",width,height);
            shader.Dispatch(kernel,(width+7)/8,(height+7)/8,1);
            return LoadUncompressedTexture(dst);
        }
        finally { RenderTexture.ReleaseTemporary(dst); }
    }
}
