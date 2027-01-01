using System;
using System.Runtime.InteropServices;
using UnityEngine.Rendering;

namespace UnityEngine.Rendering
{
    [Flags]
    public enum MeshUpdateFlags
    {
        Default=0, DontValidateIndices=1, DontResetBoneBounds=2, DontNotifyMeshUsers=4, DontRecalculateBounds=8
    }
    public enum VertexAttribute
    {
        Position,Normal,Tangent,Color,TexCoord0,TexCoord1,TexCoord2,TexCoord3,TexCoord4,TexCoord5,TexCoord6,TexCoord7,
        BlendWeight,BlendIndices
    }
    public enum VertexAttributeFormat { Float32,Float16,UNorm8,SNorm8,UNorm16,SNorm16,UInt8,SInt8,UInt16,SInt16,UInt32,SInt32 }
    public record struct VertexAttributeDescriptor(VertexAttribute attribute, VertexAttributeFormat format=VertexAttributeFormat.Float32,int dimension=3,int stream=0);
    public record struct SubMeshDescriptor(int indexStart,int indexCount,MeshTopology topology=MeshTopology.Triangles,int baseVertex=0)
    {
        public int firstVertex,vertexCount;
        public UnityEngine.Bounds bounds;
    }
    public enum IndexFormat { UInt16,UInt32 }
    public enum GraphicsDeviceType { Null, Managed }
}
namespace UnityEngine
{
    public record struct LayerMask(int value)
    {
        public static implicit operator int(LayerMask mask)=>mask.value;
        public static implicit operator LayerMask(int value)=>new(value);
    }
    public static partial class SystemInfo
    {
        public static GraphicsDeviceType graphicsDeviceType => GraphicsDeviceType.Managed;
    }
    public static class Random
    {
        static readonly System.Random generator = new(0);
        public static float Range(float min,float max)=>min+(max-min)*generator.NextSingle();
        public static int Range(int min,int max) => generator.Next(min,max);
    }
    public sealed class GraphicsBuffer(byte[] data,int vertexStride)
    {
        public int count=>vertexStride==0?0:data.Length/vertexStride;
        public int stride=>vertexStride;
        public void GetData(byte[] dest)=>data.CopyTo(dest,0);
    }
    public partial record struct Color(float r,float g,float b,float a=1)
    {
        public static Color red => new(1,0,0);
        public static Color cyan=>new(0,1,1,1);
        public static Color clear => default;
        public static Color white => new(1,1,1,1);
        public static Color operator *(Color c,float factor)=>new(c.r*factor,c.g*factor,c.b*factor,c.a*factor);
        public static Color operator +(Color a,Color b)=>new(a.r+b.r,a.g+b.g,a.b+b.b,a.a+b.a);
        public static implicit operator Color(Vector4 v) => new(v.x,v.y,v.z,v.w);
        public static implicit operator Vector4(Color c) => new(c.r,c.g,c.b,c.a);
        public static implicit operator Color32(Color c)
        {
            static byte Byte(float v) => (byte)Math.Clamp(MathF.Round(v*255),0,255);
            return new(Byte(c.r),Byte(c.g),Byte(c.b),Byte(c.a));
        }
    }
    public record struct Color32(byte r,byte g,byte b,byte a)
    {
        public static implicit operator Color(Color32 c) => new(c.r/255f,c.g/255f,c.b/255f,c.a/255f);
    }
    public enum MeshTopology { Triangles=0,Quads=2,Lines=3,LineStrip=4,Points=5 }
    public struct BoneWeight1 { public int boneIndex; public float weight; }
    public partial class Component
    {
        public bool CompareTag(string tag) => gameObject.Node.Tag == tag;
    }
}
namespace UnityEditor
{
    public static class MeshUtility
    {
        public static UnityEngine.Mesh.MeshDataArray AcquireReadOnlyMeshData(UnityEngine.Mesh mesh)=>UnityEngine.Mesh.AcquireReadOnlyMeshData(mesh);
        public static UnityEngine.Mesh.MeshDataArray AcquireReadOnlyMeshData(System.Collections.Generic.List<UnityEngine.Mesh> meshes)=>UnityEngine.Mesh.AcquireReadOnlyMeshData(meshes);
        public static int GetMeshCompression(UnityEngine.Mesh mesh) => 0;
        public static void SetMeshCompression(UnityEngine.Mesh mesh,int value)
        {
            if (value != 0) throw new NotSupportedException("Mesh compression");
        }
    }
}
