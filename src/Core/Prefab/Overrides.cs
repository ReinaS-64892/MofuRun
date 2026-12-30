using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Unilacrum;
using V=Unilacrum.ComponentValue;
using Kind=Unilacrum.Yaml.Wire.Node.KindOneofCase;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    static void OverrideObject(SceneNode node,string path,string value)
    {
        switch(path)
        {
            case "m_Name":node.Name=value;break;
            case "m_IsActive":node.Active=ReadBool(V.Text(value));break;
            case "m_TagString":node.Tag=value;break;
            case "m_Layer":node.Layer=int.Parse(value,Invariant);break;
            case "m_StaticEditorFlags":node.StaticFlags=uint.Parse(value,Invariant);break;
            case "m_Icon" or "m_NavMeshLayer" or "m_ObjectHideFlags":break;
            default:throw new NotSupportedException("Unsupported GameObject property");
        }
    }

    static void OverrideTransform(SceneNode node,string path,string value)
    {
        if(path.StartsWith("m_LocalEulerAnglesHint.",StringComparison.Ordinal) ||
            path is "m_ConstrainProportionsScale" or "m_ObjectHideFlags")return;
        float number=float.Parse(value,Invariant);
        Vector3 Set(Vector3 v)=>path[^1] switch
        {
            'x'=>v with {X=number},'y'=>v with {Y=number},'z'=>v with {Z=number},
            _=>throw new InvalidDataException("Unknown vector axis")
        };
        if(path.StartsWith("m_LocalPosition.",StringComparison.Ordinal))node.LocalPosition=Set(node.LocalPosition);
        else if(path.StartsWith("m_LocalScale.",StringComparison.Ordinal))node.LocalScale=Set(node.LocalScale);
        else if(path.StartsWith("m_LocalRotation.",StringComparison.Ordinal))
        {
            var q=node.LocalRotation;
            node.LocalRotation=path[^1] switch
            {
                'x'=>q with {X=number},'y'=>q with {Y=number},'z'=>q with {Z=number},'w'=>q with {W=number},
                _=>throw new InvalidDataException("Unknown rotation axis")
            };
        }
        else throw new NotSupportedException("Unsupported transform property");
    }

    void OverrideComponent(SceneComponent component,string path,V mod)
    {
        string[] parts=path.Split('.');
        if(parts.Length>128)throw new InvalidDataException("Excessively deep override path");
        var reference=new ResourceReference(mod["objectReference"]);
        string text=mod["value"].Scalar;
        V Replacement(V current,int i)
        {
            if(i==parts.Length)
            {
                if(Field(current,"rid")!=null && reference.IsNull)
                {
                    if(!long.TryParse(text,NumberStyles.AllowLeadingSign,Invariant,out var rid) || rid < -2)
                        throw new InvalidDataException("Invalid managed reference ID");
                    return V.Mapping(("rid",V.Text(text)));
                }
                if(!reference.IsNull || current?.Kind==Kind.Mapping || (text=="" && current==null))
                    return V.Reference(reference.FileId,reference.Guid,reference.Type??3);
                return V.Text(text);
            }
            if(parts[i]=="Array" && i+1<parts.Length)
            {
                // Particle stream lists are byte arrays serialized as packed hex.
                bool streams=i==1 && component.ClassId==199 &&
                    parts[0] is "m_VertexStreams" or "m_TrailVertexStreams";
                if(streams && current?.Kind==Kind.Scalar)
                {
                    if(current.Scalar.Length>2000000)throw new InvalidDataException("Invalid vertex stream array");
                    current=V.Sequence(Convert.FromHexString(current.Scalar)
                        .Select(b=>V.Text(b.ToString(Invariant))).ToArray());
                }
                // Unity can store the descriptor's int[] as little-endian
                // hex while addressing each override by its array index.
                if(current?.Kind==Kind.Scalar && i==2 && parts[0]=="customEyeLookSettings" && parts[1]=="eyelidsBlendshapes")
                {
                    string hex=current.Scalar;
                    if(hex.Length%8!=0 || hex.Length>8000000)throw new InvalidDataException("Invalid eyelid array");
                    var bytes=Convert.FromHexString(hex);
                    current=V.Sequence(Enumerable.Range(0,bytes.Length/4).Select(n=>V.Text(
                        System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(n*4)).ToString(Invariant))).ToArray());
                }
                var values=Items(current).ToList();
                string entry=parts[i+1];
                void Resize(int size)
                {
                    if(size is <0 or >1000000)throw new InvalidDataException("Invalid array size");
                    if(size<values.Count)values.RemoveRange(size,values.Count-size);
                    while(values.Count<size)values.Add(parts[0] switch
                    {
                        // A new serialized key starts with zero weights. Leaving
                        // them absent would apply the Keyframe constructor's 1/3
                        // default and make AAO see a different unweighted curve.
                        _ when i>0 && parts[i-1]=="m_Curve" && values.Count==0=>
                            V.Mapping(("inWeight",V.Text("0")),("outWeight",V.Text("0"))),
                        // AAO may only write overrides for the last layer.
                        // Intermediate inline PrefabLayer objects still exist.
                        _ when i>0 && parts[i-1]=="prefabLayers" && values.Count==0=>V.Mapping(),
                        _ when streams=>V.Text("0"),
                        "m_BlendShapeWeights"=>V.Text("0"),
                        "m_Bones" or "m_Materials" or "ignoreTransforms" or "colliders"=>V.Reference(0),
                        _=>values.LastOrDefault()??V.Text("")
                    });
                }
                if(entry=="size")Resize(int.Parse(text,Invariant));
                else if(entry.StartsWith("data[",StringComparison.Ordinal) && entry.EndsWith(']') &&
                    int.TryParse(entry.AsSpan(5,entry.Length-6),NumberStyles.None,Invariant,out int slot))
                {
                    if(slot>=values.Count)Resize(checked(slot+1));
                    values[slot]=Replacement(values[slot],i+2);
                }
                else throw new InvalidDataException("Unknown array property");
                if(streams)return V.Text(Convert.ToHexString(values.Select(v=>byte.Parse(v.Scalar,Invariant)).ToArray()));
                return V.Sequence(values.ToArray());
            }
            // Array.size creates empty entries before their individual
            // fields are assigned. An empty scalar has no mapping yet.
            if (current?.Kind == Kind.Scalar && current.Scalar == "") current = null;
            var fields=current?.Entries.ToDictionary(pair=>pair.Key.Scalar,pair=>pair.Value)??new();
            if(fields.ContainsKey("fileID"))throw new NotSupportedException("Cannot override part of a pointer");
            fields[parts[i]]=Replacement(fields.GetValueOrDefault(parts[i]),i+1);
            return V.Mapping(fields.Select(p=>(p.Key,p.Value)).ToArray());
        }
        const string prefix="managedReferences[";
        if(!parts[0].StartsWith(prefix,StringComparison.Ordinal))
        {
            // Keep authored order. For an existing array element only the
            // selected subtree changes. Growth still uses the resize defaults.
            if(parts.Length>=3 && parts[1]=="Array" && parts[2].StartsWith("data[",StringComparison.Ordinal) &&
               parts[2].EndsWith(']') && int.TryParse(parts[2].AsSpan(5,parts[2].Length-6),NumberStyles.None,Invariant,out int index) &&
               component.TrySetArrayItem(parts[0],index,item=>Replacement(item,3)))return;
            component.SetField(parts[0],Replacement(Field(component.Properties,parts[0]),1));
            return;
        }

        // Prefab modifications address SerializeReference data by host-local
        // ID, independently of the field that selects it or the order in RefIds.
        if(!parts[0].EndsWith(']') ||
            !long.TryParse(parts[0].AsSpan(prefix.Length,parts[0].Length-prefix.Length-1),
                NumberStyles.None,Invariant,out var managedId))
            throw new InvalidDataException("Invalid managed reference path");
        string id=managedId.ToString(Invariant);
        var registry=Field(component.Properties,"references");
        var records=Items(Field(registry,"RefIds")).ToList();
        var record=records.SingleOrDefault(r=>r["rid"].Scalar==id);
        if(parts.Length==1)
        {
            // A new type declaration is data only. FieldReader selects concrete
            // types from compiled contracts when it consumes the record.
            int start=text.IndexOf(' ')+1,split=text.LastIndexOf('.');
            if(start<=1 || start>=text.Length || split==text.Length-1 || !reference.IsNull)
                throw new InvalidDataException("Invalid managed reference declaration");
            var tag=V.Mapping(("class",V.Text(text[Math.Max(start,split+1)..])),
                ("ns",V.Text(split>start?text[start..split]:"")),("asm",V.Text(text[..(start-1)])));
            var old=Field(record,"type");
            bool same=old!=null && tag.Entries.All(p=>Field(old,p.Key.Scalar)?.Scalar==p.Value.Scalar);
            if(same)return;
            var replacement=V.Mapping(("rid",V.Text(id)),("type",tag),("data",V.Mapping()));
            if(record==null)records.Add(replacement);
            else records[records.IndexOf(record)]=replacement;
        }
        else
        {
            if(record==null)
            {
                if(!tolerateMissing)throw new InvalidDataException($"Missing managed reference {id}");
                WarnMissing($"Skipped override {path} on component {component.FileId}. Missing managed reference {id}.");
                return;
            }
            var data=Replacement(record["data"],1);
            records[records.IndexOf(record)]=V.Mapping(record.Entries.Select(pair=>
                (pair.Key.Scalar,pair.Key.Scalar=="data"?data:pair.Value)).ToArray());
        }
        component.SetField("references",V.Mapping(("version",V.Text("2")),("RefIds",V.Sequence(records.ToArray()))));
    }
}
