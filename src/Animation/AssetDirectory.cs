using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Unilacrum;
using Unilacrum.Prefabs;
using V=Unilacrum.ComponentValue;
using Kind=Unilacrum.Yaml.Wire.Node.KindOneofCase;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // The directory is an explicit CLI input. Only read YAML for reachable
    // assets. Script identities use metadata alone, no DLLs are ever opened.
    void LoadPlaybackDirectory(string directory)
    {
        directory=Path.GetFullPath(directory);
        if((File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("The asset directory must not be a symbolic link");
        var options=new EnumerationOptions
        {
            RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false
        };
        var files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var meta in Directory.EnumerateFiles(directory,"*.meta",options))
        {
            var path=meta[..^5];
            if(Path.GetExtension(path).ToLowerInvariant() is not (".controller" or ".overridecontroller" or ".anim" or ".mask" or ".asset"))continue;
            if(!File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
            var line=File.ReadLines(meta).FirstOrDefault(s=>s.StartsWith("guid:",StringComparison.Ordinal));
            if(line==null)continue;
            var guid=line[5..].Trim();
            if(!Guid.TryParseExact(guid,"N",out _))throw new InvalidDataException("Invalid GUID in "+meta);
            if(!files.TryAdd(guid,path))throw new InvalidDataException("Duplicate asset GUID "+guid);
        }
        files[ScriptCatalog.Avatars]="VRCSDK3A.dll";
        files[ScriptCatalog.PhysBones]="VRC.SDK3.Dynamics.PhysBone.dll";
        static IEnumerable<V> References(V value)
        {
            if(value.Kind==Kind.Mapping)
            {
                if(Field(value,"fileID")!=null)
                {
                    if(Field(value,"guid")!=null)yield return value;
                    yield break;
                }
                foreach(var (k,child) in value.Entries)
                    if(k.Scalar!="m_Script")foreach(var link in References(child))yield return link;
            }
            if(value.Kind==Kind.Sequence)
                foreach(var child in value.Items)foreach(var link in References(child))yield return link;
        }
        string Resolve(string guid)=>files.TryGetValue(guid,out var path) ? path :
            throw new InvalidDataException("Missing playback dependency "+guid);
        string Resource(V pointer)
        {
            string guid=pointer["guid"].Scalar;
            foreach(var id in new[]{guid+":"+pointer["fileID"].Scalar,guid+"-"+pointer["fileID"].Scalar,guid})
                if(Scene.Textures.ContainsKey(id) || Scene.Materials.ContainsKey(id))return id;
            throw new InvalidDataException("Missing embedded texture or material "+guid);
        }
        var roots=Objects.Values.SelectMany(o=>o.Components).Where(c=>c.Source!=null && c is not StoredComponent)
            .SelectMany(c=>References(c.Source.Properties));
        var loader=new AvatarPlayback(directory,files,Resolve,Resource,Resource);
        foreach(var asset in loader.ImportBuildAssets(roots))
            if(!Root.Node.Snapshots.ContainsKey(asset.Key))
            {
                Root.Node.AddSnapshot(asset);
                playbackInputs.Add(asset.Key);
            }
    }
}
