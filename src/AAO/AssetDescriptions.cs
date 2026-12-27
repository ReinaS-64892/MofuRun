using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Anatawa12.AvatarOptimizer;
using UnityEngine;
using Unilacrum;
using Unilacrum.Yaml;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    const string DescriptionScript = "672cf279ebc041f5b87addc7c6c980bb";
    const string SettingsScript = "5b939ba61a614579a09f92f8eec938cd";
    readonly List<string> optimizerSettings=new();
    internal string[] FindOptimizerAssets(string filter)
    {
        if(filter=="t:AssetDescription")return AssetDescriptions.Keys.ToArray();
        if(filter!="t:TraceAndOptimizePlatformSettings")return [];
        _=AssetDescriptions;
        return optimizerSettings.ToArray();
    }

    // Do not register StoredComponent as a globally ignored type. Many
    // unrelated external scripts share this class and only some are safe
    // to ignore. Keep exact MonoScript identities local to this build.
    readonly HashSet<(Guid,long)> meaninglessScripts = new();

    internal void ReadOptimizerSettings(string path)
    {
        const string scriptId="a34c50150bcef4c5483293e67cdcd48d";
        using var stream=File.OpenRead(path);
        var document=UnityYamlFile.Read(stream).Documents.Single();
        var fields=Field(ComponentValue.FromDocument(YamlProtobuf.ToDocument(document)),"MonoBehaviour");
        if(Field(Field(fields,"m_Script"),"guid")?.Scalar!=scriptId || Field(fields,"ignoredComponents") is not {} ignored)
            throw new InvalidDataException("Expected a text AvatarOptimizerSettings.asset with ignoredComponents");
        foreach(var entry in Items(ignored))
        {
            if(Field(entry,"fileID")?.Scalar=="0")continue;
            if(!AddIgnoredScript(entry))throw new InvalidDataException("Invalid ignoredComponents script reference");
        }
    }

    bool AddIgnoredScript(ComponentValue entry)
    {
        if(!Guid.TryParseExact(Field(entry,"guid")?.Scalar,"N",out var guid) || guid==Guid.Empty ||
            Field(entry,"fileID") is not {} id)return false;
        // AAO AssetDescription stores the unsigned GlobalObjectId, whereas
        // a MonoScript PPtr uses the signed representation of the same ID.
        var key=long.TryParse(id.Scalar,Invariant,out var signed)
            ? signed : unchecked((long)ulong.Parse(id.Scalar,Invariant));
        if(key==0)return false;
        meaninglessScripts.Add((guid,key));
        return true;
    }
    Dictionary<string,AssetDescription> descriptions;

    // AAO discovers these even when no component directly links them. Include
    // the defaults from the pinned package, plus any descriptions in --assets.
    internal IReadOnlyDictionary<string,AssetDescription> AssetDescriptions
    {
        get
        {
            if(descriptions!=null)return descriptions;
            descriptions=new(StringComparer.Ordinal);
            void Import(string path,Stream stream)
            {
                foreach(var document in UnityYamlFile.Read(stream).Documents)
                {
                    var root=ComponentValue.FromDocument(YamlProtobuf.ToDocument(document));
                    var fields=Field(root,"MonoBehaviour");
                    string script=Field(Field(fields,"m_Script"),"guid")?.Scalar;
                    if(script==SettingsScript)
                    {
                        var settings=ScriptableObject.CreateInstance<TraceAndOptimizePlatformSettings>();
                        settings.name=Field(fields,"m_Name")?.Scalar??path;
                        settings.Imported=true;
                        Populate(settings,fields);
                        var key=path+":"+document.FileId;
                        RegisterAssetPath(key,(AssetPath(path)??path)+"#"+document.FileId,settings);
                        optimizerSettings.Add(key);
                        continue;
                    }
                    if(script!=DescriptionScript) continue;
                    var asset=ScriptableObject.CreateInstance<AssetDescription>();
                    asset.name=Field(fields,"m_Name")?.Scalar??path;
                    asset.Imported=true;
                    Populate(asset,fields);
                    descriptions.Add(path+":"+document.FileId,asset);
                    foreach(var entry in Items(Field(fields,"meaninglessComponents")))
                        AddIgnoredScript(entry);
                }
            }

            var assembly=typeof(AssetDescription).Assembly;
            foreach(string name in assembly.GetManifestResourceNames().Where(n=>n.EndsWith(".asset",StringComparison.Ordinal)))
            {
                using var stream=assembly.GetManifestResourceStream(name);
                Import(name,stream);
            }
            if(resourceFiles.Count==0)return descriptions;
            var header=new byte[4096];
            var descriptionId=System.Text.Encoding.ASCII.GetBytes(DescriptionScript);
            var settingsId=System.Text.Encoding.ASCII.GetBytes(SettingsScript);
            foreach(var (guid,path) in resourceFiles)
            {
                if(!path.EndsWith(".asset",StringComparison.OrdinalIgnoreCase))continue;
                using var stream=File.OpenRead(path);
                var prefix=header.AsSpan(0,stream.ReadAtLeast(header,header.Length,false));
                if(!prefix.StartsWith("%YAML"u8) || (prefix.IndexOf(descriptionId)<0 && prefix.IndexOf(settingsId)<0))continue;
                stream.Position=0;
                Import(guid,stream);
            }
            return descriptions;
        }
    }

    bool IsMeaningless(SceneComponent source)=>source?.ScriptReference is {} script &&
        Guid.TryParseExact(Field(script,"guid")?.Scalar,"N",out var guid) &&
        long.TryParse(Field(script,"fileID")?.Scalar,Invariant,out var id) &&
        meaninglessScripts.Contains((guid,id));
}
