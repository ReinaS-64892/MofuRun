using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.IO;
using Anatawa12.AvatarOptimizer;
using UnityEngine;
using Unilacrum;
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

    // A generated SDK component must use the same reference domain as its inputs.
    F SdkField(string name,Type type,object value,bool snapshot)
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
            if(!snapshot) return F.Reference(name,"fileID",LocalFileId(item).ToString(Invariant));
            string target=!item ? "" : item is Transform or Renderer ? item.gameObject.Node.Id : snapshots[item].Key;
            return F.Reference(name,"PPtr<$"+type.Name+">",target);
        }
        if(type.IsGenericType && type.GetGenericTypeDefinition()==typeof(List<>))
        {
            var element=type.GenericTypeArguments.Single();
            var entries=((IEnumerable)value).Cast<object>().Select(v=>SdkField("data",element,v,snapshot));
            var elementType=typeof(Component).IsAssignableFrom(element) ? "PPtr<$"+element.Name+">" : element.Name;
            return F.Group(name,"vector",entries,elementType);
        }
        if(type.IsValueType)
            return F.Group(name,type.Name,type.GetFields(BindingFlags.Public|BindingFlags.Instance)
                .Select(f=>SdkField(f.Name,f.FieldType,f.GetValue(value),snapshot)));
        throw new NotSupportedException("Cannot serialize SDK field "+name);
    }

    static V RawValue(F f)
    {
        if(f.IsReference) return V.Reference(long.Parse((string)f.Value,Invariant));
        if(f.IsArray) return V.Sequence(f.Children.Select(RawValue).ToArray());
        if(f.Value is bool b) return V.Text(b?"1":"0");
        if(f.Value!=null) return V.Text(Convert.ToString(f.Value,Invariant));
        return V.Mapping(f.Children.Select(child=>(child.Name,RawValue(child))).ToArray());
    }

    string NextComponentKey()
    {
        string key;
        do key=$"AvatarComponent.{nextComponentKey++}"; while(snapshotTargets.ContainsKey(key));
        return key;
    }
    int nextComponentKey;

    void WriteGeneratedColliders()
    {
        foreach(var collider in Root.GetComponentsInChildren<VRCPhysBoneCollider>(true))
        {
            if(collider.Source!=null || snapshots.ContainsKey(collider))continue;
            var snapshot=ScriptData(NextComponentKey(),nameof(VRCPhysBoneCollider),
                ScriptMembers(collider).Append(("m_Enabled",ScriptValue(collider.enabled))));
            collider.gameObject.Node.AddSnapshot(snapshot);
            snapshots.Add(collider,snapshot);
            snapshotTargets.Add(snapshot.Key,collider);
        }
    }

    void WriteGeneratedPhysBones()
    {
        foreach(var (output,sources) in mergedBones)
        {
            if(!output) continue;
            bool useSnapshot=sources.Any(snapshots.ContainsKey);
            if(useSnapshot && !sources.All(snapshots.ContainsKey))
                throw new InvalidDataException("Cannot merge snapshot and file-ID PhysBones in one component.");
            var node=output.gameObject.Node;
            if(useSnapshot)
            {
                var template=snapshots[sources[0]];
                var data=ScriptData(NextComponentKey(),nameof(VRCPhysBone),
                    ScriptMembers(output).Append(("m_Enabled",ScriptValue(output.enabled))));
                var fields=data.Fields.ToDictionary(f=>f.Name);
                foreach(var extra in template.Fields)
                    if(extra.Name.StartsWith("foldout_") || extra.Name is "showGizmos" or "boneOpacity" or "limitOpacity")
                        fields[extra.Name]=extra;
                    else if(extra.Name!="m_GameObject")fields.TryAdd(extra.Name,extra);
                var snapshot=new ObjectSnapshot(data.Key,data.TypeName,fields.Values,data.TypeNamespace,
                    data.AssemblyName,template.MonoScriptAssemblyName);
                node.AddSnapshot(snapshot);
                snapshotTargets.Add(snapshot.Key,output);
                snapshots.Add(output,snapshot);
            }
            else
            {
                var fields=typeof(VRCPhysBoneBase).GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.DeclaredOnly)
                    .Select(f=>SdkField(f.Name,f.FieldType,f.GetValue(output),false)).ToList();
                var data=fields.Select(f=>(f.Name,RawValue(f))).ToList();
                if(sources.FirstOrDefault()?.Source is {} template)
                    foreach(var (key,value) in template.Properties.Entries)
                        if(!key.Scalar.StartsWith("m_") && fields.All(f=>f.Name!=key.Scalar))
                            data.Add((key.Scalar,value));
                output.Source=node.AddMonoBehaviour(ScriptCatalog.PhysBones,1661641543,data.ToArray());
                Local[output.Source.FileId]=output;
            }
        }
        if(mergedBones.Count>0) UpdateNetworkIds();
    }

    void UpdateNetworkIds()
    {
        foreach(var (component,snapshot) in snapshots)
        {
            if(!component || component is not VRCAvatarDescriptor) continue;
            var existing=snapshot.Fields.SingleOrDefault(f=>f.Name=="networkIDs");
            var pairs=existing?.Children.ToList() ?? new();
            var retired=mergedBones.Values.SelectMany(v=>v).Select(v=>v.gameObject.Node.Id).ToHashSet();
            var owners=Root.GetComponentsInChildren<VRCPhysBone>(true).Select(c=>c.gameObject.Node).Distinct().ToArray();
            var live=owners.Select(n=>n.Id).ToHashSet();
            pairs.RemoveAll(p=>p["gameObject"].Value is string id && retired.Contains(id) && !live.Contains(id));
            var used=pairs.Select(p=>Convert.ToInt32(p["ID"].Value,Invariant)).ToHashSet();
            var assigned=pairs.Select(p=>p["gameObject"].Value).ToHashSet();
            int next=10;
            foreach(var owner in owners.Where(n=>!assigned.Contains(n.Id)))
            {
                while(!used.Add(next)) next++;
                pairs.Add(F.Group("data","NetworkIDPair",[
                    F.Reference("gameObject","PPtr<$GameObject>",owner.Id),F.Scalar("ID","int",next++),
                    F.Group("SerializedTypeNames","vector",[],"string")]));
            }
            var fields=snapshot.Data.Fields;
            if(existing!=null) fields.Remove(existing.Data);
            fields.Add(F.Group("networkIDs","NetworkIDPair",pairs,"NetworkIDPair").Data);
        }
    }
}
