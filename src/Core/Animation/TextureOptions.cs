using System.Text.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using UnityEditor;
using UnityEngine;
using YamlDotNet.RepresentationModel;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    sealed record TextureSettings(Dictionary<string,int> Options,float Bias,string Group);

    // Only the importer and the selected platform participate. Repeated
    // setting names in sprite metadata and unrelated overrides are ignored.
    internal static Dictionary<string,int> TextureOptions(string path,out float mipBias,out string group)
    {
        using var input=File.OpenRead(path);
        var cache=ImportCache.Yaml;
        var entry=cache.Entry("texture-settings",cache.Digest(input),
            $"{ImportCache.TextureSettingsVersion}:{EditorUserBuildSettings.activeBuildTarget}");
        if(entry?.Read() is {} bytes)
        {
            try
            {
                if(JsonSerializer.Deserialize<TextureSettings>(bytes) is {Options:not null,Group:not null} hit)
                {
                    mipBias=hit.Bias;
                    group=hit.Group;
                    return hit.Options;
                }
            }
            catch(JsonException) { }
        }
        var options=ParseOptions(input,out mipBias,out group);
        entry?.Write(JsonSerializer.SerializeToUtf8Bytes(new TextureSettings(options,mipBias,group)));
        return options;
    }

    internal static YamlStream ImporterMetadata(Stream input)
    {
        using var reader=new StreamReader(input);
        var yaml=new YamlStream();
        try { yaml.Load(reader); }
        catch(YamlDotNet.Core.SemanticErrorException) when(input.CanSeek)
        {
            // Some exporters indent the TextureImporter header as far as
            // its own fields, making it look like a continuation of guid.
            input.Position=0;
            reader.DiscardBufferedData();
            string text=reader.ReadToEnd();
            string corrected=System.Text.RegularExpressions.Regex.Replace(text,
                @"(?m)^(guid: [a-fA-F0-9]{32}\r?\n)  TextureImporter:(?=\r?\n  [a-zA-Z])","$1TextureImporter:");
            if(corrected==text)throw;
            yaml=new YamlStream();
            yaml.Load(new StringReader(corrected));
            Console.Error.WriteLine("Warning: Corrected indented TextureImporter header in memory.");
        }
        return yaml;
    }

    static Dictionary<string,int> ParseOptions(Stream input,out float mipBias,out string group)
    {
        var options=new Dictionary<string,int>(StringComparer.Ordinal);
        mipBias=0;
        group="";
        var yaml=ImporterMetadata(input);
        static YamlMappingNode Map(YamlMappingNode node,string key)=>
            node.Children.TryGetValue(key,out var value) ? value as YamlMappingNode : null;
        static string Scalar(YamlMappingNode node,string key)=>
            node!=null && node.Children.TryGetValue(key,out var value) ? (value as YamlScalarNode)?.Value : null;
        if(yaml.Documents.Single().RootNode is not YamlMappingNode meta || Map(meta,"TextureImporter") is not {} importer)
            return options;
        void Collect(YamlMappingNode fields)
        {
            if(fields==null)return;
            foreach(var pair in fields)
                if(pair.Key is YamlScalarNode {Value:{} key} && pair.Value is YamlScalarNode val &&
                    int.TryParse(val.Value,NumberStyles.Integer,Invariant,out int number))
                    options[key]=number;
        }
        Collect(importer);
        Collect(Map(importer,"mipmaps"));
        Collect(Map(importer,"bumpmap"));
        var settings=Map(importer,"textureSettings");
        Collect(settings);
        group=Scalar(importer,"mipmapLimitGroupName")??"";
        if(float.TryParse(Scalar(settings,"mipBias"),NumberStyles.Float,Invariant,out float bias) && float.IsFinite(bias))
            mipBias=bias;
        if(importer.Children.TryGetValue("platformSettings",out var platforms) && platforms is YamlSequenceNode entries)
        {
            string target=EditorUserBuildSettings.activeBuildTarget switch
            {
                BuildTarget.Android=>"Android",
                BuildTarget.iOS=>"iPhone",
                _=>"Standalone"
            };
            static string Platform(YamlMappingNode row)=>Scalar(row,"buildTarget") switch
            {
                "iOS"=>"iPhone",
                var name=>name
            };
            var rows=entries.OfType<YamlMappingNode>();
            // VQT considers explicit overrides for both mobile platforms together.
            foreach (var row in rows.Where(r=>Platform(r) is "Android" or "iPhone" && Scalar(r,"overridden")=="1"))
            {
                if (!int.TryParse(Scalar(row,"textureFormat"),out int format)) continue;
                if (format is >=66 and <=71) format-=18; // ASTC HDR to matching LDR block size
                if (format is <48 or >53) continue;
                options["mobileAstcFormat"]=Math.Min(format,options.GetValueOrDefault("mobileAstcFormat",53));
                if (int.TryParse(Scalar(row,"maxTextureSize"),out int limit))
                    options["mobileAstcLimit"]=Math.Max(limit,options.GetValueOrDefault("mobileAstcLimit"));
            }
            var selected=rows.FirstOrDefault(row=>Platform(row)==target && Scalar(row,"overridden")=="1")
                ??rows.FirstOrDefault(row=>Scalar(row,"buildTarget")=="DefaultTexturePlatform");
            if(int.TryParse(Scalar(selected,"maxTextureSize"),NumberStyles.Integer,Invariant,out int max) && max>0)
                options["maxTextureSize"]=max;
            foreach(var field in new[]{"textureFormat","textureCompression"})
                if(int.TryParse(Scalar(selected,field),NumberStyles.Integer,Invariant,out int value))
                    options[field]=value;
        }
        return options;
    }

    static (int,int) TextureSize(int width,int height,int npot,int limit)
    {
        int RoundDimension(int n)
        {
            if(npot==0 || BitOperations.IsPow2(n))return n;
            int down=1<<BitOperations.Log2((uint)n);
            return npot switch
            {
                2=>down*2,
                3=>down,
                _=>n-down<down*2-n ? down : down*2
            };
        }
        int w=RoundDimension(width),h=RoundDimension(height);
        int longest=Math.Max(w,h);
        if(limit<=0 || longest<=limit)return(w,h);
        int Fit(int n)=>Math.Max(1,(int)(((long)n*limit+longest/2)/longest));
        return(Fit(w),Fit(h));
    }

    const int identity=0x03020100;
    static (int swizzle,int alpha,bool flip) ChannelSettings(Dictionary<string,int> options)
    {
        int swizzle=options.GetValueOrDefault("swizzle",identity);
        int alpha=options.GetValueOrDefault("alphaUsage",options.GetValueOrDefault("grayScaleToAlpha")==1 ? 2 : 1);
        bool flip=options.GetValueOrDefault("textureType")==1 && options.GetValueOrDefault("flipGreenChannel")==1;
        return(swizzle,alpha,flip);
    }

    static void ConvertChannels(Span<byte> data,TextureFormat format,int swizzle,int alpha,bool flip)
    {
        if(swizzle==identity && alpha==1 && !flip)return;
        static float Component(int index,Color c)=>index switch
        {
            0=>c.r,1=>c.g,2=>c.b,3=>c.a,
            4=>1-c.r,5=>1-c.g,6=>1-c.b,7=>1-c.a,
            8=>0,9=>1,_=>throw new InvalidDataException("Unsupported texture swizzle "+index)
        };
        int size=TexturePixels.PixelLayout(format).Bytes;
        for(int i=0;i<data.Length;i+=size)
        {
            var pixel=data.Slice(i,size);
            var color=TexturePixels.ReadColor(pixel,format);
            if(alpha==0)color.a=1;
            if(alpha==2)color.a=(color.r+color.g+color.b)/3;
            if(flip)color.g=1-color.g;
            if(swizzle!=identity)
                color=new(Component(swizzle&255,color),Component((swizzle>>8)&255,color),
                    Component((swizzle>>16)&255,color),Component((swizzle>>24)&255,color));
            TexturePixels.WriteColor(color,pixel,format);
        }
    }

    static void ConvertChannels(Span<Color32> pixels,int swizzle,int alpha,bool flip)
    {
        if(swizzle==identity && alpha==1 && !flip)return;
        static byte Component(int index,Color32 c)=>index switch
        {
            0=>c.r,1=>c.g,2=>c.b,3=>c.a,
            4=>(byte)(255-c.r),5=>(byte)(255-c.g),6=>(byte)(255-c.b),7=>(byte)(255-c.a),
            8=>0,9=>255,_=>throw new InvalidDataException("Unsupported texture swizzle "+index)
        };
        foreach(ref var color in pixels)
        {
            if(alpha==0)color.a=255;
            if(alpha==2)color.a=(byte)((color.r+color.g+color.b+1)/3);
            if(flip)color.g=(byte)(255-color.g);
            if(swizzle!=identity)
                color=new(Component(swizzle&255,color),Component((swizzle>>8)&255,color),
                    Component((swizzle>>16)&255,color),Component((swizzle>>24)&255,color));
        }
    }
}
