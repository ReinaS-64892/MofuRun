using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Animations;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Constraint.Components;

namespace VRC.SDK3.Avatars;

// The MA converter delegates native component creation and property path
// substitution to the SDK. The graph is serialized, never simulated here.
public static class AvatarDynamicsSetup
{
    public static Func<IConstraint,bool> IsUnityConstraintAutoConverted;
    public static Func<GameObject[],bool,bool> OnConvertUnityConstraintsAcrossGameObjects;

    static readonly Dictionary<Type,Type> Targets=new()
    {
        [typeof(ParentConstraint)]=typeof(VRCParentConstraint),
        [typeof(PositionConstraint)]=typeof(VRCPositionConstraint),
        [typeof(RotationConstraint)]=typeof(VRCRotationConstraint),
        [typeof(ScaleConstraint)]=typeof(VRCScaleConstraint),
        [typeof(AimConstraint)]=typeof(VRCAimConstraint),
        [typeof(LookAtConstraint)]=typeof(VRCLookAtConstraint)
    };

    public static void DoConvertUnityConstraints(IEnumerable<IConstraint> constraints,object clips,bool autoFix)
    {
        foreach(var source in constraints.Cast<Constraint>())
        {
            var type=source.GetType();
            var target=(VRCConstraintBase)source.gameObject.AddComponent(Targets[type]);
            target.enabled=source.enabled;
            target.GlobalWeight=source.weight;
            target.IsActive=source.constraintActive;
            target.Locked=source.locked;
            for(int i=0;i<source.sourceCount;i++)
            {
                var item=source.GetSource(i);
                var parent=source as ParentConstraint;
                target.Sources.Add(new VRCConstraintSource(item.sourceTransform,item.weight,
                    parent?.m_TranslationOffsets.ElementAtOrDefault(i)??Vector3.zero,
                    parent?.m_RotationOffsets.ElementAtOrDefault(i)??Vector3.zero));
            }
            foreach(var field in type.GetFields(BindingFlags.Public|BindingFlags.Instance))
            {
                if(!field.Name.StartsWith("m_",StringComparison.Ordinal))continue;
                if(!TryGetSubstituteAnimationBinding(type,field.Name,out var targetType,out var property,out _)) continue;
                var dest=targetType.GetField(property);
                if(dest?.FieldType==field.FieldType)dest.SetValue(target,field.GetValue(source));
            }
            MofuRun.EditorContext.Current.ConvertConstraint(source,target);
        }
    }

    internal static string SourcePath(int index)=>index<16 ? $"Sources.source{index}" :
        $"Sources.overflowList.Array.data[{index-16}]";

    public static bool TryGetSubstituteAnimationBinding(Type type,string path,out Type newType,out string property,out bool isArray)
    {
        property=null;
        isArray=false;
        if(!Targets.TryGetValue(type,out newType))return false;
        var dot=path.IndexOf('.');
        string field=dot<0 ? path : path[..dot];
        var rest=dot<0?"":path[dot..];
        if(field is "m_Sources" or "m_TranslationOffsets" or "m_RotationOffsets")
        {
            const string prefix=".Array.data[";
            int end=rest.IndexOf(']');
            if(!rest.StartsWith(prefix,StringComparison.Ordinal) || end<=prefix.Length ||
                !int.TryParse(rest.AsSpan(prefix.Length,end-prefix.Length),out int i) || i<0)return false;
            var member=rest[(end+1)..];
            var suffix=field switch
            {
                "m_Sources" when member==".weight"=>".Weight",
                "m_TranslationOffsets"=>".ParentPositionOffset"+member,
                "m_RotationOffsets"=>".ParentRotationOffset"+member,
                _=>null
            };
            if(suffix==null)return false;
            property=SourcePath(i)+suffix;
            isArray=i>=16;
            return true;
        }
        string mapped=field switch
        {
            "m_Enabled"=>"m_Enabled","m_Weight"=>"GlobalWeight","m_Active" or "m_IsContraintActive" or "m_IsConstraintActive"=>"IsActive","m_IsLocked"=>"Locked",
            "m_AimVector"=>"AimAxis","m_UpVector"=>"UpAxis","m_WorldUpObject"=>"WorldUpTransform",
            "m_UpType"=>"WorldUp","m_UseUpObject"=>"UseUpTransform",
            _ when field.StartsWith("m_",StringComparison.Ordinal)=>field[2..].Replace("Translation","Position")
                .Replace("Scaling","Scale").Replace("Affect","Affects"),
            _=>null
        };
        if(mapped==null || mapped!="m_Enabled" && newType.GetField(mapped)==null)return false;
        property=mapped+rest;
        return true;
    }
}
