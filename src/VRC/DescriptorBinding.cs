using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unilacrum;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using F=Unilacrum.SnapshotField;
using V=Unilacrum.ComponentValue;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    static readonly FieldInfo[] descriptorSettings=typeof(VRCAvatarDescriptor)
        .GetFields(BindingFlags.Instance|BindingFlags.Public)
        .Where(f=>f.DeclaringType.Namespace.StartsWith("VRC.",StringComparison.Ordinal) &&
            f.Name is not ("customizeAnimationLayers" or "specialAnimationLayers" or "baseAnimationLayers"
                or "customExpressions" or "expressionsMenu" or "expressionParameters")).ToArray();

    ObjectSnapshot Settings(VRCAvatarDescriptor descriptor)
    {
        var fields=descriptorSettings.Select(f=>(f.Name,Value:f.GetValue(descriptor))).Where(p=>p.Value!=null);
        return ScriptData("AvatarDescriptor",nameof(VRCAvatarDescriptor),fields.Select(p=>(p.Name,ScriptValue(p.Value))));
    }

    // Give SDK lists the player types, including empty arrays. For a raw
    // descriptor, resolve scene pointers back to local IDs only on write.
    V ToLocalValue(F field)
    {
        if(field.IsReference)
        {
            string key=field.GetValue<string>();
            if(key.Length==0)return V.Reference(0);
            var obj=SnapshotTarget(key,field.TypeName switch
            {
                "PPtr<$Transform>"=>typeof(Transform),
                "PPtr<$SkinnedMeshRenderer>"=>typeof(SkinnedMeshRenderer),
                "PPtr<$GameObject>"=>typeof(GameObject),
                _=>throw new NotSupportedException("Cannot convert "+field.TypeName+" to a local reference")
            });
            return V.Reference(LocalFileId(obj));
        }
        if(field.IsArray)return V.Sequence(field.Children.Select(ToLocalValue).ToArray());
        if(field.Value!=null)return RawValue(field);
        return V.Mapping(field.Children.Select(f=>(f.Name,ToLocalValue(f))).ToArray());
    }

    internal void PrepareRendererMappings()
    {
        var descriptor=Root.GetComponent<VRCAvatarDescriptor>();
        if(!descriptor)return;
        // AAO looks up missing renderer references by instance ID before
        // testing the result for Unity null. These tombstones compare equal
        // to null and serialize as a zero file ID. They never enter the scene.
        if(descriptor.lipSync is VRC.SDKBase.VRC_AvatarDescriptor.LipSyncStyle.JawFlapBlendShape
            or VRC.SDKBase.VRC_AvatarDescriptor.LipSyncStyle.VisemeBlendShape)
            descriptor.VisemeSkinnedMesh??=new(){destroyed=true};
        if(descriptor.enableEyeLook && descriptor.customEyeLookSettings.eyelidType==VRCAvatarDescriptor.EyelidType.Blendshapes)
            descriptor.customEyeLookSettings.eyelidsSkinnedMesh??=new(){destroyed=true};
        if(descriptor.enableFaceTracking)
            for(int i=0;i<descriptor.faceTrackingMeshes.Count;i++)
                descriptor.faceTrackingMeshes[i]??=new(){destroyed=true};
    }

    void TrackDescriptor()
    {
        var descriptor=Root.GetComponent<VRCAvatarDescriptor>();
        if(!descriptor)return;
        var before=Settings(descriptor);
        saveSdkChanges.Add(()=>
        {
            if(!descriptor)return;
            var after=Settings(descriptor);
            var changed=after.Fields.Where(f=>!f.Data.Equals(before.Fields.Find(f.Name)?.Data)).ToDictionary(f=>f.Name);
            if(changed.Count==0)return;
            var raw=descriptor.Source;
            if(raw!=null)
            {
                foreach(var (name,field) in changed)
                {
                    if(name=="customEyeLookSettings" && Field(raw.Properties,name) is {} existing)
                    {
                        var values=existing.Entries.ToDictionary(p=>p.Key.Scalar,p=>p.Value);
                        foreach(var child in field.Children)
                            if(!child.Data.Equals(before[name][child.Name].Data))values[child.Name]=ToLocalValue(child);
                        raw.SetField(name,V.Mapping(values.Select(p=>(p.Key,p.Value)).ToArray()));
                    }
                    else raw.SetField(name,ToLocalValue(field));
                }
                return;
            }
            var previous=Root.Node.Snapshots.TryGetValue(after.Key,out var source)?new ObjectSnapshot(source.Data):null;
            var output=previous?.Fields.ToDictionary(f=>f.Name) ?? new();
            if(changed.Keys.Any(n=>n.StartsWith("collider_",StringComparison.Ordinal)))
                foreach(var f in after.Fields.Where(f=>f.Name.StartsWith("collider_",StringComparison.Ordinal)))
                    output.TryAdd(f.Name,f);
            foreach(var (name,field) in changed)
            {
                if(name=="customEyeLookSettings" && output.TryGetValue(name,out var existing))
                {
                    var values=field.Children.ToDictionary(f=>f.Name);
                    foreach(var old in existing.Children)
                        if(!values.TryGetValue(old.Name,out var item) || item.Data.Equals(before[name][old.Name].Data))
                            values[old.Name]=old;
                    output[name]=F.Group(name,field.TypeName,values.Values);
                }
                else output[name]=field;
            }
            output.TryAdd("m_Enabled",after["m_Enabled"]);
            Store(new(after.Key,after.TypeName,output.Values,after.TypeNamespace,after.AssemblyName,previous?.MonoScriptAssemblyName??""));
        });
    }
}
