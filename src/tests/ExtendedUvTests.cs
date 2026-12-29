using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MofuRun;
using UnityEngine;
using Unilacrum;
using static Unilacrum.ComponentValue;

internal static class ExtendedUvTests
{
    const string Guid="95059f43918777048a8d4f9c2b4d2bba";
    const string ByTile="9c28afa2e4d445a5b6c8beffa8daa0e2";
    static string Geometry()
    {
        using var memory=new MemoryStream();
        using var values=new BinaryWriter(memory);
        for(int i=0;i<6;i++)
        {
            values.Write((float)i);
            values.Write((float)(i%3==1 ? 1 : 0));
            values.Write(0f);
            values.Write((i<3 ? 0f : 1f)+.1f);
            values.Write(.25f);
            values.Write(i+.75f);
            values.Write(i+10f);
            values.Write(i+20f);
            values.Write(i+30f);
            values.Write(-i-40f);
        }
        return Convert.ToHexString(memory.ToArray());
    }

    static void VerifyUV(SceneDocument scene,int first,Action<bool,string> check)
    {
        int count=6-first;
        var node=scene.Roots.Single().Find("Jacket");
        var geometry=scene.Meshes[node.MeshId];
        check(geometry.Vertices.Count==count && geometry.GetUVs(7).Count==count,"wide UV geometry count");
        var binding=new SceneBinding(scene);
        var mesh=binding.Root.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh;
        var uv0=new List<Vector3>();
        var uv7=new List<Vector4>();
        mesh.GetUVs(0,uv0);
        mesh.GetUVs(7,uv7);
        for(int v=0;v<count;v++)
        {
            int i=(int)mesh.vertices[v].x;
            check(i>=first && uv0[v].z==i+.75f && uv7[v]==new Vector4(i+10,i+20,i+30,-i-40),
                "vertex UV components remain associated after AAO");
        }
        check(scene.Roots.Single().Snapshots.Keys.Where(k=>k.StartsWith(SceneBinding.MeshUvPrefix,StringComparison.Ordinal))
            .SequenceEqual([SceneBinding.MeshUvPrefix+node.MeshId]),"release replaced mesh UV payload");
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check,string directory)
    {
        var path=Path.Combine(directory,"jacket.asset");
        File.WriteAllText(path+".meta","guid: "+Guid+"\n");
        File.WriteAllText(path,$$"""
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!43 &4300000
            Mesh:
              m_Name: Jacket
              m_VertexData:
                m_VertexCount: 6
                m_Channels:
                - {stream: 0, offset: 0, format: 0, dimension: 3}
                - {dimension: 0}
                - {dimension: 0}
                - {dimension: 0}
                - {stream: 0, offset: 12, format: 0, dimension: 3}
                - {dimension: 0}
                - {dimension: 0}
                - {dimension: 0}
                - {dimension: 0}
                - {dimension: 0}
                - {dimension: 0}
                - {stream: 0, offset: 24, format: 0, dimension: 4}
                _typelessdata: {{Geometry()}}
              m_IndexBuffer: 000001000200030004000500
              m_SubMeshes:
              - {firstByte: 0, indexCount: 6, topology: 0}
            """);
        var input=new SceneDocument();
        var skin=input.CreateGameObject("Avatar").CreateChild("Jacket");
        skin.AddComponent(137,"SkinnedMeshRenderer",("m_Mesh",Reference(4300000,Guid,2)),
            ("m_Materials",Sequence(Reference(10303,"0000000000000000f000000000000000",0))));
        var loaded=run(input,true,["--assets",directory]);
        VerifyUV(loaded,0,check);

        var stream=Path.Combine(directory,"data","body.resS");
        Directory.CreateDirectory(Path.GetDirectoryName(stream));
        var bytes=Convert.FromHexString(Geometry());
        File.WriteAllBytes(stream,[1,2,3,4,5,..bytes,6]);
        var yaml=File.ReadAllText(path).Replace(Geometry(),"");
        void Streamed(string name,int offset)=>File.WriteAllText(path,yaml+
            $"\n  m_StreamData: {{offset: {offset}, size: {bytes.Length}, path: {name}}}\n");
        foreach(var name in new[]{"data/body.resS","archive:/data/body.resS"})
        {
            Streamed(name,5);
            VerifyUV(run(input,true,["--assets",directory]),0,check);
        }
        Streamed("data/body.resS",7);
        run(input,false,["--assets",directory]);
        Streamed("missing.resS",0);
        run(input,false,["--assets",directory]);
        Streamed(Path.GetFullPath(stream),5);
        run(input,false,["--assets",directory]);
        var root=loaded.Roots.Single();
        root.Find("Jacket").AddMonoBehaviour(ByTile,("materials",Sequence(Mapping(("removeTile0",Text("1"))))));
        var filtered=run(loaded,true,["--trace-and-optimize"]);
        VerifyUV(filtered,3,check);
        VerifyUV(run(filtered,true,[]),3,check);
        var result=filtered.Roots.Single();
        var snapshot=result.Snapshots.Single(s=>s.Key.StartsWith(SceneBinding.MeshUvPrefix,StringComparison.Ordinal)).Value;
        result.RemoveSnapshot(snapshot);
        result.AddSnapshot(new(snapshot.Key,snapshot.TypeName,[SnapshotField.Scalar("uv0","Float32Z",new byte[4])]));
        run(filtered,false,[]);
    }
}
