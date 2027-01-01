using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Unilacrum;
using Unilacrum.Importers;
using Unilacrum.Prefabs;
using V=Unilacrum.ComponentValue;
using Wire=Unilacrum.Wire;
using Kind=Unilacrum.Yaml.Wire.Node.KindOneofCase;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    static string NodeId(long go,long transform)=>FormattableString.Invariant($"unity:{go}:{transform}");
    readonly Dictionary<string,SceneDocument> templates=new(StringComparer.OrdinalIgnoreCase);
    // Only the root instance establishes variant ancestry. Nested instances
    // of the same prefab must never become candidates for a cross-GUID removal.
    readonly Dictionary<string,(string Guid,long Instance)> variantBases=new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> resolving=new(StringComparer.OrdinalIgnoreCase);

    // A missing parent can leave additional roots in the preview. Only the
    // original prefab root participates in variant ancestry and reparenting.
    readonly Dictionary<string,string> primaryRoots=new(StringComparer.OrdinalIgnoreCase);
    SceneNode PrefabRoot(SceneDocument template,string guid)=>primaryRoots.TryGetValue(guid,out var id)
        ? template.Roots.Single(n=>n.Id==id) : template.Roots.Single();

    SceneDocument ResolvePrefab(string guid)
    {
        if(templates.TryGetValue(guid,out var cached))
        {
            // Reuse across inventory entries must not hide an over-deep chain.
            if(inventoryDepths!=null && resolving.Count+inventoryDepths[guid]>128)
                throw new InvalidDataException("Circular or excessively deep prefab dependency "+guid);
            return cached;
        }
        SceneDocument Remember(SceneDocument template,SceneDocument source=null)
        {
            if(inventoryDepths!=null)
            {
                int depth=1;
                if(source!=null)
                    foreach(var instance in source.PrefabInstances)
                        depth=Math.Max(depth,1+inventoryDepths.GetValueOrDefault(instance.SourceGuid));
                templateBytes+=template.Data.CalculateSize();
                inventoryDepths[guid]=depth;
            }
            return templates[guid]=template;
        }
        if(resolving.Count>=128 || !resolving.Add(guid))
            throw new InvalidDataException("Circular or excessively deep prefab dependency "+guid);
        try
        {
            if(!resourceFiles.TryGetValue(guid,out var file))
                throw new InvalidDataException("Missing prefab dependency "+guid);
            if(IsModel(file))
                return Remember(inventoryModels?.Get(this,guid)??LoadModel(guid).Template);
            if(Importers.Supports(file))
            {
                // A PSD switched back to TextureImporter has no GameObject
                // hierarchy. Preserve its normal texture references.
                if(tolerateMissing && PsdComposite.Matches(file) && TexTransToolPsdImporter.IsTexture(file))
                    return Remember(new SceneDocument());
                // The PSD importer uses shared editor state. Keep its callbacks
                // serialized even when unrelated inventory files run concurrently.
                if(inventoryModels!=null)
                    lock(inventoryModels)return Remember(Importers.Import(file,guid));
                return Remember(Importers.Import(file,guid));
            }
            if(!file.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("No registered prefab importer for "+Path.GetExtension(file));
            var doc=pendingPrefabs.Remove(file,out var prepared)?prepared():ReadYamlPrefab(file);
            var expanded=ExpandPrefabs(doc);
            var parents=doc.PrefabInstances.Where(i=>i.ParentFileId==0 &&
                templates.TryGetValue(i.SourceGuid,out var source) && source.Roots.Any()).ToArray();
            // A projected GameObject may need a replacement ID. Its Transform stays stable.
            long InheritedTransform(ScenePrefabInstance parent)
            {
                var root=PrefabRoot(templates[parent.SourceGuid],parent.SourceGuid);
                return ImportedObjectIds.Instance(root.UnityIds().Value.Transform,parent.FileId);
            }
            if(tolerateMissing && expanded.Roots.Skip(1).Any())
            {
                var authored=doc.Roots.Select(n=>n.UnityIds().Value.Transform).Concat(parents.Select(InheritedTransform)).ToHashSet();
                var candidates=expanded.Roots.Where(n=>authored.Contains(n.UnityIds().Value.Transform)).ToArray();
                if(candidates.Length!=1)throw new InvalidDataException("Ambiguous prefab root after expansion.");
                primaryRoots[guid]=candidates[0].Id;
            }
            foreach(var parent in parents)
                if(PrefabRoot(expanded,guid).UnityIds().Value.Transform==InheritedTransform(parent))
                    variantBases[guid]=(parent.SourceGuid,parent.FileId);
            return Remember(expanded,doc);
        }
        finally {resolving.Remove(guid);}
    }

    // Work on Unilacrum nodes, keeping any embedded data in the outer
    // document intact. Each dependency gets its own local file ID space.
    SceneDocument ExpandPrefabs(SceneDocument source)
    {
        if(source.PrefabInstances.Count==0)return source;
        PreparePrefabs(source);
        var data=source.Data.Clone();
        data.PrefabInstances.Clear();
        var aliases=new Dictionary<long,long>();
        var order=new Dictionary<long,int>();
        var addedChildren=new List<(long child,long parent,int index)>();
        // Saved objects take precedence over IDs generated during expansion.
        var gameObjects=new HashSet<long>();
        foreach(var node in source.Nodes)
            if(node.UnityIds() is {} identity)gameObjects.Add(identity.GameObject);
        foreach(var instance in source.PrefabInstances)
        {
            try
            {
                var template=tolerateMissing && MissingProjectAsset(instance.SourceGuid) ? null : ResolvePrefab(instance.SourceGuid);
                if(tolerateMissing && (template==null || !template.Roots.Any()))
                {
                    WarnMissing($"Missing prefab dependency {instance.SourceGuid}. Skipping instance {instance.FileId}.");
                    foreach(var doc in instance.Stripped)aliases.Add(doc.FileId,0);
                    foreach(var component in instance.ComponentDocuments)aliases.Add(component.FileId,0);
                    continue;
                }
                InstantiatePrefab(template,instance,data,aliases,order,addedChildren,gameObjects);
            }
            catch(Exception error)
            {
                throw new InvalidDataException($"Prefab {instance.SourceGuid}:{instance.FileId}: {error.Message}",error);
            }
        }

        // Added children can be stripped transforms of instances expanded later.
        // Resolve their IDs only after collecting all aliases. For append entries
        // the modification list, not the order of prefab documents, orders siblings.
        var parents=new Dictionary<long,long>();
        var appended=new Dictionary<long,int>();
        foreach(var (child,parent,index) in addedChildren)
        {
            long id=aliases.GetValueOrDefault(child,child);
            parents[id]=parent;
            if(index<0)appended[id]=appended.Count;
            else order[id]=index;
        }

        var result=new SceneDocument(source.Manifest,data);
        var nodes=result.Nodes.Where(n=>n.UnityIds()!=null).ToDictionary(n=>n.UnityIds().Value.Transform);
        foreach(var node in result.Nodes)
        {
            foreach(var component in node.Components)RemapPointers(component.Properties,aliases);
            long parent=node.Data.PrefabParentFileId;
            if(node.UnityIds() is {} ids && parents.TryGetValue(ids.Transform,out var target))parent=target;
            if(parent==0)continue;
            parent=aliases.GetValueOrDefault(parent,parent);
            if(parent==0 && tolerateMissing)
            {
                WarnMissing("Missing prefab parent. Keeping the added child as a root.");
                node.Data.PrefabParentFileId=0;
                continue;
            }
            if(!nodes.TryGetValue(parent,out var obj))throw new InvalidDataException("Missing prefab parent "+parent);
            node.Data.ParentId=obj.Id;
            node.Data.PrefabParentFileId=0;
        }
        foreach(var group in result.Nodes.GroupBy(n=>n.ParentId).ToArray())
        {
            var siblings=group.ToList();
            int Index(SceneNode n)=>n.UnityIds() is {} ids ? order.GetValueOrDefault(ids.Transform,-1) : -1;
            int AppendOrder(SceneNode n)=>n.UnityIds() is {} ids ? appended.GetValueOrDefault(ids.Transform,-1) : -1;
            var placed=siblings.Where(n=>Index(n)>=0 || AppendOrder(n)>=0)
                .OrderBy(n=>AppendOrder(n)>=0 ? int.MaxValue : Index(n)).ThenBy(AppendOrder).ToArray();
            if(placed.Length==0)continue;
            siblings.RemoveAll(n=>Index(n)>=0 || AppendOrder(n)>=0);
            foreach(var item in placed)
                if(AppendOrder(item)>=0)siblings.Add(item);
                else siblings.Insert(Math.Min(Index(item),siblings.Count),item);
            result.OrderSiblings(siblings);
        }
        return result;
    }

    static void RemapPointers(V value,IReadOnlyDictionary<long,long> ids)
    {
        if(value.Kind==Kind.Mapping && Field(value,"fileID") is {} id)
        {
            if(Field(value,"guid")?.Scalar is null or "00000000000000000000000000000000" &&
                long.TryParse(id.Scalar,out long old) && ids.TryGetValue(old,out long replacement))
                id.Scalar=replacement.ToString(Invariant);
            return;
        }
        foreach(var item in value.NestedContainers())RemapPointers(item,ids);
    }

    void InstantiatePrefab(SceneDocument template,ScenePrefabInstance instance,Wire.Scene data,
        Dictionary<long,long> aliases,Dictionary<long,int> order,List<(long child,long parent,int index)> addedChildren,
        HashSet<long> gameObjects)
    {
        var copy=new SceneDocument(template.Manifest,template.Data.Clone());
        var root=PrefabRoot(copy,instance.SourceGuid);
        var objects=new Dictionary<long,SceneNode>();
        var transforms=new Dictionary<long,SceneNode>();
        var components=new Dictionary<long,(SceneNode owner,SceneComponent component)>();
        var ids=new Dictionary<long,long>();
        var nodeIds=new Dictionary<string,string>();
        long Map(long id)=>ids[id]=ImportedObjectIds.Instance(id,instance.FileId);
        foreach(var node in copy.Nodes)
        {
            var identity=node.UnityIds()??throw new InvalidDataException("A prefab source lacks file IDs");
            if(!objects.TryAdd(identity.GameObject,node))
                throw new InvalidDataException($"Duplicate prefab GameObject fileID {identity.GameObject} on transforms "+
                    $"{objects[identity.GameObject].UnityIds().Value.Transform} and {identity.Transform} " +
                    $"in {Path.GetExtension(resourceFiles[instance.SourceGuid])} source.");
            transforms.Add(identity.Transform,node);
            Map(identity.GameObject);
            Map(identity.Transform);
            foreach(var item in node.Components)
            {
                Map(item.FileId);
                components.Add(item.FileId,(node,item));
            }
        }
        // Re-exporting a model can leave edits on deleted nodes, including
        // in the containing prefab variants. Outside Local Test, require
        // independent evidence that generated source IDs still match.
        var rootIds=root.UnityIds().Value;
        bool SameSource(ResourceReference link)=>!link.IsNull &&
            string.Equals(link.Guid,instance.SourceGuid,StringComparison.OrdinalIgnoreCase);
        var edits=instance.Overrides.Select(mod=>(mod,target:new ResourceReference(mod["target"]))).ToArray();
        string file=resourceFiles[instance.SourceGuid];
        bool identified=!Importers.Supports(file) && edits.Any(e=>
            SameSource(e.target) && (e.target.FileId==rootIds.GameObject || e.target.FileId==rootIds.Transform));
        bool Missing(ResourceReference link)=>SameSource(link) && !ids.ContainsKey(link.FileId);
        // A parent variant may already have removed this object. A removal
        // needs no property edits on the root to be valid. For generated
        // model IDs, require independent evidence that the root still matches.
        long Removal(V ptr,bool gameObject)
        {
            var link=new ResourceReference(ptr);
            if(SameSource(link))
            {
                if((tolerateMissing || file.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase) || identified) && Missing(link))return 0;
                return Target(ptr);
            }
            // Some variants retain an ancestor's original GUID and fileID.
            // Prove the original object's type, then translate one layer at a
            // time. Once removed it cannot refer to a later unrelated addition.
            // Follow the Transform across variants so a collision cannot
            // redirect a removal to the authored GameObject occupying that ID.
            static bool HasComponent(SceneDocument doc,long id)=>
                doc.Nodes.Any(n=>n.Components.Any(c=>c.FileId==id));
            var chain=new Stack<(SceneDocument Doc,long Instance)>();
            string guid=instance.SourceGuid;
            while(variantBases.TryGetValue(guid,out var parent))
            {
                chain.Push((templates[guid],parent.Instance));
                guid=parent.Guid;
                if(!string.Equals(guid,link.Guid,StringComparison.OrdinalIgnoreCase))continue;
                long id=link.FileId;
                if(gameObject)
                {
                    var original=templates[guid].Nodes.FirstOrDefault(n=>n.UnityIds()?.GameObject==id);
                    if(original==null)break;
                    long transform=original.UnityIds().Value.Transform;
                    foreach(var step in chain)
                    {
                        transform=ImportedObjectIds.Instance(transform,step.Instance);
                        var match=step.Doc.Nodes.FirstOrDefault(n=>n.UnityIds()?.Transform==transform);
                        if(match==null)return 0;
                        id=match.UnityIds().Value.GameObject;
                    }
                    return id;
                }
                if(!HasComponent(templates[guid],id))break;
                foreach(var step in chain)
                {
                    id=ImportedObjectIds.Instance(id,step.Instance);
                    if(!HasComponent(step.Doc,id))return 0;
                }
                return id;
            }
            if(tolerateMissing)return 0;
            throw new InvalidDataException($"Unresolved source object {link.Guid}:{link.FileId} for removal from {instance.SourceGuid}");
        }
        long Target(V ptr)
        {
            var link=new ResourceReference(ptr);
            if(!SameSource(link) || !ids.ContainsKey(link.FileId))
                throw new InvalidDataException($"Unresolved source object {link.Guid}:{link.FileId}");
            return link.FileId;
        }
        var removed=new HashSet<string>();
        var children=copy.Nodes.ToLookup(n=>n.ParentId);
        var pending=new Stack<SceneNode>();
        foreach(var ptr in instance.RemovedGameObjects)
        {
            long id=Removal(ptr,true);
            if(id==0)
            {
                WarnMissing("Skipped removal of a GameObject already absent from the source prefab.");
                continue;
            }
            pending.Push(objects[id]);
        }
        while(pending.TryPop(out var node))
        {
            if(node==root)throw new InvalidDataException("Cannot remove the root of a prefab instance");
            if(!removed.Add(node.Id))continue;
            var identity=node.UnityIds().Value;
            ids[identity.GameObject]=ids[identity.Transform]=0;
            foreach(var c in node.Components)ids[c.FileId]=0;
            foreach(var child in children[node.Id])pending.Push(child);
        }
        foreach(var ptr in instance.RemovedComponents)
        {
            long id=Removal(ptr,false);
            if(id==0 || ids[id]==0)
            {
                WarnMissing("Skipped removal of a component already absent from the source prefab.");
                continue;
            }
            var (owner,c)=components[id];
            owner.Remove(c);
            ids[id]=0;
        }
        long Replacement(long sourceId)
        {
            // A stripped GameObject may record Unity's replacement ID.
            foreach(var doc in instance.Data.Stripped)
            {
                if(doc.ClassId!=1)continue;
                var body=V.FromDocument(doc).Entries.Single().Value;
                var link=new ResourceReference(body["m_CorrespondingSourceObject"]);
                if(SameSource(link) && link.FileId==sourceId && gameObjects.Add(doc.FileId))return doc.FileId;
            }
            // Use a stable negative ID outside the normal projection range.
            // The next containing variant will mask off the sign bit.
            string key=FormattableString.Invariant($"Prefab:{instance.FileId}:{sourceId}");
            for(int attempt=0;;attempt++)
            {
                long id=ImportedObjectIds.FileId("GameObject",key,attempt) | long.MinValue;
                if(!gameObjects.Contains(id & long.MaxValue) && gameObjects.Add(id))return id;
            }
        }
        foreach(var (sourceId,node) in objects)
        {
            if(removed.Contains(node.Id))continue;
            if(!gameObjects.Add(ids[sourceId]))
            {
                ids[sourceId]=Replacement(sourceId);
                WarnMissing("Reassigned a colliding prefab GameObject fileID to preserve both objects.");
            }
            nodeIds.Add(node.Id,NodeId(ids[sourceId],ids[node.UnityIds().Value.Transform]));
        }
        foreach(var stripped in instance.Stripped)
        {
            var body=V.FromDocument(stripped).Entries.Single().Value;
            var pointer=body["m_CorrespondingSourceObject"];
            if(tolerateMissing && Missing(new ResourceReference(pointer)))
            {
                WarnMissing($"Missing source for stripped object {stripped.FileId}. Clearing its references.");
                aliases.Add(stripped.FileId,0);
                continue;
            }
            long target=Target(pointer);
            int type=objects.ContainsKey(target)?1:transforms.ContainsKey(target)?4:components[target].component.ClassId;
            if(type!=stripped.ClassId)throw new InvalidDataException($"Stripped object type {stripped.ClassId} does not match {type}");
            aliases.Add(stripped.FileId,ids[target]);
        }
        // Remap the template's pointers first. Overrides and additions already
        // use the containing file's object IDs and must not be remapped twice.
        foreach(var (owner,component) in components.Values)RemapPointers(component.Properties,ids);
        // Unity keeps property edits after deleting their owner, even when
        // the edit is the only reference to an asset (e.g. MeshFilter.m_Mesh).
        // The assigned object is not evidence that the target still exists.
        string firstMissing=null;
        int stale=0;
        var rotations=new HashSet<SceneNode>();
        // A managed reference can be declared after its property edits.
        // Register types first, keeping the authored order of all other edits.
        foreach(var (mod,link) in edits.OrderByDescending(edit=>
            edit.mod["propertyPath"].Scalar.StartsWith("managedReferences[",StringComparison.Ordinal) &&
            !edit.mod["propertyPath"].Scalar.Contains('.')))
        {
            // A stale override can still name the previous source prefab.
            // A matching fileID alone must never edit an unrelated instance.
            if((identified || tolerateMissing) && Missing(link) ||
                tolerateMissing && !link.IsNull && !link.IsLocal && !SameSource(link))
            {
                if(stale==0)
                {
                    string reason=SameSource(link)?"missing source object":$"expected prefab {instance.SourceGuid}";
                    firstMissing=$"{link.Guid}:{link.FileId}, property {mod["propertyPath"].Scalar} ({reason})";
                }
                stale++;
                continue;
            }
            long target=Target(mod["target"]);
            if(ids[target]==0)continue;
            string path=mod["propertyPath"].Scalar;
            try
            {
                if(objects.TryGetValue(target,out var go))OverrideObject(go,path,mod["value"].Scalar);
                else if(transforms.TryGetValue(target,out var tr))
                {
                    if(path=="m_RootOrder")order[ids[target]]=int.Parse(mod["value"].Scalar,Invariant);
                    else
                    {
                        OverrideTransform(tr,path,mod["value"].Scalar);
                        if(path.StartsWith("m_LocalRotation.",StringComparison.Ordinal))rotations.Add(tr);
                    }
                }
                else if(components.TryGetValue(target,out var c))OverrideComponent(c.component,path,mod);
            }
            catch(Exception e){throw new InvalidDataException($"Override {target}.{path}: {e.Message}",e);}
        }
        // The instance deserializes one quaternion after applying the whole
        // group of overrides. Normalizing each axis would change later edits.
        foreach(var tr in rotations)
        {
            var q=tr.LocalRotation;
            float length=q.LengthSquared();
            if(!float.IsFinite(length))throw new InvalidDataException("Non-finite prefab rotation");
            tr.LocalRotation=length==0 ? Quaternion.Identity : Quaternion.Normalize(q);
        }
        if(stale!=0)Console.Error.WriteLine($"Warning: Skipped {stale} prefab property overrides whose source objects "+
            $"no longer exist or belong to another prefab. First target {firstMissing}, instance {instance.FileId}.");
        long rootTransform=ids[rootIds.Transform];
        root.Data.PrefabParentFileId=instance.ParentFileId;
        if(instance.SiblingIndex is {} sibling)order[rootTransform]=checked((int)sibling);
        foreach(var entry in instance.AddedGameObjects)
        {
            var pointer=entry["targetCorrespondingSourceObject"];
            long child=LocalId(entry["addedObject"]);
            var target=tolerateMissing && Missing(new ResourceReference(pointer)) ? 0 : Target(pointer);
            if(tolerateMissing && (target==0 || ids[target]==0))
            {
                // The child's own parent link is resolved after all stripped
                // aliases are known. A missing link leaves the child at root.
                WarnMissing($"Missing target for added child {child}. Ignoring the stale insertion.");
                continue;
            }
            if(ids[target]==0)throw new InvalidDataException("Cannot add a child to a removed prefab object");
            addedChildren.Add((child,ids[target],(int)Number(entry,"insertIndex",-1)));
        }
        foreach(var node in copy.Nodes)
        {
            if(removed.Contains(node.Id))continue;
            if(node.ParentId!=null)node.Data.ParentId=nodeIds[node.ParentId];
            node.Data.Id=nodeIds[node.Id];
            for(int j=0;j<node.Data.ComponentOrder.Count;j++)
                node.Data.ComponentOrder[j]=ids[node.Data.ComponentOrder[j]];
            foreach(var doc in node.Data.Components)doc.FileId=ids[doc.FileId];
            data.Nodes.Add(node.Data);
        }
        var additions=instance.AddedComponents.ToDictionary(entry=>LocalId(entry["addedObject"]));
        foreach(var item in instance.ComponentDocuments)
        {
            var document=item.ToDocument();
            // Older instances can omit m_AddedComponents. The component still
            // identifies its owner through a stripped GameObject in this instance.
            long id;
            int index=-1;
            if(additions.TryGetValue(item.FileId,out var entry))
            {
                var pointer=entry["targetCorrespondingSourceObject"];
                if(tolerateMissing && Missing(new ResourceReference(pointer)))id=0;
                else id=Target(pointer);
                index=(int)Number(entry,"insertIndex",-1);
            }
            else
            {
                long local=LocalId(item.Properties["m_GameObject"]);
                var stripped=instance.Stripped.SingleOrDefault(d=>d.FileId==local && d.ClassId==1)
                    ?? throw new InvalidDataException("Missing component addition owner");
                id=tolerateMissing && aliases[local]==0 ? 0 :
                    Target(V.FromDocument(stripped).Entries.Single().Value["m_CorrespondingSourceObject"]);
                if(id!=0)Console.Error.WriteLine("Appended prefab component using its stripped GameObject owner.");
            }
            if(tolerateMissing && (id==0 || ids[id]==0))
            {
                WarnMissing($"Missing owner for added component {item.FileId}. Skipping the component.");
                aliases.Add(item.FileId,0);
                continue;
            }
            if(ids[id]==0)throw new InvalidDataException("Cannot add a component to a removed prefab object");
            var owner=objects[id];
            var component=new SceneComponent(document);
            component.Owner().Scalar=owner.UnityIds().Value.GameObject.ToString(Invariant);
            if(index<0 || index>=owner.Data.Components.Count)owner.Data.Components.Add(document);
            else owner.Data.Components.Insert(index,document);
            if(owner.Data.ComponentOrder.Count!=0)
            {
                int where=index<0?owner.Data.ComponentOrder.Count:Math.Min(index,owner.Data.ComponentOrder.Count);
                owner.Data.ComponentOrder.Insert(where,item.FileId);
            }
        }
    }
}
