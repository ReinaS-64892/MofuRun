using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Unilacrum;
using Object=UnityEngine.Object;
using Kind=Unilacrum.Yaml.Wire.Node.KindOneofCase;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // A controller consumed by Merge Animator can disappear entirely. Keep
    // unrelated library assets as well as any dependencies they still use.
    readonly HashSet<string> playbackInputs=new(StringComparer.Ordinal);
    internal bool IsPlaybackInput(string key)=>playbackInputs.Contains(key);

    void CapturePlaybackInputs()
    {
        if(playbackAssets.Count==0)return;
        var roots=Root.GetComponentsInChildren<Component>(true)
            .Where(c=>c is Animator or Animation or AudioSource or VRC.SDKBase.VRCStation or VRC.SDK3.Avatars.Components.VRCAvatarDescriptor or nadena.dev.modular_avatar.core.AvatarTagComponent)
            .SelectMany(AssetGraph.References).Select(l=>l.Read()).OfType<Object>().Where(o=>o.Origin!=null)
            .Select(o=>o.Origin.Key);
        Follow(roots,playbackInputs);
    }

    static IEnumerable<string> Links(IEnumerable<SnapshotField> fields)
    {
        foreach(var field in fields)
        {
            if(field.IsReference)yield return field.GetValue<string>();
            foreach(var key in Links(field.Children))yield return key;
        }
    }

    void Follow(IEnumerable<string> roots,HashSet<string> visited)
    {
        var queue=new Queue<string>(roots);
        while(queue.TryDequeue(out var key))
        {
            if(visited==playbackInputs)
            {
                if(Scene.Textures.ContainsKey(key))inputTextures.Add(key);
                if(Scene.Materials.ContainsKey(key))inputMaterials.Add(key);
            }
            if(!Root.Node.Snapshots.TryGetValue(key,out var snapshot) || !visited.Add(key)) continue;
            foreach(var child in Links(snapshot.Fields)) queue.Enqueue(child);
        }
    }

    void PrunePlaybackInputs()
    {
        IEnumerable<string> RawReferences(ComponentValue value)
        {
            if(value.Kind==Kind.Mapping)
            {
                if(Field(value,"$snapshot") is {} key)yield return key.Scalar;
                else if(Field(value,"guid") is {} guid && Field(value,"fileID") is {} file &&
                    assetAliases.TryGetValue(guid.Scalar+":"+file.Scalar,out var asset) && asset.Origin!=null)
                    yield return asset.Origin.Key;
                else foreach(var (_,child) in value.Entries)
                    foreach(var id in RawReferences(child))yield return id;
            }
            else if(value.Kind==Kind.Sequence)foreach(var child in value.Items)
                foreach(var id in RawReferences(child))yield return id;
        }
        var live=new HashSet<string>();
        var roots=Root.Node.Snapshots.Keys.Where(k=>!IsPlaybackInput(k))
            .Concat(Scene.Nodes.SelectMany(n=>n.Components).SelectMany(c=>RawReferences(c.Properties)))
            .Concat(Scene.Nodes.Where(n=>n!=Root.Node).SelectMany(n=>n.Snapshots.Values).SelectMany(s=>Links(s.Fields)));
        Follow(roots,live);
        foreach(var key in playbackInputs)
            if(!live.Contains(key) && playbackAssets.ContainsKey(key) && Root.Node.Snapshots.TryGetValue(key,out var snapshot))
                Root.Node.RemoveSnapshot(snapshot);
    }
}
