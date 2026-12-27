using System;
using System.Linq;
using System.Numerics;
using Unilacrum;
using static Unilacrum.ComponentValue;

static class ReactiveTests
{
    const string Toggle="a162bb8ec7e24a5abcf457887f1df3fa";
    const string Change="2db441f589c3407bb6fb5f02ff8ab541";
    const string Cutter="762726b8618cac7419e39bdc2b572b3d";
    const string SetMaterial="0adf335711644e34b6c635e94ae61fa7";
    const string Swap="b259b73280ead4e4fbbdafc5e29175d1";
    const string From="aba0123456789abcaba0123456789abc";
    const string To="abc0123456789abcabc0123456789abc";
    const string MaskId="f00dcafeab17f00dcafeab17f00dcafe";
    static ComponentValue Ref(SceneNode node)=>Mapping(("targetObject",node.GameObjectReference));

    static (SceneNode rig,SceneNode body,SceneNode limb) Model()
    {
        var scene=new SceneDocument();
        var root=scene.CreateGameObject("Avatar");
        var limb=root.CreateChild("Limb");
        var obj=root.CreateChild("Body");
        scene.AddMaterial(From,Vector3.One);
        scene.AddMaterial(To,Vector3.UnitX);
        var v=new Vector3[]{new(-2,0,0),new(-1,0,0),new(-2,1,0),new(1,0,0),new(2,0,0),new(1,1,0)};
        scene.AddMesh("mesh",v,[0,1,2,3,4,5],v.Select(_=>Vector3.UnitZ),v.Select(_=>Vector4.One),v.Select(_=>Vector4.One),
            v.Select(p=>new Vector2(p.X<0?.25f:.75f,.5f)),[6],null);
        obj.MaterialId=From;
        obj.MeshId="mesh";
        obj.SetDeformation([new(limb.Id,Matrix4x4.Identity),new(root.Id,Matrix4x4.Identity)],
            Enumerable.Range(0,6).Select(i=>new SceneInfluence(i,i/3,1)),
            [new("Sleeve",100,v.Select(p=>p.X<0?Vector3.UnitY:Vector3.Zero))],root.Id);
        return (root,obj,limb);
    }

    internal static void Verify(Func<SceneDocument,bool,SceneDocument> run,Action<bool,string> check)
    {
        foreach(string filter in new[]{"axis","bone","shape","uv","mask","multi","delete"})
        {
            var (root,body,limb)=Model();
            var tool=root.CreateChild("Cutter");
            if(filter=="delete")
                tool.AddMonoBehaviour(Change,("m_shapes",Sequence(Mapping(("Object",Ref(body)),("ShapeName",Text("Sleeve")),("ChangeType",Text("0"))))));
            else tool.AddMonoBehaviour(Cutter,("m_object",Ref(body)));
            if(filter is "axis" or "multi") tool.AddMonoBehaviour("660848d04d7443b5b6fcfb627e6be5ea");
            if(filter is "bone") tool.AddMonoBehaviour("f8e2c9a1b3d44c6d9a7e5f2c1b8d3e4f",("m_bone",Ref(limb)));
            if(filter is "shape" or "multi") tool.AddMonoBehaviour("da7788c69fae9ff4abae088a0dc92c5b",("m_shapes",Sequence(Text("Sleeve"))));
            if(filter is "uv") tool.AddMonoBehaviour("8c38d6a064dbe9b91f24ee30e85c3c4f",("m_useUMax",Text("1")),("m_uMax",Text(".5")));
            if(filter is "mask")
            {
                root.Scene.AddTexture(MaskId,"mask",2,1,[0,0,0,255,255,255,255,255]);
                tool.AddMonoBehaviour("96a7b00b1dae4a02b61b29bf02241063",("m_maskTexture",Reference(2800000,MaskId)));
            }
            var result=run(root.Scene,true);
            var output=result.Roots.Single().Find("Body");
            var mesh=result.Meshes[output.MeshId];
            check(mesh.Triangles.Count==3 && mesh.Triangles.All(i=>mesh.Vertices[i].X>0) &&
                mesh.Colors.Count==mesh.Vertices.Count && mesh.GetUVs(0).Count==mesh.Vertices.Count,
                "MA mesh selector "+filter);
        }
        foreach(bool swap in new[]{true,false})
        {
            var (root,body,_)=Model();
            root.AddMonoBehaviour(Toggle,("m_objects",Sequence(Mapping(("Object",Ref(body)),("Active",Text("0"))))));
            root.AddMonoBehaviour(Change,("Shapes",Sequence(Mapping(("Object",Ref(body)),("ShapeName",Text("Sleeve")),
                ("ChangeType",Text("1")),("Value",Text("35"))))));
            if(swap)
                root.AddMonoBehaviour(Swap,("m_root",Ref(root)),("m_swaps",Sequence(Mapping(("From",Reference(2100000,From)),("To",Reference(2100000,To))))));
            else
                root.AddMonoBehaviour(SetMaterial,("m_objects",Sequence(Mapping(("Object",Ref(body)),("Material",Reference(2100000,To)),("MaterialIndex",Text("0"))))));
            var result=run(root.Scene,true).Roots.Single().Find("Body");
            check(!result.Active,"MA object toggle");
            check(result.Deformation.Frames.Single().Weight==35,"MA shape change");
            check(result.MaterialId==To,"MA material "+(swap?"swap":"setter"));
        }
    }
}
