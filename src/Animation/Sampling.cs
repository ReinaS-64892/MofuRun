using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;

namespace UnityEngine;

public enum AnimatorCullingMode { AlwaysAnimate,CullUpdateTransforms,CullCompletely }

public partial class Animator
{
    // Synchronous evaluation of the float layers emitted by MA's reactive
    // backend. No frame loop runs during builds. AAO calls Rebind(false)
    // while collecting the avatar root and must not sample the controller.
    public AnimatorCullingMode cullingMode;
    ControllerSampler sampler;
    public void Rebind()=>Rebind(true);
    public void Rebind(bool writeDefaultValues)
    {
        if(!gameObject.activeInHierarchy)return;
        BindAvatarRoot();
        if(writeDefaultValues)sampler=null;
    }

    ControllerSampler Sampler
    {
        get
        {
            if(sampler==null || sampler.Source!=runtimeAnimatorController)
                sampler=new ControllerSampler(this,runtimeAnimatorController);
            return sampler;
        }
    }
    public AnimatorControllerParameter[] parameters=>runtimeAnimatorController is AnimatorController c ? c.parameters : [];
    public void SetInteger(string name,int value)=>SetFloat(name,value);
    public void SetBool(string name,bool value)=>SetFloat(name,value?1:0);
    public void SetTrigger(string name)=>SetBool(name,true);
    public void ResetTrigger(string name)=>SetBool(name,false);
    public void SetFloat(string name,float value)=>Sampler.Parameters[name]=value;
    public float GetFloat(string name)=>Sampler.Parameters.GetValueOrDefault(name);
    public AnimatorStateInfo GetCurrentAnimatorStateInfo(int layerIndex)=>Sampler.State(layerIndex);
    public void Update(float deltaTime)=>Sampler.Evaluate(deltaTime);
}

internal sealed class ControllerSampler
{
    internal readonly RuntimeAnimatorController Source;
    internal readonly Dictionary<string,float> Parameters=new(StringComparer.Ordinal);
    readonly Dictionary<EditorCurveBinding,float> parameterDefaults=new();
    readonly Animator animator;
    readonly MofuRun.ConstraintSampler constraints;
    readonly AnimatorController controller;
    readonly AnimatorState[] states;
    readonly float[] times;
    readonly Dictionary<EditorCurveBinding,float> frame=new(),layerValues=new();

    internal ControllerSampler(Animator owner,RuntimeAnimatorController source)
    {
        animator=owner;
        constraints=new(owner.avatarRoot);
        Source=source;
        controller=source as AnimatorController;
        if(!controller && source)throw new NotSupportedException("Sampling controller "+source.GetType().Name);
        int count=controller?.layers.Length??0;
        states=new AnimatorState[count];
        times=new float[count];
        foreach(var p in controller?.parameters??[])Parameters[p.name]=p.type switch
        {
            AnimatorControllerParameterType.Float=>p.defaultFloat,
            AnimatorControllerParameterType.Int=>p.defaultInt,
            _=>p.defaultBool?1:0
        };
        foreach(var clip in controller?.animationClips??[])
            foreach(var curve in clip.curves.Keys)
                if(curve.type==typeof(Animator) && curve.path=="")
                    parameterDefaults.TryAdd(curve,Parameters.GetValueOrDefault(curve.propertyName));
    }

    internal AnimatorStateInfo State(int layer)=>new(states[layer] ? Animator.StringToHash(states[layer].name) : 0);

    bool Applies(AnimatorTransitionBase transition)
    {
        if(transition.mute)return false;
        foreach(var condition in transition.conditions)
        {
            float value=Parameters.GetValueOrDefault(condition.parameter);
            bool match=condition.mode switch
            {
                AnimatorConditionMode.If=>value>.5f,
                AnimatorConditionMode.IfNot=>value<=.5f,
                AnimatorConditionMode.Equals=>value==condition.threshold,
                AnimatorConditionMode.NotEqual=>value!=condition.threshold,
                AnimatorConditionMode.Greater=>value>condition.threshold,
                AnimatorConditionMode.Less=>value<condition.threshold,
                _=>false
            };
            if(!match)return false;
        }
        return true;
    }

    AnimatorState Enter(AnimatorStateMachine machine)
    {
        for(int depth=0;machine && depth<128;depth++)
        {
            var entry=machine.entryTransitions.FirstOrDefault(Applies);
            if(!entry)return machine.defaultState;
            if(entry.destinationState)return entry.destinationState;
            machine=entry.destinationStateMachine;
        }
        throw new InvalidOperationException("Invalid animator entry");
    }

    AnimatorState Step(int index,AnimatorStateMachine machine)
    {
        var current=states[index];
        if(!current)return Enter(machine);
        foreach(var edge in machine.anyStateTransitions.Concat(current.transitions))
        {
            if(!edge.canTransitionToSelf && edge.destinationState==current)continue;
            if(edge.hasExitTime && times[index]<edge.exitTime*(current.motion is AnimationClip clip ? clip.length : 1))continue;
            if(!Applies(edge))continue;
            times[index]=0;
            if(edge.isExit)return Enter(machine);
            return edge.destinationState ? edge.destinationState : Enter(edge.destinationStateMachine);
        }
        return current;
    }

    // All conditions and direct weights use the same previous frame of
    // parameters. Applying animated parameters eagerly breaks counters and
    // turns delayed signals into combinational feedback.
    internal void Evaluate(float delta)
    {
        frame.Clear();
        // Unweighted parameter curves fall back to the controller default.
        // Manually driven parameters with no curves retain their last value.
        foreach(var (key,value) in parameterDefaults)frame[key]=value;
        for(int i=0;i<states.Length;i++)
        {
            var layer=controller.layers[i];
            if(!layer.stateMachine)continue;
            var state=states[i]=Step(i,layer.stateMachine);
            if(!state)continue;
            float speed=state.speed*(state.speedParameterActive?Parameters.GetValueOrDefault(state.speedParameter):1);
            times[i]+=delta*speed;
            var time=state.timeParameterActive && state.motion is AnimationClip timed
                ? Parameters.GetValueOrDefault(state.timeParameter)*timed.length : times[i];
            layerValues.Clear();
            Sample(state.motion,time,1,0);
            float weight=i==0?1:layer.defaultWeight;
            if(weight==0)continue;
            foreach(var (binding,value) in layerValues)
            {
                float previous=frame.GetValueOrDefault(binding);
                frame[binding]=layer.blendingMode==AnimatorLayerBlendingMode.Additive ? previous+value*weight :
                    weight==1 ? value : previous+(value-previous)*weight;
            }
        }
        foreach(var (binding,value) in frame)Apply(binding,value);
        constraints.Evaluate(delta);
    }

    void Sample(Motion motion,float time,float weight,int depth)
    {
        if(!motion || weight==0)return;
        if(depth>128)throw new InvalidOperationException("Nested blend tree limit exceeded");
        if(motion is AnimationClip clip)
        {
            if(clip.settings.loopTime && clip.length>0)time%=clip.length;
            foreach(var (binding,curve) in clip.curves)
                layerValues[binding]=layerValues.GetValueOrDefault(binding)+curve.Evaluate(time)*weight;
            return;
        }
        var tree=(BlendTree)motion;
        var children=tree.children;
        if(children.Length==0)return;
        void Child(ChildMotion child,float factor)=>Sample(child.motion,time*child.timeScale,weight*factor,depth+1);
        if(tree.blendType==BlendTreeType.Direct)
        {
            float Factor(ChildMotion child)=>Math.Max(0,Parameters.GetValueOrDefault(child.directBlendParameter??""));
            float total=tree.m_NormalizedBlendValues?Math.Max(1,children.Sum(Factor)):1;
            foreach(var child in children)Child(child,Factor(child)/total);
            return;
        }
        if(tree.blendType!=BlendTreeType.Simple1D)throw new NotSupportedException("Sampling "+tree.blendType);
        float x=Parameters.GetValueOrDefault(tree.blendParameter);
        if(x<=children[0].threshold){Child(children[0],1);return;}
        for(int i=1;i<children.Length;i++)
        {
            if(x>children[i].threshold)continue;
            var left=children[i-1];
            var right=children[i];
            float t=(x-left.threshold)/(right.threshold-left.threshold);
            Child(left,1-t);
            Child(right,t);
            return;
        }
        Child(children[^1],1);
    }

    void Apply(EditorCurveBinding binding,float value)
    {
        var name=binding.propertyName;
        if(binding.type==typeof(Animator) && binding.path=="")
        {
            Parameters[name]=value;
            return;
        }
        var obj=animator.avatarRoot.Find(binding.path);
        if(!obj)return;
        if(binding.type==typeof(GameObject) && name=="m_IsActive")
        {
            obj.gameObject.SetActive(value>=.5f);
            return;
        }
        var target=obj.GetComponent(binding.type);
        if(!target)return;
        if(target is Transform t)
        {
            Vector3 Axis(Vector3 v)
            {
                switch(name[^1]) {case 'x':v.x=value;break;case 'y':v.y=value;break;case 'z':v.z=value;break;}
                return v;
            }
            if(name.StartsWith("m_LocalScale.",StringComparison.Ordinal) || name.StartsWith("localScale.",StringComparison.Ordinal))t.localScale=Axis(t.localScale);
            if(name.StartsWith("m_LocalPosition.",StringComparison.Ordinal) || name.StartsWith("localPosition.",StringComparison.Ordinal))t.localPosition=Axis(t.localPosition);
            return;
        }
        if(target is SkinnedMeshRenderer skin)
        {
            if(name=="m_UpdateWhenOffscreen"){skin.updateWhenOffscreen=value>=.5f;return;}
            if(name.StartsWith("blendShape.",StringComparison.Ordinal) && skin.sharedMesh)
            {
                int index=skin.sharedMesh.GetBlendShapeIndex(name["blendShape.".Length..]);
                if(index>=0)skin.SetBlendShapeWeight(index,value);
                return;
            }
        }
        using var data=new SerializedObject(target);
        var prop=data.FindProperty(name);
        if(prop?.propertyType==SerializedPropertyType.Boolean)prop.boolValue=value>=.5f;
        if(prop?.propertyType==SerializedPropertyType.Float)prop.floatValue=value;
    }
}
