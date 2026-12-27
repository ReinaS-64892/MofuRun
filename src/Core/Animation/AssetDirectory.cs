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
    readonly HashSet<string> assetStreams=new(StringComparer.Ordinal);
    // The directory is an explicit CLI input. Only read YAML for reachable
    // assets. Script identities use metadata alone, no DLLs are ever opened.
    bool projectLayout;
    string LogicalAssetPath(string path) => (projectLayout ? "" : "Assets/") + Path.GetRelativePath(assetRoot,path);
    void IndexAssetDirectory(string directory,bool project)
    {
        assetRoot=Path.GetFullPath(directory);
        projectLayout=project;
        if(!project)IndexFolder(assetRoot);
        else
        {
            if((File.GetAttributes(assetRoot)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("The project directory must not be a symbolic link");
            IndexFolder(Path.Combine(assetRoot,"Assets"));
            string packages=Path.Combine(assetRoot,"Packages");
            if(Directory.Exists(packages))IndexFolder(packages);
        }
        resourceFiles[BuiltinComponents.Avatars]="VRCSDK3A.dll";
        resourceFiles[BuiltinComponents.PhysBones]="VRC.SDK3.Dynamics.PhysBone.dll";
    }
    void IndexFolder(string directory)
    {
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
                assetStreams.Add(meta);
            if(!meta.EndsWith(".meta",StringComparison.Ordinal))continue;
            var path=meta[..^5];
            if(!ImagePath(path) && !Importers.Supports(path) && Path.GetExtension(path).ToLowerInvariant() is not (".prefab" or ".fbx" or ".wav" or ".shader" or ".mat" or ".controller" or ".overridecontroller" or ".anim" or ".mask" or ".rendertexture" or ".asset"))continue;
            if(!File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
            var line=File.ReadLines(meta).FirstOrDefault(s=>s.StartsWith("guid:",StringComparison.Ordinal));
            if(line==null)continue;
            var guid=line[5..].Trim();
            if(!Guid.TryParseExact(guid,"N",out _))throw new InvalidDataException("Invalid GUID in "+meta);
            if(!files.TryAdd(guid,path))throw new InvalidDataException("Duplicate asset GUID "+guid);
            if(ImagePath(path))imageGuids.Add(path,guid);
            RegisterAssetPath(guid,path);
        }
    }

    byte[] ReadAssetStream(string file,V info,int size,string kind)
    {
        long offset=long.Parse(info["offset"].Scalar,Invariant);
        var path=info["path"].Scalar.Replace('\\','/');
        if(size<0 || offset<0 || assetRoot==null || Path.IsPathRooted(path))
            throw new InvalidDataException($"Invalid {kind} stream location");
        // Only sidecars indexed below --assets can supply binary data. An archive
        // path denotes its extracted relative path, never a live archive.
        string target;
        if(path.StartsWith("archive:/",StringComparison.Ordinal))
            target=Path.GetFullPath(path["archive:/".Length..],assetRoot);
        else
        {
            target=Path.GetFullPath(path,Path.GetDirectoryName(Path.GetFullPath(file)));
            if(!assetStreams.Contains(target))target=Path.GetFullPath(path,assetRoot);
        }
        if(!assetStreams.Contains(target))throw new InvalidDataException($"Missing {kind} stream "+path);
        using var stream=File.OpenRead(target);
        if(offset>stream.Length-size)throw new InvalidDataException($"Truncated {kind} stream "+path);
        stream.Position=offset;
        var bytes=new byte[size];
        stream.ReadExactly(bytes);
        return bytes;
    }

    void LoadPlaybackDirectory(string directory)
    {
        var files=resourceFiles;
        const string missingPrefix="MofuRun.MissingMotion.";
        if(Root.Node.Snapshots.Keys.Any(key=>key.StartsWith(missingPrefix,StringComparison.Ordinal)))
            AnimationIndex.OpaqueController=true;
        var missing=new Dictionary<(string asset,long clip),HashSet<(string owner,long state)>>();
        void MissingMotion(string owner,long state,string asset,long clip)
        {
            AnimationIndex.OpaqueController=true;
            if(!missing.TryGetValue((asset,clip),out var owners))missing.Add((asset,clip),owners=new());
            owners.Add((owner,state));
        }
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
        string Image(V pointer) => MenuIcon(pointer)?.Id??"";
        string MaterialId(V pointer) => ((UnityEngine.Material)ResolveRenderingAsset(
            typeof(UnityEngine.Material),new ResourceReference(pointer))).Id;
        IEnumerable<V> PlaybackReferences(UnityEngine.Component component)
        {
            // A generated FBX fileID has no class prefix. Only probe model
            // clips from components that can bind standalone motions. A
            // controller's own motion links are visited by AvatarPlayback.
            bool motions=component is UnityEngine.Animation or nadena.dev.modular_avatar.core.ModularAvatarMergeBlendTree;
            foreach(var pointer in References(component.Source.Properties))
            {
                if(!motions && files.TryGetValue(pointer["guid"].Scalar,out var file) &&
                    file.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase))continue;
                yield return pointer;
            }
        }
        var roots=Objects.Values.SelectMany(o=>o.Components).Where(c=>c.Source!=null && c is not StoredComponent)
            .SelectMany(PlaybackReferences);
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
                ResolveScript=BuiltinComponents.SdkScript,MissingMotion=projectLayout?MissingMotion:null
            };
        foreach(var asset in loader.ImportBuildAssets(roots))
            if(!Root.Node.Snapshots.ContainsKey(asset.Key))
            {
                Root.Node.AddSnapshot(asset);
                playbackInputs.Add(asset.Key);
            }
        foreach(var ((asset,clip),owners) in missing)
        {
            string key=FormattableString.Invariant($"{missingPrefix}{asset}:{clip}");
            if(Root.Node.Snapshots.ContainsKey(key))continue;
            Console.Error.WriteLine($"[MofuRun] Missing AnimationClip {asset}:{clip}. Keeping {owners.Count} empty motion binding(s).");
            Root.Node.AddSnapshot(new ObjectSnapshot(key,"MissingMotion",[
                PlaybackFields.S("asset",asset),PlaybackFields.S("fileID",clip.ToString(Invariant)),
                PlaybackFields.Vec("sources","Source",owners.Select(o=>PlaybackFields.Row("Source",
                    PlaybackFields.S("owner",o.owner),PlaybackFields.S("state",o.state.ToString(Invariant))))) ]));
        }
    }
}
