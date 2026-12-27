using System;
using System.Collections.Generic;
using nadena.dev.modular_avatar.core.editor;
using nadena.dev.modular_avatar.core;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.SDKBase;
using Change=VRC.SDKBase.VRC_AvatarParameterDriver.ChangeType;
using Parameter=VRC.SDKBase.VRC_AvatarParameterDriver.Parameter;
using Kind=UnityEngine.AnimatorControllerParameterType;

namespace UnityEngine;

// Explicit CPU playback represents a local avatar. No state behaviour is
// evaluated when importing, optimizing or exporting a controller.
// https://creators.vrchat.com/avatars/state-behaviors/#avatar-parameter-driver
internal sealed partial class ControllerSampler
{
    readonly Dictionary<string,Kind> parameterTypes=new(StringComparer.Ordinal);
    System.Random random;

    StateMachineBehaviour[] StateBehaviours(int index,UnityEditor.Animations.AnimatorState state)
    {
        if(!state)return [];
        if(clock[index]==index)return state.behaviours;
        // Only explicitly overridden behaviours belong to a synced layer.
        var layer=controller.layers[index];
        return layer.HasOverrideBehaviours(state)?layer.GetOverrideBehaviours(state):[];
    }

    void EnterStates(float delta)
    {
        for(int i=0;i<states.Length;i++)
        {
            if(!entered[i])continue;
            float start=delta-elapsed[clock[i]];
            foreach(var behaviour in StateBehaviours(i,previousStates[i]))
                if(behaviour is VRC_AnimatorPlayAudio audio)AudioCue(audio,false,start);
            foreach(var behaviour in StateBehaviours(i,states[i]))
                if(behaviour is VRC_AvatarParameterDriver driver)Drive(driver);
                else if(behaviour is VRC_AnimatorLayerControl control)ControlLayer(control);
                else if(behaviour is VRC_AnimatorPlayAudio audio)AudioCue(audio,true,start);
        }
        AdvanceAudio(delta);
    }

    void Drive(VRC_AvatarParameterDriver driver)
    {
        var expressions=animator.avatarRoot.GetComponent<VRCAvatarDescriptor>()?.expressionParameters;
        foreach(var op in driver.parameters)
        {
            if(op==null || string.IsNullOrEmpty(op.name) || ParameterPolicy.VRCSDKParameters.Contains(op.name))continue;
            var expression=expressions?.FindParameter(op.name);
            if(!parameterTypes.TryGetValue(op.name,out var type))
            {
                if(expression==null)continue;
                type=expression.valueType switch
                {
                    VRCExpressionParameters.ValueType.Bool=>Kind.Bool,
                    VRCExpressionParameters.ValueType.Int=>Kind.Int,
                    _=>Kind.Float
                };
            }
            float value;
            switch(op.type)
            {
                case Change.Set:
                    value=op.value;
                    break;
                case Change.Add when type is Kind.Int or Kind.Float:
                    value=Parameters.GetValueOrDefault(op.name,expression?.defaultValue??0)+op.value;
                    break;
                case Change.Copy:
                    if(string.IsNullOrEmpty(op.source) || ParameterPolicy.VRCSDKParameters.Contains(op.source))continue;
                    if(!Parameters.TryGetValue(op.source,out value))
                    {
                        if(expressions?.FindParameter(op.source) is not {} source)continue;
                        value=source.defaultValue;
                    }
                    if(op.convertRange)
                    {
                        float t=op.sourceMax==op.sourceMin?0:(value-op.sourceMin)/(op.sourceMax-op.sourceMin);
                        value=op.destMin+(op.destMax-op.destMin)*Math.Clamp(t,0,1);
                    }
                    break;
                case Change.Random:
                    value=RandomValue(op,type);
                    break;
                default:continue;
            }
            value=type switch
            {
                Kind.Bool or Kind.Trigger=>value==0?0:1,
                Kind.Int=>MathF.Floor(value),
                _=>value
            };
            if(expression!=null && type is Kind.Int or Kind.Float)
                value=ParameterConfig.ResolveClampedValue(value,
                    type==Kind.Int?ParameterSyncType.Int:ParameterSyncType.Float,
                    expression.GetBitWidthByType(),expression.flippedRepresentation);
            Parameters[op.name]=value;
        }
    }

    float RandomValue(Parameter op,Kind type)
    {
        // A repeatable local stream makes replay tests reproducible.
        random??=new System.Random(0);
        if(type is Kind.Bool or Kind.Trigger)return random.NextSingle()<op.chance?1:0;
        float min=Math.Min(op.valueMin,op.valueMax),max=Math.Max(op.valueMin,op.valueMax);
        if(type==Kind.Float)return min+(max-min)*random.NextSingle();
        long start=int.CreateSaturating(MathF.Floor(min)),end=int.CreateSaturating(MathF.Floor(max));
        if(start==end)return start;
        if(op.preventRepeats && Parameters.TryGetValue(op.name,out var last) && last>=start && last<=end)
        {
            long next=random.NextInt64(start,end);
            return next>=last?next+1:next;
        }
        return random.NextInt64(start,end+1);
    }
}
