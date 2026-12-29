using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Unilacrum;
using F=Unilacrum.SnapshotField;
using PlayerCurves=Unilacrum.Prefabs.AvatarPlayback;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    static ObjectSnapshot WriteMask(AvatarMask mask,string key)=>new(key,"AvatarMask",[
        S("name",mask.name),Vec("body","bool",mask.body.Select(value=>B("data",value))),
        Vec("transforms","TransformMask",mask.m_Elements.Select(e=>Row("TransformMask",S("path",e.m_Path),B("active",e.m_Weight>0))))]);

    static F BindingTarget(EditorCurveBinding binding,F source=null)
    {
        var property=binding.propertyName;
        if(source!=null && source.Children.TextOf("property")==property &&
           AnimationType(source["target"].Children)==binding.type)
        {
            var fields=source["target"].Children;
            // Older packages stored ordinary field hashes even for specialized
            // renderer, light, particle and constraint bindings. Preserve explicit custom data.
            int originalType=fields.IntOf("class");
            if(binding.isPPtrCurve || fields.IntOf("custom")!=0 ||
                originalType is not (23 or 25 or 96 or 108 or 120 or 137 or 198 or 199) &&
                !BuiltinComponents.NativeConstraints.ContainsKey(originalType))
                return source["target"];
        }
        int type=binding.type==typeof(GameObject)?1:binding.type==typeof(Transform)?4:
            binding.type==typeof(MeshRenderer)?23:binding.type==typeof(Renderer)?25:
            binding.type==typeof(Animator)?95:binding.type==typeof(SkinnedMeshRenderer)?137:
            BuiltinComponents.NativeComponents.ContainsValue(binding.type)?BuiltinComponents.NativeComponents.Single(p=>p.Value==binding.type).Key:
            BuiltinComponents.NativeConstraints.ContainsValue(binding.type) ?
            BuiltinComponents.NativeConstraints.Single(p=>p.Value==binding.type).Key:typeof(MonoBehaviour).IsAssignableFrom(binding.type)?114:
            throw new NotSupportedException($"Cannot save animation on {binding.type.Name}");
        int attribute=Animator.StringToHash(property);
        int custom=0;
        if(type==4)
        {
            attribute=property.Split('.')[0] switch
            {
                "m_LocalPosition"=>1,"m_LocalRotation"=>2,"m_LocalScale"=>3,
                "localEulerAnglesRaw" or "localEulerAngles" or "localEulerAnglesBaked"=>4,
                _=>throw new NotSupportedException($"Unknown transform property '{property}'")
            };
            if(attribute==4)custom=4;
        }
        else if(!binding.isPPtrCurve)
            return PlayerCurves.NumericTarget(type,property,type==114?binding.type.FullName:"");
        else if(binding.isPPtrCurve && TrySlot(property,out var slot))
        {
            attribute=slot;
            custom=21;
        }
        return F.Group("target","Property",[I("class",type),I("attribute",attribute),I("custom",custom),
            S("script",type==114?binding.type.FullName:"")]);
    }

    F WriteFloatCurve(EditorCurveBinding binding,AnimationCurve curve,float rate)
    {
        var result=new List<F>{S("path",binding.path),S("property",binding.propertyName),BindingTarget(binding,curve.Track)};
        var keys=curve.keys;
        if(keys.Any(k=>k.weightedMode!=WeightedMode.None))
        {
            var source=keys.Select(k=>new AnimatorKey(k.time,k.value,k.inTangent,k.outTangent,k.tangentMode,
                (CurveWeights)k.weightedMode,k.inWeight,k.outWeight)).ToList();
            result.Add(PlayerCurves.SampleWeightedKeys(source,rate));
            result.Add(PlayerCurves.PackWeightedKeys(source));
        }
        else
        {
            // Preserve unweighted floating point data verbatim, including
            // non-finite values used by some optimizer control clips.
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            foreach(var key in keys)
            {
                writer.Write(key.time);
                writer.Write(key.value);
                writer.Write(key.inTangent);
                writer.Write(key.outTangent);
            }
            result.Add(F.Scalar("keys","float4[]",stream.ToArray()));
        }
        if(curve.Track!=null)result.AddRange(curve.Track.Children.Where(f=>
            f.Name!=PlayerCurves.WeightedKeys && result.All(x=>x.Name!=f.Name)));
        return Row("Curve",result.ToArray());
    }

    F WriteObjectCurve(EditorCurveBinding binding,ObjectReferenceKeyframe[] curve)
    {
        if(!TrySlot(binding.propertyName,out _))throw new NotSupportedException("Expected material animation at "+binding.propertyName);
        var frames=curve.Select(frame=>Row("MaterialKey",N("time",frame.time),
            Link("material","Material",frame.value ? ExportMaterial((Material)frame.value) : "")));
        return Row("MaterialCurve",S("path",binding.path),S("property",binding.propertyName),BindingTarget(binding),Vec("frames","MaterialKey",frames));
    }

    ObjectSnapshot WriteClip(AnimationClip clip,string key)
    {
        var source=clip.Origin?.Fields ?? [];
        var b=clip.localBounds;
        var bounds=new[]{b.center.x,b.center.y,b.center.z,b.extents.x,b.extents.y,b.extents.z};
        var fields=new List<F>
        {
            S("name",clip.name),S("assetPath",source.TextOf("assetPath")),N("rate",clip.frameRate),I("wrap",(int)clip.wrapMode),
            N("start",source.FloatOf("start")),N("stop",source.FloatOf("stop",clip.length)),B("loop",clip.settings.loopTime),
            Vec("bounds","float",bounds.Select(v=>N("data",v))),
            Vec("curves","Curve",clip.curves.Where(p=>p.Value.length>0).Select(p=>WriteFloatCurve(p.Key,p.Value,clip.frameRate))),
            Vec("materialCurves","MaterialCurve",clip.objectCurves.Where(p=>p.Value.Length>0).Select(p=>WriteObjectCurve(p.Key,p.Value))),
            B("m_UseHighQualityCurve",clip.m_UseHighQualityCurve)
        };
        if(clip.legacy)fields.Add(B("legacy",true));
        if(clip.settings.additiveReferencePoseClip)
        {
            fields.Add(Link("additiveReferencePoseClip","AnimationClip",AssetKey(clip.settings.additiveReferencePoseClip)));
            fields.Add(N("additiveReferencePoseTime",clip.settings.additiveReferencePoseTime));
            fields.Add(B("hasAdditiveReferencePose",clip.settings.hasAdditiveReferencePose));
        }
        if(clip.events.Length!=0)
            fields.Add(Vec("events","AnimationEvent",clip.events.Select(e=>Row("AnimationEvent",
                N("time",e.time),S("functionName",e.functionName),S("stringParameter",e.stringParameter),
                N("floatParameter",e.floatParameter),I("intParameter",e.intParameter),I("messageOptions",e.messageOptions)))));
        fields.AddRange(source.Where(f=>f.Name is not ("events" or "hasAdditiveReferencePose" or "additiveReferencePoseClip" or
            "additiveReferencePoseTime") && fields.All(x=>x.Name!=f.Name)));
        foreach(var name in new[]{"orientation","level","cycle"})
            if(fields.Find(f=>f.Name==name)==null)fields.Add(N(name,0));
        foreach(var name in new[]{"mirror","blend","blendOrientation","blendY","blendXZ","keepOrientation","keepY","keepXZ",
            "feet","generic","motion","humanMotion"})
            if(fields.Find(f=>f.Name==name)==null)fields.Add(B(name,name=="keepY"));
        return new(key,"AnimationClip",fields);
    }
}
