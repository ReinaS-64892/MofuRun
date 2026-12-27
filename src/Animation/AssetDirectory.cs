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
    string assetRoot;
    readonly HashSet<string> geometryStreams=new(StringComparer.Ordinal);
    // The directory is an explicit CLI input. Only read YAML for reachable
    // assets. Script identities use metadata alone, no DLLs are ever opened.
    void IndexAssetDirectory(string directory)
    {
        assetRoot=directory=Path.GetFullPath(directory);
        if((File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("The asset directory must not be a symbolic link");
        var options=new EnumerationOptions
        {
            RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false
        };
        var files=resourceFiles;
        foreach(var meta in Directory.EnumerateFiles(directory,"*",options))
        {
            if(meta.EndsWith(".resS",StringComparison.OrdinalIgnoreCase) || meta.EndsWith(".resource",StringComparison.OrdinalIgnoreCase))
                geometryStreams.Add(meta);
            if(!meta.EndsWith(".meta",StringComparison.Ordinal))continue;
            var path=meta[..^5];
            if(!ImagePath(path) && Path.GetExtension(path).ToLowerInvariant() is not (".prefab" or ".fbx" or ".wav" or ".shader" or ".mat" or ".controller" or ".overridecontroller" or ".anim" or ".mask" or ".asset"))continue;
            if(!File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
            var line=File.ReadLines(meta).FirstOrDefault(s=>s.StartsWith("guid:",StringComparison.Ordinal));
            if(line==null)continue;
            var guid=line[5..].Trim();
            if(!Guid.TryParseExact(guid,"N",out _))throw new InvalidDataException("Invalid GUID in "+meta);
            if(!files.TryAdd(guid,path))throw new InvalidDataException("Duplicate asset GUID "+guid);
            if(ImagePath(path))imageGuids.Add(path,guid);
            RegisterAssetPath(guid,path);
        }
        files[ScriptCatalog.Avatars]="VRCSDK3A.dll";
        files[ScriptCatalog.PhysBones]="VRC.SDK3.Dynamics.PhysBone.dll";
    }

    void LoadPlaybackDirectory(string directory)
    {
        var files=resourceFiles;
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
        string Image(V pointer) => ((UnityEngine.Texture2D)ResolveRenderingAsset(
            typeof(UnityEngine.Texture2D),new ResourceReference(pointer))).Id;
        string MaterialId(V pointer) => ((UnityEngine.Material)ResolveRenderingAsset(
            typeof(UnityEngine.Material),new ResourceReference(pointer))).Id;
        var roots=Objects.Values.SelectMany(o=>o.Components).Where(c=>c.Source!=null && c is not StoredComponent)
            .SelectMany(c=>References(c.Source.Properties));
        // Raw descriptors can refer to an SDK gesture mask or proxy even without
        // an asset directory. This path does not scan the working directory.
        if(directory==null)roots=roots.Where(p=>Field(p,"fileID")?.Scalar is "31900000" or "7400000");
        else if(Build.DefaultsToVRChat(Root) || Root.Node.Snapshots.ContainsKey("AvatarDescriptor") ||
            Root.Node.Snapshots.TryGetValue("AvatarPlayback",out var legacy) && legacy.Fields.Any(f=>f.Name=="baseAnimationLayers"))
            roots=roots.Concat(DefaultControllers.Guids.Where(files.ContainsKey)
                .Select(guid=>V.Reference(9100000,guid,2)));
        var loader=new AvatarPlayback(directory==null?"":Path.GetFullPath(directory),files,Resolve,Image,MaterialId)
            {
                ExtraBehaviours=extraBehaviours,FallbackMask=GestureMask,FallbackClip=ProxySnapshot,ModelClip=LoadModelClip,
                ResolveScript=ScriptCatalog.SdkScript
            };
        foreach(var asset in loader.ImportBuildAssets(roots))
            if(!Root.Node.Snapshots.ContainsKey(asset.Key))
            {
                Root.Node.AddSnapshot(asset);
                playbackInputs.Add(asset.Key);
            }
    }
}
