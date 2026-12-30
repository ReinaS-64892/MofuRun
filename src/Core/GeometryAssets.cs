using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unilacrum;
using Unilacrum.AssetBundle;
using UnityEngine;
using UnityEngine.Rendering;
using N=System.Numerics;
using V=Unilacrum.ComponentValue;
using static System.Buffers.Binary.BinaryPrimitives;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    static Matrix4x4 ReadMatrix(V matrix)
    {
        float At(string key)=>float.Parse(matrix[key].Scalar,Invariant);
        return new Matrix4x4(new N.Matrix4x4(At("e00"),At("e10"),At("e20"),At("e30"),
            At("e01"),At("e11"),At("e21"),At("e31"),At("e02"),At("e12"),At("e22"),At("e32"),
            At("e03"),At("e13"),At("e23"),At("e33")));
    }

    // Resolve the authored geometry before AAO creates its per-renderer
    // MeshInfo2. Keep the renderer fileID usable by all other raw components.
    void BindLinkedGeometry()
    {
        foreach(var go in Objects.Values)
        {
            var node=go.Node;
            if(node.MeshId!="" || go.GetComponent<Renderer>() is not (MeshRenderer or SkinnedMeshRenderer))continue;
            var renderer=go.GetComponent<Renderer>();
            var filter=renderer is MeshRenderer ? go.GetComponent<MeshFilter>() : null;
            var data=renderer.Source?.Properties;
            var pointer=Field(filter?.Source?.Properties??data,"m_Mesh");
            if(pointer==null || data==null)continue;
            var mesh=LinkedMesh(node,pointer,filter?.Source??renderer.Source);
            if(!mesh)continue;
            renderer.sharedMesh=mesh;
            if(filter)filter.sharedMesh=mesh;
            node.MeshId=mesh.Id;
            node.RendererEnabled=renderer.OutputEnabled;
            if(renderer is SkinnedMeshRenderer skin)
            {
                int i=0;
                foreach(var weight in Items(Field(data,"m_BlendShapeWeights")))
                    skin.SetBlendShapeWeight(i++,float.Parse(weight.Scalar,Invariant));
                if(Field(data,"m_AABB")==null)skin.localBounds=mesh.bounds;
                else if(tolerateMissing)
                {
                    // A stale serialized AABB must not discard a valid mesh.
                    // ExportSkin still validates the actual mesh bounds.
                    try { _=new SceneBounds(skin.localBounds.center,skin.localBounds.extents); }
                    catch(InvalidDataException)
                    {
                        WarnMissing($"Invalid SkinnedMeshRenderer bounds on {node.Id}. Using mesh bounds for Local Test.");
                        skin.localBounds=mesh.bounds;
                    }
                }
                ExportSkin(node,skin,mesh);
                foreach(var cloth in node.Components.Where(c=>c.ClassId==183))
                {
                    var link=new ResourceReference(pointer);
                    if(resourceFiles.TryGetValue(link.Guid,out var path) && path.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase))
                        Unilacrum.Prefabs.FbxClothVertexOrder.Bind(path,Scene.Meshes[node.MeshId],cloth);
                }
            }
            WriteMaterialSlots(node,renderer,mesh.subMeshCount);
            WriteRendererSettings(node,renderer);
            node.Data.MeshRendererFileId=renderer.Source.FileId;
            node.Data.MeshFilterFileId=filter?.Source?.FileId??Scene.AllocateId();
            node.Remove(renderer.Source);
            renderer.Source=null;
            if(filter?.Source!=null)
            {
                node.Remove(filter.Source);
                filter.Source=null;
            }
        }
    }

    readonly Dictionary<(string,long),Mesh> externalMeshes=new();
    readonly Dictionary<string,Mesh> particleMeshes=new();

    Mesh LinkedMesh(SceneNode node,V pointer,SceneComponent rendererSource=null)
    {
        var link=new ResourceReference(pointer);
        if(link.IsNull || link.IsLocal || !resourceFiles.TryGetValue(link.Guid,out var path))return null;
        if(!externalMeshes.TryGetValue((link.Guid,link.FileId),out var mesh))
        {
            try
            {
                if(IsModel(path))
                {
                    var model=LoadModel(link.Guid,meshSource:true);
                    if(!model.Meshes.TryGetValue(link.FileId,out var source))
                    {
                        if(!tolerateMissing || rendererSource==null)
                            throw new InvalidDataException("Missing model mesh subasset");
                        WarnMissing($"Unresolved model mesh {link.Guid}:{link.FileId} on {node.Id} "+
                            $"({model.Meshes.Count} imported meshes). Leaving the renderer without geometry for Local Test.");
                        rendererSource.SetField("m_Mesh",V.Reference(0));
                        return null;
                    }
                    mesh=ImportMesh(model.Scene.Meshes[source.MeshId],source.Deformation);
                }
                else if(path.EndsWith(".asset",StringComparison.OrdinalIgnoreCase))mesh=ReadMeshAsset(path,link.FileId);
                else return null;
            }
            catch(Exception e)
            {
                throw new InvalidDataException($"Mesh {path}:{link.FileId} on {node.Name}: {e.Message}",e);
            }
            mesh.Id=ExportMesh(node,mesh);
            mesh.Temporary=false;
            inputMeshes.Add(mesh.Id);
            externalMeshes.Add((link.Guid,link.FileId),mesh);
        }
        return mesh;
    }

    // Particle emitters and their renderers can share a mesh with each
    // other and with an ordinary renderer, without owning a node mesh.
    Mesh ParticleMesh(Component owner,V pointer,out bool unresolved)
    {
        unresolved=false;
        if(pointer==null)return null;
        if(Field(pointer,"$snapshot") is {} key)
        {
            string id=key.Scalar;
            if(id=="")return null;
            if(!particleMeshes.TryGetValue(id,out var local))
            {
                if(!Scene.Meshes.TryGetValue(id,out var mesh))
                    throw new InvalidDataException("Missing particle mesh "+id);
                local=ImportMesh(mesh,null);
                ReadExtendedUV(local,Root.Node.Snapshots.GetValueOrDefault(MeshUvPrefix+id));
                particleMeshes.Add(id,local);
                inputMeshes.Add(id);
            }
            return local;
        }
        if(new ResourceReference(pointer).IsNull)return null;
        var linked=LinkedMesh(owner.gameObject.Node,pointer);
        unresolved=!linked;
        return linked;
    }

    void BindParticleMeshes(ParticleSystemRenderer renderer,V data)
    {
        renderer.renderMode=(ParticleSystemRenderMode)Number(data,"m_RenderMode");
        var meshes=new List<Mesh>();
        foreach(string name in new[]{"m_Mesh","m_Mesh1","m_Mesh2","m_Mesh3"})
        {
            var pointer=Field(data,name);
            var mesh=ParticleMesh(renderer,pointer,out bool missing);
            renderer.unresolvedMeshes|=missing;
            if(!mesh)continue;
            meshes.Add(mesh);
            if(renderer.Source==null || Field(pointer,"$snapshot")!=null)continue;
            renderer.Source.SetField(name,V.Mapping(("$snapshot",V.Text(mesh.Id))));
            // SetField rebuilds the wire document. Reacquire the next slot.
            data=renderer.Source.Properties;
        }
        renderer.particleMeshes=meshes.ToArray();
    }

    // The channel and shape fields correspond to Unilacrum's RenderingTree.
    // YAML and binary assets share all channel, skin and topology checks.
    internal Mesh ReadMeshAsset(string file,long id)
    {
        using var input=File.OpenRead(file);
        Span<byte> header=stackalloc byte[5];
        SerializedAsset binary=null;
        V fields;
        if(input.Read(header)==header.Length && header.SequenceEqual("%YAML"u8))
        {
            input.Position=0;
            var document=ImportCache.Yaml.ReadDocuments(input).Documents.SingleOrDefault(d=>d.FileId==id && d.ClassId==43)
                ?? throw new InvalidDataException("Missing Mesh subasset");
            fields=V.FromDocument(document)["Mesh"];
        }
        else fields=(binary=SerializedAsset.Read(input,id,43)).Fields;
        var packed=Field(fields,"m_CompressedMesh");
        var positions=new PackedChannel(packed,"m_Vertices");
        var mesh=new Mesh {name=fields["m_Name"].Scalar,isReadable=Field(fields,"m_IsReadable")?.Scalar!="0",indexFormat=(IndexFormat)Number(fields,"m_IndexFormat")};
        if(positions.Count>0)ReadPackedMesh(mesh,packed,positions);
        else ReadVertexData(mesh,fields["m_VertexData"],file,Field(fields,"m_StreamData"),binary?.VertexBuffer);
        mesh.bounds=Field(fields,"m_LocalAABB") is {} aabb ? (Bounds)Read(typeof(Bounds),aabb) : Mesh.BoundsOf(mesh.vertices);
        var triangles=new PackedChannel(packed,"m_Triangles");
        byte[] indices=triangles.Count==0 ? binary?.Indices??Convert.FromHexString(fields["m_IndexBuffer"].Scalar) : null;
        int width=mesh.indexFormat switch {IndexFormat.UInt16=>2,IndexFormat.UInt32=>4,_=>throw new InvalidDataException("Invalid index format")};
        int available=triangles.Count==0 ? indices.Length/width : triangles.Count;
        var submeshes=Items(fields["m_SubMeshes"]).ToArray();
        mesh.baseVertices=submeshes.Select(part=>int.Parse(Field(part,"baseVertex")?.Scalar??"0",Invariant)).ToArray();
        mesh.parts=submeshes.Select((part,slot)=>
        {
            int start=int.Parse(part["firstByte"].Scalar,Invariant);
            int count=int.Parse(part["indexCount"].Scalar,Invariant);
            int offset=mesh.baseVertices[slot];
            var topology=(MeshTopology)Number(part,"topology");
            if(topology is not (MeshTopology.Triangles or MeshTopology.Quads))throw new NotSupportedException("Unsupported mesh topology");
            if(start<0 || start%width!=0 || count<0 || count%(topology==MeshTopology.Triangles?3:4)!=0 ||
                count>available-start/width)
                throw new InvalidDataException("Invalid submesh index range");
            var values=new int[count];
            for(int i=0;i<count;i++)
            {
                int raw;
                if(triangles.Count>0)raw=checked((int)triangles.Raw(start/width+i));
                else
                {
                    var span=indices.AsSpan(start+i*width,width);
                    raw=width==2 ? ReadUInt16LittleEndian(span) : checked((int)ReadUInt32LittleEndian(span));
                }
                int index=checked(offset+raw);
                if((uint)index>=mesh.vertexCount)throw new InvalidDataException("Vertex index out of range");
                values[i]=index;
            }
            return (topology,values);
        }).ToArray();
        mesh.bindposes=Items(Field(fields,"m_BindPose")).Select(ReadMatrix).ToArray();
        ReadVariableWeights(mesh,Field(Field(fields,"m_VariableBoneCountWeights"),"m_Data"));
        if(mesh.Weights.Any(w=>(uint)w.boneIndex>=mesh.bindposes.Length))
            throw new InvalidDataException("Mesh skin weight references an invalid bind pose");
        if(Field(fields,"m_Shapes") is {} shapes)ReadMeshShapes(mesh,shapes,binary?.ShapeVertices??default);
        return mesh;
    }

    static int Width(VertexAttributeFormat format)=>format switch
    {
        VertexAttributeFormat.Float32 or VertexAttributeFormat.UInt32 or VertexAttributeFormat.SInt32=>4,
        VertexAttributeFormat.Float16 or VertexAttributeFormat.UNorm16 or VertexAttributeFormat.SNorm16 or
            VertexAttributeFormat.UInt16 or VertexAttributeFormat.SInt16=>2,
        VertexAttributeFormat.UNorm8 or VertexAttributeFormat.SNorm8 or VertexAttributeFormat.UInt8 or VertexAttributeFormat.SInt8=>1,
        _=>throw new InvalidDataException("Unsupported vertex format")
    };

    static float VertexValue(ReadOnlySpan<byte> input,VertexAttributeFormat format)=>format switch
    {
        VertexAttributeFormat.Float32=>ReadSingleLittleEndian(input),
        VertexAttributeFormat.Float16=>(float)ReadHalfLittleEndian(input),
        VertexAttributeFormat.UNorm8=>input[0]/255f,
        VertexAttributeFormat.SNorm8=>Math.Max(-1,(sbyte)input[0]/127f),
        VertexAttributeFormat.UNorm16=>ReadUInt16LittleEndian(input)/65535f,
        VertexAttributeFormat.SNorm16=>Math.Max(-1,ReadInt16LittleEndian(input)/32767f),
        VertexAttributeFormat.UInt8=>input[0],
        VertexAttributeFormat.SInt8=>(sbyte)input[0],
        VertexAttributeFormat.UInt16=>ReadUInt16LittleEndian(input),
        VertexAttributeFormat.SInt16=>ReadInt16LittleEndian(input),
        VertexAttributeFormat.UInt32=>ReadUInt32LittleEndian(input),
        VertexAttributeFormat.SInt32=>ReadInt32LittleEndian(input),
        _=>throw new InvalidDataException("Unsupported vertex format")
    };

    byte[] VertexBuffer(V data,string file,V info,byte[] buffer)
    {
        int size=int.Parse(Field(info,"size")?.Scalar??"0",Invariant);
        if(size==0)return buffer??Convert.FromHexString(data["_typelessdata"].Scalar);
        return ReadAssetStream(file,info,size,"mesh");
    }

    void ReadVertexData(Mesh mesh,V data,string file,V info,byte[] buffer)
    {
        int count=int.Parse(data["m_VertexCount"].Scalar,Invariant);
        var bytes=VertexBuffer(data,file,info,buffer);
        // A zero-vertex mesh can still carry named blend shape channels.
        if(count==0 && bytes.Length==0)return;
        var channels=Items(data["m_Channels"]).Select((c,index)=>new
        {
            index,stream=(int)Number(c,"stream"),offset=(int)Number(c,"offset"),
            format=(VertexAttributeFormat)Number(c,"format"),size=(int)Number(c,"dimension")
        }).Where(c=>c.size!=0).ToArray();
        if(channels.Any(c=>c.size is <1 or >4 || c.stream<0 || c.offset<0 || c.index>13 ||
            c.index is >=4 and <12 && c.size<2) || count<0 || count>bytes.Length/3)
            throw new NotSupportedException("Invalid or unsupported vertex channels");
        var strides=channels.GroupBy(c=>c.stream).ToDictionary(g=>g.Key,g=>g.Max(c=>checked(c.offset+Width(c.format)*c.size)));
        var starts=new Dictionary<int,int>();
        int end=0;
        foreach(var (stream,stride) in strides.OrderBy(kv=>kv.Key))
        {
            int start=checked((end+15)&~15);
            starts[stream]=start;
            end=checked(start+stride*count);
        }
        if(end>bytes.Length)throw new InvalidDataException("Truncated vertex data");
        var lookup=Enumerable.Range(0,14).Select(index=>channels.SingleOrDefault(c=>c.index==index)).ToArray();
        int Size(int index)=>lookup[index]?.size??0;
        float Value(int index,int vertex,int axis)
        {
            var channel=lookup[index];
            int offset=starts[channel.stream]+vertex*strides[channel.stream]+channel.offset+axis*Width(channel.format);
            return VertexValue(bytes.AsSpan(offset),channel.format);
        }
        var range=Enumerable.Range(0,count);
        Vector3[] Vectors(int index)=>range.Select(i=>new Vector3(Value(index,i,0),Value(index,i,1),Value(index,i,2))).ToArray();
        bool implicitWeight=Size(12)==0 && Size(13)==1;
        if(Size(0)!=3 || Size(1) is not (0 or 3) || Size(2) is not (0 or 4) || Size(3) is not (0 or 3 or 4) ||
            (!implicitWeight && Size(12)!=Size(13)))throw new NotSupportedException("Unsupported vertex dimensions");
        mesh.vertices=Vectors(0);
        if(Size(1)!=0)mesh.normals=Vectors(1);
        if(Size(2)!=0)mesh.tangents=range.Select(i=>new Vector4(Value(2,i,0),Value(2,i,1),Value(2,i,2),Value(2,i,3))).ToArray();
        if(Size(3)!=0)mesh.colors=range.Select(i=>new Color(Value(3,i,0),Value(3,i,1),Value(3,i,2),Size(3)==4?Value(3,i,3):1)).ToArray();
        for(int slot=0;slot<8;slot++)
        {
            int c=slot+4;
            mesh.channels[slot]=Size(c) switch
            {
                2=>range.Select(i=>new Vector2(Value(c,i,0),Value(c,i,1))).ToArray(),
                3=>Vectors(c),
                4=>range.Select(i=>new Vector4(Value(c,i,0),Value(c,i,1),Value(c,i,2),Value(c,i,3))).ToArray(),
                _=>Array.Empty<Vector2>()
            };
        }
        mesh.Counts=new byte[count];
        var weights=new List<BoneWeight1>();
        int influences=Size(13);
        for(int i=0;i<count;i++)
            for(int axis=0;axis<influences;axis++)
            {
                float weight=implicitWeight ? 1 : Value(12,i,axis);
                if(weight==0)continue;
                mesh.Counts[i]++;
                weights.Add(new BoneWeight1 {weight=weight,boneIndex=checked((int)Value(13,i,axis))});
            }
        mesh.Weights=weights.ToArray();
    }

    void ReadMeshShapes(Mesh mesh,V data,ReadOnlyMemory<byte> deltas)
    {
        var vertices=Items(Field(data,"vertices")).ToArray();
        var shapes=Items(Field(data,"shapes")).ToArray();
        var weights=Items(Field(data,"fullWeights")).Select(w=>float.Parse(w.Scalar,Invariant)).ToArray();
        if(weights.Length!=shapes.Length)throw new InvalidDataException("Mismatched shape frames");
        foreach(var channel in Items(Field(data,"channels")))
        {
            int first=int.Parse(channel["frameIndex"].Scalar,Invariant);
            int count=int.Parse(channel["frameCount"].Scalar,Invariant);
            var frames=new List<Mesh.Frame>();
            for(int i=first;i<checked(first+count);i++)
            {
                var shape=shapes[i];
                int start=int.Parse(shape["firstVertex"].Scalar,Invariant);
                int size=int.Parse(shape["vertexCount"].Scalar,Invariant);
                var positions=new Vector3[mesh.vertexCount];
                var normals=new Vector3[mesh.vertexCount];
                var tangents=new Vector3[mesh.vertexCount];
                if(!deltas.IsEmpty)
                {
                    static Vector3 Vector(ReadOnlySpan<byte> row)=>new(ReadSingleLittleEndian(row),
                        ReadSingleLittleEndian(row[4..]),ReadSingleLittleEndian(row[8..]));
                    var range=deltas.Span.Slice(checked(start*40),checked(size*40));
                    bool n=Flag(shape,"hasNormals"),t=Flag(shape,"hasTangents");
                    for(int j=0;j<size;j++)
                    {
                        var v=range[(j*40)..];
                        int index=ReadInt32LittleEndian(v[36..]);
                        if((uint)index>=mesh.vertexCount)throw new InvalidDataException("Invalid blend shape vertex");
                        positions[index]=Vector(v);
                        if(n)normals[index]=Vector(v[12..]);
                        if(t)tangents[index]=Vector(v[24..]);
                    }
                }
                else foreach(var v in vertices.AsSpan(start,size))
                {
                    int index=int.Parse(v["index"].Scalar,Invariant);
                    positions[index]=(Vector3)Read(typeof(Vector3),v["vertex"]);
                    if(Flag(shape,"hasNormals"))normals[index]=(Vector3)Read(typeof(Vector3),v["normal"]);
                    if(Flag(shape,"hasTangents"))tangents[index]=(Vector3)Read(typeof(Vector3),v["tangent"]);
                }
                frames.Add(new(weights[i],positions,normals,tangents));
            }
            mesh.Shapes.Add(new(channel["name"].Scalar,frames));
        }
    }
}
