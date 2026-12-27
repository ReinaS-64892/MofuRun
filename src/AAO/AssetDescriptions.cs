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

    readonly HashSet<(string,long)> meaninglessScripts = new();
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
                    // Unloaded third party scripts share one placeholder CLR
                    // type. Apply the description only to the declared script.
                    foreach(var entry in Items(Field(fields,"meaninglessComponents")))
                        if(Field(entry,"guid") is {} guid && Field(entry,"fileID") is {} id)
                            meaninglessScripts.Add((guid.Scalar,long.TryParse(id.Scalar,Invariant,out var signed)
                                ? signed : unchecked((long)ulong.Parse(id.Scalar,Invariant))));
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
        Field(script,"guid") is {} guid && Field(script,"fileID") is {} id &&
        meaninglessScripts.Contains((guid.Scalar,long.Parse(id.Scalar,Invariant)));
}
