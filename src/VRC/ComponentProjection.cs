using System;
using System.Linq;
using System.IO;
using UnityEngine;
using Unilacrum;
using Unilacrum.AssetBundle;
using F=Unilacrum.SnapshotField;
using V=Unilacrum.ComponentValue;
using PlayerField=Unilacrum.AssetBundle.TypeTree.PlayerField;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // Project fields to the precise component order, reference types and
    // element types expected by the Unilacrum writer, including empty lists.
    ObjectSnapshot ProjectComponent(Behaviour component,string key)
    {
        var type=component.GetType().Name;
        var layout=ComponentLayout.ManagedLayout(type);
        var data=V.Mapping(ScriptMembers(component).ToArray());

        F Project(PlayerField spec,V value)
        {
            var name=spec.Name;
            var source=spec.Source;
            if(spec.Element is {} element)
                return F.Group(name,source,Items(value).Select(item=>Project(element,item)),element.Source);
            if(source.StartsWith("PPtr<",StringComparison.Ordinal))
                return F.Reference(name,source,Field(value,"$snapshot")?.Scalar??"");
            if(spec.Members.Length>0)
                return F.Group(name,source,spec.Members.Select(child=>Project(child,Field(value,child.Name))));
            if(value==null)throw new InvalidDataException($"Missing {type}.{name} ({source})");
            return source switch
            {
                "bool"=>B(name,ReadBool(value)), "string"=>S(name,value.Scalar),
                "float"=>N(name,float.Parse(value.Scalar,Invariant)),
                "int" or "Enum"=>F.Scalar(name,source,int.Parse(value.Scalar,Invariant)),
                _=>throw new NotSupportedException($"Unsupported {type}.{name} ({source})")
            };
        }
        var fields=layout.Fields.Select(f=>Project(f,Field(data,f.Name))).Prepend(B("m_Enabled",component.enabled));
        return new(key,type,fields,layout.Identity.Namespace,layout.Identity.Assembly);
    }

    void StoreGeneratedComponent(Component component,ObjectSnapshot data)
    {
        component.gameObject.Node.AddSnapshot(data);
        snapshotTargets.Add(data.Key,component);
        snapshots.Add(component,data);
    }
}
