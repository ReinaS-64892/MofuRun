// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using Unilacrum;
using Unilacrum.AssetBundle;
using Unilacrum.Yaml;
using UnityEngine;
using static MofuRun.PlaybackFields;
using V=Unilacrum.ComponentValue;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // Native Texture2D assets already contain bottom-up, imported mip levels.
    // Do not pass them through the image importer's conversions a second time.
    string ReadSerializedTexture(string guid,long fileId,string path)
    {
        string id=FormattableString.Invariant($"{guid}:{fileId}");
        if(Scene.Textures.ContainsKey(id))return id;
        using var file=File.OpenRead(path);
        Span<byte> header=stackalloc byte[5];
        V data;
        byte[] pixels=null;
        if(file.Read(header)==header.Length && header.SequenceEqual("%YAML"u8))
        {
            file.Position=0;
            var doc=UnityYamlFile.Read(file).Documents.SingleOrDefault(d=>d.ClassId==28&&d.FileId==fileId)
                ??throw new InvalidDataException($"No Texture2D {fileId} in {path}");
            data=V.FromDocument(YamlProtobuf.ToDocument(doc))["Texture2D"];
        }
        else
        {
            var asset=SerializedAsset.Read(file,fileId,28);
            data=asset.Fields;
            pixels=asset.ImageData;
        }
        int Int(V source,string name,int fallback=0)=>Field(source,name) is {} value ? int.Parse(value.Scalar,Invariant):fallback;
        int width=Int(data,"m_Width"),height=Int(data,"m_Height");
        if(Int(data,"m_TextureDimension",2)!=2||Int(data,"m_ImageCount",1)!=1)
            throw new NotSupportedException("Expected a single 2D image in "+path);
        var stream=Field(data,"m_StreamData");
        int size=Int(stream,"size");
        if(size!=0)pixels=ReadAssetStream(path,stream,size,"texture");
        pixels??=Convert.FromHexString(Field(data,"_typelessdata")?.Scalar??"");
        var settings=Field(data,"m_TextureSettings");
        var format=(TextureFormat)Int(data,"m_TextureFormat");
        int levels=Int(data,"m_MipCount",1);
        var rgba=TexturePixels.Decode(width,height,levels,format,pixels);
        int Wrap(string axis)=>Int(settings,"m_Wrap"+axis,Int(settings,"m_WrapMode"));
        Scene.AddTexture(id,Field(data,"m_Name")?.Scalar??"",width,height,rgba,levels,Int(data,"m_ColorSpace",1)==0,
            (TextureWrap)Wrap("U"),(TextureWrap)Wrap("V"),(TextureFilter)Int(settings,"m_FilterMode",1),
            Int(settings,"m_Aniso",1),Number(settings,"m_MipBias"));
        Store(new("AvatarTexture."+id,"Texture2D",[
            B("m_IsAlphaChannelOptional",Flag(data,"m_IsAlphaChannelOptional")),
            B("m_IsReadable",Flag(data,"m_IsReadable",true)),
            B("m_IgnoreMipmapLimit",Flag(data,"m_IgnoreMipmapLimit",Flag(data,"m_IgnoreMasterTextureLimit",true))),
            S("m_MipmapLimitGroupName",Field(data,"m_MipmapLimitGroupName")?.Scalar??""),
            I("m_WrapW",Wrap("W")),I("m_LightmapFormat",Int(data,"m_LightmapFormat")),
            B("m_StreamingMipmaps",Flag(data,"m_StreamingMipmaps")),
            I("m_StreamingMipmapsPriority",Int(data,"m_StreamingMipmapsPriority"))]));
        inputTextures.Add(id);
        var texture=TextureAsset(id);
        // AAO can pack an atlas by copying independent blocks without
        // resampling. PVRTC blocks rely on their neighbors, so keep RGBA there.
        if(TexturePixels.PixelLayout(format).IndependentBlocks)texture.AttachEncoding(format,pixels);
        string logical="Assets/"+Path.GetRelativePath(assetRoot,path);
        if(MainAsset(logical)==null)RegisterAssetPath(guid,logical,texture);
        else objectPaths[texture]=logical;
        return id;
    }
}
