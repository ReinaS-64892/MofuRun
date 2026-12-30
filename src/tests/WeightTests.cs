using System;
using System.IO;
using System.Linq;
using Unilacrum;
using static Unilacrum.ComponentValue;

internal static class WeightTests
{
    internal const string Guid="55665566556655665566556655665566";
    const string Trace="8ad67726f6714ccbbb27913837ce7b15";

    static string Pack(params uint[] words)
    {
        var bytes=new byte[words.Length*4];
        for(int i=0;i<words.Length;i++)System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i*4),words[i]);
        return Convert.ToHexString(bytes);
    }

    internal static SceneDocument Model()
    {
        var input=new SceneDocument();
        var root=input.CreateGameObject("Character");
        var bones=Enumerable.Range(0,5).Select(i=>root.CreateChild("Bone"+i).TransformReference).ToArray();
        root.CreateChild("Body").AddComponent(137,"SkinnedMeshRenderer",
            ("m_Mesh",Reference(4300000,Guid,2)),("m_Bones",Sequence(bones)),("m_RootBone",root.TransformReference),
            ("m_Materials",Sequence(Reference(10303,"0000000000000000f000000000000000",0))));
        root.AddMonoBehaviour(Trace,("removeUnusedObjects",Text("0")));
        return input;
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check,string directory)
    {
        foreach(bool weighted in new[]{false,true})
        {
            var scene=new SceneDocument();
            var avatar=scene.CreateGameObject("Root");
            var removed=avatar.CreateChild("Removed");
            var keep=avatar.CreateChild("Keep");
            var body=avatar.CreateChild("Body");
            scene.AddMaterial("white",System.Numerics.Vector3.One);
            scene.AddMesh("triangle",[new(0,0,1),new(0,1,0),new(1,0,0)],[0,1,2]);
            body.MeshId="triangle";
            body.MaterialId="white";
            var pose=System.Numerics.Matrix4x4.CreateTranslation(1,2,3);
            body.SetDeformation([new(removed.Id,System.Numerics.Matrix4x4.Identity),new(keep.Id,pose)],
                weighted ? [new(0,0,1),new(1,0,.25f),new(1,1,.75f),new(2,1,1)] :
                    [new(0,1,1),new(1,1,1),new(2,1,1)],[],avatar.Id);
            var binding=new MofuRun.SceneBinding(scene);
            UnityEngine.Object.DestroyImmediate(binding.Root.transform.Find("Removed").gameObject);
            using var warnings=new StringWriter();
            var stderr=Console.Error;
            try
            {
                Console.SetError(warnings);
                binding.CommitMeshes();
            }
            finally { Console.SetError(stderr); }
            check(warnings.ToString().Contains("Missing weighted bones on Body at indices [0]")==weighted,
                "Warn only when the missing slot affects a vertex");
            var skin=body.Deformation;
            check(skin.Bones.Count==2 && skin.Bones[0].NodeId=="" && skin.Bones[1].NodeId==keep.Id &&
                skin.Bones[1].BindPose==pose && skin.RootBoneId==avatar.Id,"Preserve the null bone slot and surviving bind pose");
            PlaybackTests.Bundle(binding.Scene);
            var restored=new MofuRun.SceneBinding(binding.Scene).Root.GetComponentInChildren<UnityEngine.SkinnedMeshRenderer>();
            var baked=new UnityEngine.Mesh();
            restored.BakeMesh(baked);
            check(restored.bones[0] is null && baked.vertices[0]==(weighted?UnityEngine.Vector3.zero:new UnityEngine.Vector3(1,2,4)) &&
                baked.vertices[1]==new UnityEngine.Vector3(1,3,3)*(weighted ? .75f : 1) &&
                baked.vertices[2]==new UnityEngine.Vector3(2,2,3),"Missing bones contribute zero without renormalizing live weights");
        }
        var path=Path.Combine(directory,"body.asset");
        File.WriteAllText(path+".meta","guid: "+Guid+"\n");
        const uint one=0x3f800000;
        var data=Pack(0,0,0,2, one,0,0,0, 0,one,0,1);
        var identity="{"+string.Join(", ",Enumerable.Range(0,16).Select(i=>$"e{i/4}{i%4}: {(i%5==0 ? 1 : 0)}"))+"}";
        void Write(string weights)=>File.WriteAllText(path,$$"""
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!43 &4300000
            Mesh:
              m_Name: Body
              m_BindPose:
              - {{string.Join("\n  - ",Enumerable.Repeat(identity,5))}}
              m_VertexData:
                m_VertexCount: 3
                m_Channels:
                - {stream: 0, offset: 0, format: 0, dimension: 3}
                - {{string.Join("\n    - ",Enumerable.Repeat("{dimension: 0}",12))}}
                - {stream: 0, offset: 12, format: 10, dimension: 1}
                _typelessdata: {{data}}
              m_VariableBoneCountWeights:
                m_Data: {{weights}}
              m_IndexBuffer: 000001000200
              m_SubMeshes:
              - {firstByte: 0, indexCount: 3, topology: 0}
            """);
        string[] assets=["--assets",directory];
        Write("");
        SceneDocument InvalidBounds()
        {
            var scene=Model();
            scene.Roots.Single().Find("Body").Components.Single().SetField("m_AABB",
                Mapping(("m_Extent",Mapping(("x",Text("-1")),("y",Text("1")),("z",Text("1"))))));
            return scene;
        }
        try {new MofuRun.SceneBinding(InvalidBounds(),directory);check(false,"Invalid bounds accepted in strict mode");}
        catch(InvalidDataException e) when(e.Message.Contains("non-negative extents")) {}
        var preview=new MofuRun.SceneBinding(InvalidBounds(),directory,tolerateMissing:true);
        var previewSkin=preview.Root.GetComponentInChildren<UnityEngine.SkinnedMeshRenderer>();
        check(previewSkin.localBounds==previewSkin.sharedMesh.bounds,"Local Test replaces a negative renderer extent with mesh bounds");
        var implicitWeights=run(Model(),true,assets).Roots.Single().Find("Body").Deformation;
        check(implicitWeights.Influences.Select(w=>w.Bone).SequenceEqual([2,0,1]) &&
            implicitWeights.Influences.All(w=>w.Weight==1),"single index implies full weight");

        uint[] variable=[4,9,10,11, 0x55550000,0x44440001,0x33330002,0x22220003,0x11110004,0xffff0000,0xffff0001];
        foreach(string encoded in new[]{Pack(variable),"["+string.Join(", ",variable)+"]"})
        {
            Write(encoded);
            var full=run(Model(),true,assets);
            foreach(var output in new[]{full,run(full,true,[])})
            {
                var body=output.Roots.Single().Find("Body").Deformation;
                var first=body.Influences.Where(w=>w.Vertex==0).ToArray();
                check(body.Influences.Count==7 && first.Length==5 && Math.Abs(first.Sum(w=>w.Weight)-1)<1e-6f &&
                    Math.Abs(first.Single(w=>w.Bone==4).Weight-1f/15)<1e-6f,"variable skin weights override fallback after T&O");
            }
        }
        variable[2]=8;
        Write(Pack(variable));
        run(Model(),false,assets);
        variable[2]=10;
        variable[6]=0x33330006;
        Write(Pack(variable));
        run(Model(),false,assets);
    }
}
