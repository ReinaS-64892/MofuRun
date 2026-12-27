using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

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
