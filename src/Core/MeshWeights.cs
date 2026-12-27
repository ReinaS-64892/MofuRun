using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Unilacrum;
using Kind=Unilacrum.Yaml.Wire.Node.KindOneofCase;
using static System.Buffers.Binary.BinaryPrimitives;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // Inverse of Unilacrum.AssetBundle DeformationWriter.WriteVariableWeights.
    // The inline four weights may be a normalized subset of this table.
    // Each vertex owns the half-open range between two word offsets.
    static void ReadVariableWeights(Mesh mesh,ComponentValue data)
    {
        if(data==null)return;
        uint[] words;
        if(data.Kind==Kind.Scalar)
        {
            var raw=Convert.FromHexString(data.Scalar);
            if(raw.Length%4!=0)throw new InvalidDataException("Truncated variable bone weights");
            words=new uint[raw.Length/4];
            for(int i=0;i<words.Length;i++)words[i]=ReadUInt32LittleEndian(raw.AsSpan(i*4));
        }
        else words=Items(data).Select(item=>uint.Parse(item.Scalar,Invariant)).ToArray();
        if(words.Length==0)return;
        int count=mesh.vertexCount;
        if(words.Length<=count || words[0]!=count+1 || words[count]!=words.Length)
            throw new InvalidDataException("Incorrect variable bone weight table size");

        var weights=new List<BoneWeight1>(words.Length-count-1);
        var counts=new byte[count];
        var bones=new HashSet<int>();
        for(int i=0;i<count;i++)
        {
            uint begin=words[i],end=words[i+1];
            if(end<begin || end>words.Length || end-begin>byte.MaxValue)
                throw new InvalidDataException($"Invalid variable bone weight offsets for vertex {i}");
            bones.Clear();
            int total=0;
            for(uint j=begin;j<end;j++)
            {
                int bone=(ushort)words[j];
                int weight=(int)(words[j]>>16);
                if(weight==0)continue;
                if(!bones.Add(bone))throw new InvalidDataException($"Duplicate bone {bone} for vertex {i}");
                weights.Add(new(){boneIndex=bone,weight=weight/(float)ushort.MaxValue});
                counts[i]++;
                total+=weight;
            }
            if(begin!=end && Math.Abs(total-ushort.MaxValue)>end-begin)
                throw new InvalidDataException($"Invalid variable skin weight sum for vertex {i}");
            if(total!=0 && total!=ushort.MaxValue)
                for(int j=weights.Count-counts[i];j<weights.Count;j++)
                {
                    var item=weights[j];
                    item.weight*=ushort.MaxValue/(float)total;
                    weights[j]=item;
                }
        }
        mesh.Counts=counts;
        mesh.Weights=weights.ToArray();
    }
}
