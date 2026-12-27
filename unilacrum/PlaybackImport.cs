using V=Unilacrum.ComponentValue;

namespace Unilacrum.Prefabs;

// Import the additional animation roots referenced by editor-only build
// components using the same reader and snapshot schema as AvatarPrefab.
internal sealed partial class AvatarPlayback
{
    internal Func<string,string,ObjectSnapshot?>? FallbackClip {get;init;}
    bool PrepareProxy(Id id)
    {
        if(id.Local!=7400000 || files.ContainsKey(id.Guid))return false;
        if(keys.ContainsKey(id))return true;
        string key="AvatarClip."+keys.Count;
        if(FallbackClip?.Invoke(id.Guid,key) is not {} clip)return false;
        keys.Add(id,(key,"AnimationClip"));
        looping[id]=false;
        root.AddSnapshot(clip);
        return true;
    }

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
        foreach(var pointer in references)
        {
            var id=Pointer(pointer);
            if(id.Local==0 || keys.ContainsKey(id) || standalone.ContainsKey(id))continue;
            if(!files.TryGetValue(id.Guid,out var path))
            {
                PrepareMask(id);
                PrepareProxy(id);
                continue;
            }
            if(Path.GetExtension(path).ToLowerInvariant() is not (".controller" or ".overridecontroller" or ".anim" or ".asset" or ".mask"))
                continue;
            try
            {
                if(Path.GetExtension(path).ToLowerInvariant() is ".controller" or ".overridecontroller")
                {
                    ImportController(id);
                    continue;
                }
                var entry=Read(id);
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
        void Rename(Wire.SnapshotField field)
        {
            if(field.ValueCase==Wire.SnapshotField.ValueOneofCase.Reference &&
                names.TryGetValue(field.Reference,out var name))field.Reference=name;
            foreach(var child in field.Children)Rename(child);
        }
        foreach(var asset in root.Snapshots.Values)
        {
            var copy=asset.Data.Clone();
            copy.Key=names[asset.Key];
            foreach(var field in copy.Fields)Rename(field);
            yield return new(copy);
        }
    }
}
