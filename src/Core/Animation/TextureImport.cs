using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using StbImageSharp;
using QuickDraw.Pict;
using UnityEngine;
using Unilacrum;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    readonly Dictionary<string,string> resourceFiles=new(StringComparer.OrdinalIgnoreCase);
    static bool ImagePath(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".tga" or ".bmp" or ".psd" or ".psb" or ".hdr" or ".exr"
        or ".gif" or ".tif" or ".tiff" or ".iff" or ".pict" or ".pic" or ".pct";

    internal Texture2D LoadTexture(string guid,long fileId=2800000)=>TextureAsset(ReadTextureAsset(guid,fileId));

    string ReadTextureAsset(string guid,long fileId=2800000)
    {
        if(resourceFiles.TryGetValue(guid,out var asset)&&Path.GetExtension(asset).ToLowerInvariant() is ".asset" or ".mat")
            return ReadSerializedTexture(guid,fileId,asset);
        if(fileId==8900000)return ImportCubemap(guid) ?? throw new InvalidDataException("Unsupported cubemap "+guid);
        if(Scene.Textures.ContainsKey(guid))return guid;
        if(!resourceFiles.TryGetValue(guid,out var path) || !ImagePath(path))
            throw new InvalidDataException("Missing image "+guid);
        using var stream=File.OpenRead(path);
        var job=PrepareImage(guid,path,stream);
        FillPixels(job);
        RegisterImage(job);
        return guid;
    }

    // Batch only independent, external image slots. Keep object creation,
    // snapshots and registration on the caller in original material order.
    void ImportMaterialImages(IEnumerable<ResourceReference> links)
    {
        int limit=Math.Min(4,ImportWorkers.Count);
        if(limit<2)return;
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var batch=new List<ImageJob>();
        long pixels=0;
        void Flush()
        {
            if(batch.Count==1)FillPixels(batch[0]);
            else if(batch.Count>1)ImportWorkers.Run(batch.Count,i=>FillPixels(batch[i]));
            foreach(var job in batch)RegisterImage(job);
            foreach(var job in batch)job.Stream.Dispose();
            batch.Clear();
            pixels=0;
        }
        try
        {
            foreach(var link in links)
            {
                if(link.IsNull)continue;
                var guid=link.Guid;
                if(guid==null || link.FileId!=2800000 || !resourceFiles.TryGetValue(guid,out var path) ||
                    !ImagePath(path) || Scene.Textures.ContainsKey(guid+":"+link.FileId) ||
                    Scene.Textures.ContainsKey(guid+"-"+link.FileId))break;
                if(Scene.Textures.ContainsKey(guid))
                {
                    if(!textures.ContainsKey(guid))break;
                    continue;
                }
                if(!seen.Add(guid))continue;
                var stream=File.OpenRead(path);
                ImageJob job;
                try { job=PrepareImage(guid,path,stream); }
                catch { stream.Dispose(); throw; }
                batch.Add(job);
                pixels+=(long)job.Width*job.Height;
                if(batch.Count>=limit || pixels>=32*1024*1024)Flush();
            }
            Flush();
        }
        finally { foreach(var job in batch)job.Stream.Dispose(); }
    }

    sealed record ImageJob(Texture2D Image,string Path,Stream Stream,int Width,int Height,
        Dictionary<string,int> Options,string Group)
    {
        internal ImportCache PixelCache;
        internal byte[] SourceFloat,SourceHalf;
        internal TextureFormat Target;
    }

    static ImageJob PrepareImage(string guid,string path,Stream stream)
    {
        var options=TextureOptions(path+".meta",out var mipBias,out var group);
        return CreateImage(guid,path,stream,options,mipBias,group);
    }

    // Only project the surviving material slots. Keep cube inputs separate
    // from any ordinary 2D view and defer face projection to the player writer.
    string ImportCubemap(string guid)
    {
        if(!resourceFiles.TryGetValue(guid,out var path) || !ImagePath(path))return null;
        if(!File.Exists(path+".meta"))return null;
        var options=TextureOptions(path+".meta",out var bias,out var group);
        if(options.GetValueOrDefault("textureShape")!=2 || options.GetValueOrDefault("cubemapConvolution")!=0)return null;
        string id=guid+":8900000";
        if(Scene.Textures.ContainsKey(id))
            return Root.Node.Snapshots.TryGetValue("AvatarTexture."+id,out var existing) &&
                existing.TypeName=="Cubemap" && existing.Fields.IntOf("generateCubemap",6)==options.GetValueOrDefault("generateCubemap",6)
                ? id : null;
        using var stream=File.OpenRead(path);
        var job=CreateImage(id,path,stream,options,bias,group,cube:true);
        if(job==null)return null;
        FillPixels(job);
        RegisterImage(job,true);
        return id;
    }

    void RegisterImage(ImageJob job,bool cube=false)
    {
        var image=job.Image;
        string guid=image.Id;
        var options=job.Options;
        image.importedNormalMap=options.GetValueOrDefault("textureType")==1;
        if (options.TryGetValue("mobileAstcFormat",out int astc))
            image.mobileOverride=(options.GetValueOrDefault("mobileAstcLimit"),(TextureFormat)astc);
        AddImage(job);
        int format=options.GetValueOrDefault("textureFormat",-1);
        if(format<0 && options.GetValueOrDefault("textureCompression",1)==0)format=(int)TextureFormat.RGBA32;
        // Build passes always have access to decoded RGBA. Readability here
        // describes the texture written by Unilacrum's player bundle writer.
        Store(new("AvatarTexture."+guid,cube?"Cubemap":"Texture2D",[
            ..(cube ? new[]{I("generateCubemap",options.GetValueOrDefault("generateCubemap",6))} : Array.Empty<SnapshotField>()),
            I("m_TextureFormat",image.format==TextureFormat.RGBA32 && job.SourceFloat==null && job.SourceHalf==null ? format :(int)image.format),
            ..NativeTextureFields(image.format,image.StoredBytes,!image.isDataSRGB),
            ..(job.SourceFloat==null ? [] : new[]{SnapshotField.Scalar("sourceFloat","bytes",job.SourceFloat)}),
            ..(job.SourceHalf==null ? [] : new[]{SnapshotField.Scalar(image.format is TextureFormat.RGBA32 or TextureFormat.RGB24 ? "sourceHalf" : "rgbaHalf","bytes",job.SourceHalf)}),
            ..(cube && image.format is TextureFormat.RGBAHalf or TextureFormat.RGBAFloat
                ? new[]{I("bundleTextureFormat",format)} : []),
            B("normalMap",options.GetValueOrDefault("textureType")==1),
            B("m_IsReadable",options.GetValueOrDefault("isReadable",1)!=0),
            B("m_IgnoreMipmapLimit",options.GetValueOrDefault("ignoreMipmapLimit",1)!=0),
            S("m_MipmapLimitGroupName",job.Group),
            I("m_WrapW",Math.Clamp(options.GetValueOrDefault("wrapW"),0,3)),
            B("m_StreamingMipmaps",image.streamingMipmaps),
            I("m_StreamingMipmapsPriority",image.streamingMipmapsPriority)]));
        if(!cube)RegisterAssetPath(guid,LogicalAssetPath(job.Path),image);
    }

    void DecodeTexture(string id,string path,Stream stream,Dictionary<string,int> options,float mipBias=0)
    {
        var job=CreateImage(id,path,stream,options,mipBias,"");
        FillPixels(job);
        AddImage(job);
    }

    static ImageJob CreateImage(string id,string path,Stream stream,Dictionary<string,int> options,float mipBias,string group,bool cube=false)
    {
        (int Width,int Height) info;
        var extension=Path.GetExtension(path).ToLowerInvariant();
        bool pngAlpha=false;
        var format=TextureFormat.RGBA32;
        if(PsdComposite.Matches(path))
        {
            if(File.Exists(path+".meta") && !TexTransToolPsdImporter.IsTexture(path))
                throw new InvalidDataException("PSD importer does not provide a standard Texture2D.");
            info=PsdComposite.Header(stream,out int depth);
            format=depth switch {16=>TextureFormat.RGBA64,32=>TextureFormat.RGBAFloat,_=>TextureFormat.RGBA32};
        }
        else if(IsHdr(path) && ExrImage.Matches(stream))
        {
            info=ExrImage.Header(stream,out format);
        }
        else if(extension is ".tif" or ".tiff")info=TiffImage.Header(stream,out format);
        else if(extension==".iff")info=IffImage.Header(stream,out format);
        else if(extension is ".pict" or ".pic" or ".pct")
        {
            var bounds=PictHeader.ReadInfo(stream).Bounds;
            info=(bounds.Width,bounds.Height);
        }
        else
        {
            var header=ImageInfo.FromStream(stream) ?? throw new InvalidDataException("Unsupported texture "+path);
            if(IsHdr(path))format=TextureFormat.RGBAFloat;
            else if(header.BitsPerChannel==16)format=TextureFormat.RGBA64;
            info=(header.Width,header.Height);
            pngAlpha=(int)header.ColorComponents is 2 or 4;
        }
        if(info.Width<=0 || info.Height<=0 || (long)info.Width*info.Height>67108864)
            throw new InvalidDataException("Invalid texture dimensions in "+path);
        stream.Position=0;
        int Get(string key,int fallback,int limit)=>options.TryGetValue(key,out var n) && n>=0 && n<=limit?n:fallback;
        bool hdr=IsHdr(path) || format is TextureFormat.RGBAHalf or TextureFormat.RGBAFloat;
        bool linear=hdr || Get("sRGBTexture",1,1)==0 || Get("textureType",0,100)==1;
        var (width,height)=TextureSize(info.Width,info.Height,Get("nPOTScale",0,3),Get("maxTextureSize",0,16384));
        if(cube)
        {
            // Only TextureImporter.textureShape selects Cube. Resolve its layout on the
            // original dimensions, before NPOT rounding can distort a cross.
            if(Unilacrum.AssetBundle.CubemapLayout.Detect(info.Width,info.Height,
                options.GetValueOrDefault("generateCubemap",6),hdr) is not {} layout)return null;
            int side=layout.Columns==2 ? Math.Max(info.Width,info.Height)/2 : info.Width/layout.Columns;
            if(side<1)return null;
            int size=(int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)side);
            int limit=Get("maxTextureSize",0,16384);
            if(limit>0)size=Math.Min(size,1<<System.Numerics.BitOperations.Log2((uint)limit));
            width=layout.Columns*size;
            height=layout.Rows*size;
            if((long)width*height>67108864)throw new InvalidDataException("Cubemap dimensions too large in "+path);
        }
        var texture=new Texture2D(width,height,format,Get("enableMipMap",0,1)!=0?-1:1,linear,defer:true)
        {
            name=Path.GetFileNameWithoutExtension(path),Id=id,
            streamingMipmaps=Get("streamingMipmaps",0,1)!=0,
            streamingMipmapsPriority=options.GetValueOrDefault("streamingMipmapsPriority"),
            wrapModeU=(TextureWrapMode)Get("wrapU",0,3),wrapModeV=(TextureWrapMode)Get("wrapV",0,3),
            filterMode=(FilterMode)Get("filterMode",1,2),anisoLevel=Get("aniso",1,16),mipMapBias=mipBias
        };
        if(extension==".png" && !cube)
            texture.SourceImporter=new UnityEditor.TextureImporter
            {
                SourceHasAlpha=pngAlpha,
                alphaSource=(UnityEditor.TextureImporterAlphaSource)ChannelSettings(options).alpha,
                isReadable=Get("isReadable",1,1)!=0, streamingMipmaps=texture.streamingMipmaps
            };
        // Resolve the thread-local build target before dispatching image workers.
        var target=cube ? format : HdrTarget(texture,options.GetValueOrDefault("textureFormat",-1),
            options.GetValueOrDefault("textureCompression",1));
        return new(texture,path,stream,info.Width,info.Height,options,group) { Target=target };
    }

    void FillPixels(ImageJob job)
    {
        var (texture,_,stream,w,h,options,_)=job;
        // Only effective importer options influence pixels. Name, GUID and
        // sampler metadata are rebound from the current asset even on a hit.
        var (swizzle,alpha,flip)=ChannelSettings(options);
        string settings=FormattableString.Invariant(
            $"{typeof(ImageResult).Module.ModuleVersionId}:{texture.width}:{texture.height}:{texture.mipmapCount}:{texture.isDataSRGB}:{swizzle}:{alpha}:{flip}");
        bool psd=PsdComposite.Matches(job.Path);
        var ext=Path.GetExtension(job.Path).ToLowerInvariant();
        if(texture.DirectPixels)
        {
            var data=Decode();
            ConvertChannels(data,texture.format,swizzle,alpha,flip);
            texture.ImportNativeImage(data,w,h);
            ImportHdrFormat(job);
            return;
        }
        if(psd)settings+=":composite:"+typeof(PsdComposite).Module.ModuleVersionId+":"+typeof(net.rs64.PSDParser.PSDLowLevelParser).Module.ModuleVersionId;
        if(ext is ".tif" or ".tiff" or ".iff" or ".pict" or ".pic" or ".pct")
            settings+=":"+ext+":"+typeof(SceneBinding).Module.ModuleVersionId+":"+typeof(PictReader).Module.ModuleVersionId+":"+typeof(BitMiracle.LibTiff.Classic.Tiff).Module.ModuleVersionId;
        var cache=ImportCache.Open("texture",ImportCache.TexturePixelsVersion,settings,stream);
        if(imports?.Pixels(cache) is {} frozen)
        {
            texture.SharePixels(frozen);
            return;
        }
        job.PixelCache=cache;
        if(cache?.Read(texture.PixelCount*4) is {} bytes)
        {
            texture.AdoptPixels(bytes);
            return;
        }
        byte[] Decode()
        {
            if(psd)return PsdComposite.Read(stream,w,h);
            if(IsHdr(job.Path))return ReadHdr(job);
            if(ext is ".tif" or ".tiff")return TiffImage.Read(stream,w,h,texture.format);
            if(ext==".iff")return IffImage.Read(stream,w,h,texture.format);
            if(ext is ".pict" or ".pic" or ".pct")
            {
                var picture=PictReader.Decode(stream,new PictDecodeOptions {PreserveAlpha=true});
                if(picture.Width!=w || picture.Height!=h)throw new InvalidDataException("PICT dimensions changed");
                return picture.Pixels;
            }
            if(texture.DirectPixels)return TexturePixels.Decode16(stream,w,h);
            var data=ImageResult.FromStream(stream,ColorComponents.RedGreenBlueAlpha);
            if(data.Width!=w || data.Height!=h)throw new InvalidDataException("Texture dimensions changed");
            return data.Data;
        }
        var pixels=Decode();
        ConvertChannels(MemoryMarshal.Cast<byte,Color32>(pixels.AsSpan()),swizzle,alpha,flip);
        texture.ImportImage(pixels,w,h);
        texture.Apply();
        cache?.Write(MemoryMarshal.AsBytes(texture.ReadPixelsSpan));
    }

    void AddImage(ImageJob job)
    {
        var texture=job.Image;
        var pixels=texture.SnapshotPixels();
        if(job.PixelCache!=null)imports?.Remember(job.PixelCache,pixels);
        string id=texture.Id;
        Scene.AddFrozenTexture(id,texture.name,texture.width,texture.height,pixels,texture.mipmapCount,!texture.isDataSRGB,
            (TextureWrap)texture.wrapModeU,(TextureWrap)texture.wrapModeV,(TextureFilter)texture.filterMode,texture.anisoLevel,texture.mipMapBias);
        inputTextures.Add(id);
        textures.Add(id,texture);
    }
}
