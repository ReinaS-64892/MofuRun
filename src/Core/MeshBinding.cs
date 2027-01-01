using System.Runtime.InteropServices;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Unilacrum;
using N = System.Numerics;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    internal readonly Dictionary<string,Material> Materials = new();
    readonly Dictionary<Mesh,string> outputMeshes = new();
    // Unilacrum addresses channels by (name, occurrence). AAO uses a map
    // keyed by name and would rename collisions after animation analysis.
    // Give repeated channels stable names before any plugin sees them.
    string channelSuffix;
    readonly Dictionary<Mesh,Dictionary<string,(string name,int occurrence)>> outputChannels=new();
    internal string ChannelName(string name,int occurrence) =>
        occurrence==0 || channelSuffix==null ? name : name+channelSuffix+occurrence.ToString(Invariant);

    internal void PrepareShapeChannels()
    {
        // Leave imported model assets untouched. Only the avatar being built
        // needs unique names, including for channels loaded via external FBX.
        var skinned=Root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
            .Where(r=>r.sharedMesh && r.sharedMesh.blendShapeCount>1)
            .GroupBy(r=>r.sharedMesh).ToArray();
        foreach(var group in skinned)
        {
            var shapes=group.Key.Shapes;
            if(shapes.Select(c=>c.Name).Distinct(StringComparer.Ordinal).Count()==shapes.Count)continue;
            if(channelSuffix==null)
            {
                var names=Root.GetComponentsInChildren<Renderer>(true).Where(r=>r.sharedMesh)
                    .SelectMany(r=>r.sharedMesh.Shapes.Select(c=>c.Name)).Distinct(StringComparer.Ordinal).ToArray();
                int salt=0;
                channelSuffix="__MofuRunChannel_";
                while(names.Any(n=>n.Contains(channelSuffix,StringComparison.Ordinal)))
                    channelSuffix="__MofuRunChannel"+(++salt).ToString(Invariant)+"_";
            }
            var copy=group.Key.Copy();
            copy.Temporary=group.Key.Temporary;
            var occurrences=new Dictionary<string,int>(StringComparer.Ordinal);
            for(int i=0;i<copy.Shapes.Count;i++)
            {
                var shape=copy.Shapes[i];
                int occurrence=occurrences.GetValueOrDefault(shape.Name);
                occurrences[shape.Name]=occurrence+1;
                copy.Shapes[i]=shape with { Name=ChannelName(shape.Name,occurrence) };
            }
            foreach(var renderer in group)renderer.sharedMesh=copy;
        }
    }

    string DisplayChannel(string name)
    {
        if(channelSuffix==null)return name;
        // Merge Skinned Mesh can prefix every channel with the renderer name.
        int slot=name.LastIndexOf(channelSuffix,StringComparison.Ordinal);
        return slot>=0 && int.TryParse(name.AsSpan(slot+channelSuffix.Length),Invariant,out int ordinal) && ordinal>0
            ? name[..slot] : name;
    }

    // Recover ordinals from the final order. A preceding channel may have
    // been removed by Freeze Blend Shape or moved to another renderer.
    (string name,int occurrence) OutputChannel(GameObject target,string channel)
    {
        if(channelSuffix==null)return (channel,0);
        var mesh=target.GetComponent<Renderer>()?.sharedMesh;
        if(!mesh)return (channel,0);
        if(!outputChannels.TryGetValue(mesh,out var channels))
        {
            outputChannels[mesh]=channels=new(StringComparer.Ordinal);
            var occurrences=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var shape in mesh.Shapes)
            {
                var name=DisplayChannel(shape.Name);
                int occurrence=occurrences.GetValueOrDefault(name);
                occurrences[name]=occurrence+1;
                channels.Add(shape.Name,(name,occurrence));
            }
        }
        return channels.TryGetValue(channel,out var slot)?slot:(channel,0);
    }

    void BindMeshes()
    {
        BindMaterials();
        var shared = new Dictionary<string,Mesh>();
        foreach (var go in Objects.Values)
        {
            var n=go.Node;
            if (n.MeshId.Length==0) continue;
            // In Unilacrum bind poses and frames belong to the renderer. Distinct
            // skins can legitimately use a single geometry resource.
            var skin=n.Deformation;
            if (skin!=null || !shared.TryGetValue(n.MeshId,out var mesh))
            {
                mesh=ImportMesh(Scene.Meshes[n.MeshId],skin);
                ReadExtendedUV(mesh,Root.Node.Snapshots.GetValueOrDefault(MeshUvPrefix+n.MeshId));
                if(skin==null) shared.Add(n.MeshId,mesh);
            }
            Renderer renderer;
            if (skin!=null && skin.StaticMeshBounds==null)
            {
                var smr=go.AddComponent<SkinnedMeshRenderer>();
                renderer=smr;
                smr.bones=skin.Bones.Select(b=>b.NodeId.Length==0?null:Objects[b.NodeId].transform).ToArray();
                smr.rootBone=skin.RootBoneId==null ? null : Objects[skin.RootBoneId].transform;
                smr.updateWhenOffscreen=skin.Renderer?.UpdateWhenOffscreen ?? false;
                smr.quality=(SkinQuality)(skin.Renderer?.Quality ?? SceneSkinQuality.Auto);
                smr.skinnedMotionVectors=skin.Renderer?.SkinnedMotionVectors ?? true;
                smr.localBounds=skin.Renderer is {} r ? new(r.LocalBounds.Center,r.LocalBounds.Extents*2) : mesh.bounds;
                int i=0;
                foreach (var channel in skin.Frames.GroupBy(f=>(f.Name,f.NameOccurrence)))
                    smr.SetBlendShapeWeight(i++,channel.First().Weight);
            }
            else
            {
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                renderer=go.AddComponent<MeshRenderer>();
            }
            renderer.sharedMesh=mesh;
            ReadRendererSettings(n,renderer);
        }
    }

    static Mesh ImportMesh(SceneMesh source, SceneDeformation skin)
    {
        var mesh=new Mesh {
            Temporary=false, Id=source.Id, name=source.Name,
            vertices=source.Vertices.Select(v=>(Vector3)v).ToArray(),
            normals=source.Normals.Select(v=>(Vector3)v).ToArray(),
            tangents=source.Tangents.Select(v=>(Vector4)v).ToArray(),
            colors=source.Colors.Select(c=>new Color(c.X,c.Y,c.Z,c.W)).ToArray(),
            subMeshCount=source.SubMeshIndexCounts.Count,
            isReadable=source.IsReadable,
            indexFormat=source.Uses32BitIndices ? IndexFormat.UInt32 : IndexFormat.UInt16
        };
        var bounds=skin?.StaticMeshBounds ?? skin?.Renderer?.MeshBounds;
        mesh.bounds = bounds is {} b ? new(b.Center,b.Extents*2) : Mesh.BoundsOf(mesh.vertices);
        for(int channel=0;channel<8;channel++)
            mesh.channels[channel]=source.GetUVs(channel).Select(v=>(Vector2)v).ToArray();
        int offset=0;
        for(int i=0;i<mesh.subMeshCount;i++)
        {
            bool quads=source.QuadSubMeshes.Contains(i);
            int end=offset+source.SubMeshIndexCounts[i];
            var indices=new List<int>();
            while(offset<end)
            {
                indices.Add(source.Triangles[offset]);
                indices.Add(source.Triangles[offset+1]);
                indices.Add(source.Triangles[offset+2]);
                if (quads) indices.Add(source.Triangles[offset+5]);
                offset+=quads?6:3;
            }
            if(mesh.indexFormat==IndexFormat.UInt16 && indices.Any(index=>index>ushort.MaxValue))
            {
                int first=indices.Min();
                if(indices.Max()-first<=ushort.MaxValue)mesh.baseVertices[i]=first;
                else mesh.indexFormat=IndexFormat.UInt32;
            }
            mesh.parts[i]=(quads?MeshTopology.Quads:MeshTopology.Triangles,indices.ToArray());
        }
        mesh.Counts=new byte[mesh.vertexCount];
        if (skin==null) return mesh;
        mesh.bindposes=skin.Bones.Select(b=>new Matrix4x4(b.BindPose)).ToArray();
        mesh.Weights=skin.Influences.OrderBy(w=>w.Vertex).Select(w=>
        {
            checked { mesh.Counts[w.Vertex]++; }
            return new BoneWeight1 { boneIndex=w.Bone,weight=w.Weight };
        }).ToArray();
        foreach (var group in skin.Frames.GroupBy(f=>(f.Name,f.NameOccurrence)))
        {
            static Vector3[] Convert(IReadOnlyList<N.Vector3> values)
            {
                if(values.Count==0)return [];
                var result=new Vector3[values.Count];
                if(values is BlendDeltas sparse)
                    sparse.CopyTo(MemoryMarshal.Cast<Vector3,N.Vector3>(result.AsSpan()));
                else for(int i=0;i<result.Length;i++)result[i]=values[i];
                return result;
            }
            mesh.Shapes.Add(new(group.Key.Name,group.Select(f=>new Mesh.Frame(f.FrameWeight,Convert(f.DeltaVertices),
                Convert(f.DeltaNormals),Convert(f.DeltaTangents))).ToList()));
        }
        return mesh;
    }

    internal void CommitMeshes()
    {
        foreach (var renderer in Root.GetComponentsInChildren<Renderer>(true))
        {
            var node=renderer.gameObject.Node;
            var mesh=renderer is MeshRenderer ? renderer.GetComponent<MeshFilter>()?.sharedMesh : renderer.sharedMesh;
            if (!mesh) continue;
            if(node.MeshId.Length==0 && mesh.vertexCount==0 && renderer.Source!=null)continue;
            if(node.MeshId.Length==0)node.RendererEnabled=renderer.OutputEnabled;
            WriteMaterialSlots(node,renderer,mesh.subMeshCount);
            WriteRendererSettings(node,renderer);
            // NDMF can persist a generated mesh as a build-local subasset.
            // It still needs exporting, including the UVs assigned by AtlasTexture.
            // Vertex Color Remover clears the imported shared mesh in place.
            bool colorsRemoved=mesh.colors.Length==0 && mesh.Id!=null &&
                Scene.Meshes.TryGetValue(mesh.Id,out var original) && original.Colors.Count!=0;
            if (!mesh.Temporary && !colorsRemoved && !localAssets.Contains(AssetPath(mesh)))
            {
                if(renderer is SkinnedMeshRenderer skin && SkinChanged(node,skin,mesh)) ExportSkin(node,skin,mesh);
                continue;
            }
            if (!outputMeshes.TryGetValue(mesh,out var id))
            {
                id=ExportMesh(node,mesh);
                outputMeshes.Add(mesh,id);
            }
            node.MeshId=id;
            if (renderer is SkinnedMeshRenderer smr) ExportSkin(node,smr,mesh);
            else if (node.Deformation?.StaticMeshBounds is {} bounds && mesh.Shapes.Count!=0)
                node.SetStaticBlendShapes(Frames(mesh,null),bounds);
        }
    }

    string ExportMesh(SceneNode node,Mesh mesh)
    {
        var triangles=new List<int>();
        var counts=new List<int>();
        var quads=new List<int>();
        for(int i=0;i<mesh.subMeshCount;i++)
        {
            int before=triangles.Count;
            var (topology,indices)=mesh.parts[i];
            if (topology==MeshTopology.Triangles) triangles.AddRange(indices);
            else if (topology==MeshTopology.Quads)
            {
                if (indices.Length>0) quads.Add(i);
                for(int p=0;p<indices.Length;p+=4)
                    triangles.AddRange([indices[p],indices[p+1],indices[p+2],indices[p],indices[p+2],indices[p+3]]);
            }
            else throw new NotSupportedException($"Cannot export {topology}");
            counts.Add(triangles.Count-before);
        }
        if(counts.Count==0) counts.Add(0);
        var source=Scene.Meshes.GetValueOrDefault(node.MeshId);
        var empty=triangles.Count==0;
        N.Vector3[] positions=empty ? [] : mesh.vertices.Select(v=>(N.Vector3)v).ToArray();
        N.Vector3[] normals=empty ? [] : mesh.normals.Select(v=>(N.Vector3)v).ToArray();
        N.Vector4[] tangents=empty ? [] : mesh.tangents.Select(v=>(N.Vector4)v).ToArray();
        N.Vector4[] colors=empty ? [] : mesh.colors.Select(v=>new N.Vector4(v.r,v.g,v.b,v.a)).ToArray();
        var uv=Enumerable.Range(0,8).ToDictionary(i=>i,i=>(IReadOnlyList<N.Vector2>)
            (empty ? Array.Empty<N.Vector2>() : mesh.UV2(i).Select(v=>(N.Vector2)v).ToArray()));
        SnapshotField[] extended=empty ? [] : ExtendedUV(mesh).ToArray();
        if (source!=null && source.Vertices.SequenceEqual(positions) && source.Triangles.SequenceEqual(triangles)
            && source.Normals.SequenceEqual(normals) && source.Tangents.SequenceEqual(tangents) && source.Colors.SequenceEqual(colors)
            && source.SubMeshIndexCounts.SequenceEqual(counts) && source.QuadSubMeshes.SequenceEqual(quads)
            && uv.All(pair=>source.GetUVs(pair.Key).SequenceEqual(pair.Value)) && SameExtendedUV(source.Id,extended)) return source.Id;
        var uv0=uv[0];
        uv.Remove(0);
        string id;
        int next=1;
        do id=$"{source?.Id ?? "mesh"}-mofu-{next++}"; while (Scene.Meshes.ContainsKey(id) || Root.Node.Snapshots.ContainsKey(MeshUvPrefix+id));
        Scene.AddMesh(id,positions,triangles,normals,tangents,colors,uv0,counts,uv,quads,
            source?.IsReadable ?? true,source?.Uses32BitIndices==true || mesh.indexFormat==IndexFormat.UInt32,source?.Name ?? mesh.name);
        if(extended.Length!=0)Root.Node.AddSnapshot(new(MeshUvPrefix+id,MeshUvType,extended));
        return id;
    }

    IEnumerable<SceneBlendFrame> Frames(Mesh mesh,SkinnedMeshRenderer renderer)
    {
        var occurrences=new Dictionary<string,int>();
        int i=0;
        bool empty=mesh.parts.All(p=>p.indices.Length==0);
        // Both vector types are sequential XYZ floats. Freeze into the scene before yielding.
        ReadOnlySpan<N.Vector3> Convert(Vector3[] data) => empty ? [] : MemoryMarshal.Cast<Vector3,N.Vector3>(data.AsSpan());
        foreach (var shape in mesh.Shapes)
        {
            var name=DisplayChannel(shape.Name);
            int occurrence=occurrences.GetValueOrDefault(name);
            occurrences[name]=occurrence+1;
            foreach(var frame in shape.Frames)
                yield return new SceneBlendFrame(name,occurrence,frame.Weight,renderer?.GetBlendShapeWeight(i) ?? 0,
                    Convert(frame.Positions),
                    Convert(frame.Normals),Convert(frame.Tangents));
            i++;
        }
    }

    static bool SkinChanged(SceneNode node,SkinnedMeshRenderer renderer,Mesh mesh)
    {
        var old=node.Deformation;
        if(old==null || (renderer.rootBone?renderer.rootBone.gameObject.Node.Id:null)!=old.RootBoneId ||
           renderer.bones.Any(b=>!b) || !renderer.bones.Select(b=>b.gameObject.Node.Id).SequenceEqual(old.Bones.Select(b=>b.NodeId))) return true;
        var bounds=old.Renderer?.LocalBounds;
        var original=bounds is {} b?new Bounds(b.Center,b.Extents*2):mesh.bounds;
        if(renderer.localBounds!=original || renderer.updateWhenOffscreen!=(old.Renderer?.UpdateWhenOffscreen??false) ||
            renderer.skinnedMotionVectors!=(old.Renderer?.SkinnedMotionVectors??true) ||
            (SceneSkinQuality)renderer.quality!=(old.Renderer?.Quality??SceneSkinQuality.Auto)) return true;
        int i=0;
        foreach(var shape in old.Frames.GroupBy(f=>(f.Name,f.NameOccurrence)))
            if(shape.First().Weight!=renderer.GetBlendShapeWeight(i++)) return true;
        return false;
    }

    void ExportSkin(SceneNode node,SkinnedMeshRenderer renderer,Mesh mesh)
    {
        var old=node.Deformation;
        var bones=new List<SceneBone>();
        var weights=new List<SceneInfluence>();
        if(mesh.bindposes.Length!=renderer.bones.Length) throw new InvalidDataException("Mismatched bind pose count");
        // Preserve palette indices and weights. Unity writes a null Transform
        // for a deleted bone, so its share of the vertex contributes zero.
        for(int i=0;i<renderer.bones.Length;i++)
        {
            var bone=renderer.bones[i];
            bones.Add(new(bone?bone.gameObject.Node.Id:"",mesh.bindposes[i].Value));
        }
        if(mesh.parts.Any(p=>p.indices.Length!=0))
        {
            HashSet<int> missing=null;
            int index=0;
            for(int i=0;i<mesh.Counts.Length;i++)
                for(int j=0;j<mesh.Counts[i];j++)
                {
                    var w=mesh.Weights[index++];
                    if((uint)w.boneIndex>=bones.Count)
                        throw new InvalidDataException($"Invalid bone index {w.boneIndex} on {node.Name}");
                    if(w.weight>0 && bones[w.boneIndex].NodeId.Length==0)(missing??=new()).Add(w.boneIndex);
                    weights.Add(new(i,w.boneIndex,w.weight));
                }
            if(missing!=null)
                Debug.LogWarning($"Missing weighted bones on {node.Name} at indices [{string.Join(", ",missing)}]. Affected vertices may be pulled toward the origin.");
        }
        var render=old?.Renderer;
        if (render!=null || weights.Count==0 || renderer.localBounds!=mesh.bounds || renderer.updateWhenOffscreen || !renderer.skinnedMotionVectors || renderer.quality!=SkinQuality.Auto)
            render=new SceneSkinnedRenderer(new(mesh.bounds.center,mesh.bounds.extents),
                new(renderer.localBounds.center,renderer.localBounds.extents),renderer.updateWhenOffscreen,
                renderer.skinnedMotionVectors,(SceneSkinQuality)renderer.quality);
        string root=renderer.rootBone && bones.Count!=0 ? renderer.rootBone.gameObject.Node.Id : null;
        if (old?.RootBoneId==null && renderer.rootBone==renderer.transform) root=null;
        node.SetDeformation(bones,weights,Frames(mesh,renderer),root,render);
    }
}
