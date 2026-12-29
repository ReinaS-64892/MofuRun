using System;
using System.Linq;
using Unilacrum;
using static Unilacrum.ComponentValue;
using F=Unilacrum.SnapshotField;
using Descriptor=VRC.SDK3.Avatars.Components.VRCAvatarDescriptor;
using static MofuRun.PlaybackFields;

internal static class ControllerTests
{
    const string Trace="8ad67726f6714ccbbb27913837ce7b15";
    const string Parameters="71a96d4ea0c344f39e277d82035bf9bd";
    const string Merge="1bb122659f724ebf85fe095ac02dc339";

    static F Transition(string kind,int target,int condition) =>
        Row("Transition",S("kind",kind),I("target",target),N("duration",.25f),
            Vec("conditions","Condition",[Row("Condition",I("mode",condition),S("parameter","Trigger"))]));

    static ObjectSnapshot Nested() => new("AvatarController.1","AnimatorController",[
        S("name","Expressions"),
        Vec("parameters","Parameter", [
            Row("Parameter",S("name","Trigger"),I("type",4)),
            Row("Parameter",S("name","Ratio"),I("type",1),N("float",.2f)),
            Row("Parameter",S("name","Copy"),I("type",1))]),
        Vec("layers","Layer",[
            Row("Layer",S("name","States"),N("weight",1),Link("mask","AvatarMask","AvatarMask.Face"),
                Vec("machines","Machine",[
                    Row("Machine",I("parent",-1),I("default",0),S("path","States"),
                        Vec("entry","Transition",[Transition("entry",1,1)])),
                    Row("Machine",I("parent",0),I("default",1),S("path","States.Enabled"),
                        Vec("exit","Transition",[Transition("state",0,2)]))]),
                Vec("states","State",[
                    Row("State",S("name","Idle"),I("machine",0),
                        Vec("transitions","Transition",[Transition("entry",1,1)])),
                    Row("State",S("name","Smile"),I("machine",1),S("tag","Grin"),
                        Vec("behaviours","PPtr<StateMachineBehaviour>",[Link("data","StateMachineBehaviour","AvatarBehaviour.Copy")]),
                        Vec("motions","Motion",[
                            Row("Motion",I("type",0),S("x","Ratio"),S("name","Expression weight"),
                                B("automaticThresholds",true),N("minThreshold",-.25f),N("maxThreshold",1.25f),
                                Vec("children","Child",[
                                Row("Child",I("index",1),N("threshold",0)),
                                Row("Child",I("index",2),N("threshold",1))])),
                            Row("Motion",I("type",-1),N("speed",1),Link("clip","AnimationClip","AvatarClip.0")),
                            Row("Motion",I("type",-1),N("speed",1.5f),Link("clip","AnimationClip","AvatarClip.1"))]),
                        Vec("transitions","Transition",[Transition("exit",-1,2)]))])),
            Row("Layer",S("name","Disposable"),N("weight",1),Vec("machines","Machine",[
                Row("Machine",I("parent",-1),I("default",-1),S("path","Disposable"))]))])
    ]);

    internal static void Verify(Func<SceneDocument,bool,SceneDocument> run,Action<bool,string> check)
    {
        {
            var machine=new UnityEditor.Animations.AnimatorStateMachine();
            var state=machine.AddState("A");
            var target=machine.AddState("B");
            var clip=new UnityEngine.AnimationClip();
            clip.SetCurve("",typeof(UnityEngine.GameObject),"m_IsActive",UnityEngine.AnimationCurve.Linear(0,0,2,1));
            state.motion=clip;
            check(state.AddTransition(target) is {hasExitTime:false,hasFixedDuration:true,duration:.1f,exitTime:.9f}
                && state.AddTransition(target,true) is {hasExitTime:true,hasFixedDuration:true,duration:.25f,exitTime:.875f}
                && state.AddExitTransition() is {hasExitTime:false,isExit:true,duration:.1f}
                && machine.AddAnyStateTransition(target) is {hasExitTime:false,hasFixedDuration:true,duration:.25f,exitTime:.75f},
                "state and Any State transition factories set their own timing");
        }
        {
            var root=PlaybackTests.Fixture();
            var group=root.CreateChild("Group");
            var voice=group.CreateChild("Voice");
            voice.AddComponent(82,"AudioSource");
            group.AddMonoBehaviour(Merge,("animator",Mapping(("$snapshot",Text("AvatarController.1")))));
            root.AddSnapshot(new("AvatarBehaviour.Audio","VRCAnimatorPlayAudio",[
                S("SourcePath","Voice"),B("playOnEnter",true),N("delay",.55f)]));
            root.AddSnapshot(new("AvatarController.1","AnimatorController",[
                S("name","Audio"),Vec("layers","Layer",[Row("Layer",S("name","Voice"),N("weight",1),
                    Vec("machines","Machine",[Row("Machine",I("parent",-1),I("default",0),S("path","Voice"))]),
                    Vec("states","State",[Row("State",S("name","Cue"),I("machine",0),
                        Vec("behaviours","PPtr<StateMachineBehaviour>",[Link("data","StateMachineBehaviour","AvatarBehaviour.Audio")]))]))])]));
            root.AddMonoBehaviour(Trace);
            var output=run(root.Scene,true);
            var audio=output.Roots.Single().Snapshots.Values.Single(s=>s.TypeName=="VRCAnimatorPlayAudio");
            check(output.Roots.Single().Find(audio.Fields.TextOf("SourcePath"))?.Id==voice.Id && audio.Fields.FloatOf("delay")==.55f &&
                audio.Fields.FlagOf("playOnEnter"),"MA PlayAudio target and preserved settings " + string.Join(",",audio.Fields.Select(f=>f.Name+"="+f.Value)));
        }
        // Identical scene, with the animator optimizer enabled or disabled.
        // Two complementary zero-duration transitions can be represented by
        // one state sampling a blend tree with the same animated values.
        // A visible transition must retain its intermediate weights.
        foreach(bool optimize in new[]{false,true})
        foreach(bool fade in new[]{false,true})
        {
            var root=PlaybackTests.Fixture();
            PlaybackTests.Skin(root,"Face","Smile");
            F State(string name,int i)
            {
                var clip="AvatarClip."+i;
                var target=PlaybackTests.Clip("Face")["curves"].Children.Single()["target"];
                var keys=new float[]{0,i*100,0,0};
                root.AddSnapshot(new(clip,"AnimationClip",[S("name",name),N("rate",60),N("stop",0),
                    Vec("curves","Curve",[Row("Curve",S("path","Face"),S("property","blendShape.Smile"),target,
                        F.Scalar("keys","float4[]",System.Runtime.InteropServices.MemoryMarshal.AsBytes(keys.AsSpan()).ToArray()))])]));
                return Row("State",S("name",name),I("machine",0),B("writeDefault",true),
                    Vec("motions","Motion",[Row("Motion",I("type",-1),Link("clip","AnimationClip",clip))]),
                    Vec("transitions","Transition",[Row("Transition",S("kind","state"),I("target",1-i),
                        N("duration",fade?.25f:0),B("fixedDuration",true),
                        Vec("conditions","Condition",[Row("Condition",I("mode",1+i),S("parameter","Happy"))]))]));
            }
            root.AddSnapshot(new("AvatarController.1","AnimatorController",[
                S("name","Toggle"),Vec("parameters","Parameter",[Row("Parameter",S("name","Happy"),I("type",4))]),
                Vec("layers","Layer",[Row("Layer",S("name","Toggle"),N("weight",1),
                    Vec("machines","Machine",[Row("Machine",I("parent",-1),I("default",0),S("path","Toggle"))]),
                    Vec("states","State",[State("Off",0),State("On",1)]))])]));
            root.AddMonoBehaviour(Merge,("animator",Mapping(("$snapshot",Text("AvatarController.1")))));
            root.AddMonoBehaviour(Trace,("optimizeAnimator",Text(optimize?"1":"0")));
            var output=run(root.Scene,true);
            var assets=output.Roots.Single().Snapshots;
            var fx=assets["AvatarDescriptor"].Fields.Rows("baseAnimationLayers").Single(l=>l.Children.IntOf("type")==5);
            var controller=assets[fx.Children.TextOf("animatorController")];
            // Count states sampling our clips. The SDK's default FX layer
            // slots have separate motionless states until AAO removes them.
            var states=controller.Fields.Rows("layers").SelectMany(l=>l.Children.Rows("states"))
                .Where(s=>s.Children.Rows("motions").Count>0).ToArray();
            bool converted=optimize && !fade;
            check(states.Length==(converted?1:2),$"AAO two-state optimization, enabled={optimize}, fade={fade}, count={states.Length}");
            if(converted)check(states.Single().Children.Rows("motions").Any(m=>m.Children.TextOf("x")=="Happy" &&
                m.Children.Rows("children").Count>=2),"AAO converted boolean parameter to a blend tree");
            foreach(var model in new[]{output,run(output,true)})
            {
                PlaybackTests.Bundle(model);
                var binding=new MofuRun.SceneBinding(model);
                binding.Enter();
                try
                {
                    var animator=binding.Root.GetComponent<UnityEngine.Animator>();
                    animator.runtimeAnimatorController=binding.Root.GetComponent<Descriptor>().baseAnimationLayers
                        .Single(l=>l.type==Descriptor.AnimLayerType.FX).animatorController;
                    var face=binding.Root.GetComponentsInChildren<UnityEngine.SkinnedMeshRenderer>(true)
                        .Single(r=>r.sharedMesh && r.sharedMesh.GetBlendShapeIndex("Smile")>=0);
                    int index=face.sharedMesh.GetBlendShapeIndex("Smile");
                    foreach(bool happy in new[]{false,true,true,false,true})
                    {
                        float from=face.GetBlendShapeWeight(index);
                        float to=happy?100:0;
                        animator.SetBool("Happy",happy);
                        if(fade)
                        {
                            animator.Update(.0625f);
                            check(face.GetBlendShapeWeight(index)==from+.25f*(to-from),
                                $"MA and AAO expression crossfade, optimizeAnimator={optimize}, Happy={happy}");
                            animator.Update(.1875f);
                        }
                        else animator.Update(1f/60);
                        check(face.GetBlendShapeWeight(index)==to,
                            $"AAO optimized replay, optimizeAnimator={optimize}, Happy={happy}");
                    }
                }
                finally {binding.Exit();}
            }
        }
        foreach(bool trace in new[]{false,true})
        {
            var root=PlaybackTests.Fixture();
            var mount=root.CreateChild("Mount");
            PlaybackTests.Skin(mount,"Face","Smile");
            mount.AddMonoBehaviour(Parameters,("parameters",Sequence(
                new[]{"Trigger","Ratio","Copy"}.Select(s=>Mapping(("nameOrPrefix",Text(s)),("remapTo",Text("New"+s)),
                    ("syncType",Text(s=="Trigger"?"3":"2")))).ToArray())));
            mount.AddMonoBehaviour(Merge,("animator",Mapping(("$snapshot",Text("AvatarController.1")))));
            root.AddSnapshot(Nested());
            root.AddSnapshot(PlaybackTests.Clip("Face"));
            root.AddSnapshot(new("AvatarClip.1","AnimationClip",[S("name","Rest"),N("rate",60),N("stop",1)]));
            root.AddSnapshot(new("AvatarBehaviour.Copy","VRCAvatarParameterDriver",[
                B("localOnly",true),Vec("parameters","Parameter",[
                    Row("Parameter",I("type",3),S("source","Ratio"),S("name","Copy"),B("convertRange",true),
                        N("sourceMax",1),N("destMax",.65f))])]));
            root.AddSnapshot(new("AvatarMask.Face","AvatarMask",[
                S("name","Mask"),Vec("body","bool",Enumerable.Range(0,13).Select(i=>B("data",i==1))),
                Vec("transforms","TransformMask",[
                    Row("TransformMask",S("path",""),B("active",false)),
                    Row("TransformMask",S("path","Face"),B("active",true))])]));
            if(trace)root.AddMonoBehaviour(Trace);
            var result=run(root.Scene,true);
            for(int pass=0;pass<2;pass++)
            {
                if(pass==1)result=run(result,true);
                var assets=result.Roots.Single().Snapshots;
                var fx=assets["AvatarDescriptor"].Fields.Rows("baseAnimationLayers").Single(l=>l.Children.IntOf("type")==5);
                var controller=assets[fx.Children.TextOf("animatorController")];
                var layers=controller.Fields.Rows("layers");
                var layer=layers.Single(l=>l.Children.TextOf("name")=="States").Children;
                check(!layers.Any(l=>l.Children.TextOf("name")=="Disposable"),"MA removes empty layers");
                var states=layer.Rows("states");
                var smile=states.Single(s=>s.Children.TextOf("name")=="Smile").Children;
                var m=layer.Rows("machines");
                check(m.Count==2 && m[1].Children.IntOf("parent")==0 && smile.IntOf("machine")==1 &&
                    m[1].Children.Rows("exit").Single().Children.IntOf("target")==0 && smile.TextOf("tag")=="Grin","Nested state machine");
                var transitions=states.SelectMany(s=>s.Children.Rows("transitions")).Concat(m[0].Children.Rows("entry"))
                    .Concat(m[1].Children.Rows("exit")).ToArray();
                check(transitions.Length==4 && transitions.All(t=>t.Children.Rows("conditions").Single().Children.TextOf("parameter")=="NewTrigger") &&
                    transitions[0].Children.FloatOf("duration")==.25f,"MA transition remap");
                var motions=smile.Rows("motions");
                check(motions.Count==3 && motions[0].Children.TextOf("x")=="NewRatio" &&
                    motions[2].Children.FloatOf("speed")==1.5f,"MA blend tree child and remap");
                var tree=motions[0].Children;
                var children=tree.Rows("children");
                check(tree.TextOf("name")=="Expression weight" && tree.FlagOf("automaticThresholds") &&
                    tree.FloatOf("minThreshold")==-.25f && tree.FloatOf("maxThreshold")==1.25f &&
                    children[0].Children.FloatOf("threshold")==-.25f && children[1].Children.FloatOf("threshold")==1.25f,
                    "Preserve authored automatic threshold range through two builds");
                var behaviour=assets[smile.Rows("behaviours").Single().GetValue<string>()];
                var driver=behaviour.Fields.Rows("parameters").Single().Children;
                check(behaviour.Fields.FlagOf("localOnly") && driver.TextOf("source")=="NewRatio" &&
                    driver.TextOf("name")=="NewCopy" && driver.FloatOf("destMax")==.65f,"VRC Parameter Driver");
                var mask=assets[layer.TextOf("mask")];
                check(mask.Fields.Rows("transforms").Any(t=>t.Children.TextOf("path")=="Mount/Face" && t.Children.FlagOf("active")),
                    "MA relative AvatarMask");
                PlaybackTests.Bundle(result);
                var scene=new MofuRun.SceneBinding(result);
                scene.Enter();
                try
                {
                    var animator=scene.Root.GetComponent<UnityEngine.Animator>();
                    animator.runtimeAnimatorController=scene.Root.GetComponent<Descriptor>().baseAnimationLayers
                        .Single(l=>l.type==Descriptor.AnimLayerType.FX).animatorController;
                    animator.Update(.1f);
                    animator.SetFloat("NewRatio",.5f);
                    animator.SetBool("NewTrigger",true);
                    animator.Update(.3f);
                    check(MathF.Abs(animator.GetFloat("NewCopy")-.325f)<.0001f,"renamed driver copy on nested state entry");
                    animator.SetFloat("NewRatio",2);
                    animator.Update(.3f);
                    check(MathF.Abs(animator.GetFloat("NewCopy")-.325f)<.0001f,"driver only runs once on entry");
                    animator.SetBool("NewTrigger",false);
                    animator.Update(.3f);
                    animator.SetBool("NewTrigger",true);
                    animator.Update(.3f);
                    check(MathF.Abs(animator.GetFloat("NewCopy")-.65f)<.0001f,"nested exit and converted range on re-entry");
                }
                finally {scene.Exit();}
            }
        }
    }
}
