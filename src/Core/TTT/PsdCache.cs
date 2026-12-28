// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using net.rs64.PSDParser;
using net.rs64.TexTransTool.PSDImporter;
using net.rs64.TexTransTool.PSDParser;
using Unilacrum.Importers;
using Object=UnityEngine.Object;

namespace MofuRun;

public sealed partial class TexTransToolPsdImporter
{
    // Store only the canvas and the pinned importer's channel descriptors.
    // Source offsets refer to the exact PSD digest. TTT still reads visible
    // pixels lazily and chooses the GPU or CPU path itself.
    sealed record Layer(long Id,string Name,PSDImportedRasterImageData Raster=null,
        PSDImportedRasterMaskImageData Mask=null,PSDLowLevelParser.PSDImageDataSectionData? Composite=null);
    sealed record Canvas(byte[] Package,long Id,string Name,int Width,int Height,int Depth,bool Psb,List<Layer> Layers);
    static readonly JsonSerializerOptions json=new() { IncludeFields=true };

    static ImportCache CanvasCache(PrefabImportContext context)=>ImportCache.FileAsset("psd",ImportCache.PsdVersion,
        $"{context.AssetGuid}:{typeof(PrefabImportContext).Module.ModuleVersionId}:{typeof(TexTransToolPSDImporter).Module.ModuleVersionId}:"+
        $"{typeof(PSDImportedCanvasDescription).Module.ModuleVersionId}:{typeof(PSDLowLevelParser).Module.ModuleVersionId}",
        context.SourcePath);

    static void StoreCanvas(ImportCache cache,byte[] package,Dictionary<Object,long> references)
    {
        var canvas=references.Keys.OfType<PSDImportedCanvasDescription>().SingleOrDefault();
        if(canvas==null)return;
        var layers=new List<Layer>();
        foreach(var (asset,id) in references)
        {
            if(asset==canvas)continue;
            switch(asset)
            {
                case PSDImportedRasterImage image:
                    layers.Add(new(id,image.name,Raster:image.RasterImageData)); break;
                case PSDImportedRasterMaskImage mask:
                    layers.Add(new(id,mask.name,Mask:mask.MaskImageData)); break;
                case PSDImportedImageDataSectionImage composite:
                    layers.Add(new(id,composite.name,Composite:composite.ImageDataSectionData)); break;
                default:return;
            }
        }
        cache.Write(JsonSerializer.SerializeToUtf8Bytes(new Canvas(package,references[canvas],canvas.name,
            canvas.Width,canvas.Height,canvas.BitDepth,canvas.IsPSB,layers),json));
    }

    bool RestoreCanvas(ImportCache cache,PrefabImportContext context,Stream destination)
    {
        if(cache.Read() is not {} bytes)return false;
        Canvas data;
        try { data=JsonSerializer.Deserialize<Canvas>(bytes,json); }
        catch(JsonException) { return false; }
        var canvas=new PSDImportedCanvasDescription { name=data.Name,Width=data.Width,Height=data.Height,
            BitDepth=data.Depth,IsPSB=data.Psb };
        var items=new Dictionary<Object,long>{{canvas,data.Id}};
        foreach(var layer in data.Layers)
        {
            Object asset=layer switch
            {
                { Raster:{} raster }=>new PSDImportedRasterImage { CanvasDescription=canvas,RasterImageData=raster },
                { Mask:{} mask }=>new PSDImportedRasterMaskImage { CanvasDescription=canvas,MaskImageData=mask },
                { Composite:{} image }=>new PSDImportedImageDataSectionImage { CanvasDescription=canvas,ImageDataSectionData=image },
                _=>null
            };
            if(asset==null)return false;
            asset.name=layer.Name;
            items.Add(asset,layer.Id);
        }
        destination.Write(data.Package);
        owner?.RegisterCanvas(context.SourcePath,context.AssetGuid,items);
        return true;
    }
}
