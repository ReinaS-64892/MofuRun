using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Anatawa12.AvatarOptimizer;
using Google.Protobuf.Collections;
using nadena.dev.ndmf.animator;
using UnityEngine;
using Unilacrum;
using Wire=Unilacrum.Wire;
using Object=UnityEngine.Object;
using Kind=Unilacrum.Yaml.Wire.Node.KindOneofCase;

namespace MofuRun;

// Stable node IDs survive hierarchy moves. AnimationClip snapshots and imported
// curves instead address objects by paths, so resolve those paths before any pass.
internal sealed partial class SceneBinding
{
    internal ObjectMapping Mapping;
    readonly Dictionary<string,Renderer> originalRenderers=new();
    readonly Dictionary<string,GameObject> oldPaths=new();
    void CaptureBindings()
    {
        foreach(var go in Objects.Values)
            oldPaths.TryAdd(Utils.RelativePath(Root.transform,go.transform),go);
    }

    internal void TrackShapeRenames(nadena.dev.ndmf.BuildContext context)
    {
        // RenameBlendShape changes the vertex buffers. Record the corresponding
        // property moves at the end of that processor, before subsequent AAO
        // merges and removal of invalid properties. Simultaneous moves allow swaps.
        foreach(var rename in context.GetComponents<RenameBlendShape>())
        {
            var renderer=rename.GetComponent<SkinnedMeshRenderer>();
            var renameMap=rename.nameMap.GetAsMap();
            DestroyTracker.Track(rename,_=>
            {
                var shapes=context.GetMeshInfoFor(renderer).BlendShapes.Select(x=>x.name).ToHashSet();
                var moves=renameMap.Where(kv=>kv.Key!=kv.Value && shapes.Contains(kv.Value))
                    .Select(kv=>(ShapeProperty(kv.Key),ShapeProperty(kv.Value))).ToArray();
                if(moves.Length>0) context.RecordMoveProperties(renderer,moves);
            });
        }
    }

    Dictionary<string,GameObject> virtualObjects;
    internal void BeginObjectRemapping(ObjectPathRemapper paths)
    {
        virtualObjects=Root.GetComponentsInChildren<Transform>(true)
            .ToDictionary(t=>paths.GetVirtualPathForObject(t),t=>t.gameObject);
    }

    // Save the upstream remapper's replacements before NDMF closes the context.
    // This also handles duplicate sibling names, which receive virtual suffixes.
    internal void EndObjectRemapping(ObjectPathRemapper paths)
    {
        foreach(var (path,original) in virtualObjects)
        {
            var target=paths.GetObjectForPath(path);
            if(!target || target==original) continue;
            replacements[original]=target;
            foreach(var group in original.Components.GroupBy(c=>c.GetType()))
                foreach(var (before,after) in group.Zip(target.GetComponents(group.Key)))
                    replacements[before]=after;
        }
        virtualObjects=null;
    }

    internal GameObject OriginalPath(string path) => Replacement(oldPaths.GetValueOrDefault(path)) as GameObject;
    internal GameObject RemapNode(string id) => Replacement(Objects.GetValueOrDefault(id)) as GameObject;
    internal static string ShapeProperty(string name) => "blendShape."+name;
    internal static string MaterialProperty(int index) => $"m_Materials.Array.data[{index}]";

    static bool TrySlot(string property,out int slot)
    {
        const string prefix="m_Materials.Array.data[";
        slot=-1;
        return property.StartsWith(prefix,StringComparison.Ordinal) && property.EndsWith(']') &&
            int.TryParse(property.AsSpan(prefix.Length,property.Length-prefix.Length-1),out slot);
    }

    internal Object Replacement(Object original)
    {
        if(ReferenceEquals(original,null)) return null;
        int remaining=replacements.Count;
        while(replacements.TryGetValue(original,out var next))
        {
            if(remaining--==0) throw new InvalidOperationException("Component replacement cycle");
            original=next;
        }
        if(original is Component source && Mapping!=null &&
            Mapping.MapComponentInstance(source.GetEntityId(),out var mapped)) return mapped;
        return original ? original : null;
    }

    internal (GameObject target,string property) MapRenderer(string id,string property)
    {
        if(!originalRenderers.TryGetValue(id,out var renderer)) return (Objects.GetValueOrDefault(id),property);
        var info=Mapping?.GetComponentMapping(renderer.GetEntityId());
        if(info!=null && info.PropertyMapping.TryGetValue(property,out var result))
        {
            var dest=result.MappedProperty;
            if(dest==PropertyDescriptor.Removed) return default;
            return ((FindEntity(dest.InstanceId.InstanceID) as Component)?.gameObject,dest.Name);
        }
        return ((Replacement(renderer) as Renderer)?.gameObject,property);
    }

    static void Retain<T>(RepeatedField<T> items,Func<T,bool> keep)
    {
        for(int i=items.Count-1;i>=0;i--) if(!keep(items[i])) items.RemoveAt(i);
    }
    internal void RemapBindings()
    {
        foreach(var clip in Scene.Data.Animations.Concat(Scene.Data.AnimationPreviews))
        {
            ConvertTracks(clip);
            Retain(clip.Transforms,t=>
            {
                var target=RemapNode(t.NodeId);
                if(!target)return false;
                t.NodeId=target.Node.Id;
                return true;
            });
            Retain(clip.BlendShapes,t=>
            {
                var (target,property)=MapRenderer(t.NodeId,ShapeProperty(ChannelName(t.ShapeName,t.NameOccurrence)));
                if(!target) return false;
                t.NodeId=target.Node.Id;
                (t.ShapeName,t.NameOccurrence)=OutputChannel(target,property["blendShape.".Length..]);
                return true;
            });
            Retain(clip.Visibility,t=>
            {
                var (target,_)=MapRenderer(t.NodeId,"m_Enabled");
                if(!target) return false;
                t.NodeId=target.Node.Id;
                return true;
            });
            Retain(clip.Properties,t=>
            {
                if(!t.HasMaterialSlot)
                {
                    var node=RemapNode(t.NodeId);
                    if(!node)return false;
                    t.NodeId=node.Node.Id;
                    return true;
                }
                var (target,property)=MapRenderer(t.NodeId,MaterialProperty(t.MaterialSlot));
                if(!target || !TrySlot(property,out int slot)) return false;
                t.NodeId=target.Node.Id;
                t.MaterialSlot=slot;
                return true;
            });
            if(clip.ImportedCurves.Count!=0)
            {
                Retain(clip.ImportedCurves,c=>
                {
                    if(!RemapPath(c.Path,c.Curve?.Name ?? c.HumanCurve,c.ComponentType.EndsWith("Renderer"),
                        out var path,out var property)) return false;
                    c.Path=path;
                    if(c.Curve!=null) c.Curve.Name=property;
                    return true;
                });
                if(clip.ImportedCurves.Count==0) clip.EmptyBindings=true;
            }
            if(clip.Mask!=null) Retain(clip.Mask.Transforms,t=>
            {
                if(!RemapPath(t.Path,"",false,out var path,out _)) return false;
                t.Path=path;
                return true;
            });
        }
        foreach(var node in Scene.Nodes)
        {
            foreach(var component in node.Components) RemapLocal(component.Properties);
            foreach(var snapshot in node.Data.Snapshots)
                foreach(var field in snapshot.Fields) RemapSnapshot(field);
        }
    }

    bool RemapPath(string path,string property,bool renderer,out string newPath,out string newProperty)
    {
        newPath=path;
        newProperty=property;
        if(!oldPaths.TryGetValue(path,out var go)) return true;
        if(renderer || property.StartsWith("blendShape.",StringComparison.Ordinal) || TrySlot(property,out _))
            (go,newProperty)=MapRenderer(go.Node.Id,property);
        else go=Replacement(go) as GameObject;
        if(!go) return false;
        newPath=Utils.RelativePath(Root.transform,go.transform);
        return newPath!=null;
    }

    long LocalFileId(Object obj)
    {
        if(!obj) return 0;
        if(obj is GameObject go) return go.Node.UnityIds()?.GameObject ?? throw new InvalidDataException("Object needs a local ID");
        var component=(Component)obj;
        var node=component.gameObject.Node;
        if(component is Transform) return node.UnityIds()?.Transform ?? throw new InvalidDataException("Transform needs a local ID");
        if(component.Source!=null) return component.Source.FileId;
        if(component is Renderer or MeshFilter)
        {
            if(node.Data.MeshRendererFileId==0)
            {
                node.Data.MeshFilterFileId=Scene.AllocateId();
                node.Data.MeshRendererFileId=Scene.AllocateId();
            }
            // A renderer created by an optimization pass has no input record.
            // A raw descriptor may point to it before player projection.
            var id=component is Renderer ? node.Data.MeshRendererFileId : node.Data.MeshFilterFileId;
            if(Local.TryGetValue(id,out var previous) && previous && previous!=component)
                throw new InvalidDataException("Conflicting renderer file ID");
            Local[id]=component;
            return id;
        }
        throw new InvalidDataException($"No file ID for {component.GetType().Name} on {node.Name}");
    }

    void RemapLocal(ComponentValue value)
    {
        if(value.Kind==Kind.Mapping)
        {
            if(Field(value,"fileID")!=null || Field(value,"$snapshot")!=null)
            {
                if(LocalTarget(value) is not {} original)return;
                var target=Replacement(original);
                if(ReferenceEquals(original,target) &&
                    !(target is Component promoted && dynamicsKeys.ContainsKey(promoted) && Field(value,"fileID")!=null))return;
                var (key,ptr)=value.Entries.First(p=>p.Key.Scalar is "fileID" or "$snapshot");
                if(key.Scalar=="$snapshot" || target is Component c && snapshots.ContainsKey(c))
                {
                    key.Scalar="$snapshot";
                    ptr.Scalar=AssetKey(target);
                }
                else ptr.Scalar=LocalFileId(target).ToString(Invariant);
                return;
            }
            foreach(var (_,child) in value.Entries) RemapLocal(child);
        }
        else if(value.Kind==Kind.Sequence) foreach(var item in value.Items) RemapLocal(item);
    }

    bool RemapSnapshot(Wire.SnapshotField field)
    {
        if(field.ValueCase==Wire.SnapshotField.ValueOneofCase.Reference)
        {
            if(Objects.TryGetValue(field.Reference,out var go))
            {
                if(field.TypeName.Contains("Renderer") && originalRenderers.TryGetValue(field.Reference,out var original))
                    go=(Replacement(original) as Renderer)?.gameObject;
                else go=Replacement(go) as GameObject;
                field.Reference=go ? go.Node.Id : "";
            }
            else if(snapshotTargets.TryGetValue(field.Reference,out var target) && !target)
                field.Reference=Replacement(target) is Component c && snapshots.TryGetValue(c,out var snap) ? snap.Key : "";
        }
        if(field.Children.Count==0) return true;
        var path=field.Children.FirstOrDefault(f=>f.Name=="path");
        var property=field.Children.FirstOrDefault(f=>f.Name=="property");
        if(path?.ValueCase==Wire.SnapshotField.ValueOneofCase.Text && property?.ValueCase==Wire.SnapshotField.ValueOneofCase.Text)
        {
            var target=field.Children.FirstOrDefault(f=>f.Name=="target")?.Children;
            long? type=target?.FirstOrDefault(f=>f.Name=="class")?.SignedValue;
            if(!RemapPath(path.Text,property.Text,type is 23 or 25 or 137,out var mapped,out var prop)) return false;
            path.Text=mapped;
            if(property.Text!=prop)
            {
                property.Text=prop;
                if(target?.FirstOrDefault(f=>f.Name=="attribute") is {} attribute)
                {
                    if(TrySlot(prop,out int slot)) attribute.SignedValue=slot;
                    else if(prop.StartsWith("blendShape.",StringComparison.Ordinal))
                        attribute.SignedValue=Animator.StringToHash(prop["blendShape.".Length..]);
                }
            }
        }
        Retain(field.Children,RemapSnapshot);
        return true;
    }
}
