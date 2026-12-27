using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Unilacrum;
using static System.Buffers.Binary.BinaryPrimitives;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // SceneMesh represents XY for every UV channel. Keep the additional
    // dimensions by mesh ID and vertex index in the package's snapshot table.
    // Values use IEEE 754 single precision in little-endian vertex order.
    internal const string MeshUvPrefix="MofuRun.MeshUV.";
    const string MeshUvType="MofuRunMeshUV";

    static void ReadExtendedUV(Mesh mesh,ObjectSnapshot data)
    {
        if(data==null)return;
        if(data.TypeName!=MeshUvType || data.Fields.Count==0)
            throw new InvalidDataException($"Invalid UV snapshot {data.Key}");
        foreach(var field in data.Fields)
        {
            if(field.Name is not ['u','v', >= '0' and <= '7'] ||
                mesh.channels[field.Name[2]-'0'] is not Vector2[] {Length:>0} xy)
                throw new InvalidDataException($"Missing or duplicate UV channel {data.Key}/{field.Name}");
            int slot=field.Name[2]-'0';
            int stride=field.TypeName switch {"Float32Z"=>4,"Float32ZW"=>8,_=>0};
            var bytes=field.GetValue<ReadOnlyMemory<byte>>().Span;
            if(stride==0 || bytes.Length!=(long)xy.Length*stride)
                throw new InvalidDataException($"Invalid UV payload {data.Key}/{field.Name}");
            if(stride==4)
            {
                var channel=new Vector3[xy.Length];
                for(int i=0;i<channel.Length;i++)
                    channel[i]=new(xy[i].x,xy[i].y,ReadSingleLittleEndian(bytes[(i*4)..]));
                mesh.channels[slot]=channel;
            }
            else
            {
                var channel=new Vector4[xy.Length];
                for(int i=0;i<channel.Length;i++)
                    channel[i]=new(xy[i].x,xy[i].y,ReadSingleLittleEndian(bytes[(i*8)..]),ReadSingleLittleEndian(bytes[(i*8+4)..]));
                mesh.channels[slot]=channel;
            }
        }
    }

    static IEnumerable<SnapshotField> ExtendedUV(Mesh mesh)
    {
        for(int slot=0;slot<mesh.channels.Length;slot++)
        {
            switch(mesh.channels[slot])
            {
                case Vector3[] {Length:>0} xyz:
                {
                    var bytes=new byte[checked(xyz.Length*4)];
                    for(int i=0;i<xyz.Length;i++)WriteSingleLittleEndian(bytes.AsSpan(i*4),xyz[i].z);
                    yield return SnapshotField.Scalar("uv"+slot,"Float32Z",bytes);
                    break;
                }
                case Vector4[] {Length:>0} xyzw:
                {
                    var bytes=new byte[checked(xyzw.Length*8)];
                    for(int i=0;i<xyzw.Length;i++)
                    {
                        WriteSingleLittleEndian(bytes.AsSpan(i*8),xyzw[i].z);
                        WriteSingleLittleEndian(bytes.AsSpan(i*8+4),xyzw[i].w);
                    }
                    yield return SnapshotField.Scalar("uv"+slot,"Float32ZW",bytes);
                    break;
                }
            }
        }
    }

    bool SameExtendedUV(string id,SnapshotField[] fields)
    {
        if(!Root.Node.Snapshots.TryGetValue(MeshUvPrefix+id,out var original))return fields.Length==0;
        if(fields.Length!=original.Fields.Count)return false;
        foreach(var field in fields)
        {
            var prior=original.Fields.FirstOrDefault(f=>f.Name==field.Name);
            if(prior?.TypeName!=field.TypeName || !field.GetValue<ReadOnlyMemory<byte>>().Span
                .SequenceEqual(prior.GetValue<ReadOnlyMemory<byte>>().Span))return false;
        }
        return true;
    }
}
