// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using YamlDotNet.RepresentationModel;
using net.rs64.TexTransCore;
using net.rs64.TexTransTool.MultiLayerImage;
using net.rs64.TexTransTool.PSDImporter;
using Unilacrum;
using Unilacrum.Importers;
using Unilacrum.Prefabs;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using Object=UnityEngine.Object;
using V=Unilacrum.ComponentValue;

namespace MofuRun;

/// <summary>Runs the pinned TexTransTool PSD importer and writes an uninstantiated canvas.</summary>
public sealed partial class TexTransToolPsdImporter : IPrefabImporter
{
    // The upstream parser reads legacy Pascal layer names in Shift-JIS.
    static TexTransToolPsdImporter()=>Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    public IReadOnlyCollection<string> Extensions { get; }=Array.AsReadOnly(new[]{".psd",".psb"});
    readonly SceneBinding owner;
    public TexTransToolPsdImporter() { }
    internal TexTransToolPsdImporter(SceneBinding owner)=>this.owner=owner;

    static YamlMappingNode Metadata(string path)
    {
        string meta=path+".meta";
        if((File.GetAttributes(meta)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Linked PSD importer metadata");
        using var input=File.OpenRead(meta);
        var yaml=SceneBinding.ImporterMetadata(input);
        return yaml.Documents.Single().RootNode as YamlMappingNode ?? throw new InvalidDataException("Invalid PSD metadata.");
    }

    enum Importer { Texture, Canvas, OtherScript, OtherName, OtherType }

    internal static bool IsTexture(string path)=>SelectImporter(Metadata(path))==Importer.Texture;

    static Importer SelectImporter(YamlMappingNode root)
    {
        static bool Empty(YamlNode node)=>node is YamlScalarNode {Value:null or "" or "~" or "null"} ||
            node is YamlMappingNode {Children.Count:0};
        static string Scalar(YamlMappingNode map,string key)=>
            map.Children.TryGetValue(key,out var field)?(field as YamlScalarNode)?.Value:null;

        // A PSD can retain TextureImporter settings under an explicit override.
        // Unity 6000 also accepts empty overrides and an all-zero importer ID.
        if(root.Children.TryGetValue("importerOverride",out var selector) && !Empty(selector))
        {
            if(selector is YamlMappingNode legacy)
            {
                string native=Scalar(legacy,"nativeImporterType");
                legacy.Children.TryGetValue("scriptedImporterType",out var type);
                string hash=type is YamlMappingNode map?Scalar(map,"Hash"):null;
                if(native=="2089858483" &&
                    string.Equals(hash,"98f16ade8d836d8ce6bf5570ab660d2e",StringComparison.OrdinalIgnoreCase))
                    return Importer.Canvas;
                bool noScript=type==null || Empty(type) || hash=="00000000000000000000000000000000";
                if(native=="1006" && noScript)return Importer.Texture;
                if(native!="0" || !noScript)return Importer.OtherType;
            }
            else return selector switch
            {
                YamlScalarNode {Value:"net.rs64.ttt-psd-importer.editor:net.rs64.TexTransTool.PSDImporter:TexTransToolPSDImporter" or
                    "net.rs64.tex-trans-tool:net.rs64.TexTransTool.MultiLayerImage.Importer:TexTransToolPSDImporter"}=>Importer.Canvas,
                YamlScalarNode {Value:"TextureImporter"}=>Importer.Texture,
                _=>Importer.OtherName
            };
        }
        if(!root.Children.TryGetValue("ScriptedImporter",out var section) || Empty(section))return Importer.Texture;
        if(section is not YamlMappingNode importer)return Importer.OtherScript;
        if(!importer.Children.TryGetValue("script",out var script) || Empty(script))return Importer.Texture;
        if(script is not YamlMappingNode reference)return Importer.OtherScript;
        string id=Scalar(reference,"fileID");
        if(id=="0")return Importer.Texture;
        return id=="11500000" && string.Equals(Scalar(reference,"guid"),"c8ff8c08909365c428b76b2e5a47e7b6",
            StringComparison.OrdinalIgnoreCase)?Importer.Canvas:Importer.OtherScript;
    }

    public void Import(PrefabImportContext context,Stream destination)
    {
        if(!Extensions.Contains(Path.GetExtension(context.SourcePath),StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Expected a PSD or PSB canvas.",nameof(context));
        var importer=SelectImporter(Metadata(context.SourcePath));
        if(importer!=Importer.Canvas)
        {
            string selector=importer switch
            {
                Importer.OtherType=>"importerOverride (type hash)",
                Importer.OtherName=>"importerOverride (name)",
                Importer.OtherScript=>"ScriptedImporter",
                _=>"TextureImporter"
            };
            throw new NotSupportedException($"PSD metadata does not select the TexTransTool canvas importer ({selector}).");
        }
        string assetGuid=context.AssetGuid;
        var cache=CanvasCache(context);
        if(cache!=null && RestoreCanvas(cache,context,destination))return;
        var ctx=SceneBinding.ImportCanvas(context.SourcePath,assetGuid);
        if(ctx.Main is not GameObject root || !root.GetComponent<MultiLayerImageCanvas>())
            throw new InvalidDataException("TTT did not create a canvas prefab.");
        var output=new SceneDocument { AssetGuid=assetGuid };
        var references=new Dictionary<Object,long>();
        foreach(var (key,asset) in ctx.Assets)
            if(asset is ScriptableObject)references.Add(asset,context.AddScriptableObject(key));
        var scripts=ScriptCatalog.BuildScripts.ToDictionary(pair=>pair.Name,pair=>pair.Guid);
        var fields=new CanvasFields(assetGuid,references);
        void Visit(GameObject obj,PrefabImportContext.Node ids,SceneNode parent)
        {
            var node=output.AddNode(ids.SceneId,obj.name,parent?.Id);
            node.Active=obj.activeSelf;
            foreach(var behaviour in obj.GetComponents<MonoBehaviour>())
            {
                string type=behaviour.GetType().FullName;
                node.AddComponent(114,ids.AddBehaviour(type),"MonoBehaviour",
                    [("m_Enabled",V.Text(behaviour.enabled?"1":"0")),
                     ("m_Script",V.Reference(11500000,scripts[type],3)),("m_Name",V.Text("")),
                     ("m_EditorClassIdentifier",V.Text("")),..fields.Serialize(behaviour)]);
            }
            foreach(var child in obj.Children)Visit(child,ids.AddChild(child.name),node);
        }
        Visit(root,context.AddRoot(ctx.Assets.Single(p=>p.Asset==root).Key,root.name),null);
        if(cache==null)ScenePackage.Write(destination,output,ScenePackage.AvatarSceneLimit);
        else
        {
            using var buffer=new MemoryStream();
            ScenePackage.Write(buffer,output,ScenePackage.AvatarSceneLimit);
            var package=buffer.ToArray();
            destination.Write(package);
            StoreCanvas(cache,package,references);
        }
        owner?.RegisterCanvas(ctx.assetPath,assetGuid,references);
    }

    // Serialize only the fields of the runtime components produced by TTT.
    // Imported pixels stay on disk until TTT evaluates a visible layer.
    sealed class CanvasFields(string guid,Dictionary<Object,long> references)
    {
        readonly List<V> managed=new();
        internal IEnumerable<(string,V)> Serialize(MonoBehaviour component)
        {
            managed.Clear();
            foreach(var field in Fields(component))yield return field;
            if(managed.Count!=0)
                yield return ("references",V.Mapping(("version",V.Text("2")),("RefIds",V.Sequence(managed.ToArray()))));
        }

        IEnumerable<(string,V)> Fields(object instance)
        {
            foreach(var field in AssetGraph.Fields(instance.GetType()))
            {
                if(field.DeclaringType==typeof(Behaviour) || field.IsInitOnly)continue;
                var value=field.GetValue(instance);
                if(!field.IsDefined(typeof(SerializeReference)))
                {
                    yield return (field.Name,Value(value,field.FieldType));
                    continue;
                }
                string id="-2";
                if(value is ILayerMask)
                {
                    id=(managed.Count+1).ToString(CultureInfo.InvariantCulture);
                    var type=value.GetType();
                    managed.Add(V.Mapping(("rid",V.Text(id)),("type",V.Mapping(
                        ("class",V.Text(type.Name)),("ns",V.Text(type.Namespace)),
                        ("asm",V.Text("net.rs64.tex-trans-tool.runtime")))),
                        ("data",V.Mapping(Fields(value).ToArray()))));
                }
                else if(value!=null)throw new NotSupportedException("Unknown managed canvas property.");
                yield return (field.Name,V.Mapping(("rid",V.Text(id))));
            }
        }

        V Value(object value,Type type)
        {
            static V F(float n)=>V.Text(n.ToString("R",CultureInfo.InvariantCulture));
            if(value is UnityEngine.Color c)return V.Mapping(("r",F(c.r)),("g",F(c.g)),("b",F(c.b)),("a",F(c.a)));
            if(value is Vector4 v)return V.Mapping(("x",F(v.x)),("y",F(v.y)),("z",F(v.z)),("w",F(v.w)));
            if(value is Vector2 xy)return V.Mapping(("x",F(xy.x)),("y",F(xy.y)));
            if(typeof(Object).IsAssignableFrom(type))
                return value==null?V.Reference(0):V.Reference(references[(Object)value],guid,3);
            if(value is bool flag)return V.Text(flag?"1":"0");
            if(value is string text)return V.Text(text);
            if(value is Enum number)return V.Text(Convert.ToInt32(number).ToString(CultureInfo.InvariantCulture));
            if(value is IFormattable scalar && type.IsPrimitive)return V.Text(scalar.ToString(null,CultureInfo.InvariantCulture));
            if(value is IList list)
                return V.Sequence(list.Cast<object>().Select(item=>Value(item,item.GetType())).ToArray());
            if(value==null)return V.Text("");
            return V.Mapping(Fields(value).ToArray());
        }
    }
}

internal sealed partial class SceneBinding
{
    PrefabImporters importers;
    PrefabImporters Importers=>importers??=new(new TexTransToolPsdImporter(this));

    internal static AssetImportContext ImportCanvas(string path,string guid)
    {
        // The importer creates a hierarchy through the same component API as
        // build passes. Keep that hierarchy separate from every avatar instance.
        var scene=new SceneDocument();
        scene.CreateGameObject("Import");
        var sandbox=new SceneBinding(scene);
        sandbox.RegisterAssetPath(guid,path);
        var ctx=new AssetImportContext(path);
        var old=EditorContext.Active;
        EditorContext.Active=sandbox;
        try { ScriptableObject.CreateInstance<TexTransToolPSDImporter>().Import(ctx); }
        finally { EditorContext.Active=old; }
        return ctx;
    }

    internal void RegisterCanvas(string path,string guid,Dictionary<Object,long> items)
    {
        foreach(var (asset,id) in items)
        {
            asset.Imported=true;
            Object value=asset;
            // Unity deserializes an absent inline channel as an empty object.
            // TTT tests its byte length to select opaque alpha for RGB layers.
            if(asset is PSDImportedRasterImage { RasterImageData: {} raster })
                raster.A ??= new();
            if(asset is PSDImportedRasterMaskImage mask &&
                mask.CanvasDescription is PSDImportedCanvasDescription { BitDepth:8, IsPSB:false } &&
                mask.MaskImageData.MaskImage.Compression!=net.rs64.PSDParser.ChannelImageDataParser.ChannelImageData.CompressionEnum.RLECompressed)
                value=new BufferedPsdMask { name=mask.name,Imported=true,
                    CanvasDescription=mask.CanvasDescription,MaskImageData=mask.MaskImageData };
            assetAliases.Add(guid+":"+id.ToString(Invariant),value);
            if(asset is TTTImportedCanvasDescription)RegisterAssetPath(guid,path,asset);
        }
    }

    // The pinned mask fast path assumes RLE for every 8-bit PSD. Route
    // other compressions through the importer's own channel decoder.
    sealed class BufferedPsdMask : PSDImportedRasterMaskImage
    {
        public override void LoadImage<TTCE>(ITTImportedCanvasSource source,TTCE engine,ITTRenderTexture target)
        {
            var pixels=new byte[checked(CanvasDescription.Width*CanvasDescription.Height*4)];
            base.LoadImage(source,pixels.AsSpan());
            engine.UploadTexture<byte>(target,pixels,CanvasDescription.ImportedImageFormat);
        }
    }
}
