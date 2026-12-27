using System;
using System.IO;
using System.Linq;
using Anatawa12.AvatarOptimizer;
using MofuRun;
using Unilacrum;
using VRC.SDK3.Avatars.Components;
using static MofuRun.PlaybackFields;

internal static class DefaultLayerTests
{
    const string Guid="4e4e1a372a526074884b7311d6fc686b";
    static SceneDocument Avatar()
    {
        var root=PlaybackTests.Fixture();
        root.AddMonoBehaviour(ScriptCatalog.Avatars,542108242);
        return root.Scene;
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check,string directory)
    {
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
        var other=run(Avatar(),true,["--trace-and-optimize"]);
        check(!other.Roots.Single().Snapshots.Values.Any(s=>s.TypeName=="AnimatorController"),
            "A later scene does not inherit the previous SDK default");
    }
}
