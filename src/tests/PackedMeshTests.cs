using System;
using System.IO;
using System.Linq;
using System.Numerics;
using MofuRun;
using Unilacrum;

internal static class PackedMeshTests
{
    // Deliberately encode bit-by-bit independently of the production reader.
    static string Channel(int width,uint[] numbers,int start=0,int range=1)
    {
        var bytes=new byte[(numbers.Length*width+7)/8];
        int bit=0;
        foreach(var v in numbers)
            for(int b=0;b<width;b++,bit++)
                bytes[bit/8]|=(byte)(((v>>b)&1)<<(bit%8));
        return $"{{m_BitSize: {width}, m_Start: {start}, m_Range: {range}, m_NumItems: {numbers.Length}, m_Data: {Convert.ToHexString(bytes)}}}";
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check,string directory)
    {
        var path=Path.Combine(directory,"compressed.asset");
        File.WriteAllText(path+".meta","guid: "+WeightTests.Guid+"\n");
        var identity="{"+string.Join(", ",Enumerable.Range(0,16).Select(i=>$"e{i/4}{i%4}: {(i%5==0 ? 1 : 0)}"))+"}";
        var positions=Channel(13,[4,4,4,5,4,4,4,5,4],-4,8191);
        var source=$$"""
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!43 &4300000
            Mesh:
              m_Name: Body
              m_BindPose:
              - {{string.Join("\n  - ",Enumerable.Repeat(identity,5))}}
              m_MeshCompression: 2
              m_CompressedMesh:
                m_Vertices: {{positions}}
                m_UV: {{Channel(5,[0,0,1,0,0,1, 8,9,10,11, 12,13,14,15, 16,17,18,19],0,31)}}
                m_UVInfo: {{0x70000005u}}
                m_Normals: {{Channel(2,[0,0,0,0,0,0])}}
                m_NormalSigns: {{Channel(1,[1,0,1])}}
                m_Tangents: {{Channel(32,[uint.MaxValue,0,uint.MaxValue,0,uint.MaxValue,0])}}
                m_TangentSigns: {{Channel(1,[1,0,1,1,1,0])}}
                m_FloatColors: {{Channel(4,[15,0,0,15,0,15,0,15,0,0,15,15])}}
                m_Weights: {{Channel(5,[15,10,5,31,16,15])}}
                m_BoneIndices: {{Channel(3,[0,1,2,3,1,4,2])}}
                m_Triangles: {{Channel(2,[0,1,2])}}
              m_SubMeshes:
              - {firstByte: 0, indexCount: 3, topology: 0}
            """;
        File.WriteAllText(path,source);
        string[] assets=["--assets",directory];
        var optimized=run(WeightTests.Model(),true,assets);
        foreach(var scene in new[]{optimized,run(optimized,true,[])})
        {
            var body=scene.Roots.Single().Find("Body");
            var mesh=scene.Meshes[body.MeshId];
            check(mesh.Vertices.SequenceEqual([Vector3.Zero,Vector3.UnitX,Vector3.UnitY]) &&
                mesh.Triangles.SequenceEqual([0,1,2]),"packed position range and indices");
            check(mesh.Normals.SequenceEqual([Vector3.UnitZ,-Vector3.UnitZ,Vector3.UnitZ]) &&
                mesh.Tangents[0]==new Vector4(1,0,0,-1) && mesh.Tangents[1].W==1 &&
                mesh.Colors[2]==new Vector4(0,0,1,1),"packed signs, 32-bit attribute and colors");
            check(mesh.UV0[2]==Vector2.UnitY && mesh.GetUVs(7)[1]==new Vector2(12,13) &&
                scene.Roots.Single().Snapshots.ContainsKey(SceneBinding.MeshUvPrefix+body.MeshId),"packed sparse UV layout");
            var weights=body.Deformation.Influences;
            check(weights.Count==7 && weights.Single(w=>w.Vertex==0 && w.Bone==3).Weight==1f/31 &&
                weights.Single(w=>w.Vertex==1).Weight==1,"packed bone weight remainder");
        }
        foreach(var malformed in new[]{
            source.Replace(positions,positions.Replace("m_NumItems: 9","m_NumItems: 90")),
            source.Replace(Channel(5,[15,10,5,31,16,15]),Channel(5,[23,10,5,31,16,15])),
            source.Replace(Channel(2,[0,1,2]),Channel(2,[0,1,3])),
            source.Replace("m_BitSize: 13","m_BitSize: 33")})
        {
            File.WriteAllText(path,malformed);
            run(WeightTests.Model(),false,assets);
        }
    }
}
