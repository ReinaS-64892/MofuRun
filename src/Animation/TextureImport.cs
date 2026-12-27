using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using StbImageSharp;
using UnityEngine;
using Unilacrum;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    readonly Dictionary<string,string> resourceFiles=new(StringComparer.OrdinalIgnoreCase);
    static bool ImagePath(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".tga" or ".bmp" or ".psd";

    internal Texture2D LoadTexture(string guid,long fileId=2800000)=>TextureAsset(ReadTextureAsset(guid,fileId));

    string ReadTextureAsset(string guid,long fileId=2800000)
    {
        if(resourceFiles.TryGetValue(guid,out var asset)&&Path.GetExtension(asset).ToLowerInvariant() is ".asset" or ".mat")
            return ReadSerializedTexture(guid,fileId,asset);
        if(Scene.Textures.ContainsKey(guid))return guid;
        if(!resourceFiles.TryGetValue(guid,out var path) || !ImagePath(path))
            throw new InvalidDataException("Missing image "+guid);
        var options=TextureOptions(path+".meta",out var mipBias,out var group);
        using var stream=File.OpenRead(path);
        DecodeTexture(guid,path,stream,options,mipBias);
        // Build passes always have access to decoded RGBA. Readability here
        // describes the texture written by Unilacrum's player bundle writer.
        var image=textures[guid];
        Store(new("AvatarTexture."+guid,"Texture2D",[
            B("m_IsReadable",options.GetValueOrDefault("isReadable",1)!=0),
            B("m_IgnoreMipmapLimit",options.GetValueOrDefault("ignoreMipmapLimit",1)!=0),
            S("m_MipmapLimitGroupName",group),
            I("m_WrapW",Math.Clamp(options.GetValueOrDefault("wrapW"),0,3)),
            B("m_StreamingMipmaps",image.streamingMipmaps),
            I("m_StreamingMipmapsPriority",image.streamingMipmapsPriority)]));
        RegisterAssetPath(guid,"Assets/"+Path.GetRelativePath(assetRoot,path),textures[guid]);
        return guid;
    }

    void DecodeTexture(string id,string path,Stream stream,Dictionary<string,int> options,float mipBias=0)
    {
        var info=ImageInfo.FromStream(stream) ?? throw new InvalidDataException("Unsupported texture "+path);
        if(info.Width<=0 || info.Height<=0 || (long)info.Width*info.Height>67108864)
            throw new InvalidDataException("Invalid texture dimensions in "+path);
        stream.Position=0;
        var data=ImageResult.FromStream(stream,ColorComponents.RedGreenBlueAlpha);
        int Get(string key,int fallback,int limit)=>options.TryGetValue(key,out var n) && n>=0 && n<=limit?n:fallback;
        bool linear=Get("sRGBTexture",1,1)==0 || Get("textureType",0,100)==1;
        var (width,height)=TextureSize(data.Width,data.Height,Get("nPOTScale",0,3),Get("maxTextureSize",0,16384));
        var texture=new Texture2D(width,height,TextureFormat.RGBA32,Get("enableMipMap",0,1)!=0,linear)
        {
            name=Path.GetFileNameWithoutExtension(path),Id=id,
            streamingMipmaps=Get("streamingMipmaps",0,1)!=0,
            streamingMipmapsPriority=options.GetValueOrDefault("streamingMipmapsPriority"),
            wrapModeU=(TextureWrapMode)Get("wrapU",0,3),wrapModeV=(TextureWrapMode)Get("wrapV",0,3),
            filterMode=(FilterMode)Get("filterMode",1,2),anisoLevel=Get("aniso",1,16),mipMapBias=mipBias
        };
        // The first decoded row is the top of the image. SceneTexture and
        // texture coordinates used by mesh filters start at the bottom.
        var colors=MemoryMarshal.Cast<byte,Color32>(data.Data.AsSpan());
        ConvertChannels(colors,options);
        texture.ImportImage(colors,data.Width,data.Height);
        texture.Apply();
        var rgba=MemoryMarshal.AsBytes(texture.pixels.AsSpan());
        Scene.AddTexture(id,texture.name,width,height,rgba,texture.mipmapCount,linear,
            (TextureWrap)texture.wrapModeU,(TextureWrap)texture.wrapModeV,(TextureFilter)texture.filterMode,texture.anisoLevel,texture.mipMapBias);
        inputTextures.Add(id);
        textures.Add(id,texture);
    }
}
