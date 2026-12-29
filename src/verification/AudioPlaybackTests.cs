using NUnit.Framework;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace UnitTests;

public sealed class AudioPlaybackTests:TestBase
{
    static AudioClip Clip()=>new(){samples=48000,channels=1,frequency=48000};

    static (Animator animator,AnimatorController controller,AnimatorState state) Player(GameObject root)
    {
        var controller=new AnimatorController();
        controller.AddLayer("FX");
        var state=controller.layers[0].stateMachine.AddState("Cue");
        var animator=root.GetComponent<Animator>();
        animator.runtimeAnimatorController=controller;
        return (animator,controller,state);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void ClipOrderOnStateReentry(int order)
    {
        var root=CreateRoot("Avatar");
        var source=root.AddComponent<AudioSource>();
        var (animator,controller,state)=Player(root);
        controller.AddParameter("Next",AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Index",AnimatorControllerParameterType.Int);
        var parameters=ScriptableObject.CreateInstance<VRCExpressionParameters>();
        parameters.parameters=[new(){name="Index",valueType=VRCExpressionParameters.ValueType.Int}];
        root.GetComponent<VRCAvatarDescriptor>().expressionParameters=parameters;
        var behaviour=state.AddStateMachineBehaviour<VRCAnimatorPlayAudio>();
        behaviour.PlaybackOrder=order;
        behaviour.ParameterName="Index";
        behaviour.Clips=[Clip(),Clip(),Clip()];
        state.AddTransition(state).AddCondition(AnimatorConditionMode.If,0,"Next");
        AudioClip last=null;
        for(int i=0;i<10;i++)
        {
            if(i!=0)animator.SetTrigger("Next");
            animator.SetInteger("Index",2-i%3);
            animator.Update(.25f);
            Assert.That(source.time,Is.EqualTo(.25f));
            Assert.That(behaviour.Clips,Does.Contain(source.clip));
            if(order==1)Assert.That(source.clip,Is.Not.SameAs(last));
            if(order==2)Assert.That(source.clip,Is.SameAs(behaviour.Clips[i%3]));
            if(order==3)Assert.That(source.clip,Is.SameAs(behaviour.Clips[2-i%3]));
            last=source.clip;
        }
        animator.Update(.75f);
        Assert.That(source.isPlaying,Is.False);
    }

    [Test]
    public void DelayPolicyAndExit()
    {
        var root=CreateRoot("Avatar");
        var source=CreateChild(root,"Sound").AddComponent<AudioSource>();
        var (animator,controller,state)=Player(root);
        var start=state.AddStateMachineBehaviour<VRCAnimatorPlayAudio>();
        start.SourcePath="Sound";
        start.Clips=[Clip()];
        start.DelayInSeconds=.25f;
        start.Volume=new(.75f,.75f);
        start.Pitch=new(2,2);
        start.Loop=true;
        var machine=controller.layers[0].stateMachine;
        var update=machine.AddState("Change");
        var edit=update.AddStateMachineBehaviour<VRCAnimatorPlayAudio>();
        edit.SourcePath="Sound";
        edit.Clips=[Clip()];
        edit.StopOnEnter=edit.PlayOnEnter=false;
        edit.PitchApplySettings=0;
        edit.Pitch=new(4,4);
        edit.VolumeApplySettings=2;
        edit.StopOnExit=true;
        var edge=state.AddTransition(update);
        edge.hasExitTime=true;
        edge.exitTime=.5f;
        update.AddTransition(machine.AddState("Stop"));
        animator.Update(.125f);
        Assert.That(source.isPlaying,Is.False);
        animator.Update(.25f);
        Assert.That(source.isPlaying,Is.True);
        Assert.That(source.time,Is.EqualTo(.25f));
        animator.Update(.25f);
        Assert.That(source.clip,Is.SameAs(start.Clips[0]));
        Assert.That(source.loop,Is.True);
        Assert.That(source.volume,Is.EqualTo(.75f));
        Assert.That(source.pitch,Is.EqualTo(3));
        Assert.That(source.time,Is.EqualTo(.875f));
        animator.Update(.25f);
        Assert.That(source.isPlaying,Is.False);
    }
}
