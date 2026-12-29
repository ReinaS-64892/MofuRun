using V=Unilacrum.ComponentValue;

namespace Unilacrum.Prefabs;

// Import the additional animation roots referenced by editor-only build
// components using the same reader and snapshot schema as AvatarPrefab.
internal sealed partial class AvatarPlayback
{
    internal Func<string,string,ObjectSnapshot?>? FallbackMask {get;init;}
    void PrepareMask(Id id)
    {
        if(id.Local!=31900000 || keys.ContainsKey(id) || files.ContainsKey(id.Guid))return;
        string key="AvatarMask."+keys.Count;
        if(FallbackMask?.Invoke(id.Guid,key) is not {} mask)return;
        keys.Add(id,(key,"AvatarMask"));
        root.AddSnapshot(mask);
    }

    internal IEnumerable<ObjectSnapshot> ImportBuildAssets(IEnumerable<V> references)
    {
        var staging=new SceneDocument();
        root=staging.CreateGameObject("Assets");
        var standalone=new Dictionary<Id,(string Key,string Type)>();
        foreach(var pointer in Prefetch(references,p=>Pointer(p)))
        {
            var id=Pointer(pointer);
            if(id.Local==0 || keys.ContainsKey(id) || standalone.ContainsKey(id))continue;
            if(!files.TryGetValue(id.Guid,out var path))
            {
                PrepareMask(id);
                PrepareExternalClip(id);
                continue;
            }
            if(Path.GetExtension(path).Equals(".fbx",StringComparison.OrdinalIgnoreCase))
            {
                // Root pointers include meshes, materials and rigs as well as standalone clips.
                PrepareExternalClip(id,required:false);
                continue;
            }
            if(Path.GetExtension(path).ToLowerInvariant() is not (".controller" or ".overridecontroller" or ".anim" or ".asset" or ".mask"))
                continue;
            // A .asset reference can denote geometry or an Avatar. The
            // playback reader accepts YAML only, so let the model loader
            // handle standalone serialized files with embedded type trees.
            if(Path.GetExtension(path).Equals(".asset",StringComparison.OrdinalIgnoreCase))
            {
                using var file=File.OpenRead(path);
                var header=new byte[12];
                if(file.ReadAtLeast(header,header.Length,false)==header.Length &&
                    System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(8))==22)continue;
            }
            try
            {
                if(Path.GetExtension(path).ToLowerInvariant() is ".controller" or ".overridecontroller")
                {
                    ImportController(id);
                    continue;
                }
                var entry=ReadMotion(id);
                if(entry==null)continue;
                if(entry.Type is "AnimationClip" or "BlendTree")Prepare(entry);
                string? type=entry.Type=="MonoBehaviour"?Script(Field(entry.Fields,"m_Script")):entry.Type;
                if(type=="BlendTree")
                {
                    string key="BlendTree."+standalone.Count;
                    standalone.Add(id,(key,type));
                    root.AddSnapshot(new(key,type,[EditorMotions(id,Motions(id,[],out _))]));
                }
                else if(type is "AnimationClip" or "AnimatorController" or "AvatarMask" or "VRCExpressionsMenu" or "VRCExpressionParameters")
                    Asset(id,type,entry);
            }
            catch(Exception error) when(error is InvalidDataException or NotSupportedException or IOException)
            {
                throw new InvalidDataException($"Reading {path} ({id.Local}): {error.Message}",error);
            }
        }
        // The original package may already own numeric keys. Use a stable
        // identity for every new asset and all links in the imported graph.
        var names=keys.Concat(standalone).ToDictionary(pair=>pair.Value.Key,pair=>
            pair.Value.Key.Split('.')[0]+"."+pair.Key.Guid+":"+pair.Key.Local);
        // The staging scene is private to this import. Reuse immutable
        // fields and rebuild only paths to references whose keys changed.
        SnapshotField Rename(SnapshotField field)
        {
            if(field.IsReference && names.TryGetValue(field.GetValue<string>(),out var name))
                return SnapshotField.Reference(field.Name,field.TypeName,name);
            SnapshotField[]? changed=null;
            for(int i=0;i<field.Children.Count;i++)
            {
                var child=field.Children[i];
                var renamed=Rename(child);
                if(ReferenceEquals(child,renamed))continue;
                changed??=field.Children.ToArray();
                changed[i]=renamed;
            }
            return changed==null?field:SnapshotField.Group(field.Name,field.TypeName,changed,field.ElementType);
        }
        foreach(var asset in root.Snapshots.Values)
            yield return new(names[asset.Key],asset.TypeName,asset.Fields.Select(Rename),
                asset.TypeNamespace,asset.AssemblyName,asset.MonoScriptAssemblyName);
    }
}
