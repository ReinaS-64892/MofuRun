using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.IO;
using Anatawa12.AvatarOptimizer;
using UnityEngine;
using Unilacrum;
using Unilacrum.AssetBundle;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;
using F=Unilacrum.SnapshotField;
using V=Unilacrum.ComponentValue;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    readonly Dictionary<VRCPhysBone,VRCPhysBoneBase[]> mergedBones=new();
    readonly Dictionary<UnityEngine.Object,UnityEngine.Object> replacements=new();

    void ObserveGeneratedPhysBone(VRCPhysBone output)
    {
        if(!output.TryGetComponent<MergePhysBone>(out var config)) return;
        var sources=config.componentsSet.GetAsList().Where(pb=>pb).ToArray();
        mergedBones.Add(output,sources);
        foreach(var input in sources) replacements[input]=output;
    }

    static AnimationCurve ReadCurve(V field)
    {
        var keys=Items(Field(field,"m_Curve")).Select(key=>new Keyframe(
            Number(key,"time"),Number(key,"value"),Number(key,"inSlope"),Number(key,"outSlope"),
            Number(key,"inWeight",1f/3),Number(key,"outWeight",1f/3))
        {
            tangentMode=(int)Number(key,"tangentMode"),
            weightedMode=(WeightedMode)Number(key,"weightedMode")
        });
        return new AnimationCurve(keys.ToArray()) { Data=field };
    }

    static F CurveField(string name,AnimationCurve curve)
    {
        static F Float(string key,float n)=>F.Scalar(key,"float",n);
        static F Int(string key,int n)=>F.Scalar(key,"int",n);
        var keys=(curve?.keys ?? []).Select(k=>F.Group("data","Keyframe",[
            Int("serializedVersion",3),Float("time",k.time),Float("value",k.value),
            Float("inSlope",k.inTangent),Float("outSlope",k.outTangent),Int("tangentMode",k.tangentMode),
            Int("weightedMode",(int)k.weightedMode),Float("inWeight",k.inWeight),Float("outWeight",k.outWeight)]));
        return F.Group(name,"AnimationCurve",[
            Int("serializedVersion",2),F.Group("m_Curve","vector",keys,"Keyframe"),
            Int("m_PreInfinity",2),Int("m_PostInfinity",2),Int("m_RotationOrder",4)]);
    }

    F SdkField(string name,Type type,object value)
    {
        if(type==typeof(Vector3)) return PositionField(name,(Vector3)value);
        if(type==typeof(AnimationCurve)) return CurveField(name,(AnimationCurve)value);
        if(type==typeof(float)) return F.Scalar(name,"float",(float)value);
        if(type==typeof(bool)) return F.Scalar(name,"bool",(bool)value);
        if(type==typeof(string)) return F.Scalar(name,"string",value as string ?? "");
        if(type.IsEnum || type==typeof(int)) return F.Scalar(name,"int",Convert.ToInt32(value,Invariant));
        if(typeof(Component).IsAssignableFrom(type))
        {
            var item=(Component)value;
            if(item && snapshots.TryGetValue(item,out var data))return F.Reference(name,"$snapshot",data.Key);
            return F.Reference(name,"fileID",LocalFileId(item).ToString(Invariant));
        }
        if(type.IsGenericType && type.GetGenericTypeDefinition()==typeof(List<>))
        {
            var element=type.GenericTypeArguments.Single();
            var entries=((IEnumerable)value).Cast<object>().Select(v=>SdkField("data",element,v));
            var elementType=typeof(Component).IsAssignableFrom(element) ? "PPtr<$"+element.Name+">" : element.Name;
            return F.Group(name,"vector",entries,elementType);
        }
        if(type.IsValueType)
            return F.Group(name,type.Name,type.GetFields(BindingFlags.Public|BindingFlags.Instance)
                .Select(f=>SdkField(f.Name,f.FieldType,f.GetValue(value))));
        throw new NotSupportedException("Cannot serialize SDK field "+name);
    }

    static V RawValue(F f)
    {
        if(f.IsReference && f.TypeName=="$snapshot") return V.Mapping(("$snapshot",V.Text((string)f.Value)));
        if(f.IsReference) return V.Reference(long.Parse((string)f.Value,Invariant));
        if(f.IsArray) return V.Sequence(f.Children.Select(RawValue).ToArray());
        if(f.Value is bool b) return V.Text(b?"1":"0");
        if(f.Value!=null) return V.Text(Convert.ToString(f.Value,Invariant));
        return V.Mapping(f.Children.Select(child=>(child.Name,RawValue(child))).ToArray());
    }

    string NextComponentKey()
    {
        reservedComponentKeys??=Scene.Nodes.SelectMany(n=>n.Snapshots.Keys).ToHashSet(StringComparer.Ordinal);
        string key;
        do key=$"AvatarComponent.{nextComponentKey++}"; while(!reservedComponentKeys.Add(key));
        return key;
    }
    int nextComponentKey;
    HashSet<string> reservedComponentKeys;

    // A typed component link requires a component key. A node ID cannot
    // distinguish two colliders on a single GameObject. Allocate keys for
    // the connected dynamics before serializing either end of a cycle.
    readonly Dictionary<Component,string> dynamicsKeys=new();
    void PrepareDynamics()
    {
        var seen=new HashSet<Component>();
        var pending=new Queue<Component>();
        void Include(Component source)
        {
            if(Replacement(source) is not Component c || c is not (VRCPhysBone or VRCPhysBoneCollider) || !seen.Add(c))return;
            if(!snapshots.ContainsKey(c))dynamicsKeys.Add(c,NextComponentKey());
            pending.Enqueue(c);
        }
        foreach(var c in snapshots.Keys)
            if(c is VRCPhysBone or VRCPhysBoneCollider)Include(c);
        foreach(var c in Root.GetComponentsInChildren<VRCPhysBoneCollider>(true))
            if(c.Source==null)Include(c);
        while(pending.TryDequeue(out var component))
        {
            if(component is VRCPhysBone bone)
                foreach(var link in bone.colliders)Include(link);
            else if(component is VRCPhysBoneCollider collider)
            {
                // Remapping can already have cleared a destroyed bone in
                // the live list. Its original ID still names a replacement.
                if(collider.Source is {} source)
                    foreach(var ptr in Items(Field(source.Properties,"globalIgnoredPhysBones")))
                        Include(LocalTarget(ptr) as Component);
                else
                    foreach(var link in collider.globalIgnoredPhysBones)Include(link);
            }
        }

        foreach(var (component,key) in dynamicsKeys)
        {
            if(component is VRCPhysBone merged && mergedBones.ContainsKey(merged))continue;
            ObjectSnapshot snapshot;
            if(component.Source is {} raw)
            {
                snapshot=AvatarScriptBuilder.Build(key,component.GetType().Name,Pointers(raw.Properties),
                    (_,ptr)=>AssetKey(Replacement(LocalTarget(ptr))));
                component.gameObject.Node.Remove(raw);
                component.Source=null;
            }
            else
                snapshot=ScriptData(key,component.GetType().Name,
                    ScriptMembers(component).Append(("m_Enabled",ScriptValue(((Behaviour)component).enabled))));
            StoreGeneratedComponent(component,snapshot);
        }
    }

    void WriteGeneratedPhysBones()
    {
        foreach(var (output,sources) in mergedBones)
        {
            if(!output) continue;
            var node=output.gameObject.Node;
            if(dynamicsKeys.TryGetValue(output,out var key))
            {
                var template=sources.Select(s=>snapshots.GetValueOrDefault(s)).FirstOrDefault(s=>s!=null);
                var data=ScriptData(key,nameof(VRCPhysBone),
                    ScriptMembers(output).Append(("m_Enabled",ScriptValue(output.enabled))));
                var fields=data.Fields.ToDictionary(f=>f.Name);
                foreach(var extra in template?.Fields??[])
                    if(extra.Name.StartsWith("foldout_") || extra.Name is "showGizmos" or "boneOpacity" or "limitOpacity")
                        fields[extra.Name]=extra;
                    else if(extra.Name!="m_GameObject")fields.TryAdd(extra.Name,extra);
                var snapshot=new ObjectSnapshot(data.Key,data.TypeName,fields.Values,data.TypeNamespace,
                    data.AssemblyName,template?.MonoScriptAssemblyName??data.MonoScriptAssemblyName);
                StoreGeneratedComponent(output,snapshot);
            }
            else
            {
                var fields=typeof(VRCPhysBoneBase).GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.DeclaredOnly)
                    .Select(f=>SdkField(f.Name,f.FieldType,f.GetValue(output))).ToList();
                var data=fields.Select(f=>(f.Name,RawValue(f))).ToList();
                if(sources.FirstOrDefault()?.Source is {} template)
                    foreach(var (name,value) in template.Properties.Entries)
                        if(!name.Scalar.StartsWith("m_") && fields.All(f=>f.Name!=name.Scalar))
                            data.Add((name.Scalar,value));
                output.Source=node.AddMonoBehaviour(BuiltinComponents.PhysBones,1661641543,data.ToArray());
                Local[output.Source.FileId]=output;
            }
        }
    }
}
