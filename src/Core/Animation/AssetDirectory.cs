using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.IO.Enumeration;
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
    readonly List<string> otherMetadata=new();
    Lazy<HashSet<string>> otherGuids;

    HashSet<string> ReadOtherGuids()
    {
        var guids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string meta in otherMetadata)
        {
            string line=File.ReadLines(meta).FirstOrDefault(s=>s.StartsWith("guid:",StringComparison.Ordinal));
            if(line!=null)guids.Add(line[5..].Trim());
        }
        return guids;
    }

    // A stale PPtr and a real asset with an unsupported importer both miss
    // resourceFiles. Only the former reads as null in an imported project.
    bool MissingProjectAsset(string guid)
    {
        if(!projectLayout || !Guid.TryParseExact(guid,"N",out _) ||
            guid.StartsWith("0000000000000000",StringComparison.Ordinal) || resourceFiles.ContainsKey(guid))return false;
        return !otherGuids.Value.Contains(guid);
    }
    bool MissingOptionalAsset(ResourceReference link,string slot)
    {
        if(!tolerateMissing || link.IsNull || link.IsLocal || !MissingProjectAsset(link.Guid))return false;
        WarnMissing($"Missing {slot} {link.Guid}:{link.FileId}. Using a null reference for Local Test.");
        return true;
    }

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
            // All inventory workers share this fallback index. Most projects
            // never need to open metadata for unsupported file types.
            otherGuids=new(ReadOtherGuids);
            IndexFolder(Path.Combine(assetRoot,"Assets"));
            string packages=Path.Combine(assetRoot,"Packages");
            if(Directory.Exists(packages))IndexFolder(packages);
        }
        resourceFiles[BuiltinComponents.Avatars]="VRCSDK3A.dll";
        resourceFiles[BuiltinComponents.PhysBones]="VRC.SDK3.Dynamics.PhysBone.dll";
    }
    // Prune before descending so package tests and unimported samples cannot
    // shadow installed assets with the same GUID. Explicit --assets is a raw folder.
    static bool IgnoredProjectDirectory(ReadOnlySpan<char> name)=>name[0]=='.' || name[^1]=='~';

    IEnumerable<string> AssetFiles(string directory,bool metadataOnly=false)
    {
        var options=new EnumerationOptions
        {
            RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false
        };
        return new FileSystemEnumerable<string>(directory,(ref FileSystemEntry entry)=>entry.ToFullPath(),options)
        {
            ShouldRecursePredicate=(ref FileSystemEntry entry)=>!projectLayout || !IgnoredProjectDirectory(entry.FileName),
            ShouldIncludePredicate=(ref FileSystemEntry entry)=>!entry.IsDirectory &&
                (!metadataOnly || entry.FileName.EndsWith(".meta",StringComparison.Ordinal))
        };
    }

    void IndexFolder(string directory)
    {
        if((File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("The asset directory must not be a symbolic link");
        var files=resourceFiles;
        foreach(var meta in AssetFiles(directory))
        {
            if(meta.EndsWith(".resS",StringComparison.OrdinalIgnoreCase) || meta.EndsWith(".resource",StringComparison.OrdinalIgnoreCase))
                assetStreams.Add(meta);
            if(!meta.EndsWith(".meta",StringComparison.Ordinal))continue;
            var path=meta[..^5];
            if(!ImagePath(path) && !Importers.Supports(path) && Path.GetExtension(path).ToLowerInvariant() is not (".prefab" or ".fbx" or ".obj" or ".wav" or ".mp3" or ".ogg" or ".shader" or ".mat" or ".controller" or ".overridecontroller" or ".anim" or ".mask" or ".rendertexture" or ".asset"))
            {
                if(projectLayout)otherMetadata.Add(meta);
                continue;
            }
            if(!File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            {
                if(projectLayout)otherMetadata.Add(meta);
                continue;
            }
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

    // MA asks AssetDatabase for this SDK resource when a descriptor has
    // no parameter asset. It can be reachable without a serialized PPtr.
    const string DefaultExpressionParameters="03a6d797deb62f0429471c4e17ea99a7";

    void LoadPlaybackDirectory(string directory)
    {
        var files=resourceFiles;
        const string missingPrefix="MofuRun.MissingMotion.";
        if(Root.Node.Snapshots.Keys.Any(key=>key.StartsWith(missingPrefix,StringComparison.Ordinal)))
            AnimationIndex.OpaqueController=true;
        var missing=new HashSet<UnresolvedMotion>();
        void MissingMotion(UnresolvedMotion motion)
        {
            // A fully read controller with one null clip does not make its
            // other states opaque. Keep type mismatches conservative.
            if(motion.Reason==MotionReferenceError.MissingAsset && motion.ReferenceType is 2 or 3)
                AnimationIndex.MissingProjectClip=true;
            else AnimationIndex.OpaqueController=true;
            missing.Add(motion);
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
                if(files.TryGetValue(pointer["guid"].Scalar,out var file) && IsModel(file) &&
                    (!motions || file.EndsWith(".obj",StringComparison.OrdinalIgnoreCase)))continue;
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
        {
            roots=roots.Concat(DefaultControllers.Guids.Where(files.ContainsKey)
                .Select(guid=>V.Reference(9100000,guid,2)));
            if(files.ContainsKey(DefaultExpressionParameters))
                roots=roots.Append(V.Reference(11400000,DefaultExpressionParameters,2));
        }
        var assets=projectLayout?Path.Combine(assetRoot,"Assets"):assetRoot??"";
        var loader=new AvatarPlayback(assets,files,Resolve,Image,MaterialId)
            {
                YamlCache=ImportCache.Yaml,Workers=ImportWorkers.Count,
                ExtraBehaviours=extraBehaviours,FallbackMask=GestureMask,FallbackClip=ProxySnapshot,
                ModelSource=guid=>(LoadModel(guid).Scene,ModelIdentities(files[guid])),
                MissingMotionAsset=tolerateMissing?MissingProjectAsset:null,
                MissingPoseAsset=tolerateMissing?ptr=>MissingOptionalAsset(new ResourceReference(ptr),"additive reference pose"):null,
                WarnInvalidTangent=tolerateMissing?WarnMissing:null,
                WarnMissingBehaviour=tolerateMissing?WarnMissing:null,
                MissingScriptAsset=tolerateMissing?(type,ptr)=>
                {
                    var link=new ResourceReference(ptr);
                    if(!link.IsLocal)return MissingOptionalAsset(link,type);
                    WarnMissing($"Missing {type} subasset {link.FileId}. Using a null reference for Local Test.");
                    return true;
                }:null,
                ResolveScript=BuiltinComponents.SdkScript,MissingMotion=projectLayout?MissingMotion:null
            };
        foreach(var asset in loader.ImportBuildAssets(roots))
            if(!Root.Node.Snapshots.ContainsKey(asset.Key))
            {
                Root.Node.AddSnapshot(asset);
                playbackInputs.Add(asset.Key);
            }
        if(AnimationIndex.MissingProjectClip && !AnimationIndex.OpaqueController &&
            HasUnindexedMotion(missing.Select(m=>m.AssetGuid).ToHashSet(StringComparer.OrdinalIgnoreCase)))
            AnimationIndex.OpaqueController=true;
        foreach(var owners in missing.GroupBy(m=>(m.AssetGuid,m.FileId,m.Reason)))
        {
            var (asset,clip,error)=owners.Key;
            string key=FormattableString.Invariant($"{missingPrefix}{asset}:{clip}");
            if(Root.Node.Snapshots.ContainsKey(key))continue;
            var reason=error==MotionReferenceError.ReferenceTypeMismatch?
                $"reference type does not match {Path.GetExtension(files[asset])}":"GUID not found in Assets or Packages";
            var types=string.Join(", ",owners.Select(o=>o.ReferenceType?.ToString(Invariant)??"unspecified").Distinct().Order());
            Console.Error.WriteLine($"[MofuRun] Missing AnimationClip {asset}:{clip}. PPtr type {types}, {reason}. " +
                $"Keeping {owners.Count()} empty motion binding(s) in {owners.Select(o=>o.OwnerGuid).Distinct().Count()} asset(s).");
            static SnapshotField Source(UnresolvedMotion motion)
            {
                var fields=new List<SnapshotField>
                {
                    PlaybackFields.S("owner",motion.OwnerGuid),PlaybackFields.S("state",motion.OwnerId.ToString(Invariant))
                };
                if(motion.ReferenceType is int type)fields.Add(PlaybackFields.I("type",type));
                return PlaybackFields.Row("Source",fields.ToArray());
            }
            Root.Node.AddSnapshot(new ObjectSnapshot(key,"MissingMotion",[
                PlaybackFields.S("asset",asset),PlaybackFields.S("fileID",clip.ToString(Invariant)),
                PlaybackFields.S("reason",error.ToString()),
                PlaybackFields.Vec("sources","Source",owners.Select(Source)) ]));
        }
    }

    // The fast index intentionally filters extensions. A GUID owned by
    // another importer is unresolved, not an absent clip. Only pay for the
    // second scan on projects reporting missing clip references.
    bool HasUnindexedMotion(HashSet<string> missing)
    {
        foreach(var folder in new[]{"Assets","Packages"})
        {
            string path=Path.Combine(assetRoot,folder);
            if(!Directory.Exists(path))continue;
            foreach(var meta in AssetFiles(path,metadataOnly:true))
            {
                var line=File.ReadLines(meta).FirstOrDefault(s=>s.StartsWith("guid:",StringComparison.Ordinal));
                if(line!=null && missing.Contains(line[5..].Trim()))return true;
            }
        }
        return false;
    }
}
