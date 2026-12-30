using System;
using System.IO;
using System.Linq;
using Anatawa12.AvatarOptimizer;
using MofuRun;
using Unilacrum;
using VRC.SDK3.Avatars.Components;
using static MofuRun.PlaybackFields;
using static Unilacrum.ComponentValue;

internal static class DefaultLayerTests
{
    const string Guid="4e4e1a372a526074884b7311d6fc686b";
    static SceneDocument Avatar()
    {
        var root=PlaybackTests.Fixture();
        root.AddMonoBehaviour(BuiltinComponents.Avatars,542108242);
        return root.Scene;
    }

    static void PackageMask(Action<bool,string> check,string directory)
    {
        // SDK avatar discovery is optional, but a referenced package mask
        // must still win over the gesture fallback. Use synthetic mask data.
        const string guid="b2b8bad9583e56a46a3e21795e96ad92";
        const string missing="d790405a5050445b88547970217109a4";
        var project=Directory.CreateDirectory(Path.Combine(directory,"MaskProject"));
        project.CreateSubdirectory("Assets");
        var masks=project.CreateSubdirectory("Packages/com.vrchat.avatars/Samples/Test/Masks");
        string path=Path.Combine(masks.FullName,"Synthetic.mask");
        File.WriteAllText(path+".meta","guid: "+guid+"\n");
        File.WriteAllText(path,$"""
            --- !u!319 &31900000
            AvatarMask:
              m_Name: Synthetic
              m_Mask: 01000000{new string('0',96)}
              m_Elements:
              - m_Path: Arm
                m_Weight: 1
            """);
        SceneDocument Input(string mask)
        {
            var root=new SceneDocument().CreateGameObject("Avatar");
            root.CreateChild("Arm");
            root.AddMonoBehaviour(BuiltinComponents.Avatars,542108242,("customizeAnimationLayers",Text("1")),
                ("baseAnimationLayers",Sequence(Mapping(("type",Text("0")),("isDefault",Text("1")),
                    ("mask",Reference(31900000,mask,2))))));
            return root.Scene;
        }
        var build=new Build(Input(guid),project.FullName,project:true,tolerateMissing:true);
        var loaded=build.Binding.Root.GetComponent<VRCAvatarDescriptor>().baseAnimationLayers.First().mask;
        check(loaded && loaded.name=="Synthetic" && loaded.body.Count(v=>v)==1 && loaded.body[0] &&
            loaded.transformCount==1 && loaded.GetTransformPath(0)=="Arm" && loaded.GetTransformActive(0),
            "Descriptor loads the package mask's body and transform settings");
        const string logical="Packages/com.vrchat.avatars/Samples/Test/Masks/Synthetic.mask";
        check(build.Binding.AssetPath(guid)==logical && build.Binding.MainAsset(logical)==loaded,
            "Package path and descriptor resolve the same mask");
        build.Run(null,localTest:true);
        var snapshots=build.Output.Roots.Single().Snapshots;
        var key=snapshots["AvatarDescriptor"].Fields.Rows("baseAnimationLayers").First().Children.TextOf("mask");
        check(snapshots[key].Fields.TextOf("name")=="Synthetic","Local Test retains package mask reference");
        try
        {
            _=new Build(Input(missing),project.FullName,project:true);
            throw new Exception("Strict import accepted a missing AvatarMask");
        }
        catch(InvalidDataException e) when(e.Message.Contains(missing+":31900000")) {}
        var absent=new Build(Input(missing),project.FullName,project:true,tolerateMissing:true);
        absent.Run(null,localTest:true);
        check(absent.Output.Roots.Single().Snapshots["AvatarDescriptor"].Fields.Rows("baseAnimationLayers")
            .First().Children.TextOf("mask")=="","Missing mask is null in Local Test");
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check,string directory)
    {
        PackageMask(check,directory);
        // Exercise the SDK lookup by GUID and by package path with a small OSS
        // controller including a nested motion. No SDK files are required.
        var source=Path.Combine(UpstreamTests.Source,"modular-avatar/UnitTests~/GenericTests/SerializationTests");
        const string name="TestLocomotion";
        File.Copy(Path.Combine(source,"Animation.anim"),Path.Combine(directory,"Animation.anim"));
        File.Copy(Path.Combine(source,"Animation.anim.meta"),Path.Combine(directory,"Animation.anim.meta"));
        File.WriteAllText(Path.Combine(directory,"locomotion.controller"),
            File.ReadAllText(Path.Combine(source,"Controller.controller")).Replace("m_Name: Controller","m_Name: "+name));
        File.WriteAllText(Path.Combine(directory,"locomotion.controller.meta"),"guid: "+Guid+"\n");

        foreach(var useAssets in new[]{false,true,false})
        {
            var scene=new SceneBinding(Avatar(),useAssets ? directory : null);
            try
            {
                scene.Enter();
                var layer=new VRCAvatarDescriptor.CustomAnimLayer{type=VRCAvatarDescriptor.AnimLayerType.Base,isDefault=true};
                var controller=VRCSDKUtils.GetPlayableLayerController(layer);
                check(controller.name==(useAssets ? name : "vrc_AvatarV3LocomotionLayer") &&
                    controller.animationClips.Length==(useAssets ? 1 : 0),"AAO default layer cache isolation");
            }
            finally {scene.Exit();}
        }

        var result=run(Avatar(),true,["--assets",directory]);
        for(int i=0;i<2;i++)
        {
            if(i==1)result=run(result,true,[]);
            var root=result.Roots.Single();
            var layer=root.Components.Single().Properties["baseAnimationLayers"].Items.Single(row=>row["type"].Scalar=="0");
            var controller=root.Snapshots[layer["animatorController"]["$snapshot"].Scalar];
            check(controller.Fields.TextOf("name")==name &&
                controller.Fields.Rows("layers")[0].Children.Rows("states")[0].Children.Rows("motions").Count==2 &&
                root.Snapshots.Values.Count(s=>s.TypeName=="AnimationClip")==1,"Loaded SDK controller round trip");
        }
        Station(run,check,directory);
        var other=run(Avatar(),true,["--trace-and-optimize"]);
        check(!other.Roots.Single().Snapshots.Values.Any(s=>s.TypeName=="AnimatorController"),
            "A later scene does not inherit the previous SDK default");
    }

    static void Station(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check,string directory)
    {
        const string stationController="ef422d7a81c04e1abde226833bb73b1f";
        var source=directory;
        directory=Directory.CreateDirectory(Path.Combine(source,"station")).FullName;
        foreach(var file in new[]{"Animation.anim","Animation.anim.meta"})
            File.Copy(Path.Combine(source,file),Path.Combine(directory,file));
        File.Copy(Path.Combine(source,"locomotion.controller"),Path.Combine(directory,"station.controller"));
        File.WriteAllText(Path.Combine(directory,"station.controller.meta"),"guid: "+stationController+"\n");
        var scene=new SceneDocument();
        var avatar=scene.CreateGameObject("Avatar");
        var station=avatar.CreateChild("Chair");
        var entry=station.CreateChild("Seat");
        var exit=station.CreateChild("Exit");
        station.AddBoxCollider(System.Numerics.Vector3.One);
        station.AddMonoBehaviour(BuiltinComponents.Avatars,120943834,("PlayerMobility",Text("2")),
            ("seated",Text("1")),("stationEnterPlayerLocation",entry.TransformReference),
            ("stationExitPlayerLocation",exit.TransformReference),("animatorController",Reference(9100000,stationController,2)));
        var raw=run(scene,true,["--assets",directory,"--trace-and-optimize"]);
        var seat=raw.Roots.Single().Find("Chair");
        var data=seat.GetComponent("MonoBehaviour").Properties;
        var key=data["animatorController"]["$snapshot"].Scalar;
        check(seat.GetComponent("BoxCollider")!=null && seat.Find("Seat")!=null && seat.Find("Exit")!=null &&
            raw.Roots.Single().Snapshots[key].TypeName=="AnimatorController","Station dependencies survive AAO");
        var projected=run(raw,true,["--project-components","--trace-and-optimize"]);
        for(int pass=0;pass<2;pass++)
        {
            if(pass!=0)projected=run(projected,true,["--trace-and-optimize"]);
            var root=projected.Roots.Single();
            var snapshot=root.Find("Chair").Snapshots.Values.Single(a=>a.TypeName=="VRCStation");
            check(snapshot.Fields.IntOf("PlayerMobility")==2 && snapshot.Fields.FlagOf("seated") &&
                snapshot.Fields.TextOf("stationEnterPlayerLocation")==entry.Id &&
                snapshot.Fields.TextOf("stationExitPlayerLocation")==exit.Id &&
                root.Snapshots[snapshot.Fields.TextOf("animatorController")].Fields.TextOf("name")=="TestLocomotion" &&
                root.Snapshots.Values.Count(x=>x.TypeName=="AnimationClip")==1,"Station playback round trip");
            PlaybackTests.Bundle(projected);
        }
        var nested=HumanoidTests.Model();
        nested.RemoveSnapshot(nested.Snapshots["Animator.avatar"]);
        var parent=nested.Scene.CreateGameObject("Outer");
        nested.Data.ParentId=parent.Id;
        nested.AddComponent(95,"Animator",("m_Enabled",Text("1")));
        var humanoid=run(nested.Scene,true,["--project-components"]);
        foreach(var pass in new[]{humanoid,run(humanoid,true,[])})
        {
            var owner=pass.Roots.Single().Find("Avatar");
            check(owner.Snapshots.Values.Single(s=>s.TypeName=="Animator").Fields.TextOf("m_Avatar")==owner.Id &&
                owner.Snapshots["Animator.avatar"]["m_TOS"].Children.Any(r=>r["second"].GetValue<string>()=="Pelvis/Spine"),
                "Child humanoid retains a relative skeleton across rebuilds");
            PlaybackTests.Bundle(pass);
        }
        foreach(bool withRig in new[]{false,true})
        {
            var child=new SceneDocument();
            var outer=child.CreateGameObject("Avatar");
            outer.CreateChild("Joint").AddBoxCollider(System.Numerics.Vector3.One);
            var actorNode=outer.CreateChild("Actor");
            if(withRig)actorNode.GenericAvatar=new SceneGenericAvatar("ActorRig");
            actorNode.CreateChild("Joint").AddBoxCollider(System.Numerics.Vector3.One);
            actorNode.AddComponent(95,"Animator",
                ("m_Controller",Reference(9100000,stationController,2)),("m_ApplyRootMotion",Text("1")));
            projected=run(child,true,["--assets",directory,"--project-components"]);
            for(int pass=0;pass<2;pass++)
            {
                if(pass!=0)projected=run(projected,true,[]);
                var root=projected.Roots.Single();
                var actor=root.Find("Actor").Snapshots.Values.Single(s=>s.TypeName=="Animator");
                if(!withRig)check(actor.Fields.TextOf("m_Avatar")=="","Child Animator without a rig");
                else check(actor.Fields.TextOf("m_Avatar")==root.Find("Actor").Id &&
                    root.Find("Actor").Snapshots["Animator.avatar"]["m_TOS"].Children.Select(r=>r["second"].GetValue<string>())
                        .SequenceEqual(new[]{"","Joint"}),"Child Animator owns a distinct relative rig");
                check(actor.Fields.FlagOf("m_ApplyRootMotion") &&
                    root.Snapshots[actor.Fields.TextOf("m_Controller")].Fields.TextOf("name")=="TestLocomotion" &&
                    root.Snapshots.Values.Count(x=>x.TypeName=="AnimationClip")==1,"Child Animator playback round trip");
                PlaybackTests.Bundle(projected);
            }
        }
    }
}
