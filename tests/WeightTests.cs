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
