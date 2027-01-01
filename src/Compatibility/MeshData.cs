using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Collections;

namespace Unity.Jobs
{
    [AttributeUsage(AttributeTargets.Assembly,AllowMultiple=true)]
    public sealed class RegisterGenericJobTypeAttribute : Attribute {public RegisterGenericJobTypeAttribute(Type type){}}
}
namespace Unity.Collections
{
    public class DeallocateOnJobCompletionAttribute:Attribute {}
    public class NativeDisableParallelForRestrictionAttribute:Attribute {}
    public struct NativeSlice<T> where T:struct
    {
        NativeArray<T> source;
        readonly nint address;
        readonly int stride,count;
        internal NativeSlice(nint address,int stride,int count)=>(this.address,this.stride,this.count)=(address,stride,count);
        public readonly int Length=>address==0?source.Length:count;
        public readonly T[] ToArray()
        {
            if(address==0)return source.ToArray();
            var result=new T[count];
            for(int i=0;i<count;i++)result[i]=At(i);
            return result;
        }
        public readonly NativeSlice<T> Slice(int start,int length)
        {
            if(address==0)return new(source,start,length);
            if(start<0 || length<0 || start>count-length)throw new ArgumentOutOfRangeException();
            return new(address+checked(stride*start),stride,length);
        }
        public NativeSlice(NativeArray<T> source,int start,int length)=>this.source=source.GetSubArray(start,length);
        public readonly ReadOnlySpan<T>.Enumerator GetEnumerator()=>address==0 ? source.AsReadOnlySpan().GetEnumerator() : new ReadOnlySpan<T>(ToArray()).GetEnumerator();
        public static implicit operator NativeSlice<T>(NativeArray<T> source)=>new(source,0,source.Length);
        readonly unsafe ref T At(int i)
        {
            if((uint)i>=(uint)count)throw new IndexOutOfRangeException();
            return ref System.Runtime.CompilerServices.Unsafe.AsRef<T>((byte*)address+checked(stride*i));
        }
        public T this[int i]
        {
            get=>address==0?source[i]:At(i);
            set {if(address==0)source[i]=value;else At(i)=value;}
        }
    }
    public partial struct NativeArray<T>
    {
        public readonly struct ReadOnly(NativeArray<T> source)
        {
            public int Length=>source.Length;
            public T this[int index]=>source[index];
            public ReadOnlySpan<T>.Enumerator GetEnumerator()=>source.AsReadOnlySpan().GetEnumerator();
            public NativeArray<U>.ReadOnly Reinterpret<U>() where U:unmanaged
            {
                return new(source.Reinterpret<U>(System.Runtime.CompilerServices.Unsafe.SizeOf<T>()));
            }
        }
        public readonly ReadOnly AsReadOnly()=>new(this);
        public static void Copy(NativeArray<T> src,NativeArray<T> dst,int length)=>Copy(src,0,dst,0,length);
        public static void Copy(NativeArray<T> src,int start,NativeArray<T> dst,int offset,int length)=>src.AsReadOnlySpan().Slice(start,length).CopyTo(dst.AsSpan().Slice(offset,length));
        public U ReinterpretLoad<U>(int offset) where U : unmanaged =>
            MemoryMarshal.Read<U>(MemoryMarshal.AsBytes(AsReadOnlySpan()[offset..]));
        public readonly NativeArray<U> Reinterpret<U>() where U:unmanaged=>
            Reinterpret<U>(System.Runtime.CompilerServices.Unsafe.SizeOf<T>());
        public readonly NativeArray<U> Reinterpret<U>(int size) where U : unmanaged
        {
            if(size!=System.Runtime.CompilerServices.Unsafe.SizeOf<T>() ||
                checked(size*Length)%System.Runtime.CompilerServices.Unsafe.SizeOf<U>()!=0)
                throw new ArgumentException("Mismatched NativeArray element size");
            var source=this;
            Span<U> View()=>MemoryMarshal.Cast<T,U>(source.AsSpan());
            return new NativeArray<U>(View,0,View().Length){backing=data??backing};
        }
    }
}
namespace Unity.Mathematics
{
#pragma warning disable CS8981
    public record struct half(Half value) { public static explicit operator half(float v)=>new((Half)v); public static implicit operator float(half h)=>(float)h.value; }
    public record struct float2(float x,float y)
    {
        public static float2 zero=>default;
        public static float2 operator +(float2 a,float2 b)=>new(a.x+b.x,a.y+b.y);
        public static float2 operator /(float2 a,float b)=>new(a.x/b,a.y/b);
        public static implicit operator float2(Vector2 v)=>new(v.x,v.y);
        public static implicit operator Vector2(float2 v)=>new(v.x,v.y);
    }
    public partial record struct float3(float x,float y,float z)
    {
        public static float3 zero=>default;
        public static float3 operator +(float3 a,float3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static float3 operator /(float3 a,float b)=>new(a.x/b,a.y/b,a.z/b);
        public static implicit operator float3(Vector3 v)=>new(v.x,v.y,v.z);
        public static implicit operator Vector3(float3 v)=>new(v.x,v.y,v.z);
        public static float3 operator -(float3 a,float3 b)=>(Vector3)a-(Vector3)b;
    }
    public record struct float4x4(Matrix4x4 value)
    {
        public float4x4(float4 c0,float4 c1,float4 c2,float4 c3):this(new Matrix4x4(c0,c1,c2,c3)){}
        public float4 c0=>new(value.m00,value.m10,value.m20,value.m30);
        public float4 c1=>new(value.m01,value.m11,value.m21,value.m31);
        public float4 c2=>new(value.m02,value.m12,value.m22,value.m32);
        public float4 c3=>new(value.m03,value.m13,value.m23,value.m33);
        public static float4x4 identity=>new(Matrix4x4.identity);
        public static implicit operator float4x4(Matrix4x4 m)=>new(m);
    }
    public static partial class math
    {
        public static float4x4 mul(float4x4 a,float4x4 b)=>a.value*b.value;
        public static float3 transform(float4x4 m,float3 point)=>m.value.MultiplyPoint3x4(point);
        public static float lengthsq(float4 v)=>v.x*v.x+v.y*v.y+v.z*v.z+v.w*v.w;
        public static float dot(float3 a,float3 b)=>Vector3.Dot(a,b);
        public static int clamp(int a,int min,int max)=>Math.Clamp(a,min,max);
        public static float floor(float v)=>MathF.Floor(v);
        public static float max(float a,float b)=>MathF.Max(a,b);
    }
#pragma warning restore CS8981
}
namespace UnityEngine
{
    public readonly record struct Hash128(ulong Low,ulong High)
    {
        internal Hash128(int id):this((uint)id,0) {}

        // FaceTune includes the hexadecimal bytes in its generated parameter names.
        static readonly System.Data.HashFunction.SpookyHash.ISpookyHashV2 Spooky =
            System.Data.HashFunction.SpookyHash.SpookyHashV2Factory.Instance.Create(
                new System.Data.HashFunction.SpookyHash.SpookyHashConfig { HashSizeInBits=128 });
        public static Hash128 Compute(string value) => ComputeBytes(System.Text.Encoding.UTF8.GetBytes(value));
        public static Hash128 Compute(int value) => ComputeBytes(BitConverter.GetBytes(value));
        static Hash128 ComputeBytes(byte[] data)
        {
            var bytes=Spooky.ComputeHash(data).Hash;
            return new(System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(bytes),
                System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(8)));
        }
        public override string ToString()
        {
            Span<byte> bytes=stackalloc byte[16];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(bytes,Low);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(bytes[8..],High);
            return Convert.ToHexStringLower(bytes);
        }
    }
    public partial class Mesh
    {
        public static MeshDataArray AcquireReadOnlyMeshData(Mesh mesh)=>new([new(mesh)]);
        public static MeshDataArray AcquireReadOnlyMeshData(List<Mesh> meshes)=>new(meshes.Select(m=>new MeshData(m)).ToArray());
        public static MeshDataArray AllocateWritableMeshData(int count)=>
            new(Enumerable.Range(0,count).Select(_=>new MeshData(new Mesh())).ToArray());
        public static void ApplyAndDisposeWritableMeshData(MeshDataArray data,Mesh mesh,MeshUpdateFlags flags)=>
            ApplyAndDisposeWritableMeshData(data,new List<Mesh>{mesh},flags);
        public static void ApplyAndDisposeWritableMeshData(MeshDataArray data,List<Mesh> meshes,MeshUpdateFlags flags)
        {
            if(meshes.Count!=data.Length)throw new ArgumentException("Mesh count mismatch");
            for(int i=0;i<data.Length;i++)data[i].Apply(meshes[i]);
            data.Dispose();
        }
        public readonly struct MeshDataArray(MeshData[] data) : IDisposable
        {
            public int Length=>data.Length;
            public MeshData this[int i]=>data[i];
            public void Dispose(){}
        }
        public readonly struct MeshData(Mesh mesh)
        {
            sealed class Buffers
            {
                public readonly Dictionary<int,byte[]> Streams=new();
                public Array Indices;
                public SubMeshDescriptor[] Parts;
            }
            readonly Buffers buffers=new();
            public void GetNormals(NativeArray<Vector3> result)=>mesh.normals.AsSpan().CopyTo(result.AsSpan());
            public void SetVertexBufferParams(int count,NativeArray<VertexAttributeDescriptor> layout)=>
                mesh.SetVertexBufferParams(count,layout.ToArray());
            public void SetIndexBufferParams(int count,IndexFormat format)
            {
                mesh.indexFormat=format;
                buffers.Indices=format==IndexFormat.UInt16?new ushort[count]:new int[count];
            }
            public void SetSubMesh(int index,SubMeshDescriptor part)=>buffers.Parts[index]=part;
            internal void Apply(Mesh destination)
            {
                destination.SetVertexBufferParams(vertexCount,mesh.GetVertexAttributes());
                foreach(var (stream,bytes) in buffers.Streams)
                    destination.SetVertexBufferData(bytes,0,0,bytes.Length,stream);
                destination.indexFormat=indexFormat;
                destination.subMeshCount=subMeshCount;
                int[] indices=buffers.Indices is ushort[] small?Array.ConvertAll(small,i=>(int)i):(int[])buffers.Indices;
                for(int i=0;i<subMeshCount;i++)
                {
                    var part=buffers.Parts[i];
                    destination.SetIndices(indices,part.indexStart,part.indexCount,part.topology,i,part.baseVertex);
                }
            }
            public int vertexCount=>mesh.vertexCount;
            public void GetIndices(NativeArray<int> result,int index,bool applyBaseVertex=true) =>
                mesh.GetIndices(index,applyBaseVertex).AsSpan().CopyTo(result.AsSpan());
            public void GetUVs(int channel,NativeArray<Vector2> result) =>
                mesh.UV2(channel).ToArray().AsSpan().CopyTo(result.AsSpan());
            public void GetVertices(NativeArray<Vector3> result) => mesh.vertices.AsSpan().CopyTo(result.AsSpan());
            public int subMeshCount {get=>buffers.Parts?.Length??mesh.subMeshCount;set=>buffers.Parts=new SubMeshDescriptor[value];}
            public IndexFormat indexFormat=>mesh.indexFormat;
            public SubMeshDescriptor GetSubMesh(int submesh)=>buffers.Parts?[submesh]??mesh.GetSubMesh(submesh);
            public int GetVertexAttributeOffset(VertexAttribute attr)=>mesh.GetVertexAttributeOffset(attr);
            public int GetVertexAttributeStream(VertexAttribute attr)=>mesh.GetVertexAttributeStream(attr);
            public int GetVertexAttributeDimension(VertexAttribute attr)=>mesh.GetVertexAttributeDimension(attr);
            public VertexAttributeFormat GetVertexAttributeFormat(VertexAttribute attr)=>mesh.GetVertexAttributeFormat(attr);
            public int GetVertexBufferStride(int stream)=>mesh.GetVertexBufferStride(stream);
            public bool HasVertexAttribute(VertexAttribute attr)=>mesh.GetVertexAttributeStream(attr)>=0;
            public NativeArray<T> GetIndexData<T>() where T : unmanaged
            {
                if(buffers.Indices==null)
                {
                    var offsets=mesh.baseVertices;
                    var indices=mesh.parts.SelectMany((p,i)=>p.indices.Select(index=>index-offsets[i])).ToArray();
                    buffers.Indices=indexFormat==IndexFormat.UInt16 ? Array.ConvertAll(indices,i=>checked((ushort)i)) : indices;
                }
                return buffers.Indices is ushort[] small?NativeArray<T>.Wrap(small):NativeArray<T>.Wrap((int[])buffers.Indices);
            }
            public NativeArray<T> GetVertexData<T>(int stream) where T : unmanaged
            {
                lock(buffers.Streams)
                {
                    if(!buffers.Streams.TryGetValue(stream,out var bytes))
                        buffers.Streams.Add(stream,bytes=mesh.Interleave(stream));
                    return NativeArray<T>.Wrap(bytes);
                }
            }
        }
    }
}
namespace UnityEngine
{
    public partial class Mesh
    {
        // A separate stream lets MeshVertexCopyUtil reorder vertices and
        // weights together, including vertices with more than four influences.
        int pendingBoneWidth;
        int BoneWidth=>pendingBoneWidth>0 ? pendingBoneWidth :
            Weights.Length==0 ? 0 : Math.Max(4,(int)Counts.Max());
        public int vertexBufferCount=>vertexCount==0 ? 0 : BoneWidth==0 ? 1 : 2;
        public int GetVertexBufferStride(int stream)=>stream switch
        {
            0=>Streams().Sum(s=>s.width)*sizeof(float),
            1=>BoneWidth*(sizeof(float)+sizeof(int)),
            _=>0
        };
        public GraphicsBuffer GetVertexBuffer(int stream)=>new(Interleave(stream),GetVertexBufferStride(stream));
        public VertexAttributeDescriptor[] GetVertexAttributes()
        {
            if(vertexCount==0 && retainedLayout.Length>0)return retainedLayout.ToArray();
            var attrs=Streams().Select(s=>new VertexAttributeDescriptor(s.attr,VertexAttributeFormat.Float32,s.width,0)).ToList();
            int width=BoneWidth;
            if(width>0)
            {
                attrs.Add(new(VertexAttribute.BlendWeight,VertexAttributeFormat.Float32,width,1));
                attrs.Add(new(VertexAttribute.BlendIndices,VertexAttributeFormat.UInt32,width,1));
            }
            return attrs.ToArray();
        }
        public int GetVertexAttributeOffset(VertexAttribute attribute)=>attribute switch
        {
            VertexAttribute.BlendWeight=>0,VertexAttribute.BlendIndices=>BoneWidth*sizeof(float),
            _=>Streams().TakeWhile(a=>a.attr!=attribute).Sum(a=>a.width)*sizeof(float)
        };
        public int GetVertexAttributeStream(VertexAttribute attribute)=>
            attribute is VertexAttribute.BlendWeight or VertexAttribute.BlendIndices ? (BoneWidth>0?1:-1) : Streams().Any(a=>a.attr==attribute)?0:-1;
        public VertexAttributeFormat GetVertexAttributeFormat(VertexAttribute attribute)=>
            attribute==VertexAttribute.BlendIndices ? VertexAttributeFormat.UInt32 : VertexAttributeFormat.Float32;
        public int GetVertexAttributeDimension(VertexAttribute attribute)
        {
            int dimension=attribute is VertexAttribute.BlendWeight or VertexAttribute.BlendIndices
                ? BoneWidth : Streams().FirstOrDefault(a=>a.attr==attribute).width;
            return dimension>0?dimension:retainedLayout.FirstOrDefault(a=>a.attribute==attribute).dimension;
        }

        byte[] PackBones()
        {
            int width=BoneWidth;
            var bytes=new byte[checked(vertexCount*width*8)];
            var words=MemoryMarshal.Cast<byte,int>(bytes);
            int next=0;
            if(Weights.Length==0)return bytes;
            for(int i=0;i<vertexCount;i++)
                for(int j=0;j<Counts[i];j++)
                {
                    var w=Weights[next++];
                    int offset=i*2*width+j;
                    words[offset]=BitConverter.SingleToInt32Bits(w.weight);
                    words[offset+width]=w.boneIndex;
                }
            return bytes;
        }

        void UnpackBones(ReadOnlySpan<byte> data)
        {
            int width=BoneWidth;
            var words=MemoryMarshal.Cast<byte,int>(data);
            Counts=new byte[vertexCount];
            var weights=new List<BoneWeight1>();
            for(int i=0;i<vertexCount;i++)
                for(int j=0;j<width;j++)
                {
                    int offset=i*2*width+j;
                    float w=BitConverter.Int32BitsToSingle(words[offset]);
                    if(w==0)continue;
                    Counts[i]++;
                    weights.Add(new(){boneIndex=words[offset+width],weight=w});
                }
            Weights=weights.ToArray();
            pendingBoneWidth=0;
        }

        static Span<byte> ChannelBytes(Array values)=>values switch
        {
            Vector2[] a=>MemoryMarshal.AsBytes(a.AsSpan()),
            Vector3[] a=>MemoryMarshal.AsBytes(a.AsSpan()),
            Vector4[] a=>MemoryMarshal.AsBytes(a.AsSpan()),
            Color[] a=>MemoryMarshal.AsBytes(a.AsSpan()),
            _=>throw new NotSupportedException(values.GetType().Name)
        };
        byte[] Interleave(int stream)
        {
            if(stream==1)return PackBones();
            if(stream!=0) throw new ArgumentOutOfRangeException(nameof(stream));
            int stride=GetVertexBufferStride(stream);
            var bytes=new byte[checked(stride*vertexCount)];
            int offset=0;
            foreach(var (_,values,width) in Streams())
            {
                int size=width*sizeof(float);
                var source=ChannelBytes(values);
                for(int i=0;i<vertexCount;i++)
                    source.Slice(i*size,size).CopyTo(bytes.AsSpan(i*stride+offset));
                offset+=size;
            }
            return bytes;
        }
        public void SetVertexBufferParams(int count,params VertexAttributeDescriptor[] attributes)
        {
            retainedLayout=[];
            vertices=normals=[]; tangents=[]; vertexColors=[];
            Counts=[];Weights=[];pendingBoneWidth=0;
            for(int i=0;i<channels.Length;i++) channels[i]=Array.Empty<Vector2>();
            foreach(var a in attributes)
            {
                switch(a.attribute)
                {
                    case VertexAttribute.BlendWeight or VertexAttribute.BlendIndices:
                        if(a.stream!=1 || a.dimension is <1 or >255 || pendingBoneWidth!=0 && a.dimension!=pendingBoneWidth)
                            throw new NotSupportedException("Invalid bone stream");
                        pendingBoneWidth=a.dimension;
                        break;
                    case VertexAttribute.Position: vertices=new Vector3[count];break;
                    case VertexAttribute.Normal:normals=new Vector3[count];break;
                    case VertexAttribute.Tangent:tangents=new Vector4[count];break;
                    case VertexAttribute.Color:vertexColors=new Color[count];break;
                    case >=VertexAttribute.TexCoord0 and <=VertexAttribute.TexCoord7:
                        channels[a.attribute-VertexAttribute.TexCoord0]=a.dimension switch
                        {
                            2=>new Vector2[count],3=>new Vector3[count],4=>new Vector4[count],
                            _=>throw new NotSupportedException($"UV dimension {a.dimension}")
                        };
                        break;
                    default:throw new NotSupportedException(a.attribute.ToString());
                }
            }
        }
        public void SetVertexBufferData(byte[] data,int start,int offset,int count,int stream)
        {
            var stride=GetVertexBufferStride(stream);
            if(offset!=0 || count!=stride*vertexCount || stream is <0 or >1) throw new NotSupportedException("Partial vertex buffer");
            if(stream==1){UnpackBones(data.AsSpan(start,count));return;}
            foreach(var (_,values,width) in Streams())
            {
                int size=width*sizeof(float);
                var dest=ChannelBytes(values);
                for(int i=0;i<vertexCount;i++)
                    data.AsSpan(start+i*stride+offset,size).CopyTo(dest.Slice(i*size));
                offset+=size;
            }
        }
        public int bindposeCount=>bindposes.Length;
        public void GetBindposes(List<Matrix4x4> output){output.Clear();output.AddRange(bindposes);}
        public void ClearBlendShapes()=>Shapes.Clear();
        public MeshTopology GetTopology(int index)=>parts[index].topology;
        public int[] GetIndices(int index,bool applyBaseVertex=true)
        {
            int[] indices=parts[index].indices.ToArray();
            if(!applyBaseVertex && baseVertices[index]!=0)
                for(int i=0;i<indices.Length;i++)indices[i]-=baseVertices[index];
            return indices;
        }
        public void SetIndices(int[] indices,MeshTopology topology,int index,bool calculateBounds=true,int baseVertex=0)
            =>SetIndices(indices,0,indices.Length,topology,index,baseVertex);
        public void SetIndices(List<int> indices,int start,int count,MeshTopology topology,int index,int baseVertex=0)
            =>SetIndices(indices.ToArray(),start,count,topology,index,baseVertex);
        public void SetIndices(IReadOnlyList<ushort> indices,int start,int count,MeshTopology topology,int index,bool calculateBounds,int baseVertex)
            =>SetIndices(indices.Select(i=>(int)i).ToArray(),start,count,topology,index,baseVertex);
    }
}
namespace UnityEngine
{
    public partial class SkinnedMeshRenderer
    {
        // Mesh selectors request positions after applying shape frames and skinning.
        public void BakeMesh(Mesh target,bool useScale=false)
        {
            var mesh=sharedMesh;
            target.Clear();
            var positions=mesh.vertices.ToArray();
            for(int i=0;i<mesh.Shapes.Count;i++)
            {
                float weight=GetBlendShapeWeight(i);
                if(weight==0) continue;
                var frames=mesh.Shapes[i].Frames;
                var keys=frames.Select(f=>(f.Weight,f.Positions)).ToList();
                if(!keys.Any(f=>f.Weight==0)) keys.Add((0,[]));
                keys.Sort((a,b)=>a.Weight.CompareTo(b.Weight));
                if(keys.Count<2) continue;
                int high=keys.FindIndex(f=>f.Weight>=weight);
                high=high<0 ? keys.Count-1 : Math.Max(1,high);
                var a=keys[high-1];
                var b=keys[high];
                float factor=(weight-a.Weight)/(b.Weight-a.Weight);
                for(int j=0;j<positions.Length;j++)
                {
                    if(a.Positions.Length>0) positions[j]+=a.Positions[j]*(1-factor);
                    if(b.Positions.Length>0) positions[j]+=b.Positions[j]*factor;
                }
            }
            if(mesh.Weights.Length>0)
            {
                var inverse=transform.worldToLocalMatrix;
                var matrices=bones.Select((b,i)=>b ? inverse*b.localToWorldMatrix*mesh.bindposes[i] : default).ToArray();
                for(int i=0,j=0;i<positions.Length;i++)
                {
                    if(mesh.Counts[i]==0) continue;
                    Vector3 vertex=default;
                    for(int k=0;k<mesh.Counts[i];k++)
                    {
                        var w=mesh.Weights[j++];
                        vertex+=matrices[w.boneIndex].MultiplyPoint3x4(positions[i])*w.weight;
                    }
                    positions[i]=vertex;
                }
            }
            if(useScale)
            {
                var scale=transform.lossyScale;
                for(int i=0;i<positions.Length;i++) positions[i]=Vector3.Scale(positions[i],scale);
            }
            target.vertices=positions;
            // TexTransTool reads both the deformed positions and the original
            // texture coordinates from this mesh. Empty UV streams collapse
            // every projected triangle to a single point.
            target.channels=mesh.channels.Select(channel=>(Array)channel.Clone()).ToArray();
            target.parts=mesh.parts.Select(part=>(part.topology,part.indices.ToArray())).ToArray();
            target.baseVertices=mesh.baseVertices.ToArray();
            target.indexFormat=mesh.indexFormat;
        }
    }
}
