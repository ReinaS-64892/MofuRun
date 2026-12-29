using System;
using System.Linq;
using System.Numerics;
using Unilacrum;
using static MofuRun.PlaybackFields;
using static Unilacrum.ComponentValue;

internal static class HumanoidTests
{
    const string Trace="8ad67726f6714ccbbb27913837ce7b15";
    const string Vha="33dac8cfeaeb4c399ddd90597f849f70";
    const string Floor="ba18e6eae93342fd8774b3f3f132928a";

    internal static SceneNode Model()
    {
        var scene=new SceneDocument();
        var root=scene.CreateGameObject("Avatar");
        var joints=new System.Collections.Generic.List<SceneHumanBone>();
        var pose=new System.Collections.Generic.List<SceneSkeletonBone> {new(root.Name,Vector3.Zero,Quaternion.Identity,Vector3.One)};
        SceneNode Joint(SceneNode parent,string name,Vector3 offset,string mapped=null)
        {
            var node=parent.CreateChild(name);
            node.LocalPosition=offset;
            pose.Add(new(name,offset,Quaternion.Identity,Vector3.One,parent.Name));
            joints.Add(new(name,mapped??name));
            return node;
        }
        var hips=Joint(root,"Pelvis",Vector3.UnitY,"Hips");
        var spine=Joint(hips,"Spine",Vector3.UnitY*.25f);
        Joint(spine,"Head",Vector3.UnitY*.5f);
        foreach(var side in new[]{"Left","Right"})
        {
            var sign=side=="Left"?1:-1;
            var arm=Joint(spine,side+"UpperArm",new Vector3(.18f*sign,.3f,0));
            var elbow=Joint(arm,side+"LowerArm",Vector3.UnitX*.27f*sign);
            Joint(elbow,side+"Hand",Vector3.UnitX*.25f*sign);
        }
        foreach(var side in new[]{"Left","Right"})
        {
            var leg=Joint(hips,side+"UpperLeg",Vector3.UnitX*(side=="Left"?.13f:-.13f));
            var knee=Joint(leg,side+"LowerLeg",Vector3.UnitY*-.46f);
            Joint(knee,side+"Foot",Vector3.UnitY*-.43f);
        }
        root.HumanoidAvatar=new SceneHumanoidAvatar("Imported",joints,pose).WithModelPose(scene);
        root.AddSnapshot(Unilacrum.AssetBundle.HumanoidRigBuilder.Build(scene));
        return root;
    }

    internal static void Verify(Func<SceneDocument,bool,SceneDocument> run,Action<bool,string> check)
    {
        {
            var avatar=Model();
            var accessory=avatar.CreateChild("Unused").CreateChild("Head");
            var head=avatar.Scene.Nodes.Single(n=>n.Name=="Head" && n.Id!=accessory.Id);
            avatar.AddMonoBehaviour(Trace);
            var optimized=run(avatar.Scene,true);
            check(optimized.Nodes.Any(n=>n.Id==head.Id) && !optimized.Nodes.Any(n=>n.Id==accessory.Id),
                "the compiled humanoid protects the mapped joint without unrelated namesakes");
        }
        foreach(bool trace in new[]{false,true})
        {
            var root=Model();
            var level=root.CreateChild("Base");
            level.LocalPosition=new(1,.25f,2);
            level.AddMonoBehaviour(Floor);
            root.AddSnapshot(new("AvatarDescriptor","VRCAvatarDescriptor",[
                SnapshotField.Group("ViewPosition","Vector3f",[N("x",.125f),N("y",1.75f),N("z",.15f)])
            ],"VRC.SDK3.Avatars.Components","VRCSDK3A"));
            if(trace) root.AddMonoBehaviour(Trace);
            var output=run(root.Scene,true);
            var built=output.Roots.Single();
            var view=built.Snapshots["AvatarDescriptor"]["ViewPosition"].Children;
            check(built.Find("Pelvis").LocalPosition==Vector3.UnitY*.75f &&
                built.HumanoidAvatar.Skeleton[1].Position==Vector3.UnitY*.75f &&
                built.Snapshots["Animator.avatar"]["m_HumanDescription"]["m_Skeleton"].Children[1]["m_Position"].Children.FloatOf("y")==.75f &&
                built.HumanoidAvatar.DefaultPose[1].Position==Vector3.UnitY*.75f && view.FloatOf("y")==1.5f && view.FloatOf("x")==.125f && view.FloatOf("z")==.15f,"MA Floor Adjuster updates hips, rest pose and view");
            PlaybackTests.Bundle(output);
        }
        foreach(bool trace in new[]{false,true})
        {
            var root=Model();
            var scene=root.Scene;
            var head=root.Find("Pelvis/Spine/Head");
            var hat=head.CreateChild("Hat");
            hat.AddMonoBehaviour(Vha);
            // Current MA drops redundant targets below an already marked root.
            var nested=hat.CreateChild("Ribbon");
            nested.AddMonoBehaviour(Vha);
            nested.CreateChild("Tip").AddMonoBehaviour(Vha);
            if(trace) root.AddMonoBehaviour(Trace);
            var mesh=root.CreateChild("Hair");
            scene.AddMesh("mesh",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2]);
            scene.AddMaterial("mat",Vector3.One);
            mesh.MeshId="mesh";
            mesh.MaterialId="mat";
            mesh.SetDeformation([new(head.Id,Matrix4x4.Identity),new(hat.Id,Matrix4x4.Identity)],
                [new(0,0,1),new(1,1,1),new(2,1,1)],[],root.Find("Pelvis").Id);
            var output=run(scene,true);
            for(int pass=0;pass<2;pass++)
            {
                if(pass==1)output=run(output,true);
                var built=output.Roots.Single();
                var clone=built.Find("Pelvis/Spine/Head/Head (VHA Clone)");
                var chop=output.Nodes.SelectMany(n=>n.Snapshots.Values).Single(s=>s.TypeName=="VRCHeadChop");
                var targets=chop.Fields.Rows("targetBones");
                check(chop.Fields.FloatOf("globalScaleFactor")==1 && targets.Count==2 &&
                    targets.All(t=>t.Children.FloatOf("scaleFactor")==1) &&
                    targets.Select(t=>t.Children.TextOf("transform")).ToHashSet().SetEquals([hat.Id,clone.Id]) &&
                    built.Find("Hair").Deformation.Bones.Any(b=>b.NodeId==clone.Id),"MA VHA head chop and retargeted bone");
                PlaybackTests.Bundle(output);
            }
        }
    }
}
