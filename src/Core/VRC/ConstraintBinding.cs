using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using Unilacrum;
using Unilacrum.AssetBundle;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Constraint.Components;
using F=Unilacrum.SnapshotField;
using V=Unilacrum.ComponentValue;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    const string WorldAnchorKey="AvatarConstraintSource.MAFixed";
    readonly Dictionary<string,Transform> anchors=new(StringComparer.Ordinal);
    readonly Dictionary<Constraint,SceneConstraint> nativeConstraints=new();
    readonly HashSet<LookAtConstraint> nativeLookAt=new();
    readonly SceneDocument anchorScene=new();
    readonly Dictionary<string,GameObject> anchorObjects=new();

    Transform NewAnchor(string key,string name)
    {
        var node=anchorScene.CreateGameObject(name);
        var obj=new GameObject(node,anchorObjects);
        anchorObjects.Add(node.Id,obj);
        anchors.Add(key,obj.transform);
        obj.Imported=true;
        obj.transform.Imported=true;
        return obj.transform;
    }

    // Anchors are imported before a build scene is active. They belong to
    // their own hierarchy and must not trigger avatar reparent events.
    static void ParentAnchor(Transform child,Transform parent)
    {
        child.gameObject.Node.SetParent(parent.gameObject.Node);
        parent.gameObject.Children.Add(child.gameObject);
    }

    // MA's FixedPrefab asset is an unparented identity transform. Its
    // reference must stay outside of the avatar when the prefab is cloned.
    internal GameObject FixedPrefab => (anchors.GetValueOrDefault(WorldAnchorKey) ??
        NewAnchor(WorldAnchorKey,"FixedPrefab")).gameObject;

    // A constraint can point at a prefab asset itself. Keep that hierarchy
    // separate from the avatar and any instances of the same prefab.
    Transform ExternalConstraintSource(ResourceReference link)
    {
        string Address(long id)=>link.Guid+":"+id.ToString(Invariant);
        string Key(long id)=>"AvatarConstraintSource."+Address(id);
        if(anchors.TryGetValue(Key(link.FileId),out var cached))
        {
            assetAliases.TryAdd(Address(link.FileId),cached);
            return cached;
        }
        if(!resourceFiles.TryGetValue(link.Guid,out var file) ||
            Path.GetExtension(file).ToLowerInvariant() is not (".prefab" or ".fbx" or ".obj"))
            throw new InvalidDataException("Missing external constraint source.");
        var template=ResolvePrefab(link.Guid);
        var target=template.Nodes.SingleOrDefault(n=>n.UnityIds()?.Transform==link.FileId)
            ?? throw new InvalidDataException("The constraint source is not a transform in the referenced asset.");
        var chain=new Stack<SceneNode>();
        Transform parent=null;
        for(var node=target;node!=null;node=node.Parent)
        {
            if(anchors.TryGetValue(Key(node.UnityIds().Value.Transform),out parent))break;
            if(chain.Count>=template.Nodes.Count)throw new InvalidDataException("Circular constraint source hierarchy.");
            chain.Push(node);
        }
        while(chain.TryPop(out var node))
        {
            long id=node.UnityIds().Value.Transform;
            var anchor=NewAnchor(Key(id),node.Name);
            if(parent)ParentAnchor(anchor,parent);
            anchor.localPosition=node.LocalPosition;
            anchor.localRotation=node.LocalRotation;
            anchor.localScale=node.LocalScale;
            anchor.gameObject.Node.Active=node.Active;
            anchor.gameObject.Node.Layer=node.Layer;
            var q=node.LocalRotation;
            static F Vector(string name,System.Numerics.Vector3 v)=>
                F.Group(name,"Vector3",[N("x",v.X),N("y",v.Y),N("z",v.Z)]);
            anchor.Origin=new ObjectSnapshot(Key(id),"Transform",[
                Link("m_Father","Transform",parent?.Origin.Key??""),S("m_Name",node.Name),
                I("m_Layer",node.Layer),B("m_IsActive",node.Active),
                F.Group("m_LocalRotation","Quaternion",[N("x",q.X),N("y",q.Y),N("z",q.Z),N("w",q.W)]),
                Vector("m_LocalPosition",node.LocalPosition),Vector("m_LocalScale",node.LocalScale)]);
            Store(anchor.Origin);
            assetAliases.Add(Address(id),anchor);
            parent=anchor;
        }
        return parent;
    }

    void ReadAnchors()
    {
        var entries=Root.Node.Snapshots.Values.Where(s=>s.Key.StartsWith("AvatarConstraintSource.",StringComparison.Ordinal)).ToArray();
        foreach(var item in entries)
        {
            var t=NewAnchor(item.Key,item.Fields.TextOf("m_Name"));
            t.Origin=item;
            t.gameObject.Node.Active=item.Fields.FlagOf("m_IsActive",true);
            t.gameObject.Node.Layer=item.Fields.IntOf("m_Layer",0);
            t.localPosition=(Vector3)Read(typeof(Vector3),SnapshotValue(item["m_LocalPosition"]));
            t.localScale=(Vector3)Read(typeof(Vector3),SnapshotValue(item["m_LocalScale"]));
            t.localRotation=(Quaternion)Read(typeof(Quaternion),SnapshotValue(item["m_LocalRotation"]));
        }
        foreach(var item in entries)
            if(item.Fields.TextOf("m_Father") is {Length:>0} parent)
                ParentAnchor(anchors[item.Key],anchors[parent]);
    }

    void BindConstraints()
    {
        foreach(var go in Objects.Values)
        {
            Constraint Attach(SceneConstraint source,SceneLookAt look)
            {
                var data=ComponentLayout.ConstraintSnapshot(source,look,0);
                var entry=(Constraint)go.AddComponent(BuiltinComponents.SnapshotType(data.TypeName));
                Bind(entry,V.Mapping(data.Fields.Select(f=>(f.Name,SnapshotValue(f))).ToArray()));
                return entry;
            }
            foreach(var item in go.Node.Constraints)
                nativeConstraints.Add(Attach(item,null),item);
            if(go.Node.LookAt is {} look)nativeLookAt.Add((LookAtConstraint)Attach(null,look));
        }
    }

    internal override void ConvertConstraint(Constraint source,VRCConstraintBase target)
    {
        var node=source.gameObject.Node;
        convertedTypes[(node.Id,source.GetType().FullName)]=source.GetType();
        convertedTypes[(node.Id,source.GetType().Name)]=source.GetType();
        if(nativeConstraints.TryGetValue(source,out var item))
            convertedTracks[(node.Id,node.Constraints.ToList().IndexOf(item))]=target.GetType();
        else if(source is LookAtConstraint look && nativeLookAt.Contains(look))
            convertedTracks[(node.Id,-1)]=target.GetType();
        replacements[source]=target;
        UnityEngine.Object.DestroyImmediate(source);
    }

    List<VRCConstraintSource> ReadSources(V value)
    {
        int count=int.Parse(value["totalLength"].Scalar,Invariant);
        var overflow=Items(Field(value,"overflowList")).ToList();
        if(count<0 || count>16+overflow.Count)throw new InvalidDataException("Invalid VRC constraint source count");
        return Enumerable.Range(0,count).Select(i=>(VRCConstraintSource)Read(typeof(VRCConstraintSource),
            i<16 ? value["source"+i] : overflow[i-16])).ToList();
    }

    V WriteSources(List<VRCConstraintSource> values)
    {
        var fields=Enumerable.Range(0,16)
            .Select(i=>("source"+i,ScriptValue(values.ElementAtOrDefault(i)))).ToList();
        fields.Add(("totalLength",ScriptValue(values.Count)));
        fields.Add(("overflowList",V.Sequence(values.Skip(16).Select(s=>ScriptValue(s)).ToArray())));
        return V.Mapping(fields.ToArray());
    }

    ObjectSnapshot FixedConstraint(VRCConstraintBase target,string key)
    {
        if(!Root.Node.Snapshots.ContainsKey(WorldAnchorKey))
        {
            var anchor=new ObjectSnapshot(WorldAnchorKey,"Transform",[
                Link("m_Father","Transform",""),S("m_Name",FixedPrefab.name),I("m_Layer",0),B("m_IsActive",true),
                F.Group("m_LocalRotation","Quaternion","xyzw".Select(c=>N(c.ToString(),c=='w'?1:0))),
                F.Group("m_LocalPosition","Vector3","xyz".Select(c=>N(c.ToString(),0))),
                F.Group("m_LocalScale","Vector3","xyz".Select(c=>N(c.ToString(),1)))]);
            Store(anchor);
            FixedPrefab.transform.Origin=anchor;
        }
        // Unilacrum resolves external anchors only through PPtr<Transform>.
        // Both static MA world constraints have an equivalent native form.
        SceneConstraint native=target switch
        {
            VRCParentConstraint=>new(ConstraintKind.Parent,ConstraintAxes.All,true,1,default,default,
                [(WorldAnchorKey,1f)],new ParentSettings(ConstraintAxes.All,default,[(default,default)])),
            VRCScaleConstraint=>new(ConstraintKind.Scale,ConstraintAxes.All,true,1,System.Numerics.Vector3.One,default,
                [(WorldAnchorKey,1f)]),
            _=>throw new NotSupportedException("Unsupported fixed constraint "+target.GetType().Name)
        };
        var data=ComponentLayout.ConstraintSnapshot(native,null,0);
        return new(key,data.TypeName,data.Fields,data.TypeNamespace,data.AssemblyName);
    }

    // Raw and SDK constraints already pass through the pointer remapper.
    // Typed constraints carry node IDs directly and need the final transforms.
    string ConstraintTarget(Transform current,string original)
    {
        if(current && current.gameObject.Node.Scene==Scene)return current.gameObject.Node.Id;
        if(string.IsNullOrEmpty(original))return "";
        if(anchors.ContainsKey(original))return original;
        if(Objects.TryGetValue(original,out var obj) && Replacement(obj.transform) is Transform target && target)
            return target.gameObject.Node.Id;
        if(RemapNode(original) is {} mapped && mapped)return mapped.Node.Id;
        throw new InvalidDataException($"Constraint source {original} was removed without a replacement");
    }

    SceneConstraint WriteConstraint(Constraint component,SceneConstraint source)
    {
        var aim=source.Aim;
        if(aim!=null && component is AimConstraint c)
            aim=new(aim.Direction,aim.Up,aim.WorldUp,aim.WorldUpType,ConstraintTarget(c.worldUpObject,aim.WorldUpId));
        var targets=source.Sources.Select((s,i)=>
        {
            var item=component.GetSource(i);
            return (ConstraintTarget(item.sourceTransform,s.NodeId),item.weight);
        });
        System.Numerics.Vector3 rest=component switch
        {
            PositionConstraint position=>position.m_TranslationAtRest,
            RotationConstraintBase rotation=>rotation.m_RotationAtRest,
            ScaleConstraint scale=>scale.m_ScaleAtRest,
            ParentConstraint parent=>parent.m_TranslationAtRest,
            _=>source.AtRest
        };
        var settings=source.Parent;
        if(component is ParentConstraint p)
            settings=new ParentSettings(settings.RotationAxes,p.m_RotationAtRest,settings.Offsets);
        return new SceneConstraint(source.Kind,source.Axes,component.constraintActive,component.weight,
            rest,source.Offset,targets,settings,aim);
    }

    // SDK Build evaluates the final hierarchy, including disabled constraints
    // and zero-weight sources. A source or target parent can itself be driven.
    static void RefreshConstraintGroups(VRCConstraintBase[] constraints)
    {
        static Transform Target(VRCConstraintBase c)=>c.TargetTransform?c.TargetTransform:c.transform;
        var drivers=constraints.ToLookup(Target);
        var previous=new Dictionary<Transform,VRCConstraintBase>();
        var remaining=new Dictionary<VRCConstraintBase,int>();
        var users=new Dictionary<VRCConstraintBase,List<VRCConstraintBase>>();
        var ready=new Queue<(VRCConstraintBase component,int group)>();
        foreach(var c in constraints)
        {
            c.cachedExecutionGroupIndex=-1;
            var dependencies=new HashSet<VRCConstraintBase>();
            void Include(Transform start)
            {
                for(var t=start;t;t=t.parent)dependencies.UnionWith(drivers[t]);
            }
            Include(Target(c).parent);
            foreach(var source in c.Sources)Include(source.SourceTransform);
            if(c is VRC.Dynamics.ManagedTypes.VRCWorldUpConstraintBase world)Include(world.WorldUpTransform);
            if(previous.TryGetValue(c.transform,out var prior))dependencies.Add(prior);
            previous[c.transform]=c;
            dependencies.Remove(c);
            remaining[c]=dependencies.Count;
            if(dependencies.Count==0)ready.Enqueue((c,0));
            foreach(var dep in dependencies)
            {
                if(!users.TryGetValue(dep,out var list))users.Add(dep,list=new());
                list.Add(c);
            }
        }
        // Leave the last valid value intact for unresolved dependency cycles.
        while(ready.TryDequeue(out var entry))
        {
            entry.component.latestValidExecutionGroupIndex=entry.group;
            if(!users.TryGetValue(entry.component,out var list))continue;
            foreach(var next in list)
                if(--remaining[next]==0)ready.Enqueue((next,entry.group+1));
        }
    }

    void WriteConstraints()
    {
        foreach(var g in nativeConstraints.GroupBy(kv=>kv.Key.gameObject))
        {
            if(!g.Key)continue;
            g.Key.Node.SetConstraints(g.Where(p=>p.Key).Select(p=>WriteConstraint(p.Key,p.Value)));
        }
        foreach(var entry in nativeLookAt)
        {
            if(!entry.gameObject)continue;
            var node=entry.gameObject.Node;
            var look=node.LookAt;
            node.LookAt=entry ? new SceneLookAt(ConstraintTarget(entry.GetSource(0).sourceTransform,look.TargetId),
                ConstraintTarget(entry.worldUpObject,look.UpId),entry.m_Roll) : null;
        }
        // Passes after MA's converter (e.g. Exclude Child Bones) can create
        // native constraints that have no input component or typed record.
        foreach(var c in Root.GetComponentsInChildren<Constraint>(true))
        {
            if(c.Source!=null || snapshots.ContainsKey(c) || nativeConstraints.ContainsKey(c) ||
               c is LookAtConstraint look && nativeLookAt.Contains(look))continue;
            int id=BuiltinComponents.NativeConstraints.Single(p=>p.Value==c.GetType()).Key;
            var data=V.Mapping(ScriptMembers(c).Append(("m_Enabled",ScriptValue(c.enabled))).ToArray());
            StoreGeneratedComponent(c,ProjectLayout(NextComponentKey(),ComponentLayout.Native(id),data,c.enabled,
                ptr=>Field(ptr,"$snapshot")?.Scalar??""));
        }
        var constraints=Root.GetComponentsInChildren<VRCConstraintBase>(true);
        RefreshConstraintGroups(constraints);
        foreach(var c in constraints)
        {
            if(c.Source!=null || snapshots.ContainsKey(c))continue;
            var key=NextComponentKey();
            var fixedSource=c.Sources.Count==1 && anchors.TryGetValue(WorldAnchorKey,out var anchor) && c.Sources[0].SourceTransform==anchor;
            StoreGeneratedComponent(c,fixedSource?FixedConstraint(c,key):ProjectComponent(c,key));
        }
    }
}
