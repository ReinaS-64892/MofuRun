using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Unilacrum;
using static Unilacrum.ComponentValue;
using static MofuRun.PlaybackFields;

internal static class ProjectionTests
{
    const string Physics="2a2c05204084d904aa4945ccff20d8e5";
    const string Contacts="80f1b8067b0760e4bb45023bc2e9de66";
    const string Trace="8ad67726f6714ccbbb27913837ce7b15";
    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        foreach(bool trace in new[]{true,false})
        {
            var scene=new SceneDocument();
            var root=scene.CreateGameObject("Avatar");
            root.AddComponent(95,"Animator",("m_ApplyRootMotion",Text("1")));
            root.AddMonoBehaviour("4ecd63eff847044b68db9453ce219299",-1427037861,("blueprintId",Text("example")));
            root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,
                ("ViewPosition",Mapping(("x",Text("0")),("y",Text("1.5")),("z",Text(".25")))));
            root.AddMonoBehaviour("71a96d4ea0c344f39e277d82035bf9bd",("parameters",Sequence(
                Mapping(("nameOrPrefix",Text("Touch")),("syncType",Text("2"))),
                Mapping(("nameOrPrefix",Text("Hair_Angle")),("syncType",Text("2"))))));
            if(trace)root.AddMonoBehaviour(Trace);
            var hair=root.CreateChild("Hair");
            hair.CreateChild("Tip").LocalPosition=Vector3.UnitY;
            var foot=root.CreateChild("Foot");
            foot.AddBoxCollider(new(1,2,3),isTrigger:true);
            var collider=foot.AddMonoBehaviour(Physics,-1631200402,("radius",Text("2")));
            hair.AddMonoBehaviour(Physics,1661641543,("colliders",Sequence(collider.Reference)),("parameter",Text("Hair")));
            foot.AddMonoBehaviour(Contacts,-1450912254,("parameter",Text("Touch")),("rootTransform",hair.TransformReference),
                ("height",Text("1.25")),("collisionTags",Sequence(Text("Test"))));
            var result=run(scene,true,["--project-components"]);
            for(int n=0;n<2;n++)
            {
                if(n!=0)result=run(result,true,[]);
                var avatar=result.Roots.Single();
                check(!result.Nodes.SelectMany(node=>node.Components).Any(),"Project all raw SDK components");
                var a=avatar.Snapshots;
                check(a["PipelineManager"].Fields.TextOf("blueprintId")=="example" && a["Animator.settings"].Fields.FlagOf("m_ApplyRootMotion"),
                    "Animator and pipeline settings");
                var descriptor=a["AvatarDescriptor"].Fields;
                check(descriptor.Rows("ViewPosition").FloatOf("y")==1.5f &&
                    a[descriptor.TextOf("expressionParameters")].TypeName=="VRCExpressionParameters" &&
                    descriptor.Rows("networkIDs").Single().Children.TextOf("gameObject")==hair.Id,"Projected descriptor links");
                var nodes=result.Nodes.SelectMany(node=>node.Snapshots.Values).Where(s=>s.Key.StartsWith("AvatarComponent.")).ToDictionary(s=>s.TypeName);
                var receiver=nodes["VRCContactReceiver"].Fields;
                check(receiver.TextOf("rootTransform")==hair.Id && receiver.FloatOf("height")==1.25f &&
                    receiver.Rows("collisionTags").Single().GetValue<string>()=="Test","Projected contact");
                if(!trace)
                {
                    check(nodes["VRCPhysBone"].Fields.Rows("colliders").Single().GetValue<string>()==nodes["VRCPhysBoneCollider"].Key,
                        "Projected PhysBone collider reference");
                    check(nodes["BoxCollider"].Fields.FlagOf("m_IsTrigger"),"Projected BoxCollider");
                }
                PlaybackTests.Bundle(result);
            }
        }
        foreach(var file in new[]{
            "UnitTests~/GenericTests/ScaleAdjusterTests/Generic",
            "UnitTests~/GenericTests/TransformMappingThroughSwitchedObject/TransformMappingThroughSwitchedObject",
            "UnitTests~/VRChatTests/AnimateAddedBones/AnimateAddedBones",
            "UnitTests~/VRChatTests/ReactiveComponent/ParameterAssignment/MenuItemsWithChildRC_CreateParameterOnAnimator",
            "Samples/ReactiveMove_FixToWorldExample"})
        {
            var input=UpstreamTests.Read(Path.Combine(UpstreamTests.Source,"modular-avatar",file+".prefab"));
            var numbers=input.Nodes.Where(n=>n.LinkedRendering?.Mesh!=null)
                .Select(n=>n.LinkedRendering.Mesh.FileId).Distinct().Order().ToArray();
            input.Roots.Single().AddMonoBehaviour(Trace);
            var result=run(input,true,["--assets",UpstreamTests.Source,"--project-components"]);
            var projected=result.Roots.Single().Snapshots.Values.Where(s=>s.Key.StartsWith("AvatarMesh."))
                .Select(s=>s["defaultResourceId"].GetValue<long>()).Order();
            check(numbers.Length>0 && numbers.SequenceEqual(projected),"Built-in meshes for "+file);
            PlaybackTests.Bundle(run(result,true,[]));
        }
        var unsupported=new SceneDocument();
        unsupported.CreateGameObject("Unrecognized").AddMonoBehaviour("f1111111111111111111111111111111");
        run(unsupported,false,["--project-components"]);
        var light=UpstreamTests.Read(Path.Combine(UpstreamTests.Source,"modular-avatar/UnitTests~/GenericTests/MergeArmatureTests/ColliderMergeTest.prefab"));
        light.Roots.Single().AddMonoBehaviour(Trace);
        var lights=run(light,true,["--project-components"]);
        check(lights.Nodes.SelectMany(n=>n.Snapshots.Values).Any(s=>s.TypeName=="Light" &&
            s.Fields.Rows("m_BakingOutput").IntOf("probeOcclusionLightIndex")==-1),"Projected lights after armature merge");
        PlaybackTests.Bundle(run(lights,true,[]));
        var folder=Path.Combine(UpstreamTests.Source,"modular-avatar/UnitTests~/VRChatTests");
        foreach(string path in new[]{"Animation/AnimParameterPathRewrite/AnimParameterPathRewriting",
            "ActiveAnimationRetargeterTests/SimpleRetarget","MergeAnimatorTests/Replacement/ReplaceParameters",
            "MergeAnimatorTests/Replacement/ReplacePreservesMergedBlendTrees","MergeDBT/DBT_DoesNotOverwriteParameters"})
        {
            var fixture=UpstreamTests.Read(Path.Combine(folder,path+".prefab"));
            fixture.Roots.Single().AddMonoBehaviour(Trace);
            var projected=run(fixture,true,["--assets",folder,"--project-components"]);
            PlaybackTests.Bundle(run(projected,true,[]));
        }
    }
}
