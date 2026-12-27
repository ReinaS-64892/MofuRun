using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using V=Unilacrum.ComponentValue;
using Kind=Unilacrum.Yaml.Wire.Node.KindOneofCase;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // Mesh asset schema also used by Unilacrum.AssetBundle.RenderingTree.
    // Format references (packed attributes, signs and UV channel layout)
    // https://github.com/Perfare/AssetStudio/blob/master/AssetStudio/Classes/Mesh.cs
    // https://github.com/Perfare/AssetStudio/blob/master/AssetStudio/Classes/AnimationClip.cs
    readonly struct PackedChannel
    {
        internal readonly int Count;
        readonly byte[] data;
        readonly int width;
        readonly uint mask;
        readonly float start,step;

        internal PackedChannel(V container,string name)
        {
            var channel=Field(container,name);
            Count=int.Parse(Field(channel,"m_NumItems")?.Scalar??"0",Invariant);
            if(Count==0)return;
            width=int.Parse(channel["m_BitSize"].Scalar,Invariant);
            // A zero-bit auxiliary channel can encode one constant for an
            // independently known vertex count. Vertex and index streams
            // themselves must carry data for each requested item.
            if(Count<0 || width is <0 or >32 || (width==0 && name is "m_Vertices" or "m_Triangles"))
                throw new InvalidDataException("Invalid packed mesh channel "+name);
            var bytes=channel["m_Data"];
            data=bytes.Kind==Kind.Scalar ? Convert.FromHexString(bytes.Scalar)
                : Items(bytes).Select(item=>byte.Parse(item.Scalar,Invariant)).ToArray();
            if((long)data.Length*8<(long)Count*width)
                throw new InvalidDataException("Truncated packed mesh channel "+name);
            mask=(uint)((1UL<<width)-1);
            start=Number(channel,"m_Start");
            var range=Number(channel,"m_Range");
            if(!float.IsFinite(range) || !float.IsFinite(start) || !float.IsFinite(start+range))
                throw new InvalidDataException("Non-finite packed mesh range "+name);
            step=width==0 ? 0 : range/mask;
        }

        // Values are contiguous, least significant bit first. An unaligned
        // 32-bit item can cross five bytes, so assemble into a wider word.
        internal uint Raw(int index)
        {
            if((uint)index>=Count)throw new InvalidDataException("Packed mesh channel size mismatch");
            long bit=(long)index*width;
            int at=(int)(bit>>3);
            int shift=(int)(bit&7);
            ulong word=0;
            for(int n=0;n<shift+width;n+=8)word|=(ulong)data[at++]<<n;
            return (uint)(word>>shift)&mask;
        }

        internal float this[int index]=>start+step*Raw(index);

        internal void Require(long expected,string label)
        {
            if(Count!=expected)throw new InvalidDataException($"Packed {label} count {Count}, expected {expected}");
        }
    }

    static void ReadPackedMesh(Mesh mesh,V data,PackedChannel positions)
    {
        if(positions.Count%3!=0)throw new InvalidDataException("Invalid packed vertex count");
        int count=positions.Count/3;
        var vertices=new Vector3[count];
        for(int i=0;i<count;i++)vertices[i]=new(positions[3*i],positions[3*i+1],positions[3*i+2]);
        mesh.vertices=vertices;
        var uv=new PackedChannel(data,"m_UV");
        uint layout=uint.Parse(Field(data,"m_UVInfo")?.Scalar??"0",Invariant);
        if(layout==0 && uv.Count>0)layout=uv.Count==2L*count ? 0x5u : 0x55u;
        int cursor=0;
        for(int slot=0;slot<8;slot++,layout>>=4)
        {
            if((layout&4)==0)continue;
            int size=(int)(layout&3)+1;
            if(size==1)throw new NotSupportedException("Single-component packed UV");
            if(uv.Count-cursor<(long)size*count)throw new InvalidDataException("Truncated packed UV channel");
            var range=Enumerable.Range(0,count);
            mesh.channels[slot]=size switch
            {
                2=>range.Select(i=>new Vector2(uv[cursor+2*i],uv[cursor+2*i+1])).ToArray(),
                3=>range.Select(i=>new Vector3(uv[cursor+3*i],uv[cursor+3*i+1],uv[cursor+3*i+2])).ToArray(),
                _=>range.Select(i=>new Vector4(uv[cursor+4*i],uv[cursor+4*i+1],uv[cursor+4*i+2],uv[cursor+4*i+3])).ToArray()
            };
            cursor+=size*count;
        }
        uv.Require(cursor,"UV");
        var normals=new PackedChannel(data,"m_Normals");
        if(normals.Count!=0)
        {
            var signs=new PackedChannel(data,"m_NormalSigns");
            normals.Require(2L*count,"normals");
            signs.Require(count,"normal signs");
            var values=new Vector3[count];
            for(int i=0;i<count;i++)values[i]=Direction(normals[2*i],normals[2*i+1],signs.Raw(i));
            mesh.normals=values;
        }
        var tangents=new PackedChannel(data,"m_Tangents");
        if(tangents.Count!=0)
        {
            var signs=new PackedChannel(data,"m_TangentSigns");
            tangents.Require(2L*count,"tangents");
            signs.Require(2L*count,"tangent signs");
            var values=new Vector4[count];
            for(int i=0;i<count;i++)
            {
                var v=Direction(tangents[2*i],tangents[2*i+1],signs.Raw(2*i));
                values[i]=new(v.x,v.y,v.z,signs.Raw(2*i+1)==0 ? -1 : 1);
            }
            mesh.tangents=values;
        }
        var colors=new PackedChannel(data,"m_FloatColors");
        if(colors.Count!=0)
        {
            colors.Require(4L*count,"colors");
            var values=new Color[count];
            for(int i=0;i<count;i++)values[i]=new(colors[4*i],colors[4*i+1],colors[4*i+2],colors[4*i+3]);
            mesh.colors=values;
        }
        ReadPackedWeights(mesh,new(data,"m_Weights"),new(data,"m_BoneIndices"));

        static Vector3 Direction(float x,float y,uint sign)
        {
            float z2=1-x*x-y*y;
            if(z2<0)return new Vector3(x,y,0).normalized;
            return new(x,y,MathF.Sqrt(z2)*(sign==0 ? -1 : 1));
        }
    }

    static void ReadPackedWeights(Mesh mesh,PackedChannel amounts,PackedChannel bones)
    {
        mesh.Counts=new byte[mesh.vertexCount];
        if(amounts.Count==0 && bones.Count==0)return;
        var weights=new List<BoneWeight1>();
        int value=0,index=0;
        for(int vertex=0;vertex<mesh.vertexCount;vertex++)
        {
            // Five-bit weights sum to 31. The fourth influence uses the
            // remainder and requires only a bone index.
            uint remaining=31;
            for(int slot=0;remaining!=0;slot++)
            {
                uint weight=slot==3 ? remaining : amounts.Raw(value++);
                if(weight>remaining)throw new InvalidDataException($"Packed skin weights exceed one at vertex {vertex}");
                remaining-=weight;
                int bone=checked((int)bones.Raw(index++));
                if(weight==0)continue;
                weights.Add(new(){boneIndex=bone,weight=weight/31f});
                mesh.Counts[vertex]++;
            }
        }
        amounts.Require(value,"weights");
        bones.Require(index,"bone indices");
        mesh.Weights=weights.ToArray();
    }
}
