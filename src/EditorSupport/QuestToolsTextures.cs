// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using UnityEngine;

namespace KRT.VRCQuestTools.Utils;

// Readback and texture generation finish synchronously in the in-memory editor.
public class AsyncCallbackRequest
{
    public void WaitForCompletion() { }
}
public sealed class ResultRequest<T> : AsyncCallbackRequest
{
    public ResultRequest(T value, Action<T> completion) => completion?.Invoke(value);
}

public static class MaterialGeneratorUtility
{
    public static AsyncCallbackRequest GenerateTexture(Material source, object settings, string slot, bool save,
        string path, Func<Action<Texture2D>,AsyncCallbackRequest> generate, Action<Texture2D> complete,
        (int MaxTextureSize,TextureFormat Format)? platform, bool preview)
    {
        if (save || preview) throw new NotSupportedException("VQT requires in-memory build mode.");
        return generate(t =>
        {
            t.name = source.name+"_"+slot;
            t.streamingMipmaps = t.mipmapCount>1;
            if (platform.HasValue) t.AttachEncoding(platform.Value.Format,null);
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
    public static bool IsUncompressedFormat(TextureFormat format) => format is TextureFormat.RGBA32 or TextureFormat.RGB24 or TextureFormat.ARGB32 or TextureFormat.BGRA32;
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
        rt.ReadPixelsSpan[..(rt.width*rt.height)].CopyTo(t.pixels);
        t.Apply();
        return new ResultRequest<Texture2D>(t,completion);
    }
    public static void DownscaleBlit(Texture input,bool srgb,RenderTexture output) => Graphics.Blit(input,output);
    public static AsyncCallbackRequest BakeTexture(Texture source,bool srgb,int width,int height,bool mip,Material baker,Action<Texture2D> complete)
    {
        var rt = RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32,srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
        try
        {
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
