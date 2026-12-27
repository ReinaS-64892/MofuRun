using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace UnitTests;

public sealed class TransitionPlaybackTests:TestBase
{
    static AnimationClip Clip(float value,float length=1,string axis="x")
    {
        var clip=new AnimationClip();
        clip.SetCurve("Bone",typeof(Transform),"m_LocalPosition."+axis,AnimationCurve.Constant(0,length,value));
        return clip;
    }

    (Animator animator,Transform bone,AnimatorController controller,AnimatorStateMachine machine) Fixture()
    {
        var root=CreateRoot("Avatar");
        var bone=CreateChild(root,"Bone");
        var controller=new AnimatorController();
        controller.AddLayer("Base");
        var animator=root.GetComponent<Animator>();
        animator.runtimeAnimatorController=controller;
        return (animator,bone.transform,controller,controller.layers[0].stateMachine);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FixedAndNormalizedDuration(bool seconds)
    {
        var (animator,bone,controller,machine)=Fixture();
        controller.AddParameter("Go",AnimatorControllerParameterType.Trigger);
        var start=machine.AddState("Start");
        start.motion=Clip(4,2);
        var end=machine.AddState("End");
        end.motion=Clip(12);
        var edge=start.AddTransition(end);
        edge.AddCondition(AnimatorConditionMode.If,0,"Go");
        edge.duration=seconds?1:.5f;
        edge.hasFixedDuration=seconds;
        edge.offset=.25f;
        var sync=new AnimatorControllerLayer{name="Sync",stateMachine=new(),syncedLayerIndex=0,defaultWeight=1};
        sync.SetOverrideMotion(start,Clip(0,2,"y"));
        sync.SetOverrideMotion(end,Clip(4,1,"y"));
        controller.AddLayer(sync);
        animator.Update(.5f);
        animator.SetTrigger("Go");
        animator.Update(.25f);
        Assert.That(animator.GetBool("Go"),Is.False);
        Assert.That(animator.IsInTransition(1),Is.True);
        var info=animator.GetAnimatorTransitionInfo(0);
        Assert.That(info.durationUnit,Is.EqualTo(seconds?DurationUnit.Fixed:DurationUnit.Normalized));
        Assert.That(info.normalizedTime,Is.EqualTo(.25f));
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).normalizedTime,Is.EqualTo(.375f));
        Assert.That(animator.GetNextAnimatorStateInfo(1).normalizedTime,Is.EqualTo(.5f));
        Assert.That(bone.localPosition,Is.EqualTo(new Vector3(6,1,0)));
        animator.Update(.75f);
        Assert.That(animator.IsInTransition(0),Is.False);
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).shortNameHash,Is.EqualTo(Animator.StringToHash("End")));
        Assert.That(bone.localPosition,Is.EqualTo(new Vector3(12,4,0)));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ExitTimeIsACrossing(bool loop)
    {
        var (animator,bone,controller,machine)=Fixture();
        controller.AddParameter("Ready",AnimatorControllerParameterType.Bool);
        var source=machine.AddState("Loop");
        var clip=Clip(2);
        var settings=AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime=loop;
        AnimationUtility.SetAnimationClipSettings(clip,settings);
        source.motion=clip;
        var target=machine.AddState("End");
        target.motion=Clip(10);
        var edge=source.AddTransition(target);
        edge.hasExitTime=true;
        edge.exitTime=.75f;
        edge.duration=.5f;
        edge.hasFixedDuration=true;
        edge.AddCondition(AnimatorConditionMode.If,0,"Ready");
        animator.Update(.8f);
        animator.SetBool("Ready",true);
        animator.Update(.2f);
        Assert.That(animator.IsInTransition(0),Is.False);
        animator.Update(.875f);
        Assert.That(animator.IsInTransition(0),Is.EqualTo(loop));
        Assert.That(bone.localPosition.x,Is.EqualTo(loop?4:2).Within(1e-5f));
        if(loop)Assert.That(animator.GetNextAnimatorStateInfo(0).normalizedTime,Is.EqualTo(.125f).Within(1e-5f));
    }

    [Test]
    public void AnyStateBlendsRotationsAndSwitchesObjectReferences()
    {
        var (animator,bone,controller,machine)=Fixture();
        var renderer=bone.gameObject.AddComponent<MeshRenderer>();
        var original=new Material(Shader.Find("Standard"));
        var replacement=new Material(original);
        AnimationClip Motion(float z,float w,Material material)
        {
            var clip=Clip(0);
            foreach(var (axis,value) in new[]{("x",0f),("y",0f),("z",z),("w",w)})
                clip.SetCurve("Bone",typeof(Transform),"m_LocalRotation."+axis,AnimationCurve.Constant(0,1,value));
            var slot=EditorCurveBinding.PPtrCurve("Bone",typeof(Renderer),"m_Materials.Array.data[0]");
            AnimationUtility.SetObjectReferenceCurve(clip,slot,[new(){time=0,value=material}]);
            return clip;
        }
        machine.AddState("Default").motion=Motion(0,1,original);
        var state=machine.AddState("Turn");
        state.motion=Motion(-.70710678f,-.70710678f,replacement);
        var edge=machine.AddAnyStateTransition(state);
        edge.duration=1;
        edge.canTransitionToSelf=false;
        animator.Update(.25f);
        Assert.That(animator.GetAnimatorTransitionInfo(0).anyState,Is.True);
        Assert.That(renderer.sharedMaterial,Is.SameAs(original));
        animator.Update(.25f);
        Assert.That(renderer.sharedMaterial,Is.SameAs(replacement));
        Assert.That(bone.localRotation.z,Is.EqualTo(.38268343f).Within(1e-5f));
        Assert.That(bone.localRotation.w,Is.EqualTo(.92387953f).Within(1e-5f));
        animator.Update(.5f);
        animator.Update(0);
        Assert.That(animator.IsInTransition(0),Is.False);
    }

    [TestCase(TransitionInterruptionSource.None,false,false)]
    [TestCase(TransitionInterruptionSource.Source,true,false)]
    [TestCase(TransitionInterruptionSource.Source,false,true)]
    [TestCase(TransitionInterruptionSource.Destination,true,true)]
    [TestCase(TransitionInterruptionSource.DestinationThenSource,true,true)]
    [TestCase(TransitionInterruptionSource.SourceThenDestination,true,false)]
    public void InterruptionsBlendFromLastOutput(TransitionInterruptionSource policy,bool ordered,bool interrupts)
    {
        var (animator,bone,controller,machine)=Fixture();
        controller.AddParameter("Stop",AnimatorControllerParameterType.Trigger);
        var a=machine.AddState("A");
        a.motion=Clip(0);
        var b=machine.AddState("B");
        b.motion=Clip(8);
        var c=machine.AddState("C");
        c.motion=Clip(16);
        var active=a.AddTransition(b);
        active.duration=1;
        active.orderedInterruption=ordered;
        active.interruptionSource=policy;
        foreach(var state in new[]{a,b})
        {
            var edge=state.AddTransition(c);
            edge.duration=1;
            edge.AddCondition(AnimatorConditionMode.If,0,"Stop");
        }
        animator.Update(.5f);
        Assert.That(bone.localPosition.x,Is.EqualTo(4));
        animator.SetTrigger("Stop");
        animator.Update(.25f);
        Assert.That(animator.GetBool("Stop"),Is.EqualTo(!interrupts));
        Assert.That(animator.GetNextAnimatorStateInfo(0).shortNameHash,
            Is.EqualTo(Animator.StringToHash(interrupts?"C":"B")));
        animator.Update(.25f);
        Assert.That(bone.localPosition.x,Is.EqualTo(interrupts?10:8));
        Assert.That(animator.IsInTransition(0),Is.EqualTo(interrupts));
    }
}
