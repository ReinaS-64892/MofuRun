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
    public AnimatorControllerParameter[] parameters=>Sampler.Definitions;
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
    readonly List<AnimatorOverrideController> overrides=new();
    internal AnimatorControllerParameter[] Definitions=>controller?.parameters??[];
    readonly record struct Sample(AnimationClip Clip,float Weight,float Scale,float Offset);
    readonly List<Sample>[] layers;
    readonly int[] clock;

    readonly AnimatorState[] states;
    readonly float[] times,durations,speeds;
    readonly Dictionary<EditorCurveBinding,float> frame=new(),layerValues=new();
    readonly Dictionary<Transform,Quaternion> rotations=new();
    readonly Dictionary<Transform,Vector3> eulerAngles=new();
    readonly Dictionary<EditorCurveBinding,(float Weight,Object Value)> layerObjects=new();
    readonly Dictionary<EditorCurveBinding,Object> objects=new(),objectDefaults=new();

    internal ControllerSampler(Animator owner,RuntimeAnimatorController source)
    {
        animator=owner;
        constraints=new(owner.avatarRoot);
        Source=source;
        while(source is AnimatorOverrideController overlay)
        {
            if(overrides.Contains(overlay))throw new InvalidOperationException("Circular animator override");
            overrides.Add(overlay);
            source=overlay.runtimeAnimatorController;
        }
        overrides.Reverse();
        controller=source as AnimatorController;
        if(!controller && source)throw new NotSupportedException("Sampling controller "+source.GetType().Name);
        int count=controller?.layers.Length??0;
        states=new AnimatorState[count];
        times=new float[count];
        durations=new float[count];
        speeds=new float[count];
        clock=new int[count];
        layers=new List<Sample>[count];
        for(int i=0;i<count;i++)
        {
            int main=controller.layers[i].syncedLayerIndex;
            if(main>=count || main>=0 && controller.layers[main].syncedLayerIndex>=0)
                throw new InvalidOperationException("Invalid synchronized layer");
            clock[i]=main>=0?main:i;
            layers[i]=new();
        }
        foreach(var p in Definitions)Parameters[p.name]=p.type switch
        {
            AnimatorControllerParameterType.Float=>p.defaultFloat,
            AnimatorControllerParameterType.Int=>p.defaultInt,
            _=>p.defaultBool?1:0
        };
        foreach(var original in controller?.animationClips??[])
        {
            var clip=Override(original);
            foreach(var curve in clip.curves.Keys)
                if(curve.type==typeof(Animator) && curve.path=="")
                    parameterDefaults.TryAdd(curve,Parameters.GetValueOrDefault(curve.propertyName));
            foreach(var key in clip.objectCurves.Keys)
                if(TrySlot(key,out var renderer,out int index))objectDefaults.TryAdd(key,renderer.sharedMaterials[index]);
        }
    }

    AnimationClip Override(AnimationClip original)
    {
        var clip=original;
        foreach(var layer in overrides)clip=layer[clip];
        return clip;
    }

    static AnimatorState Default(AnimatorStateMachine machine)=>machine.defaultState??machine.states.FirstOrDefault().state;

    internal AnimatorStateInfo State(int layer)
    {
        var state=states[layer]??Default(controller.layers[clock[layer]].stateMachine);
        return new(state ? Animator.StringToHash(state.name) : 0,durations[layer],times[layer],speeds[layer]);
    }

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
            if(!entry)return Default(machine);
            if(entry.destinationState)return entry.destinationState;
            machine=entry.destinationStateMachine;
        }
        throw new InvalidOperationException("Invalid animator entry");
    }

    AnimatorState Step(int index,AnimatorStateMachine machine)
    {
        var current=states[index]??Enter(machine);
        if(!current)return null;
        foreach(var edge in machine.anyStateTransitions.Concat(current.transitions))
        {
            if(!edge.canTransitionToSelf && edge.destinationState==current)continue;
            if(edge.hasExitTime && times[index]<edge.exitTime)continue;
            if(!Applies(edge))continue;
            times[index]=edge.offset;
            if(edge.isExit)return Enter(machine);
            return edge.destinationState ? edge.destinationState : Enter(edge.destinationStateMachine);
        }
        return current;
    }

    void Advance(float delta)
    {
        // Resolve transitions just once for each shared state machine. A
        // synchronized layer may precede its source in the layer list.
        for(int i=0;i<states.Length;i++)
            if(clock[i]==i && controller.layers[i].stateMachine)
                states[i]=Step(i,controller.layers[i].stateMachine);
        for(int i=0;i<states.Length;i++)
        {
            var state=states[i]=states[clock[i]];
            var layer=controller.layers[i];
            layers[i].Clear();
            if(!state)continue;
            Collect(layers[i],layer.MotionFor(state),1,1,0,0);
            // Direct trees count each child's weighted length, including
            // constant clips. All children share the normalized clock.
            float length=0;
            foreach(var c in layers[i])
                if(c.Scale!=0)length+=c.Weight*c.Clip.length/MathF.Abs(c.Scale);
            durations[i]=length;
            speeds[i]=state.speed*(state.speedParameterActive?Parameters.GetValueOrDefault(state.speedParameter):1);
        }

        for(int i=0;i<states.Length;i++)
        {
            var layer=controller.layers[i];
            if(clock[i]!=i && layer.syncedLayerAffectsTiming)
                durations[clock[i]]=Mathf.Lerp(durations[clock[i]],durations[i],layer.defaultWeight);
        }
        for(int i=0;i<states.Length;i++)
            if(clock[i]==i)times[i]+=delta*speeds[i]/(durations[i]>0 ? durations[i] : 1);
        for(int i=0;i<states.Length;i++)
        {
            times[i]=times[clock[i]];
            durations[i]=durations[clock[i]];
        }
    }

    // All conditions and direct weights use the same previous frame of
    // parameters. Applying animated parameters eagerly breaks counters and
    // turns delayed signals into combinational feedback.
    internal void Evaluate(float delta)
    {
        frame.Clear();
        objects.Clear();
        foreach(var (binding,value) in objectDefaults)objects[binding]=value;
        // Unweighted parameter curves fall back to the controller default.
        // Manually driven parameters with no curves retain their last value.
        foreach(var (key,value) in parameterDefaults)frame[key]=value;
        Advance(delta);
        for(int i=0;i<states.Length;i++)
        {
            var layer=controller.layers[i];
            var state=states[i];
            if(!state)continue;
            float phase=state.timeParameterActive ? Parameters.GetValueOrDefault(state.timeParameter) : times[i];
            phase+=state.cycleOffsetParameterActive ? Parameters.GetValueOrDefault(state.cycleOffsetParameter) : state.cycleOffset;
            layerValues.Clear();
            layerObjects.Clear();
            foreach(var c in layers[i])
            {
                var childPhase=(c.Scale<0 ? 1-phase : c.Scale==0 ? 0 : phase)+c.Offset;
                if(c.Clip.settings.loopTime)childPhase=Mathf.Repeat(childPhase,1);
                var time=childPhase*c.Clip.length;
                foreach(var (binding,curve) in c.Clip.curves)
                    layerValues[binding]=layerValues.GetValueOrDefault(binding)+curve.Evaluate(time)*c.Weight;

                // Object references are discrete. Select the last key at
                // or before the sample and the strongest contributing motion.
                foreach(var (binding,keys) in c.Clip.objectCurves)
                {
                    if(keys.Length==0 || c.Weight<layerObjects.GetValueOrDefault(binding).Weight)continue;
                    int key=keys.Length-1;
                    while(key>0 && keys[key].time>time)key--;
                    layerObjects[binding]=(c.Weight,keys[key].value);
                }
            }
            float weight=i==0?1:layer.defaultWeight;
            if(weight==0)continue;
            if(weight>=.5f)
                foreach(var (binding,sample) in layerObjects)
                    objects[binding]=sample.Value;
            foreach(var (binding,value) in layerValues)
            {
                float previous=frame.GetValueOrDefault(binding);
                frame[binding]=layer.blendingMode==AnimatorLayerBlendingMode.Additive ? previous+value*weight :
                    weight==1 ? value : previous+(value-previous)*weight;
            }
        }
        // Collect all axes before normalizing a quaternion or converting
        // Euler angles. Per-axis normalization changes the other curves.
        rotations.Clear();
        eulerAngles.Clear();
        foreach(var (binding,value) in frame)Apply(binding,value);
        foreach(var (transform,q) in rotations)
            if(Quaternion.Dot(q,q)>1e-12f)transform.localRotation=System.Numerics.Quaternion.Normalize(q);
        foreach(var (transform,angles) in eulerAngles)transform.localEulerAngles=angles;
        foreach(var (binding,value) in objects)
            if(TrySlot(binding,out var renderer,out int index))renderer.sharedMaterials[index]=(Material)value;
        constraints.Evaluate(delta);
    }

    void Collect(List<Sample> clips,Motion motion,float weight,float scale,float offset,int depth)
    {
        if(!motion || weight==0)return;
        if(depth>128)throw new InvalidOperationException("Nested blend tree limit exceeded");
        if(motion is AnimationClip clip)
        {
            clips.Add(new(Override(clip),weight,scale,offset));
            return;
        }
        var tree=(BlendTree)motion;
        var children=tree.children;
        if(children.Length==0)return;
        void Child(ChildMotion child,float factor)=>Collect(clips,child.motion,weight*factor,scale*child.timeScale,
            offset+child.cycleOffset,depth+1);
        if(tree.blendType==BlendTreeType.Direct)
        {
            float Factor(ChildMotion child)=>Math.Max(0,Parameters.GetValueOrDefault(child.directBlendParameter??""));
            float total=tree.m_NormalizedBlendValues?Math.Max(1,children.Sum(Factor)):1;
            foreach(var child in children)Child(child,Factor(child)/total);
            return;
        }
        float x=Parameters.GetValueOrDefault(tree.blendParameter??"");
        if(tree.blendType!=BlendTreeType.Simple1D)
        {
            float y=Parameters.GetValueOrDefault(tree.blendParameterY??"");
            Span<float> weights=children.Length<=64?stackalloc float[children.Length]:new float[children.Length];
            BlendSpace.Evaluate(tree.blendType,children,new(x,y),weights);
            for(int i=0;i<children.Length;i++)Child(children[i],weights[i]);
            return;
        }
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

    bool TrySlot(EditorCurveBinding binding,out Renderer renderer,out int index)
    {
        const string prefix="m_Materials.Array.data[";
        var name=binding.propertyName;
        index=-1;
        renderer=AnimationUtility.ResolvePlaybackTarget(animator.avatarRoot.gameObject,binding) as Renderer;
        return renderer && name.StartsWith(prefix,StringComparison.Ordinal) && name.EndsWith(']') &&
            int.TryParse(name.AsSpan(prefix.Length,name.Length-prefix.Length-1),out index) &&
            (uint)index<(uint)renderer.sharedMaterials.Length;
    }

    void Apply(EditorCurveBinding binding,float value)
    {
        var name=binding.propertyName;
        if(binding.type==typeof(Animator) && binding.path=="")
        {
            Parameters[name]=value;
            return;
        }
        var target=AnimationUtility.ResolvePlaybackTarget(animator.avatarRoot.gameObject,binding);
        if(!target)return;
        if(target is GameObject obj && name=="m_IsActive")
        {
            obj.SetActive(value>=.5f);
            return;
        }
        if(target is Transform t)
        {
            Vector3 Axis(Vector3 v)
            {
                switch(name[^1]) {case 'x':v.x=value;break;case 'y':v.y=value;break;case 'z':v.z=value;break;}
                return v;
            }
            if(name.StartsWith("m_LocalScale.",StringComparison.Ordinal) || name.StartsWith("localScale.",StringComparison.Ordinal))t.localScale=Axis(t.localScale);
            if(name.StartsWith("m_LocalPosition.",StringComparison.Ordinal) || name.StartsWith("localPosition.",StringComparison.Ordinal))t.localPosition=Axis(t.localPosition);
            if(name.StartsWith("localEulerAngles",StringComparison.Ordinal))
                eulerAngles[t]=Axis(eulerAngles.GetValueOrDefault(t,t.localEulerAngles));
            if(name.StartsWith("m_LocalRotation.",StringComparison.Ordinal) || name.StartsWith("localRotation.",StringComparison.Ordinal))
            {
                var q=rotations.GetValueOrDefault(t,t.localRotation);
                switch(name[^1])
                {
                    case 'x':q.x=value;break;
                    case 'y':q.y=value;break;
                    case 'z':q.z=value;break;
                    case 'w':q.w=value;break;
                }
                rotations[t]=q;
            }
            return;
        }
        if(name=="m_Enabled" && target is Renderer renderer){renderer.enabled=value>=.5f;return;}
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
