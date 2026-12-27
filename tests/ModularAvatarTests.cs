using System;
using System.Linq;
using System.Numerics;
using Unilacrum;
using static Unilacrum.ComponentValue;
using static MofuRun.PlaybackFields;

static class ModularAvatarTests
{
    const string Armature="2df373bf91cf30b4bbd495e11cb1a2ec";
    const string Proxy="42581d8044b64899834d3d515ab3a144";
    const string Replace="7e949680c0864ee7b441d9b2c93b890b";
    const string Settings="560fdafd46c74b2db6422fdf0e7f2363";
    const string Scale="09a660aa9d4e47d992adcac5a05dd808";
    const string Trace="8ad67726f6714ccbbb27913837ce7b15";
    static ComponentValue ReferenceTo(SceneNode n)=>Mapping(("targetObject",n.GameObjectReference));
    static ComponentValue XYZ(string x,string y,string z)=>Mapping(("x",Text(x)),("y",Text(y)),("z",Text(z)));
    static SceneNode Skin(SceneNode root,SceneNode bone)
    {
        root.Scene.AddMaterial("base",Vector3.One);
        root.Scene.AddMesh("tri",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2]);
        var mesh=root.CreateChild("Clothes");
        mesh.MeshId="tri";
        mesh.MaterialId="base";
        mesh.SetDeformation([new(bone.Id,Matrix4x4.Identity)],[new(0,0,1),new(1,0,1),new(2,0,1)],[],bone.Id);
        return mesh;
    }

    internal static void Verify(Func<SceneDocument,bool,SceneDocument> run,Action<bool,string> check)
    {
        {
            var root=new SceneDocument().CreateGameObject("Avatar");
            var probe=root.CreateChild("Anchor");
            var skin=Skin(root,root);
            root.Scene.AddMaterial("second",Vector3.One);
            skin.AddSnapshot(new("Renderer.materials","SkinnedMeshRenderer",[
                Vec("m_Materials","PPtr<Material>",[Link("data","Material","base"),Link("data","Material","second")])]));
            root.AddMonoBehaviour(Settings,("InheritProbeAnchor",Text("1")),("ProbeAnchor",ReferenceTo(probe)));
            var result=run(root.Scene,true);
            for(int pass=0;pass<2;pass++)
            {
                if(pass>0)result=run(result,true);
                var output=result.Roots.Single().Find("Clothes");
                var settings=output.Snapshots["Renderer.settings"].Fields;
                check(settings.TextOf("m_ProbeAnchor")==probe.Id && settings.FlagOf("m_ReceiveShadows") &&
                    result.Roots.Single().Find("Anchor")!=null,"MA mesh probe anchor");
                check(output.MaterialId=="base" && output.Snapshots["Renderer.materials"]["m_Materials"].Children.Last().GetValue<string>()=="second",
                    "Captured extra material pass");
                PlaybackTests.Bundle(result);
            }
        }
        foreach(bool keepWorld in new[]{false,true})
        {
            var root=new SceneDocument().CreateGameObject("Avatar");
            var head=root.CreateChild("Armature").CreateChild("Head");
            head.LocalPosition=Vector3.UnitY;
            var hat=root.CreateChild("Hat");
            hat.LocalPosition=Vector3.UnitY*3;
            hat.AddBoxCollider(Vector3.One);
            hat.AddMonoBehaviour(Proxy,("subPath",Text("Armature/Head")),("attachmentMode",Text(keepWorld?"2":"1")));
            var output=run(root.Scene,true).Roots.Single();
            var moved=output.Find("Armature/Head/Hat");
            check(moved!=null && moved.LocalPosition==(keepWorld?Vector3.UnitY*2:Vector3.Zero) && moved.Components.Count==1,
                "MA bone proxy attachment and pose");
        }
        {
            var root=new SceneDocument().CreateGameObject("Avatar");
            var scale=root.CreateChild("Belt");
            scale.AddMonoBehaviour(Scale,("m_Scale",XYZ("1.25","1","1.25")));
            var skin=Skin(root,scale);
            skin.AddMonoBehaviour(Settings,("RootBone",ReferenceTo(root)),("InheritBounds",Text("1")),
                ("Bounds",Mapping(("m_Center",XYZ("0","1","0")),("m_Extent",XYZ("3","2","1")))));
            var result=run(root.Scene,true).Roots.Single();
            var deformation=result.Find("Clothes").Deformation;
            var proxy=result.Find("Belt/ScaleProxy");
            check(proxy!=null && proxy.LocalScale==new Vector3(1.25f,1,1.25f) && deformation.Bones.Single().NodeId==proxy.Id,
                "MA scale proxy skin remapping");
            check(deformation.RootBoneId==root.Id && deformation.Renderer?.LocalBounds.Center==Vector3.UnitY &&
                deformation.Renderer.LocalBounds.Extents==new Vector3(3,2,1),"MA mesh settings bounds");
        }
        {
            var root=new SceneDocument().CreateGameObject("Avatar");
            var baseRig=root.CreateChild("Armature");
            var hips=baseRig.CreateChild("Hips");
            hips.LocalPosition=Vector3.UnitY;
            var outfit=root.CreateChild("GarmentRig");
            var other=outfit.CreateChild("Cloth_Hips");
            other.LocalPosition=Vector3.UnitY;
            outfit.AddMonoBehaviour(Armature,("mergeTarget",ReferenceTo(baseRig)),("prefix",Text("Cloth_")),("mangleNames",Text("0")));
            Skin(root,other);
            var result=run(root.Scene,true).Roots.Single();
            var deformation=result.Find("Clothes").Deformation;
            check(result.Find("GarmentRig")==null && deformation.Bones.Single().NodeId==hips.Id &&
                deformation.RootBoneId==hips.Id && deformation.Bones[0].BindPose==Matrix4x4.Identity,
                "MA merge armature and bind poses");
        }
        {
            var root=new SceneDocument().CreateGameObject("Avatar");
            var old=root.CreateChild("Old");
            var child=old.CreateChild("Child");
            child.AddBoxCollider(Vector3.One);
            var sibling=root.CreateChild("Sibling");
            sibling.AddBoxCollider(Vector3.One);
            var next=root.CreateChild("New");
            next.LocalPosition=Vector3.UnitX;
            next.AddMonoBehaviour(Replace,("targetObject",ReferenceTo(old)));
            root.AddMonoBehaviour("000000000000000000000000000000ab",("handle",old.TransformReference));
            root.AddMonoBehaviour(Trace);
            var result=run(root.Scene,true).Roots.Single();
            check(result.Find("Old")==null && result.Children.First().Id==next.Id &&
                result.Find("New/Child")?.LocalPosition==-Vector3.UnitX,"MA replace hierarchy");
            check(result.Components.Single().Properties["handle"]["fileID"].Scalar==next.TransformReference["fileID"].Scalar,
                "MA replace opaque reference");
        }
    }
}
