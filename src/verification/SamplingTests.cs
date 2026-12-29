using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Change=VRC.SDKBase.VRC_AvatarParameterDriver.ChangeType;
using Kind=UnityEngine.AnimatorControllerParameterType;

namespace UnitTests;

public sealed class SamplingTests:TestBase
{
    static AnimatorController Single(Motion motion)
    {
        var controller=new AnimatorController();
        controller.AddLayer("Base");
        controller.layers[0].stateMachine.AddState("Sample").motion=motion;
        return controller;
    }

    [Test]
    public void MaskedLayerControlFadesFromAuthoredValues()
    {
        var root=CreateRoot("Avatar");
        var bone=CreateChild(root,"Bone");
        var other=CreateChild(root,"Other");
        bone.transform.localPosition=new(4,0,0);
        var animator=root.GetComponent<Animator>();
        var controller=Single(null);
        var descriptor=root.GetComponent<VRCAvatarDescriptor>();
        descriptor.baseAnimationLayers=[new(){type=VRCAvatarDescriptor.AnimLayerType.FX,animatorController=controller}];
        var state=controller.layers[0].stateMachine.defaultState;
        var control=state.AddStateMachineBehaviour<VRCAnimatorLayerControl>();
        control.playable=VRCAnimatorLayerControl.BlendableLayer.FX;
        control.layer=1;
        control.blendDuration=1;
        control.goalWeight=1;
        var unrelated=state.AddStateMachineBehaviour<VRCAnimatorLayerControl>();
        unrelated.playable=VRCAnimatorLayerControl.BlendableLayer.Gesture;
        unrelated.layer=1;
        unrelated.goalWeight=0;
        var layer=new AnimatorControllerLayer{name="Masked",stateMachine=new(),avatarMask=new(){transformCount=2}};
        layer.avatarMask.SetTransformPath(0,"Bone");
        layer.avatarMask.SetTransformActive(0,true);
        layer.avatarMask.SetTransformPath(1,"Other");
        var clip=new AnimationClip();
        clip.SetCurve("Bone",typeof(Transform),"m_LocalPosition.x",AnimationCurve.Constant(0,1,8));
        clip.SetCurve("Bone",typeof(Transform),"m_LocalScale.y",AnimationCurve.Constant(0,1,5));
        clip.SetCurve("Other",typeof(Transform),"m_LocalPosition.x",AnimationCurve.Constant(0,1,8));
        layer.stateMachine.AddState("Move").motion=clip;
        controller.AddLayer(layer);
        animator.runtimeAnimatorController=controller;
        Assert.That(animator.GetLayerIndex("Masked"),Is.EqualTo(1));
        Assert.That(animator.GetLayerIndex("Missing"),Is.EqualTo(-1));
        animator.Update(.25f);
        Assert.That(animator.GetLayerWeight(1),Is.EqualTo(.25f));
        Assert.That(bone.transform.localPosition.x,Is.EqualTo(5));
        Assert.That(bone.transform.localScale.y,Is.EqualTo(2));
        Assert.That(other.transform.localPosition.x,Is.Zero);
        animator.Update(1);
        Assert.That(bone.transform.localPosition.x,Is.EqualTo(8));
        animator.SetLayerWeight(1,0);
        animator.SetLayerWeight(0,0);
        animator.Update(1);
        Assert.That(animator.GetLayerWeight(0),Is.EqualTo(1));
        Assert.That(bone.transform.localPosition.x,Is.EqualTo(4));
        Assert.That(bone.transform.localScale.y,Is.EqualTo(1));
        Assert.That(layer.defaultWeight,Is.Zero);
    }

    [Test]
    public void LocalParameterDriverRunsInListOrderAndRespectsExpressionRanges()
    {
        var root=CreateRoot("Avatar");
        var animator=root.GetComponent<Animator>();
        var expressions=ScriptableObject.CreateInstance<VRCExpressionParameters>();
        root.GetComponent<VRCAvatarDescriptor>().expressionParameters=expressions;
        expressions.parameters=[
            new(){name="Int",valueType=VRCExpressionParameters.ValueType.Int,bitWidth=3,flippedRepresentation=true},
            new(){name="Float",valueType=VRCExpressionParameters.ValueType.Float,flippedRepresentation=true}
        ];
        var controller=Single(null);
        controller.AddParameter("Local",Kind.Float);
        controller.AddParameter("Int",Kind.Int);
        controller.AddParameter("Floor",Kind.Int);
        controller.AddParameter("Float",Kind.Float);
        controller.AddParameter("Bool",Kind.Bool);
        controller.AddParameter("Coin",Kind.Int);
        controller.AddParameter("Count",Kind.Int);
        controller.AddParameter("IsLocal",Kind.Bool);
        var state=controller.layers[0].stateMachine.defaultState;
        var driver=state.AddStateMachineBehaviour<VRCAvatarParameterDriver>();
        driver.parameters=[
            new(){name="Local",type=Change.Set,value=-4.25f},
            new(){name="Local",type=Change.Add,value=-1},
            new(){name="Int",type=Change.Copy,source="Local"},
            new(){name="Floor",type=Change.Copy,source="Local"},
            new(){name="Float",type=Change.Copy,source="Int"},
            new(){name="Bool",type=Change.Random,chance=1},
            new(){name="Coin",type=Change.Random,valueMin=0,valueMax=1,preventRepeats=true},
            new(){name="Count",type=Change.Add,value=1},
            new(){name="IsLocal",type=Change.Set,value=1}
        ];
        controller.AddParameter("Again",Kind.Trigger);
        state.AddTransition(state).AddCondition(AnimatorConditionMode.If,0,"Again");
        animator.runtimeAnimatorController=controller;
        animator.Update(0);
        animator.Update(.1f);
        Assert.That(animator.GetFloat("Local"),Is.EqualTo(-5.25f));
        Assert.That(animator.GetInteger("Int"),Is.EqualTo(-4));
        Assert.That(animator.GetInteger("Floor"),Is.EqualTo(-6));
        Assert.That(animator.GetFloat("Float"),Is.Zero);
        Assert.That(animator.GetBool("Bool"),Is.True);
        Assert.That(animator.GetInteger("Coin"),Is.EqualTo(1));
        Assert.That(animator.GetInteger("Count"),Is.EqualTo(1));
        Assert.That(animator.GetBool("IsLocal"),Is.False);
        animator.SetTrigger("Again");
        animator.Update(.1f);
        Assert.That(animator.GetInteger("Coin"),Is.Zero);
        Assert.That(animator.GetInteger("Count"),Is.EqualTo(2));
    }

    [Test]
    public void OnlySelectedTransitionsConsumeTriggersAcrossLayers()
    {
        var animator=CreateRoot("Avatar").GetComponent<Animator>();
        var controller=new AnimatorController();
        controller.AddParameter("Go",AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Ready",AnimatorControllerParameterType.Bool);
        for(int i=0;i<2;i++)
        {
            controller.AddLayer("Layer"+i);
            var layer=controller.layers[i];
            layer.defaultWeight=1;
            var machine=layer.stateMachine;
            var idle=machine.AddState("Idle");
            var running=machine.AddState("Running");
            var muted=idle.AddTransition(machine.AddState("Muted"));
            muted.mute=true;
            idle.AddTransition(machine.AddState("Ignored"));
            var edge=idle.AddTransition(running);
            // Observe trigger selection immediately, before any time advances.
            edge.duration=0;
            edge.solo=true;
            edge.AddCondition(AnimatorConditionMode.If,0,"Go");
            edge.AddCondition(AnimatorConditionMode.If,0,"Ready");
            running.AddTransition(idle);
        }
        animator.runtimeAnimatorController=controller;
        animator.SetTrigger("Go");
        animator.Update(0);
        Assert.That(animator.GetBool("Go"),Is.True);
        animator.SetBool("Ready",true);
        animator.Update(0);
        Assert.That(animator.GetBool("Go"),Is.False);
        for(int layer=0;layer<2;layer++)
            Assert.That(animator.GetCurrentAnimatorStateInfo(layer).shortNameHash,Is.EqualTo(Animator.StringToHash("Running")));
        animator.Update(.1f);
        animator.Update(.1f);
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).shortNameHash,Is.EqualTo(Animator.StringToHash("Idle")));
    }

    [Test]
    public void NestedExitResolvesThroughParentMachineTransitions()
    {
        var animator=CreateRoot("Avatar").GetComponent<Animator>();
        var controller=Single(null);
        var root=controller.layers[0].stateMachine;
        var outer=root.AddStateMachine("Outer");
        var inner=outer.AddStateMachine("Inner");
        var active=inner.AddState("Active");
        outer.AddState("Other");
        var done=root.AddState("Done");
        root.defaultState.AddTransition(outer);
        outer.entryTransitions=[new(){destinationStateMachine=inner}];
        inner.defaultState.AddExitTransition().AddCondition(AnimatorConditionMode.If,0,"Go");
        outer.SetStateMachineTransitions(inner,[new(){isExit=true}]);
        root.SetStateMachineTransitions(outer,[new(){destinationState=done}]);
        controller.AddParameter("Go",AnimatorControllerParameterType.Trigger);
        animator.runtimeAnimatorController=controller;
        animator.Update(.1f);
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).shortNameHash,Is.EqualTo(Animator.StringToHash(active.name)));
        animator.SetTrigger("Go");
        animator.Update(.1f);
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).shortNameHash,Is.EqualTo(Animator.StringToHash(done.name)));
        Assert.That(animator.GetBool("Go"),Is.False);
    }

    [TestCase(BlendTreeType.SimpleDirectional2D)]
    [TestCase(BlendTreeType.FreeformDirectional2D)]
    [TestCase(BlendTreeType.FreeformCartesian2D)]
    public void TwoDimensionalWeights(BlendTreeType type)
    {
        var root=CreateRoot("Avatar");
        var bone=CreateChild(root,"Bone");
        ChildMotion Clip(float x,float y,float value)
        {
            var clip=new AnimationClip();
            clip.SetCurve("Bone",typeof(Transform),"m_LocalPosition.x",AnimationCurve.Constant(0,1,value));
            return new(){motion=clip,timeScale=1,position=new(x,y)};
        }
        var tree=new BlendTree {blendType=type,blendParameter="X",blendParameterY="Y",
            children=[Clip(0,0,0),Clip(1,0,1),Clip(0,1,2),Clip(-1,0,3),Clip(0,-1,4)]};
        var animator=root.GetComponent<Animator>();
        animator.runtimeAnimatorController=Single(tree);
        void Sample(float x,float y,float expected)
        {
            animator.SetFloat("X",x);
            animator.SetFloat("Y",y);
            animator.Update(1f/60);
            Assert.That(bone.transform.localPosition.x,Is.EqualTo(expected).Within(.00001f));
        }
        Sample(1,0,1);
        Sample(0,0,0);
        Sample(0,-1,4);
        if(type==BlendTreeType.SimpleDirectional2D)
        {
            Sample(.25f,.25f,.75f);
            Sample(-2,-2,3.5f);
        }
        else
        {
            tree.children=[Clip(2,0,2),Clip(1,0,1),Clip(0,0,0)];
            Sample(.5f,0,.5f);
            Sample(1.75f,0,1.75f);
            Sample(5,0,2);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SyncedMotionContributesItsOwnClipsAndSharesNormalizedTime(bool affectsTiming)
    {
        var root=CreateRoot("Avatar");
        var bone=CreateChild(root,"Bone");
        AnimationClip Clip(string axis,float length)
        {
            var clip=new AnimationClip();
            clip.SetCurve("Bone",typeof(Transform),"m_LocalPosition."+axis,AnimationCurve.Linear(0,0,length,1));
            return clip;
        }

        var primary=Clip("x",1);
        var secondary=Clip("y",2);
        var replacement=Clip("y",3);
        var controller=Single(primary);
        controller.AddParameter("value",AnimatorControllerParameterType.Float);
        var source=controller.layers[0];
        var sync=new AnimatorControllerLayer {name="Sync",stateMachine=new(),syncedLayerIndex=0,
            defaultWeight=.5f,syncedLayerAffectsTiming=affectsTiming};
        sync.SetOverrideMotion(source.stateMachine.defaultState,secondary);
        controller.AddLayer(sync);
        var overlay=new AnimatorOverrideController(controller){[secondary]=replacement};
        Assert.That(controller.animationClips,Is.EquivalentTo(new[]{primary,secondary}));
        Assert.That(overlay.animationClips,Is.EquivalentTo(new[]{primary,replacement}));

        var animator=root.GetComponent<Animator>();
        animator.runtimeAnimatorController=overlay;
        Assert.That(animator.parameters[0].name,Is.EqualTo("value"));
        animator.Update(.5f);
        float phase=affectsTiming?.25f:.5f;
        Assert.That(animator.GetCurrentAnimatorStateInfo(0).normalizedTime,Is.EqualTo(phase));
        Assert.That(animator.GetCurrentAnimatorStateInfo(1).normalizedTime,Is.EqualTo(phase));
        Assert.That(bone.transform.localPosition.x,Is.EqualTo(phase).Within(1e-5f));
        Assert.That(bone.transform.localPosition.y,Is.EqualTo(phase*.5f).Within(1e-5f));

        sync.SetOverrideMotion(source.stateMachine.defaultState,null);
        Assert.That(controller.animationClips,Is.EquivalentTo(new[]{primary}));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SlashPathsUseSiblingOrder(bool literalFirst)
    {
        var root=CreateRoot("Avatar");
        var literal=literalFirst?CreateChild(root,"A/B/C"):null;
        var parent=CreateChild(root,"A/B");
        var nested=CreateChild(parent,"C");
        if(!literalFirst)literal=CreateChild(root,"A/B/C");
        var animator=root.GetComponent<Animator>();
        var clip=new AnimationClip();
        clip.SetCurve("A/B/C",typeof(GameObject),"m_IsActive",AnimationCurve.Constant(0,1,0));
        animator.runtimeAnimatorController=Single(clip);
        animator.Update(.1f);
        Assert.That(literal.activeSelf,Is.EqualTo(!literalFirst));
        Assert.That(nested.activeSelf,Is.EqualTo(literalFirst));

        var renderer=nested.AddComponent<MeshRenderer>();
        var slot=EditorCurveBinding.PPtrCurve("A/B/C",typeof(Renderer),"m_Materials.Array.data[0]");
        Assert.That(AnimationUtility.GetAnimatedObject(root,slot),Is.Null);
        Assert.That(AnimationUtility.ResolvePlaybackTarget(root,slot),Is.SameAs(renderer));
        var original=new Material(Shader.Find("Standard"));
        var replacement=new Material(original);
        renderer.sharedMaterial=original;
        var curve=new AnimationClip();
        AnimationUtility.SetObjectReferenceCurve(curve,slot,
            [new(){time=0,value=original},new(){time=.25f,value=replacement},new(){time=1,value=null}]);
        animator.runtimeAnimatorController=Single(curve);
        animator.Update(.24f);
        Assert.That(renderer.sharedMaterial,Is.SameAs(original));
        animator.Update(.02f);
        Assert.That(renderer.sharedMaterial,Is.SameAs(replacement));
        animator.Update(1);
        Assert.That(renderer.sharedMaterial,Is.Null);
    }
}
