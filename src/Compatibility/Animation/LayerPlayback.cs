using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase;

namespace UnityEngine;

public partial class Animator
{
    public int layerCount=>Sampler.LayerWeights.Length;
    public string GetLayerName(int layerIndex)=>Sampler.LayerName(layerIndex);
    public int GetLayerIndex(string layerName)
    {
        for(int i=0;i<layerCount;i++)if(GetLayerName(i)==layerName)return i;
        return -1;
    }
    public void SetLayerWeight(int layerIndex,float weight)=>Sampler.BlendLayer(layerIndex,weight,0);
    public float GetLayerWeight(int layerIndex)=>Sampler.LayerWeights[layerIndex];
}

internal sealed partial class ControllerSampler
{
    internal readonly float[] LayerWeights;
    readonly record struct Fade(float From,float To,float Duration,float Time);
    readonly Fade[] fades;
    readonly Dictionary<EditorCurveBinding,float> authored=new();
    readonly HashSet<string>[] masks;

    internal string LayerName(int index)=>controller.layers[index].name;

    internal void BlendLayer(int index,float weight,float duration)
    {
        if(index<=0 || index>=LayerWeights.Length)return;
        float target=Math.Clamp(weight,0,1);
        fades[index]=new(LayerWeights[index],target,duration,0);
        if(duration<=0)LayerWeights[index]=target;
    }

    // The explicit sampler evaluates one controller. Controls addressed to
    // a different playable must not change an identically numbered layer.
    void ControlLayer(VRC_AnimatorLayerControl control)
    {
        var descriptor=animator.avatarRoot.GetComponent<VRCAvatarDescriptor>();
        if(!descriptor)return;
        var target=control.playable switch
        {
            VRC_AnimatorLayerControl.BlendableLayer.Action=>VRCAvatarDescriptor.AnimLayerType.Action,
            VRC_AnimatorLayerControl.BlendableLayer.Additive=>VRCAvatarDescriptor.AnimLayerType.Additive,
            VRC_AnimatorLayerControl.BlendableLayer.Gesture=>VRCAvatarDescriptor.AnimLayerType.Gesture,
            VRC_AnimatorLayerControl.BlendableLayer.FX=>VRCAvatarDescriptor.AnimLayerType.FX,
            _=>VRCAvatarDescriptor.AnimLayerType.Deprecated0
        };
        if(descriptor.baseAnimationLayers.Any(l=>l.type==target &&
            (l.animatorController==Source || l.animatorController==controller)))
            BlendLayer(control.layer,control.goalWeight,control.blendDuration);
    }

    void AdvanceLayers(float delta)
    {
        for(int i=1;i<fades.Length;i++)
        {
            var fade=fades[i];
            if(fade.Time>=fade.Duration)continue;
            float time=Math.Clamp(fade.Time+delta,0,fade.Duration);
            LayerWeights[i]=Mathf.Lerp(fade.From,fade.To,time/fade.Duration);
            fades[i]=fade with {Time=time};
        }
    }

    bool Included(int layer,EditorCurveBinding key)=>masks[layer]==null ||
        key.type==typeof(Animator) && string.IsNullOrEmpty(key.path) || masks[layer].Contains(key.path??"");

    // An override layer with no preceding curve blends with the authored
    // value, which can be non-zero for positions, scale or visibility.
    float AuthoredValue(EditorCurveBinding key)
    {
        var target=AnimationUtility.ResolvePlaybackTarget(animator.avatarRoot.gameObject,key);
        if(!target)return 0;
        string name=key.propertyName;
        if(target is Transform t && name.Length!=0)
        {
            int i=name[^1] switch {'x'=>0,'y'=>1,'z'=>2,'w'=>3,_=>-1};
            if(i<0)return 0;
            if(name.StartsWith("m_LocalRotation.") || name.StartsWith("localRotation."))
            {
                var q=t.localRotation;
                return i switch {0=>q.x,1=>q.y,2=>q.z,_=>q.w};
            }
            var v=name.StartsWith("m_LocalScale.") || name.StartsWith("localScale.")?t.localScale:
                name.StartsWith("localEulerAngles")?t.localEulerAngles:t.localPosition;
            return i switch {0=>v.x,1=>v.y,2=>v.z,_=>0};
        }
        if(name=="m_IsActive" && target is GameObject go)return go.activeSelf?1:0;
        if(name=="m_Enabled" && target is Renderer renderer)return renderer.enabled?1:0;
        if(target is SkinnedMeshRenderer skin && skin.sharedMesh && name.StartsWith("blendShape.",StringComparison.Ordinal))
        {
            int index=skin.sharedMesh.GetBlendShapeIndex(name["blendShape.".Length..]);
            return index<0?0:skin.GetBlendShapeWeight(index);
        }
        using var data=new SerializedObject(target);
        var property=data.FindProperty(name);
        return property?.propertyType switch
        {
            SerializedPropertyType.Float=>property.floatValue,
            SerializedPropertyType.Boolean=>property.boolValue?1:0,
            _=>0
        };
    }
}
