using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;

namespace UnityEngine;

public enum DurationUnit { Fixed,Normalized }
public readonly record struct AnimatorTransitionInfo(bool anyState,float duration,DurationUnit durationUnit,float normalizedTime);

public partial class Animator
{
    public bool IsInTransition(int layerIndex)=>Sampler.Blending(layerIndex);
    public AnimatorStateInfo GetNextAnimatorStateInfo(int layerIndex)=>Sampler.NextState(layerIndex);
    public AnimatorTransitionInfo GetAnimatorTransitionInfo(int layerIndex)=>Sampler.Transition(layerIndex);
}

internal sealed partial class ControllerSampler
{
    // The graph tracks the destination as soon as its entry behaviours run.
    // Keep the previous state's clock alive until its contribution reaches 0.
    sealed class TransitionClock
    {
        internal AnimatorState Source;
        internal AnimatorStateTransition Edge;
        internal bool Any,Interrupted;
        internal float Phase,Length,Speed,Progress;
    }
    readonly TransitionClock[] transitions;
    readonly float[] elapsed;
    readonly List<Sample> measuring=new();

    internal bool Blending(int layer)=>transitions[clock[layer]]!=null;

    internal AnimatorTransitionInfo Transition(int layer)
    {
        if(transitions[clock[layer]] is not {} t)return default;
        return new(t.Any,t.Edge.duration,t.Edge.hasFixedDuration?DurationUnit.Fixed:DurationUnit.Normalized,t.Progress);
    }

    internal AnimatorStateInfo NextState(int layer)=>Blending(layer)?Destination(layer):default;

    internal AnimatorStateInfo State(int layer)
    {
        if(transitions[clock[layer]] is not {} t)return Destination(layer);
        return new(Animator.StringToHash(t.Source.name),t.Length,t.Phase,t.Speed);
    }

    float Speed(AnimatorState state)=>state.speed*(state.speedParameterActive?Parameters.GetValueOrDefault(state.speedParameter):1);

    // Direct tree lengths include all weighted children. Layers synchronized
    // to another controller layer may influence that layer's clock.
    float MotionLength(int index,AnimatorState state,List<Sample> samples)
    {
        samples.Clear();
        Collect(samples,controller.layers[index].MotionFor(state),1,1,0,0);
        float length=0;
        foreach(var c in samples)
            if(c.Scale!=0)length+=c.Weight*c.Clip.length/MathF.Abs(c.Scale);
        return length;
    }

    float SourceLength(int index,AnimatorState state,out bool loop)
    {
        float length=MotionLength(index,state,measuring);
        loop=measuring.Any(c=>c.Clip.settings.loopTime);
        for(int i=0;i<clock.Length;i++)
            if(clock[i]==index && i!=index && controller.layers[i].syncedLayerAffectsTiming)
                length=Mathf.Lerp(length,MotionLength(i,state,measuring),LayerWeights[i]);
        return length;
    }

    // An exit time is a crossing, not a permanently true comparison. Exit
    // times below one can recur on the next cycle of a looping motion.
    // https://docs.unity3d.com/2022.3/Documentation/Manual/class-Transition.html
    bool Crosses(int index,AnimatorState state,float phase,float exit,out float wait)
    {
        wait=0;
        if(phase==0 && exit==0 && entered[index])return true;
        float length=SourceLength(index,state,out bool loop);
        float rate=Speed(state)/(length>0?length:1);
        float change=elapsed[index]*rate;
        if(change==0)return false;
        float target=exit;
        if(loop && exit<1)
            target+=change>0?MathF.Floor(phase-exit)+1:MathF.Ceiling(phase-exit)-1;
        if(change>0 ? target<=phase || target>phase+change : target>=phase || target<phase+change)return false;
        wait=(target-phase)/rate;
        return true;
    }

    void StartTransition(int index,AnimatorState state,float phase,AnimatorStateTransition edge,bool any,float wait)
    {
        bool interrupted=transitions[index]!=null;
        transitions[index]=null;
        if(interrupted)
            for(int i=0;i<clock.Length;i++)
                if(clock[i]==index)interruptedPoses[i]=edge.duration>0?poses[i].Copy():null;
        if(edge.duration>0)
        {
            transitions[index]=new()
            {
                Source=state,Phase=phase,Speed=Speed(state),Length=SourceLength(index,state,out _),
                Edge=edge,Any=any,Interrupted=interrupted
            };
        }
        times[index]=edge.offset;
        elapsed[index]-=wait;
        entered[index]=true;
    }

    void AdvanceTransition(int index,float delta)
    {
        if(transitions[index] is not {} t)return;
        t.Speed=Speed(t.Source);
        float rate=t.Speed/(t.Length>0?t.Length:1);
        t.Phase+=delta*rate;
        float amount=t.Edge.hasFixedDuration?elapsed[index]:elapsed[index]*MathF.Abs(rate);
        t.Progress=Math.Clamp(t.Progress+amount/t.Edge.duration,0,1);
    }

    sealed class Pose
    {
        internal readonly Dictionary<EditorCurveBinding,float> Values=new();
        internal readonly Dictionary<EditorCurveBinding,(float Weight,Object Value)> Objects=new();
        internal Pose Copy()
        {
            var pose=new Pose();
            foreach(var (key,value) in Values)pose.Values.Add(key,value);
            foreach(var (key,value) in Objects)pose.Objects.Add(key,value);
            return pose;
        }
    }

    readonly Pose[] poses,interruptedPoses;
    readonly Pose outgoing=new();

    static void AlignRotations(Pose source,Pose target)
    {
        // q and -q represent the same orientation. Interpolating across
        // hemispheres would take the long way around or yield a zero vector.
        foreach(var w in target.Values.Keys)
        {
            if(w.type!=typeof(Transform) || w.propertyName is not ("m_LocalRotation.w" or "localRotation.w"))continue;
            bool prefixed=w.propertyName[0]=='m';
            var x=w with {propertyName=prefixed?"m_LocalRotation.x":"localRotation.x"};
            var y=w with {propertyName=prefixed?"m_LocalRotation.y":"localRotation.y"};
            var z=w with {propertyName=prefixed?"m_LocalRotation.z":"localRotation.z"};
            bool Read(Pose pose,out Quaternion q)
            {
                if(pose.Values.TryGetValue(x,out var a) && pose.Values.TryGetValue(y,out var b) &&
                    pose.Values.TryGetValue(z,out var c) && pose.Values.TryGetValue(w,out var d))
                {
                    q=new(a,b,c,d);
                    return true;
                }
                q=default;
                return false;
            }
            if(!Read(source,out var from) || !Read(target,out var to) || Quaternion.Dot(from,to)>=0)continue;
            target.Values[x]=-to.x;
            target.Values[y]=-to.y;
            target.Values[z]=-to.z;
            target.Values[w]=-to.w;
        }
    }

    void SamplePose(int i,AnimatorState state,float normalized,Pose pose)
    {
        float phase=state.timeParameterActive ? Parameters.GetValueOrDefault(state.timeParameter) : normalized;
        phase+=state.cycleOffsetParameterActive ? Parameters.GetValueOrDefault(state.cycleOffsetParameter) : state.cycleOffset;
        pose.Values.Clear();
        pose.Objects.Clear();
        foreach(var c in layers[i])
        {
            var childPhase=(c.Scale<0 ? 1-phase : c.Scale==0 ? 0 : phase)+c.Offset;
            if(c.Clip.settings.loopTime)childPhase=Mathf.Repeat(childPhase,1);
            var time=childPhase*c.Clip.length;
            foreach(var (binding,curve) in c.Clip.curves)
                if(Included(i,binding))pose.Values[binding]=pose.Values.GetValueOrDefault(binding)+curve.Evaluate(time)*c.Weight;

            // Object references are discrete. Select the last key at
            // or before the sample and the strongest contributing motion.
            foreach(var (binding,keys) in c.Clip.objectCurves)
            {
                if(!Included(i,binding) || keys.Length==0 || c.Weight<pose.Objects.GetValueOrDefault(binding).Weight)continue;
                int key=keys.Length-1;
                while(key>0 && keys[key].time>time)key--;
                pose.Objects[binding]=(c.Weight,keys[key].value);
            }
        }
    }

    void CrossFade(int index,TransitionClock transition)
    {
        var current=poses[index];
        // Interruptions begin from the last blended pose. Normal transitions
        // advance both clips independently, with a shared clock for sync layers.
        var source=transition.Interrupted?interruptedPoses[index]:outgoing;
        if(!transition.Interrupted)
        {
            MotionLength(index,transition.Source,layers[index]);
            SamplePose(index,transition.Source,transition.Phase,source);
        }
        AlignRotations(source,current);
        bool additive=controller.layers[index].blendingMode==AnimatorLayerBlendingMode.Additive;
        float Baseline(EditorCurveBinding key)=>additive?0:frame.GetValueOrDefault(key,authored.GetValueOrDefault(key));
        float weight=transition.Progress;
        foreach(var (key,to) in current.Values)
        {
            float from=source.Values.TryGetValue(key,out var initial)?initial:Baseline(key);
            current.Values[key]=Mathf.Lerp(from,to,weight);
        }
        foreach(var (key,from) in source.Values)
            if(!current.Values.ContainsKey(key))
                current.Values[key]=states[index].writeDefaultValues?Mathf.Lerp(from,Baseline(key),weight):from;

        // Object references switch at the midpoint, without interpolating
        // between the IDs of the two materials.
        if(weight<.5f)
        {
            current.Objects.Clear();
            foreach(var (key,value) in source.Objects)current.Objects.Add(key,value);
        }
    }
}
