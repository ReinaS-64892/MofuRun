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
