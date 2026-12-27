using System;
using System.IO;
using System.Numerics;
using System.Linq;
using System.Reflection;
using Unilacrum;
using Unilacrum.AssetBundle;
using static System.Buffers.Binary.BinaryPrimitives;
using static Unilacrum.ComponentValue;

internal static class SerializedAssetTests
{
    // Wrap objects created by the OSS Unilacrum writer in a standalone
    // SerializedFile. No SDK or engine-produced fixture is required.
    static byte[] Asset(bool common,params (int Class,long Id,Action<BinaryWriter> Write)[] records)
    {
        using var file=new MemoryStream();
        using var writer=new BinaryWriter(file);
        writer.Write(new byte[48]);
        writer.Write("2022.3.22f1\0"u8);
        writer.Write(-2);
        writer.Write(true);
        writer.Write(records.Length);
        foreach(var (id,_,_) in records)
        {
            writer.Write(id);
            writer.Write(false);
            writer.Write((short)-1);
            var tree=TypeTree.Create(id,commonStrings:common);
            writer.Write(tree.TypeHash);
            tree.Write(writer);
        }
        using var body=new MemoryStream();
        using var payload=new BinaryWriter(body);
        writer.Write(records.Length);
        for(int i=0;i<records.Length;i++)
        {
            while(body.Length%8!=0)payload.Write((byte)0);
            long position=body.Length;
            records[i].Write(payload);
            while(file.Length%4!=0)writer.Write((byte)0);
            writer.Write(records[i].Id);
            writer.Write(position);
            writer.Write(checked((int)(body.Length-position)));
            writer.Write(i);
        }
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write((byte)0);
        int metadata=(int)file.Length-48;
        while(file.Length%16!=0)writer.Write((byte)0);
        long start=file.Length;
        body.WriteTo(file);
        var bytes=file.ToArray();
        WriteInt32BigEndian(bytes.AsSpan(8),22);
        WriteInt32BigEndian(bytes.AsSpan(20),metadata);
        WriteInt64BigEndian(bytes.AsSpan(24),bytes.Length);
        WriteInt64BigEndian(bytes.AsSpan(32),start);
        return bytes;
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check,string directory)
    {
        string path=Path.Combine(directory,"geometry.asset");
        File.WriteAllText(path+".meta","guid: "+WeightTests.Guid+"\n");
        var fixture=new SceneDocument();
        var root=fixture.CreateGameObject("Character");
        var bones=Enumerable.Range(0,5).Select(i=>new SceneBone(root.CreateChild("Bone"+i).Id,Matrix4x4.Identity)).ToArray();
        var body=root.CreateChild("Body");
        root.GenericAvatar=new SceneGenericAvatar("Binary Rig");
        HumanoidRigBuilder.UpdateGeneric(fixture,true);
        var rig=root.Snapshots["Animator.avatar"];
        var vertices=new[]{Vector3.Zero,Vector3.UnitX,Vector3.UnitY};
        fixture.AddMesh("face",vertices,[0,1,2],null,null,null,[Vector2.Zero,Vector2.UnitX,Vector2.UnitY],[3],null);
        body.MeshId="face";
        var shape=new SceneBlendFrame("顎",100,[Vector3.Zero,Vector3.UnitZ,Vector3.Zero],
            [Vector3.Zero,Vector3.UnitY,Vector3.Zero],[Vector3.Zero,Vector3.UnitX,Vector3.Zero]);
        body.SetDeformation(bones,[..Enumerable.Range(0,5).Select(i=>new SceneInfluence(0,i,(5-i)/15f)),
            new(1,0,1),new(2,1,1)],[shape],root.Id);
        var write=typeof(PrefabBundleWriter).GetMethod("Mesh",BindingFlags.NonPublic|BindingFlags.Static);
        byte[] Build(bool common)=>Asset(common,(90,9000000,w=>TypeTree.WriteRig(w,rig,null)),
            (43,4300000,w=>write.Invoke(null,[w,fixture.Meshes["face"],body.Deformation,null,false,0])));
        foreach(bool common in new[]{false,true})
        {
            var bytes=Build(common);
            File.WriteAllBytes(path,bytes);
            var source=WeightTests.Model();
            var avatar=source.Roots.Single();
            avatar.Components.Single().SetField("optimizeBlendShape",Text("0"));
            avatar.AddComponent(95,"Animator",("m_Avatar",Reference(9000000,WeightTests.Guid,2)));
            var result=run(source,true,["--assets",directory]);
            foreach(var scene in new[]{result,run(result,true,[])})
            {
                var output=scene.Roots.Single();
                var renderer=output.Find("Body");
                var mesh=scene.Meshes[renderer.MeshId];
                check(mesh.Vertices.SequenceEqual(vertices)&&mesh.Triangles.SequenceEqual([0,1,2]),"binary vertex and index buffers");
                var skin=renderer.Deformation;
                check(skin.Influences.Count==7&&skin.Influences.Count(i=>i.Vertex==0)==5,"binary variable weights");
                var frame=skin.Frames.Single();
                check(frame.Name==shape.Name&&frame.DeltaVertices.SequenceEqual(shape.DeltaVertices)&&
                    frame.DeltaNormals.SequenceEqual(shape.DeltaNormals)&&frame.DeltaTangents.SequenceEqual(shape.DeltaTangents),
                    "binary blend shape deltas");
                check(output.GenericAvatar!=null&&output.Snapshots.ContainsKey("Animator.avatar"),"binary Avatar rig");
            }
            void Reject(byte[] data,long id)
            {
                try {SerializedAsset.Read(new MemoryStream(data),id,43);}
                catch(InvalidDataException){return;}
                throw new Exception("Incomplete or wrong-class binary mesh accepted");
            }
            Reject(bytes,9000000);
            Reject(bytes[..^1],4300000);
            WriteInt32BigEndian(bytes.AsSpan(20),4);
            Reject(bytes,4300000);
        }
    }
}
