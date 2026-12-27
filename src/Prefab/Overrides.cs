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

    static void OverrideComponent(SceneComponent component,string path,V mod)
    {
        string[] parts=path.Split('.');
        if(parts.Length>128)throw new InvalidDataException("Excessively deep override path");
        var reference=new ResourceReference(mod["objectReference"]);
        string text=mod["value"].Scalar;
        V Replacement(V current,int i)
        {
            if(i==parts.Length)
            {
                if(!reference.IsNull || current?.Kind==Kind.Mapping || (text=="" && current==null))
                    return V.Reference(reference.FileId,reference.Guid,reference.Type??3);
                return V.Text(text);
            }
            if(parts[i]=="Array" && i+1<parts.Length)
            {
                var values=Items(current).ToList();
                string entry=parts[i+1];
                void Resize(int size)
                {
                    if(size is <0 or >1000000)throw new InvalidDataException("Invalid array size");
                    if(size<values.Count)values.RemoveRange(size,values.Count-size);
                    while(values.Count<size)values.Add(parts[0] switch
                    {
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
        component.SetField(parts[0],Replacement(Field(component.Properties,parts[0]),1));
    }
}
