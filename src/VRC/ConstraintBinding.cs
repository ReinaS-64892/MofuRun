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

    // MA's FixedPrefab asset is an unparented identity transform. Its
    // reference must stay outside of the avatar when the prefab is cloned.
    internal GameObject FixedPrefab => (anchors.GetValueOrDefault(WorldAnchorKey) ??
        NewAnchor(WorldAnchorKey,"FixedPrefab")).gameObject;

    void ReadAnchors()
    {
        var entries=Root.Node.Snapshots.Values.Where(s=>s.Key.StartsWith("AvatarConstraintSource.",StringComparison.Ordinal)).ToArray();
        foreach(var item in entries)
        {
            var t=NewAnchor(item.Key,item.Fields.TextOf("m_Name"));
            t.Origin=item;
            t.localPosition=(Vector3)Read(typeof(Vector3),SnapshotValue(item["m_LocalPosition"]));
            t.localScale=(Vector3)Read(typeof(Vector3),SnapshotValue(item["m_LocalScale"]));
            t.localRotation=(Quaternion)Read(typeof(Quaternion),SnapshotValue(item["m_LocalRotation"]));
        }
        foreach(var item in entries)
            if(item.Fields.TextOf("m_Father") is {Length:>0} parent)
                anchors[item.Key].SetParent(anchors[parent],false);
    }

    void BindConstraints()
    {
        foreach(var go in Objects.Values)
        {
            Constraint Attach(SceneConstraint source,SceneLookAt look)
            {
                var data=ComponentLayout.ConstraintSnapshot(source,look,0);
                var entry=(Constraint)go.AddComponent(ScriptCatalog.SnapshotType(data.TypeName));
                Bind(entry,V.Mapping(data.Fields.Select(f=>(f.Name,SnapshotValue(f))).ToArray()));
                return entry;
            }
            foreach(var item in go.Node.Constraints)
                nativeConstraints.Add(Attach(item,null),item);
            if(go.Node.LookAt is {} look)nativeLookAt.Add((LookAtConstraint)Attach(null,look));
        }
    }

    internal void ConvertConstraint(Constraint source,VRCConstraintBase target)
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
        return new SceneConstraint(source.Kind,source.Axes,component.constraintActive,component.weight,
            source.AtRest,source.Offset,targets,source.Parent,aim);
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
        foreach(var c in Root.GetComponentsInChildren<VRCConstraintBase>(true))
        {
            if(c.Source!=null || snapshots.ContainsKey(c))continue;
            var key=NextComponentKey();
            var fixedSource=c.Sources.Count==1 && anchors.TryGetValue(WorldAnchorKey,out var anchor) && c.Sources[0].SourceTransform==anchor;
            StoreGeneratedComponent(c,fixedSource?FixedConstraint(c,key):ProjectComponent(c,key));
        }
    }
}
